# 多 Agent 决策：把 LLM 从"决策者"降级为"信号源"

> **这一章要回答的问题**：LLM 到底该在量化系统里扮演什么角色？
> 答案是：**它只能提出意图，不能决定意图是否成立。**
> 这一章把这条纪律拆成六层可执行的机制——
> **提示词版本化、上下文脱敏、输出解析、白名单校验、分歧转观望、决策幂等。**

---

## 0. 一个角色的重新定义

### 0.1 三种可能的架构

| 架构 | LLM 的权限 | 失效模式 |
|---|---|---|
| **A. LLM 直接下单** | 输出即订单 | 编造指标、越界仓位、无风控、无审计 |
| **B. LLM 出策略，人写代码执行** | 输出是代码/参数 | 难以审计，每次都要人改代码 |
| **C. LLM 出意图，机器判定** | **输出是受限结构** | 意图被拒、观望——**这是本章的架构** |

架构 C 的关键在于**"意图"这个词的严格定义**：

> **意图 = 一个待验证的请求，不是一个已生效的决定。**
> 它带着「我为什么这么做」的理由，和「我依据什么指标」的白名单引用，
> 但**它必须先通过意图校验（引用是否合法）、再通过风控闸门（是否可执行）**，
> 才可能变成一笔订单。

### 0.2 为什么这个降级是必要的

用一句话说：**LLM 的输出是概率性的，风控的输出是确定性的。**
让一个概率性的东西直接驱动一个确定性的动作，中间必须有**一道确定性的闸**。

更实际的理由是**责任归属**：
一笔亏钱的交易，责任在谁？
- 如果 LLM 直接下单 → 责任在"模型" → **不可追责**；
- 如果 LLM 出意图、风控否决 → 责任在"风控规则" → **可追责、可复盘、可改进**。

---

## 1. LLM 客户端的工程契约

解剖标本的 LLM 客户端（上游 `crates/core/src/agent/llm.rs`）在文件头写了四条纪律：

```rust
//! 纪律：
//!   - 温度固定 0.2（`docs/PRD.md` §19.12 `AGENT_TEMPERATURE`），保证决策稳定
//!   - 单次响应超时不产生半成品意图
//!   - **密钥失效自动切换备用**（防灾），切换过程对上层透明
//!   - **密钥永不出现在错误信息与日志里**
```

### 1.1 温度固定 0.2

```rust
pub struct LlmConfig {
    pub provider: String,
    pub base_url: String,
    pub model: String,
    pub timeout: Duration,
    pub temperature: f32,      // 固定 0.2
    pub max_tokens: u32,
    pub max_retries: u32,
}
```

默认值：

```rust
impl Default for LlmConfig {
    fn default() -> Self {
        LlmConfig {
            provider: "deepseek".into(),
            base_url: "https://api.deepseek.com/v1".into(),
            model: "deepseek-chat".into(),
            timeout: Duration::from_secs(40),
            temperature: 0.2,
            max_tokens: 2000,
            max_retries: 2,
        }
    }
}
```

**为什么是 0.2 而不是 0？**

- **0** 不保证确定性（服务端实现、批处理、浮点归约顺序都可能引入差异），
  但它**暗示**确定性，容易让人误以为"温度 0 = 可复现"；
- 0.2 承认"输出有随机性"，同时把随机性压到足够低；
- **真正的可复现性不靠温度，靠 [03 章](./03-事件驱动回测与确定性.md) 的确定性架构**
  （回测不走 LLM，走策略代码）。

测试把这条钉死：

```rust
#[test]
fn temperature_is_fixed_low() {
    // 温度必须固定 0.2，保证决策稳定（PRD §19.12）
    assert_eq!(LlmConfig::default().temperature, 0.2);
}
```

> **工程结论**：**温度不是可调参数**。
> 让用户能调温度，就等于让用户能调"决策的随机性"——
> 而在交易系统里，随机性应该由**策略**表达，不由**采样参数**表达。
> 把 `temperature` 设为常量并加测试，是一条便宜的纪律。

### 1.2 错误分类：不同错误要不同处理

```rust
pub enum LlmError {
    #[error("未配置 {provider} 的密钥，请在设置中输入")]
    NoCredential { provider: String },
    #[error("请求超时（超过 {secs} 秒）")]
    Timeout { secs: u64 },
    #[error("认证失败：密钥无效或已过期")]
    Unauthorized,
    #[error("触发限流：{message}")]
    RateLimited { message: String },
    #[error("服务端错误（{status}）：{message}")]
    ServerError { status: u16, message: String },
    #[error("网络错误：{0}")]
    Network(String),
    #[error("响应格式错误：{0}")]
    InvalidResponse(String),
    #[error("全部密钥均不可用：{0}")]
    AllKeysUnavailable(String),
}
```

**分类的意义在于处置方式不同**：

| 错误 | 语义 | 处置 |
|---|---|---|
| `Unauthorized` | 密钥失效 | **永久失败**，立刻换备用，不重试 |
| `RateLimited` | 限流 | 临时，换备用 |
| `ServerError` / `Timeout` | 服务端/网络 | 临时，**同密钥先重试**，再换备用 |
| `NoCredential` | 没配 | **不是故障**，是用户还没设置 |
| `AllKeysUnavailable` | 全部挂了 | 明确报错，不静默 |

HTTP 状态码的映射：

```rust
match status {
    401 | 403 => Err(LlmError::Unauthorized),
    429 => Err(LlmError::RateLimited { message: extract_error_message(&text) }),
    s if s >= 500 => Err(LlmError::ServerError { status: s, ... }),
    s => Err(LlmError::ServerError { status: s, ... }),
}
```

注意 `NoCredential` 与 `AllKeysUnavailable` 的区分——前者是**用户没配置**，
后者是**配置了但全挂了**。这两者的用户提示完全不同：

```rust
Err(match last_err {
    // 尝试过密钥但都失败 → 明确报「全部密钥不可用」
    Some(e) if attempted => LlmError::AllKeysUnavailable(e.to_string()),
    Some(e) => e,
    None => LlmError::NoCredential { provider: self.config.provider.clone() },
})
```

### 1.3 "不产生半成品意图"

上游的契约（`docs/CONTRACT.md` §5 超时与重试矩阵）：

> | LLM 单轮总时长 | 45s（`AGENT_ROUND_TIMEOUT_MS`） | — | — | **中止本轮，不产出半成品意图** |

这与 [08 章](./08-决策链审计与可重放.md) 的 F-3 是同一条纪律的两次应用：
**要么完整地产出一个可校验的意图，要么什么都不产出。**

一个"半成品意图"（比如推理写了一半、JSON 被截断）如果被当成有效意图接受，
就会在审计链里留下一个**永远无法复现**的记录。

> **工程结论**：**超时和截断必须走"整条丢弃"路径，不能走"尽力解析"路径。**
> `max_tokens: 2000` 被截断的响应，应该被识别为 `truncated` 而不是被"聪明地"解析出半个 JSON。

### 1.4 密钥永不出现在错误信息里

这是**唯一一个有专门测试**的客户端纪律：

```rust
#[test]
fn error_messages_never_contain_secret() {
    let secrets = SecretStore::in_memory();
    secrets.set_primary("deepseek", "sk-verysecretkey");
    let c = client(secrets);
    let e = c.chat(&[Message::user("测试")]).unwrap_err();
    let msg = format!("{e:?} {e}");
    assert!(!msg.contains("verysecret"), "错误信息泄露密钥：{msg}");
}
```

注意测试同时检查了 `Debug` 和 `Display` 两种格式化——
**`#[derive(Debug)]` 很容易把密钥带出来**。

上游的响应体错误提取也做了截断：

```rust
/// 从错误响应中提取信息（**不包含密钥**）。
fn extract_error_message(text: &str) -> String {
    if let Ok(v) = serde_json::from_str::<serde_json::Value>(text) {
        if let Some(m) = v.pointer("/error/message").and_then(|m| m.as_str()) {
            return m.chars().take(200).collect();
        }
    }
    text.chars().take(200).collect()
}
```

**截断到 200 字符**是双重的：既避免刷屏，也避免把上游返回的一大坨内容
（可能包含请求回显）整个塞进日志。

> **工程结论**：**密钥泄露的路径几乎全是日志和错误信息**，不是配置文件。
> 所以纪律要落在**错误类型的构造**上，而不是"记得别打印密钥"。
> 一个有效的做法是：**让密钥类型不实现 `Debug`**，或者实现一个脱敏的 `Debug`。
> 上游用的是"测试断言"的方式——可行，但**每次新增错误类型都要记得跑这个测试**。

---

## 2. 密钥管理：DPAPI、槽位状态机与故障转移

### 2.1 明文不落盘

上游的密钥存储（`crates/core/src/secret/mod.rs`）：

```rust
//!   - **密钥永不明文落盘**：持久化时用 Windows DPAPI 加密（当前用户绑定）
```

实现用的是 **Windows DPAPI**（`CryptProtectData` / `CryptUnprotectData`）：

```rust
mod dpapi {
    ...
    extern "system" fn CryptProtectData(...) -> BOOL;
    ...
}

fn dpapi_encrypt(plain: &str) -> Result<String, String> {
    let entropy = ...;
    let cipher = dpapi::protect(plain.as_bytes(), entropy)?;
    Ok(base64_encode(&cipher))
}
```

非 Windows 平台明确拒绝：

```rust
fn dpapi_encrypt(_plain: &str) -> Result<String, String> {
    Err("当前平台不支持 DPAPI，密钥仅能保存在内存中".into())
}
```

**这是正确的失败方式**——不是"用明文存"，也不是"静默跳过持久化"。

DPAPI 的两个关键性质值得说清楚：

| 性质 | 含义 | 对量化工具的意义 |
|---|---|---|
| **绑定当前 Windows 用户** | 别的用户账户解不开（除非有 master key） | 密钥不会因为拷贝文件到另一台机器而泄露 |
| **绑定机器** | 换机器解不开 | 同上 |

上游的解密错误信息也点明了这一点：

```rust
Err("DPAPI 解密失败（可能不是同一 Windows 用户）".into())
```

> **工程结论**：**API Key 的存储方案要和部署形态匹配。**
> 单机桌面工具 → DPAPI / 钥匙串 是对的；
> 服务端多用户 → 需要 KMS / Vault，不能用 DPAPI；
> CI 环境 → 环境变量或短期令牌。
> **最糟的方案是"明文存一个配置文件"**——
> 而这恰恰是绝大多数教程示例的做法。

### 2.2 槽位状态机与故障转移

```rust
pub enum SlotState { ... }
```

三个维度：**是否可用**、**是否永久失败**、**可读标签**。

```rust
impl SlotState {
    pub fn is_usable(&self) -> bool { ... }
    pub fn is_permanent(&self) -> bool { ... }
    pub fn label(&self) -> &'static str { ... }
}
```

密钥环（`KeyRing`）支持**主密钥 + 若干备用密钥**：

```rust
pub fn add_slot(&mut self, label: impl Into<String>, secret: impl Into<String>) { ... }
pub fn usable_count(&self) -> usize { ... }
pub fn next_usable(&self) -> Option<usize> { ... }
pub fn mark_failure(&mut self, idx: usize, state: SlotState) { ... }
pub fn mark_success(&mut self, idx: usize) { ... }
```

客户端的重试/转移逻辑（上游 `llm.rs` 的 `chat()`）：

```rust
// 逐个尝试可用槽位
let mut attempts = 0;
while let Some((idx, secret)) = self.secrets.next_credential(&self.config.provider) {
    attempts += 1;
    attempted = true;
    if attempts > 8 {
        // 防止死循环（全部失效但仍被取出）
        break;
    }
    ...
}
```

**`attempts > 8` 这个上限**是一个**死循环保护**——
如果所有槽位都被标记为失效但 `next_usable` 仍然返回它们，
这个循环会永远转下去。**任何"从外部状态取下一个候选"的循环都必须有硬上限。**

失败分类与处置：

```rust
let state = match &e {
    LlmError::Unauthorized => SlotState::Invalid,
    LlmError::RateLimited { .. } => SlotState::RateLimited,
    LlmError::ServerError { .. } => SlotState::ServerError,
    LlmError::Timeout { .. } => SlotState::ServerError,
    _ => SlotState::ServerError,
};
let permanent = state.is_permanent();
last_err = Some(e);

// 认证失败 → 立即换备用，不重试
if permanent {
    if self.secrets.fail_over(&self.config.provider, idx, state).is_none() {
        break;
    }
    continue;
}

// 其他错误：同密钥先重试
for _ in 0..self.config.max_retries { ... }
```

**决策矩阵**：

| 错误 | 是否永久 | 动作 |
|---|---|---|
| `Unauthorized` (401/403) | 是 | **立即换备用**，不重试（重试一个失效密钥毫无意义） |
| `RateLimited` (429) | 否 | 同密钥重试 → 失败换备用 |
| `ServerError` (5xx) | 否 | 同密钥重试 → 失败换备用 |
| `Timeout` | 否 | 同密钥重试 → 失败换备用 |
| 网络错误 | 否 | 同上 |

**"永久失败不重试"这一条是这里最值钱的设计**：
重试一个 401 的密钥，只是浪费 40 秒的超时时间，
而且**把决策轮次拖到超时**——那意味着这轮决策**整体作废**。

### 2.3 密钥指纹：不泄露但可识别

```rust
/// 密钥指纹。
pub fn fingerprint(&self) -> String { ... }
```

指纹的作用是：**在界面和审计里显示"用的是哪个密钥"，但不显示密钥本身。**
上游的 `ChatResponse` 带了 `key_label` 字段：

```rust
pub struct ChatResponse {
    pub content: String,
    /// 使用的槽位标签（哪个密钥），用于审计与界面显示
    pub key_label: String,
    ...
}
```

> **工程结论**：**审计需要能区分"这次用了主密钥"和"这次用了备用"，
> 但不需要知道密钥本身。** 指纹 / 槽位标签是这两者之间的桥。
> 这个模式和本库 [15 主线](../15-AI安全红队与合规工程/) 的"凭据只入不出"是同一条纪律。

---

## 3. 提示词版本化：提示词是代码

### 3.1 文件命名即版本

上游的提示词注册表（`crates/core/src/agent/orchestrator.rs`）：

```rust
/// 提示词文件路径：`prompts/<name>@<version>.md`。
pub fn path(&self, name: &str, version: u32) -> std::path::PathBuf {
    self.dir.join(format!("{name}@{version}.md"))
}
```

### 3.2 旧版本永不可覆盖

```rust
/// 登记一个新版本。
///
/// **旧版本文件不覆盖**——历史决策引用的是具体版本号，
/// 覆盖会让历史决策无法复现（FR-4.1.3）。
pub fn register(&self, name: &str, content: &str) -> Result<u32, String> {
    let next = self.latest_version(name) + 1;
    let path = self.path(name, next);

    if path.exists() {
        return Err(format!("版本已存在，拒绝覆盖：{}", path.display()));
    }
    std::fs::write(&path, content).map_err(|e| format!("写入提示词失败：{e}"))?;
    ...
}
```

测试直接模拟了"篡改旧版本"这个场景：

```rust
#[test]
fn prompt_registry_never_overwrites_old_version() {
    ...
    let v1 = reg.register("agent_bull", "第一版").unwrap();
    assert_eq!(v1, 1);
    // 写同名同版本 → 必须失败，不得覆盖
    std::fs::write(reg.path("agent_bull", 1), "被篡改").unwrap();
    assert!(reg.register("agent_bull", "第二版").is_ok());
    // 第一版文件仍在
    assert!(reg.path("agent_bull", 1).exists());
}
```

注意这里的测试顺序：先**手动篡改** v1，再注册 v2，最后断言 **v1 仍然存在**。
这测的是"注册新版本不会动旧版本"，比"注册两次同名会报错"更贴近真实风险。

### 3.3 一个真实踩过的坑：版本号必须扫磁盘

```rust
/// 当前最高版本号。
///
/// **必须同时扫描磁盘**：`registered` 只记录本进程内 `register()` 过的版本，
/// 新进程里它恒为空。若只看内存，`latest_version` 会返回 0，
/// 导致「加载提示词 xxx@0 失败」——prompts/ 下明明已有版本也无法使用。
pub fn latest_version(&self, name: &str) -> u32 {
    let in_mem = self.registered.lock().unwrap().get(name).copied().unwrap_or(0);
    in_mem.max(self.scan_disk_latest(name))
}
```

扫描实现：

```rust
/// 扫描目录，找出 `<name>@<n>.md` 的最大 n；无匹配返回 0。
fn scan_disk_latest(&self, name: &str) -> u32 {
    let prefix = format!("{name}@");
    let Ok(rd) = std::fs::read_dir(&self.dir) else { return 0; };
    let mut best = 0u32;
    for entry in rd.flatten() {
        let file_name = entry.file_name();
        let Some(file_name) = file_name.to_str() else { continue; };
        let Some(rest) = file_name.strip_prefix(&prefix) else { continue; };
        let Some(num) = rest.strip_suffix(".md") else { continue; };
        if let Ok(v) = num.parse::<u32>() { best = best.max(v); }
    }
    best
}
```

对应的回归测试：

```rust
#[test]
fn latest_version_scans_disk_not_only_memory() {
    // 回归：新进程里 registered 为空，若只看内存会返回 0，
    // 导致「加载提示词 xxx@0 失败」——prompts/ 已有文件却不可用。
    ...
    std::fs::write(dir.join("agent_bull@3.md"), "第三版").unwrap();
    let reg = PromptRegistry::new(&dir);
    assert_eq!(reg.latest_version("agent_bull"), 3, "须识别磁盘上的已有版本");
    // 未知名称仍为 0（不伪造）
    assert_eq!(reg.latest_version("agent_unknown"), 0);
    // 新增版本应接着磁盘最大版本往后排
    assert_eq!(reg.register("agent_bull", "第四版").unwrap(), 4);
    assert_eq!(reg.load("agent_bull", 3).unwrap(), "第三版");
}
```

**注意 "未知名称仍为 0（不伪造）"这条断言**——
不认识的提示词返回 0 而不是编一个 1。调用方（`run_one`）对此的处理是：

```rust
let version = prompts.latest_version(&prompt_name).max(1);
let system = prompts.load(&prompt_name, version)
    .unwrap_or_else(|_| default_system_prompt(role));
```

即"找不到就用内置兜底提示词"。**这是一个必须显式设计的降级路径**，
而不是让它崩掉。

> **工程结论**：**版本号的真源必须在磁盘，不在内存。**
> 内存态的版本号在进程重启后就归零，而文件是持久的。
> 这条规律的通用形式是：**"资源的真源"应该是持久的那个**。
> 上游的注释把这个 bug 的症状写得很清楚——
> "加载提示词 xxx@0 失败，prompts/ 下明明已有版本也无法使用"。

### 3.4 提示词版本要进审计

回到 [08 章](./08-决策链审计与可重放.md) 的四要素之一：

```rust
/// 要素 2：提示词版本（每个 Agent 一个）
pub prompt_versions: BTreeMap<String, String>,
```

**每个 Agent 一个版本**——因为多头、空头、风控是三份不同的提示词。

> **工程结论**：**审计里存版本号不够，还要能取回那一份内容。**
> 上游的做法是"版本文件永不覆盖"，
> 所以只要文件还在，就能取回。**但这也意味着提示词文件需要长期保留**
> ——和审计日志 20 年留存的要求是同一个量级。

---

## 4. 决策上下文：送什么与不送什么

上游的契约（`docs/CONTRACT.md` §9.1）给出了一张明确的表：

> 送给 LLM 的上下文必须**脱敏**（NFR-SEC4）：
>
> | 可发送 | 禁止发送 |
> |---|---|
> | 标的代码与名称 | 账户总资产与可用资金精确值 |
> | 因子值、涨跌幅、成交额 | 完整持仓明细与成本 |
> | 近 N 根 K 线的关键字段 | 完整 K 线序列（仅裁剪后的关键点） |
> | 历史回测的绩效摘要 | 逐笔交易明细 |
> | 市场概览统计值 | 审计日志内容 |

### 4.1 这张表为什么重要

它防的是三类问题：

| 类别 | 说明 |
|---|---|
| **隐私** | 账户资产是**个人财务信息**，发给第三方模型服务 = 泄露 |
| **提示注入** | 完整持仓明细里可能有恶意构造的字符串（虽然概率低，但不是零） |
| **合规** | 审计日志内容属于"内部记录"，不该外流 |

### 4.2 但上游的实现与契约**不完全一致**

上游的 `build_user_prompt()`：

```rust
fn build_user_prompt(ctx: &DecisionContext) -> String {
    let mut s = String::new();
    s.push_str(&format!("决策日期：{}\n", ctx.trade_date));
    s.push_str(&format!("快照编号：{}\n", ctx.snapshot_id));
    s.push_str(&format!(
        "可用资金：{:.2}　总资产：{:.2}\n",
        ctx.cash, ctx.total_equity
    ));
    ...
}
```

**它把"可用资金"和"总资产"的精确值发给了模型**——
而契约 §9.1 明确把这两项列入"禁止发送"。

这是一处**真实的文档与实现不一致**。

> **工程结论**：**脱敏规则必须写在代码里，不能只写在文档里。**
> 上游把契约写得很清楚，但 `build_user_prompt` 里恰好写反了——
> **这说明"契约文档"和"实现"之间必须有自动化的检查**。
> 一个可行的做法是：
> ① 把"可发送/禁止发送"的字段名做成一份**共享常量表**，
>    提示词构建和脱敏检查都从这张表读；
> ② 加一个测试：**渲染出的提示词里不包含任何禁止字段的值**。
>
> 这类不一致在任何系统里都会发生，**区别只在于有没有机制去发现它**。

### 4.3 上下文里还包含什么

```rust
s.push_str("\n标的明细：\n");
for sym in &ctx.symbols {
    s.push_str(&format!("\n【{sym}】\n"));
    if let Some(m) = ctx.market.get(sym) {
        s.push_str(&format!(
            "  收盘 {:.2}　涨跌幅 {:.2}%　成交量 {:.0}　成交额 {:.0}\n",
            m.close, m.change_pct, m.volume, m.turnover
        ));
    }
    if let Some(fs) = ctx.factors.get(sym) {
        s.push_str("  因子：");
        let parts: Vec<String> = fs.iter().map(|(k, v)| match v {
            Some(x) => format!("{k}={x:.4}"),
            None => format!("{k}=无数据"),
        }).collect();
        s.push_str(parts.join("　"));
        s.push('\n');
    }
}
```

**注意 `None => format!("{k}=无数据")`**——
因子缺失时**显式告诉模型"这个因子没数据"**，而不是填 0。

这是一个很好的做法：**把缺失也当成信息传给模型**。
模型看到"turnover=无数据"，可能会降低对它的依赖；
如果它看到 `turnover=0.0000`，它会以为换手率是零（不可能）。

> **工程结论**：**缺失要显式传给模型，而且要用自然语言表达**（"无数据"而非 `null`）。
> LLM 对 `null` 和 `0` 的区分远没有对"无数据"这三个字的区分敏感。
> 这是一个**把数据语义翻译给模型**的实例。

### 4.4 输出格式约束

```rust
s.push_str(
    "\n请只输出 JSON，格式：\n\
     {\"symbol\":\"标的代码\",\"side\":\"Buy|Sell|Hold\",\"target_weight\":0.0,\
     \"reasoning\":\"必须引用具体指标数值的理由\",\"cited_metrics\":[\"指标名\"],\"confidence\":0.0}\n",
);
```

**格式约束写在提示词里，但这不是安全边界**——真正的安全边界是 §5 的白名单校验。
提示词里的"只输出 JSON"只是一个**减少无效输出的优化**。

---

## 5. 输出解析：容忍包装，但不信任内容

### 5.1 手写 JSON 提取器

上游不依赖 JSON mode，而是**手写了一个提取器**：

```rust
/// 从文本中提取第一个 JSON 对象。
fn extract_json_object(text: &str) -> Option<String> {
    let start = text.find('{')?;
    let mut depth = 0;
    let mut in_string = false;
    let mut escape = false;
    for (i, c) in text[start..].char_indices() {
        let ch = text[start + i..].chars().next().unwrap_or(c);
        if in_string {
            if escape { escape = false; }
            else if ch == '\\' { escape = true; }
            else if ch == '"' { in_string = false; }
            continue;
        }
        match ch {
            '"' => in_string = true,
            '{' => depth += 1,
            '}' => {
                depth -= 1;
                if depth == 0 {
                    return Some(text[start..start + i + 1].to_string());
                }
            }
            _ => {}
        }
    }
    None
}
```

它处理了三件事：
1. **跳过 ```json 围栏**（靠 `find('{')`）；
2. **跟踪大括号深度**（处理嵌套对象）；
3. **识别字符串里的花括号**（`"reasoning": "包含 } 的文本"`）。

对应的测试：

```rust
#[test]
fn json_parsing_tolerates_code_fence() {
    let text = "```json\n{\"symbol\":\"sh600519\",...}\n```";
    let i = parse_intent(text).unwrap();
    ...
}

#[test]
fn json_parsing_handles_nested_braces() {
    let text = r#"{"symbol":"sh1","side":"Hold","target_weight":0,"reasoning":"包含 } 的文本","cited_metrics":[],"confidence":0.1}"#;
    let i = parse_intent(text).unwrap();
    assert!(i.reasoning.contains('}'));
}
```

**第二个测试是关键**——"推理文本里含 `}`"是**非常常见的**：
模型说"RSI 达到 70.5% 后回落"，或者引用了 `{...}` 格式的公式。
一个天真的 `text.find('}')` 会在这里截断。

### 5.2 逐字段的宽容解析

```rust
let side = match v.get("side").and_then(|x| x.as_str()).unwrap_or("Hold") {
    "Buy" | "买入" => TradeSide::Buy,
    "Sell" | "卖出" => TradeSide::Sell,
    _ => TradeSide::Hold,
};

let target_weight = v.get("target_weight").and_then(|x| x.as_f64()).unwrap_or(0.0);
let reasoning = v.get("reasoning").and_then(|x| x.as_str()).unwrap_or("").to_string();
let confidence = v.get("confidence").and_then(|x| x.as_f64()).unwrap_or(0.0);
```

**注意 `side` 的默认值是 `Hold`**——
模型给了一个看不懂的值（比如 "sell short"），结果是**观望**，不是猜。

这个选择是对的：**未知即最保守**。

> **工程结论**：**解析层对未知值的默认必须是"最保守的那个"。**
> `side` 未知 → `Hold`；`confidence` 缺失 → 0.0；`target_weight` 缺失 → 0.0；
> `symbol` 缺失 → **直接报错**（因为没有标的就没有意图）：
> ```rust
> let symbol = v.get("symbol").and_then(|x| x.as_str())
>     .ok_or_else(|| IntentValidationError::Malformed { reason: "缺少 symbol".into() })?
>     .to_string();
> ```

### 5.3 置信度的兜底提取

当意图校验失败时，意图被丢弃，**但推理文本必须保留**（审计要求）：

```rust
let intent = match parsed {
    Ok(i) => {
        // 校验失败则丢弃意图（但保留推理文本——审计要求）
        if validate_intent(&i, &self.known_metrics).is_err() { None } else { Some(i) }
    }
    Err(_) => None,
};
let confidence = intent.as_ref().map(|i| i.confidence)
    .unwrap_or_else(|| extract_confidence(&resp.content));
```

兜底提取用文本扫描：

```rust
/// 从自由文本中提取置信度。
fn extract_confidence(text: &str) -> f64 {
    for marker in ["\"confidence\"", "confidence"] {
        if let Some(pos) = text.find(marker) {
            let rest = &text[pos + marker.len()..];
            let rest = rest.trim_start().trim_start_matches(':').trim_start();
            let num: String = rest.chars()
                .take_while(|c| c.is_ascii_digit() || *c == '.' || *c == '-')
                .collect();
            if let Ok(v) = num.parse::<f64>() {
                return v.clamp(0.0, 1.0);
            }
        }
    }
    0.0
}
```

**`clamp(0.0, 1.0)` 是必要的**——模型可能说 "confidence: 0.85（但不太确定）"，
解析出 0.85，没问题；但如果它写 "confidence: 150%"，clamp 会把它压到 1.0。

> **工程结论**：**LLM 的置信度不能当概率用，但可以当"打分"用。**
> 它是模型自己宣称的一个数，**没有校准**。
> 它的正确用途是：**相对比较**（多头 vs 空头谁更自信），
> 而不是**绝对阈值**（"置信度 > 0.7 才买"）。
> 上游的分歧检测正是**相对比较**——这是对的用法。
> 绝对阈值型用法在 LLM 上是**没有校准依据**的。

---

## 6. 意图校验：四道闸

（[01 章](./01-从回测到实盘的三道断层.md) 已给出总体，这里逐条深挖。）

### 6.1 校验顺序：先结构，后语义

```rust
pub fn validate_intent(intent: &TradeIntent, known_metrics: &[String])
    -> Result<(), IntentValidationError>
{
    if intent.confidence < 0.0 || intent.confidence > 1.0 {
        return Err(IntentValidationError::InvalidConfidence { value: intent.confidence });
    }
    if intent.target_weight < 0.0 || intent.target_weight > 1.0 {
        return Err(IntentValidationError::InvalidWeight { value: intent.target_weight });
    }
    // 引用的因子必须都在白名单内
    for m in &intent.cited_metrics {
        if !known_metrics.iter().any(|k| k == m) {
            return Err(IntentValidationError::UnknownFactor { factor: m.clone() });
        }
    }
    // 理由必须引用具体指标
    if !intent.has_metric_reference(known_metrics) {
        return Err(IntentValidationError::NoMetricReference);
    }
    Ok(())
}
```

**顺序的意义**：先做 O(1) 的数值检查（快、几乎必然失败），
再做 O(n·m) 的白名单检查（慢、偶尔失败）。**便宜的检查放前面**。

### 6.2 错误类型要能区分

```rust
pub enum IntentValidationError {
    NoMetricReference,
    UnknownFactor { factor: String },
    InvalidConfidence { value: f64 },
    InvalidWeight { value: f64 },
    Malformed { reason: String },
}
```

每一种错误对应**不同的处置**：

| 错误 | 性质 | 该做什么 |
|---|---|---|
| `Malformed` | 输出格式问题 | 记事件，可能改提示词 |
| `InvalidConfidence` / `InvalidWeight` | **幻觉数值** | 记事件，可能改提示词或加约束 |
| `UnknownFactor` | **幻觉因子** | 记事件；考虑把该因子加入白名单（如果它确实存在） |
| `NoMetricReference` | **空洞叙事** | 记事件；提示词问题 |

上游的契约把它们映射到两个错误码：

> | CT-02 | 意图引用未注册因子 | 拒绝，错误码 `INTENT_UNKNOWN_FACTOR`（A-1） |
> | CT-03 | 意图理由无因子引用 | 拒绝，错误码 `INTENT_INVALID_REASONING`（A-2、F-6） |

**区分错误类型不是为了好看**——
它决定了**这是模型的问题、提示词的问题，还是白名单的问题**。
三种问题的修法完全不同：改模型、改提示词、还是改白名单。

### 6.3 白名单从哪来

```rust
pub struct AgentOrchestrator {
    llm: Arc<LlmClient>,
    prompts: Arc<PromptRegistry>,
    /// 已注册的因子名（白名单）
    known_metrics: Vec<String>,
    aggregate: AggregateConfig,
}
```

白名单来自**因子注册表**——也就是 [04 章](./04-因子研究与横截面处理.md) 的 `FACTOR_LAYOUT`。
**这是整个系统里最重要的一条连接**：

> 因子注册表既是"能算什么"的定义，也是"模型能引用什么"的定义。
> **模型的输出空间被因子注册表限制住了。**
> 模型不可能引用一个不存在的因子，因为它会过不了白名单。

### 6.4 一处值得注意的细节

在 `run_all()` 里，每个线程构造的 orchestrator 是这样的：

```rust
let orch = AgentOrchestrator {
    llm: Arc::clone(&llm),
    prompts: Arc::clone(&prompts),
    known_metrics: Vec::new(),          // ← 注意这里
    aggregate: AggregateConfig::default(),
};
orch.run_one(llm, prompts, (*ctx).clone(), role)
```

`known_metrics` 是**空的**！但 `run_one` 里用的是 `self.known_metrics`：

```rust
if validate_intent(&i, &self.known_metrics).is_err() { None } else { Some(i) }
```

**这意味着并行路径下的意图校验，白名单是空的！**

一个空的 `known_metrics` 意味着：
- `cited_metrics` 的每一项都**不在白名单里** → `UnknownFactor` → 意图被丢弃；
- `has_metric_reference` 里 `known_metrics.iter().any(...)` 对空列表恒为 false → `NoMetricReference` → 意图被丢弃。

**结论：并行执行路径下，所有 LLM 产出的意图都会被丢弃。**

而 `aggregate()` 里没有 `validate_intent`——它直接用 `t.intent`，
所以聚合时 `intent` 恒为 `None`，最终 side 会是 `Hold`（"未能产出有效意图"）。

> **这是上游的一个真实 bug。** 单线程路径（`run_one` 直接调用）没问题，
> 但 `run_all()` 这条并行路径——**正是生产路径**——会永远观望。
>
> **这正好是本库反复强调的那条纪律的一个实例**：
> **"两条实现路径"是最危险的**——D-6 说"回测和模拟盘要用同一份成交实现"，
> 这里的问题是"并行路径和串行路径要用同一份白名单"。
>
> **一个能抓住它的测试**：
> ```rust
> #[test]
> fn parallel_path_validates_with_same_whitelist() {
>     // 用一个已知因子构造意图，run_all 后断言至少有一条 trace 的 intent 是 Some
> }
> ```
> 这个测试会立刻失败，从而把 bug 暴露出来。

> **工程结论**：**任何"两条路径"的实现，必须有一条测试断言它们行为一致。**
> 上游有 **CT-21（回测与模拟盘同输入 → 成交逐笔一致）**，
> 但**没有**"串行与并行 Agent 路径一致"的对应测试。
> **依赖铁律的等价测试，是这套工程纪律里性价比最高的一类测试。**

---

## 7. 三 Agent 并行与聚合

### 7.1 并行实现

```rust
pub fn run_all(&self, ctx: &DecisionContext) -> Vec<AgentTrace> {
    let ctx = Arc::new(ctx.clone());
    let handles: Vec<_> = AgentRole::all().into_iter().map(|role| {
        let llm = Arc::clone(&self.llm);
        let prompts = Arc::clone(&self.prompts);
        let ctx = Arc::clone(&ctx);
        std::thread::spawn(move || {
            let orch = AgentOrchestrator { ... };
            orch.run_one(llm, prompts, (*ctx).clone(), role)
        })
    }).collect();

    handles.into_iter().map(|h| h.join().unwrap_or_else(|_| AgentTrace {
        role: AgentRole::Bull,
        reasoning: String::new(),
        confidence: 0.0,
        intent: None,
        failed: true,
        error: Some("Agent 线程异常".into()),
        elapsed_ms: 0,
    })).collect()
}
```

两个值得学的细节：

**① 线程 panic 不炸掉整轮。**
`h.join().unwrap_or_else(|_| ...)` 把 panic 转成一个 `failed: true` 的 trace。
**一个 Agent 崩溃不会让另外两个的结果作废。**

**② panic 时返回的 `role` 是 `Bull`**——
这是个**无害但值得注意的瑕疵**：如果多头 Agent panic 了，
返回的 trace 仍然标记为 Bull，而 `aggregate()` 会用 `find(|t| t.role == Bull)` 找到它，
其 confidence = 0.0 → **看起来像"极度看空"**。

在当前设计下（失败的 confidence = 0），这导致**多空差被放大**，结果是**转观望**——
**结果上是安全的**。但如果失败时返回 `confidence: 0.5`（中性），
那分歧检测就失效了。

> **工程结论**：**失败状态的 confidence 取值必须和分歧检测的语义一致。**
> 上游取 0.0，**恰好**因为"0 是最保守的一端，会导致观望"——
> 这是**正确的**，但**依赖了一个隐含假设**：
> **失败 → confidence 0 → 分歧放大 → 观望。**
> 这条链应该被写成注释和测试，否则将来有人把失败时的 confidence 改成 0.5
> （"看起来更合理"），**整个安全网就无声地失效了**。

### 7.2 聚合规则

```rust
pub fn aggregate(&self, symbol: &str, traces: &[AgentTrace]) -> AggregatedDecision {
    let bull = traces.iter().find(|t| t.role == AgentRole::Bull);
    let bear = traces.iter().find(|t| t.role == AgentRole::Bear);

    let bull_conf = bull.map(|t| t.confidence).unwrap_or(0.0);
    let bear_conf = bear.map(|t| t.confidence).unwrap_or(0.0);

    // 分歧检测
    let gap = (bull_conf - bear_conf).abs();
    let turned_hold = gap > self.aggregate.confidence_gap;

    // 有效推理占比
    let total_len: usize = traces.iter().map(|t| t.reasoning.len()).sum();
    let effective_len: usize = traces.iter()
        .filter(|t| !t.failed && t.reasoning.len() > 50)
        .map(|t| t.reasoning.len()).sum();
    let ratio = if total_len > 0 { effective_len as f64 / total_len as f64 } else { 0.0 };
    let low_signal_ratio = ratio < self.aggregate.signal_ratio_min;

    // 取置信度更高的方向
    let (_side, conf, intent) = if bull_conf >= bear_conf {
        (TradeSide::Buy, bull_conf, bull.and_then(|t| t.intent.clone()))
    } else {
        (TradeSide::Sell, bear_conf, bear.and_then(|t| t.intent.clone()))
    };
    ...
}
```

聚合参数：

```rust
impl Default for AggregateConfig {
    fn default() -> Self {
        AggregateConfig { confidence_gap: 0.3, signal_ratio_min: 0.30 }
    }
}
```

### 7.3 三个设计点

**① 分歧 → 观望，且是"覆盖"而不是"否决"。**

```rust
if turned_hold && side != TradeSide::Hold {
    side = TradeSide::Hold;
    weight = 0.0;
    reasoning = format!("{}（多空置信度差 {:.2} 超过阈值 {:.2}，转观望）",
        reasoning, gap, self.aggregate.confidence_gap);
}
```

注意 `reasoning` 被**追加**了分歧说明，而不是被替换——
**审计里能看到"本来想干什么、为什么没干"**。

**② 选方向只看多头和空头，风控视角不参与投票。**

`aggregate()` 只取 `bull` 和 `bear` 的 trace。风控 Agent 的作用是
**它的推理文本进入审计链**（`reasonings`），但**不参与方向选择**。

这是对的：**风控是一个 veto 角色，不是一个 voter。**
它真正的权力在后面的 [06 章](./06-确定性风控八闸门.md)——
那里有**确定性的机械闸门**，而不依赖 LLM 的判断。

> **这个区分很重要**：如果让 LLM 的"风控视角"参与投票，
> 那风控就变成了"一个说风控话的人"，**而不是闸门**。
> **闸门必须是代码。**

**③ 低信号比只打标记，不改变决策。**

```rust
pub struct AggregatedDecision {
    ...
    /// 是否因分歧转观望
    pub turned_hold: bool,
    /// 分歧标记
    pub low_signal_ratio: bool,
}
```

`low_signal_ratio` **只记录、不干预**。这是一个保守的选择——
它不改变行为，但**在审计和界面上可见**，
让人事后能看出"这轮决策的信号质量偏低"。

### 7.4 决策状态机

上游的 `CONTRACT.md` §3.2：

```mermaid
stateDiagram-v2
    [*] --> Building: 触发
    Building --> Snapshotting: 上下文构建完成
    Snapshotting --> Running: 快照冻结完成
    Running --> Aggregating: 三 Agent 全部返回或超时
    Aggregating --> Validating: 产出候选意图
    Validating --> Rejected: 校验不通过
    Validating --> GateChecking: 校验通过
    GateChecking --> Rejected: 风控拒绝
    GateChecking --> Trimmed: 风控裁剪
    GateChecking --> Executing: 风控放行
    Trimmed --> Executing
    Rejected --> [*]
    Executing --> [*]
```

**注意 `Snapshotting` 在 `Running` 之前**——
**先冻结快照，再让模型看**。这保证了"模型看到的数据"和"审计留痕的数据"是同一份。

---

## 8. 幂等：同输入不重复下单

```rust
/// 决策幂等键。
pub fn idempotency_key(snapshot_id: &str, prompt_version: &str, strategy: &str) -> String {
    // 简单拼接 + 哈希（不必抗碰撞，仅需稳定可复现）
    let raw = format!("{snapshot_id}|{prompt_version}|{strategy}");
    let mut hash: u64 = 0xcbf29ce484222325;   // FNV-1a 偏移基
    for b in raw.as_bytes() {
        hash ^= *b as u64;
        hash = hash.wrapping_mul(0x100000001b3);   // FNV-1a 质数
    }
    format!("{raw}#{hash:016x}")
}
```

三个组成部分：

| 成分 | 挡住了什么 |
|---|---|
| `snapshot_id` | 同一次决策被触发两次（比如用户双击、调度器重跑） |
| `prompt_version` | 换了提示词版本后的**新**决策（**这是有意为之**） |
| `strategy` | 同一快照下跑不同策略 |

测试：

```rust
#[test]
fn idempotency_key_is_stable() {
    let a = idempotency_key("snap1", "v1", "ma");
    let b = idempotency_key("snap1", "v1", "ma");
    let c = idempotency_key("snap1", "v2", "ma");
    assert_eq!(a, b, "相同输入须得相同键");
    assert_ne!(a, c, "提示词版本不同须得不同键");
}
```

上游的契约把它列为 **CT-09**：

> | CT-09 | 同快照同策略重复决策 | 第二次返回首次结果，无新订单（FR-4.6） |

**"第二次返回首次结果"而不是"第二次报错"**——
重试语义必须是**幂等且成功**的，因为调用方（调度器、网络重试）会自然重试。

**哈希是 FNV-1a 而不是 SHA-256**——注释说"不必抗碰撞，仅需稳定可复现"。
这个取舍是对的：**幂等键不需要抗碰撞，需要跨进程稳定**。
但要注意：FNV-1a 的输出被拼在原始字符串后面（`{raw}#{hash}`），
所以**真正的键是原串**，哈希只是个可读性辅助。

> **工程结论**：**幂等键要包含"所有会影响结果的输入"。**
> 上游包含了快照、提示词版本、策略——三个正确的成分。
> 但**没有包含模型名和温度**。
> 如果哪天允许换模型，**同一个幂等键会对应两种不同的决策**。
> 这是一个**可以加固**的点：键里应该带上"决策配置指纹"。

---

## 9. 成本与延迟：LLM 是实时链路的大头

上游的性能实测报告（`docs/research/性能实测报告_20261125.md`）给出了这条链路的真实数字：

| 环节 | 耗时 |
|---|---|
| 上游行情拉取（单只，本机实测中位） | **5 086 ms** |
| 上游行情拉取（批量 20 只） | **4 301 ms** |
| **L2 AI 研判（LLM 推理）** | **3 000 ~ 10 000 ms** |
| 内核计算（500 标的全链路） | **0.35 ms** |
| 界面渲染（60fps 一帧） | 16.7 ms |

三 Agent 并行的话，**墙钟时间 ≈ 单个 Agent 的耗时**（不是三倍），
但**成本 ≈ 三倍**（三个 Agent 都要付费）。

上游的已知限制里明确写了这一条：

> **LLM 成本未量化**：三 Agent 并行的单轮成本需在 M3 实测后补充到决策表。

这是一个**诚实的已知限制**。但它可以估算：

```
单轮成本 ≈ 3 × (prompt_tokens × 单价_in + completion_tokens × 单价_out)
```

上游配置里 `max_tokens: 2000`、`max_tokens` 是单次响应上限，
而 `build_user_prompt` 的长度取决于**标的数量 × 因子数量**——
**500 个标的全市场扫描时，这个提示词会非常大**。

> **工程结论**：**LLM 的成本和延迟随上下文规模线性增长，而量化场景的上下文天然很大。**
> 这直接推出三条设计约束：
> ① **不要把全市场送给 LLM**——先在代码层筛出候选（比如 z-score > 2 的前 20 只）；
> ② **三 Agent 并行是成本三倍，不是延迟三倍**——在延迟敏感场景它是对的，
>    在成本敏感场景它可能是错的；
> ③ **必须给成本设上限**（每轮 token 上限 + 每日决策次数上限）。
>
> 这三条也解释了为什么 [04 章](./04-因子研究与横截面处理.md) 的横截面处理如此重要——
> **它不只是"更准"，它还是"让 LLM 的上下文可控"的机制**。

---

## 10. 本章工程结论

1. **LLM 是信号源，不是决策者**。意图 = 待验证的请求，不是已生效的决定。
2. **温度是常量不是参数**（0.2），真正的可复现靠架构不靠采样参数。
3. **错误分类决定处置**：401 永久失败立即换备用、不重试；超时/5xx 同密钥重试后再换。
4. **密钥永不明文落盘**（DPAPI）、**永不出现在错误信息里**（有专门测试）、
   **密钥环要有死循环保护**（attempts > 8）。
5. **提示词是代码**：版本文件永不覆盖、**版本号真源在磁盘**、每个 Agent 一个版本进审计。
6. **脱敏规则要写进代码**，不能只写在契约文档里——上游这里恰好有一处不一致。
7. **缺失要显式传给模型**（"无数据" 而非 0）——把数据语义翻译给模型。
8. **解析层对未知值的默认必须是最保守的**（`side` 未知 → Hold）。
9. **LLM 的置信度只能用于相对比较**，绝对阈值没有校准依据。
10. **白名单来自因子注册表**——模型的输出空间被注册表限制。
11. **两条实现路径必须有一致性测试**——上游的并行路径白名单为空，是个真 bug。
12. **失败态的 confidence 取值必须与分歧检测语义一致**（0.0 → 观望），别改成 0.5。
13. **风控是 veto 不是 voter**——真正的闸门在 [06 章](./06-确定性风控八闸门.md)。
14. **幂等键要包含所有影响结果的输入**——上游漏了模型名和温度。
15. **LLM 成本随上下文线性增长**——横截面筛选不只是为了准，也是为了让上下文可控。

---

## 11. 资料出处

**代码**：上游 `Michael522020/quantagent`（MIT）：
- `crates/core/src/agent/llm.rs`（温度、超时、错误分类、密钥 failover、密钥不泄露测试）；
- `crates/core/src/agent/orchestrator.rs`（角色、意图校验、聚合、提示词注册表、幂等键、
  `build_user_prompt`）；
- `crates/core/src/secret/mod.rs`（DPAPI 加密、槽位状态机、密钥环）。

**契约**：上游 `docs/CONTRACT.md` §3.2（决策状态机）、§5（超时重试矩阵）、§9.1（脱敏表）、
§13.2（CT-02 / CT-03 / CT-09 / CT-14 ~ CT-16 / CT-22）。

**性能数字**：上游 `docs/research/性能实测报告_20261125.md` §4.1（各环节耗时）。

**本章的判断**（非上游原文，已在正文标注）：
- §4.2 指出的"契约 §9.1 与 `build_user_prompt` 实现不一致"；
- §6.4 指出的"并行路径 `known_metrics` 为空导致意图恒被丢弃"；
- §8 关于"幂等键缺少模型名/温度"；
- §9 的成本估算框架。

---

**下一章** → [06-确定性风控八闸门](./06-确定性风控八闸门.md)
　八道闸门、短路语义、裁剪收敛取最严、硬顶不可突破、关闭类字段的扫描拒绝。
