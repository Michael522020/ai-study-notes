# westock 客户端与上游契约：把外部程序当成一等公民

> **这一章要回答的问题**：调用一个你不能修改的外部程序，
> 怎么才能在它超时、限流、改了字段名、或者干脆挂了的时候，
> **做出正确的反应**？
> 答案：**七个错误变体 + 一个"可重试"判定 + 三级可执行文件探测 +
> 每一层返回值的校验。**

---

## 0. 外部程序是一等公民

上游的 `crates/core/src/data/client.rs`：

```rust
//! westock CLI 客户端。
//!
//! 纪律：
//!   D-13  调用强制 `--json`，禁止解析 Markdown 输出
//!   M-6   每个上游返回值都要校验（退出码、schema、条数）
```

**两条纪律的共同点**：**上游是一个不可控的第三方**。

| 不可控的方面 | 具体的坏情况 |
|---|---|
| **可能超时** | 上游慢、或者网络断了 |
| **可能限流** | 调太频繁 |
| **可能改格式** | 字段名变了、返回结构变了 |
| **可能输出乱码** | 不是 UTF-8 |
| **可能不在** | 没装、装错地方 |
| **可能退出非零** | 用退出码表达限流 |

**每一条在下游都有对应处置**——
**这就是本章的全部内容**。

---

## 1. D-13：强制 `--json`，禁止解析 Markdown

上游的 `call_raw`：

```rust
fn call_raw(&self, args: &[&str]) -> Result<String, DataError> {
    ...
    let mut cmd = Command::new(&self.executable);
    cmd.args(args);
    cmd.arg("--json");
    ...
}
```

**`--json` 是被强制追加的**——
**调用方没有机会忘记它**。

> **工程结论**：**"必须用机器可读的格式"应该在客户端里强制，不能靠调用方自觉。**
>
> **Markdown 解析为什么危险**：
>
> | 问题 | 后果 |
> |---|---|
> | 上游改一行文案 | 解析静默失败，**拿到空数据** |
> | 文案里有数字 | **把"成交额 1.2 亿"解析成 1.2** |
> | 表格对齐/换行变化 | 行列错位 |
> | 数字带千分位/单位 | 解析错误 |
>
> **最坏的一种是"部分解析成功"**——
> 它不报错，只是**悄悄少了数据**。
>
> **而 Markdown 解析的收益是什么？零。**
> **JSON 是结构化的、可校验的、可版本化的。**
>
> 这与 [20 章](./20-开发规则本体-31条禁止项与四段输出契约.md) §1.2 的
> "禁止项要写成穷举形态的清单"是同一条原则：
> **X-8 禁止的是"解析 westock 的 Markdown 输出"这个具体行为，
> 而 D-13 把它变成了"客户端自动加 `--json`"——**
> **从"禁止你做"变成"让你不用做"。**

---

## 2. `DataError`：七个变体

```rust
#[derive(Debug, thiserror::Error)]
pub enum DataError {
    #[error("上游调用超时（超过 {0:?}）")]
    Timeout(Duration),

    #[error("上游退出码异常：{code}")]
    ExitCode { code: i32 },

    #[error("上游输出不是合法 JSON：{message}")]
    InvalidJson { message: String },

    #[error("上游返回的 schema 与预期不符：{message}")]
    Schema { message: String },

    #[error("上游限流：{message}")]
    RateLimited { message: String },

    #[error("westock 可执行文件未找到：{path}")]
    ExecutableNotFound { path: String },

    #[error("IO 错误：{0}")]
    Io(#[from] std::io::Error),

    #[error("数据校验失败：{0}")]
    Validation(String),
}
```

**三个设计点**：

**① 全部是具名变体，没有裸 `String`。**

这与 [20 章](./20-开发规则本体-31条禁止项与四段输出契约.md) §8 的
"错误类型用 `thiserror` 定义具名变体，不用裸 `String`"完全一致。

**好处不只是类型安全**——**它让"可重试"这个判定可以写成一张穷举表**：

```rust
pub fn is_retryable(&self) -> bool {
    match self {
        DataError::Timeout(_) | DataError::RateLimited { .. } => true,
        DataError::ExitCode { .. } => true,
        DataError::InvalidJson { .. } => false,
        DataError::Schema { .. } => false,
        _ => false,
    }
}
```

**因为是穷举 `match`，编译器会强制你处理每一个变体**——
**新增一个变体时，这个函数会编译失败**。

> **工程结论**：**"可重试"这种分类应该是类型的一个函数，而不是一个字段。**
>
> 如果 `DataError` 上有一个 `retryable: bool` 字段，
> **那么每个构造点都要自己填对**——而**填错的默认值往往是不重试**，
> **结果是"该重试的不重试"，问题会静默地表现为"上游一挂就全挂"**。
>
> **用 `match` 的话，新增变体 = 编译错误 = 强制表态。**

**② `Validation(String)` 是唯一的裸 `String` 变体。**

因为它是**业务层的校验失败**（不是上游的问题），消息内容是自由文本。

**③ 错误消息全是简体中文且带上下文。**

`"上游返回的 schema 与预期不符：{message}"`——
**用户能看懂是哪一类问题**，而不只是"出错了"。

---

## 3. "schema 不可重试"——本章最重要的一条

```rust
/// 是否属于「可重试」的错误。
///
/// 注意：**schema 不符不可重试**——脏数据比没数据更危险，
/// 重试只会重复拿到同样的脏数据（`PRD.md` FR-1.1.3）。
pub fn is_retryable(&self) -> bool {
```

**"脏数据比没数据更危险"**——这句话值得单独拿出来。

### 3.1 为什么重试 schema 错误是危险的

| 错误类型 | 重试会得到 | 后果 |
|---|---|---|
| `Timeout` | **可能成功**（上游只是慢） | ✅ 重试有意义 |
| `RateLimited` | **可能成功**（等一会儿） | ✅ 重试有意义 |
| `ExitCode` | **可能成功**（临时故障） | ✅ 重试有意义 |
| **`Schema`** | **同样的脏数据** | ❌ **重试是浪费** |

**更严重的是**：如果重试逻辑是"失败了就把结果塞进缓存"，
那么**一段脏数据会被写入缓存并长期存在**——
而**没有数据只是"这次没有"，脏数据是"以后都是错的"**。

> **工程结论**：**"重试"不是万能的容错策略，它只对"临时性失败"有效。**
>
> **判断一个失败是不是临时性的，标准是：**
> **同样的输入再来一次，结果会不同吗？**
>
> | 失败 | 再来一次会不同吗 |
> |---|---|
> | 超时 | **会**（网络状况变了） |
> | 限流 | **会**（配额恢复了） |
> | 进程异常退出 | **会** |
> | **schema 不符** | **不会**（上游的结构没变） |
> | **JSON 非法** | **不会** |
>
> **上游的 `is_retryable` 正是这张表的可执行版本。**
>
> **而"脏数据比没数据更危险"这条一般化之后是**：
> **在设计任何缓存/重试/降级机制时，先问"这次失败重试之后会不会变好"。**
> 不会 → **立即失败并告警**，不要重试、不要缓存。

### 3.2 与上游的 fail-closed 契约呼应

上游的 **F-4**：

> | F-4 | 上游数据 schema 不符 | **中止该分片采集**，不使用脏数据 |

**"中止该分片采集"** 与 "**不可重试**" 是同一条纪律的两个面：
**不可重试 = 别再试了；中止该分片 = 别把脏的存进去。**

---

## 4. `call_raw`：进程管理、超时与限流识别

上游的进程调用循环：

```rust
let mut cmd = Command::new(&self.executable);
cmd.args(args);
cmd.arg("--json");
cmd.stdin(Stdio::null());
cmd.stdout(Stdio::piped());
cmd.stderr(Stdio::piped());

let mut child = cmd.spawn().map_err(DataError::Io)?;

// 轮询等待，超时则杀掉进程
let start = std::time::Instant::now();
loop {
    match child.try_wait() {
        Ok(Some(status)) => {
            let output = child.wait_with_output().map_err(DataError::Io)?;
            if !status.success() {
                let stderr = String::from_utf8_lossy(&output.stderr);
                let msg = stderr.trim().to_string();
                // 上游用非零退出码表达限流
                if msg.contains("rate") || msg.contains("频繁") || msg.contains("limit") {
                    return Err(DataError::RateLimited { message: msg });
                }
                return Err(DataError::ExitCode {
                    code: status.code().unwrap_or(-1),
                });
            }
            return String::from_utf8(output.stdout)
                .map_err(|e| DataError::InvalidJson {
                    message: format!("输出不是 UTF-8：{e}"),
                });
        }
        Ok(None) => {
            if start.elapsed() > self.timeout {
                let _ = child.kill();
                let _ = child.wait();
                return Err(DataError::Timeout(self.timeout));
            }
            std::thread::sleep(Duration::from_millis(20));
        }
        Err(e) => return Err(DataError::Io(e)),
    }
}
```

### 4.1 六个值得学的细节

**① `stdin(Stdio::null())`。**

**上游不该从我们这里读任何东西。** 显式给 null——
**避免子进程继承了我们的 stdin 然后阻塞等待输入**。

> **工程结论**：**spawn 外部进程时，stdin/stdout/stderr 三个流都要显式指定。**
> 默认的 `inherit` 会让子进程**继承父进程的 stdin**，
> 而一个想读输入的程序会**永远等下去**——
> **症状是"进程卡住"，而不是"报错"**。

**② 轮询 + 20 ms 睡眠，而不是阻塞等待。**

因为要**在等待过程中检查超时**——
`child.wait()` 是阻塞的，会让超时逻辑无法实现。

**20 ms 的粒度**是一个取舍：
- 太细 → CPU 空转；
- 太粗 → 超时精度差 20 ms。

**对一个 30 秒超时的场景，20 ms 完全够用。**

**③ 超时后 `kill()` + `wait()` 两步。**

```rust
let _ = child.kill();
let _ = child.wait();
```

**`kill()` 只是发信号，`wait()` 才是回收。**
少一步就会留下**僵尸进程**。

**④ 限流是靠 stderr 文本识别的。**

```rust
// 上游用非零退出码表达限流
if msg.contains("rate") || msg.contains("频繁") || msg.contains("limit") {
    return Err(DataError::RateLimited { message: msg });
}
```

**这是一个"逆向出来的契约"**——
上游没有结构化的限流码，只能靠文本匹配。

**三个关键词**（`rate` / `频繁` / `limit`）——
**"频繁"是中文关键词**，说明上游的错误文案是中文的。

> **工程结论**：**靠文本匹配识别错误是脆弱的，但它常常是唯一选择。**
>
> **减轻脆弱性的三个做法**：
> ① **多关键词**（上游做了：三个）；
> ② **匹配失败时保守处理**——这里匹配不到就归为 `ExitCode`（**可重试**），
>    **宁可多重试几次，也不要把限流误判成不可重试**；
> ③ **记下原始 stderr**——`RateLimited { message: msg }` 保留了原文，
>    **排障时能看到上游到底说了什么**。
>
> **第 ② 点尤其重要**：**分类错误的默认方向应该是"更保守的那个"**。
> 把限流误判为"不可重试"会导致**系统在压力下停止工作**；
> 反过来只是多几次无效重试。

**⑤ 非 UTF-8 输出归为 `InvalidJson`。**

```rust
return String::from_utf8(output.stdout)
    .map_err(|e| DataError::InvalidJson {
        message: format!("输出不是 UTF-8：{e}"),
    });
```

**这是一个语义上的小妥协**——"不是 UTF-8"严格说不是"JSON 非法"。
但两者的处置相同（**不可重试**），**归到一类不影响行为**。

**⑥ `stdin` 不给、stdout/stderr 都收。**

**收 stderr 是为了识别限流**——**如果丢弃了 stderr，就只能靠退出码猜**。

### 4.2 一个可以指出的缺口：孤儿进程

上游的契约 **C-3**：

> | C-3 | spawn `westock` 后必须 kill 孤儿进程：**父进程退出时子进程一并终止** |

上游在**超时路径**上做了 `kill()` + `wait()`，
**但在"父进程自己被杀掉"的路径上没有显式处理**——
`Command::kill_on_drop` 在某些 Rust 版本上可用但上游没显式设置。

> **工程结论**：**超时 kill 和"父进程被杀"是两回事。**
>
> - **超时 kill**：父进程活着，主动清理 ✅ 上游做了
> - **父进程被杀**：父进程没了，**子进程变孤儿** ❌ 需要额外机制
>
> **Rust 里的标准做法**是 `Command::kill_on_drop(true)`——
> **但注意它的语义是"Child 被 drop 时 kill"，
> 而进程被 SIGKILL 时 Rust 不会运行析构**，所以它**也救不了 SIGKILL**。
>
> **真正彻底的解法是"进程组"**：
> 让子进程成为独立进程组，父进程退出时**整个组一起被终止**
> （Windows 上用 Job Object，Unix 上用 `setsid` + 杀进程组）。
>
> **这是一个真实的工程缺口**——上游的 C-3 写了这条纪律，
> **但当前实现只覆盖了超时路径**。

---

## 5. `call_json`：指数退避重试

```rust
pub fn call_json<T: DeserializeOwned>(&self, args: &[&str]) -> Result<T, DataError> {
    let mut attempt = 0u32;
    let mut last_err = None;

    while attempt <= self.max_retries {
        match self.call_once::<T>(args) {
            Ok(v) => return Ok(v),
            Err(e) => {
                let retryable = e.is_retryable();
                last_err = Some(e);
                if !retryable {
                    break;
                }
                attempt += 1;
                // 指数退避：100ms, 200ms, 400ms...
                let backoff = Duration::from_millis(100 * (1 << (attempt - 1)));
                std::thread::sleep(backoff);
            }
        }
    }

    Err(last_err.unwrap_or(DataError::Validation("未知错误".into())))
}
```

**五个设计**：

| 设计 | 价值 |
|---|---|
| **`is_retryable()` 决定是否重试** | **不可重试的立刻 break**——不浪费时间 |
| **指数退避 100/200/400 ms** | **避免"重试风暴"** |
| **`1 << (attempt - 1)`** | **位运算代替 `2^n`** |
| **保存 `last_err`** | **返回的是最后一次的真实错误**，不是"重试耗尽"这种泛化错误 |
| **返回 `last_err` 而非包装错误** | **调用方能直接匹配到具体变体** |

> **工程结论**：**"重试耗尽"应该返回最后一次的真实错误。**
>
> 如果包装成 `Error::RetriesExhausted`，调用方就**丢失了根因**——
> 而根因（限流？超时？schema？）**决定了调用方该做什么**：
> 限流 → 降并发；schema → 保留样本让人看；超时 → 再等等。
>
> **上游保留 `last_err` 是对的**，
> **但它可以更进一步**：把"重试了几次"也带出去
> （比如 `DataError` 加一个 `attempts` 字段，或者在错误消息里附上）。

**退避基数 100 ms、上限由 `max_retries` 决定**——
上游的默认 `max_retries: 3`，所以最坏情况是 100+200+400 = 700 ms 的额外等待，
**相对于 30 秒的超时可以忽略**。

> **注意 `while attempt <= self.max_retries`**——
> `max_retries = 3` 意味着**最多 4 次调用**（1 次原始 + 3 次重试）。
> 语义正确，但 `while attempt <= max_retries` 这个写法容易看错——
> **`for _ in 0..=max_retries` 更直观**。

---

## 6. `locate_executable`：三级探测

```rust
fn locate_executable() -> PathBuf {
    // 优先找随包分发的版本（与 exe 同目录）
    if let Ok(current) = std::env::current_exe() {
        if let Some(dir) = current.parent() {
            let candidate = dir.join("westock.exe");
            if candidate.exists() { return candidate; }
            let candidate = dir.join("westock");
            if candidate.exists() { return candidate; }
        }
    }
    // 其次找 PATH 上的
    if let Ok(path) = std::env::var("PATH") {
        for dir in path.split(';') {
            if dir.is_empty() { continue; }
            let candidate = PathBuf::from(dir).join("westock.exe");
            if candidate.exists() { return candidate; }
        }
    }
    // 兜底：常见的用户级安装位置
    let user = std::env::var("USERPROFILE").unwrap_or_default();
    if !user.is_empty() {
        let candidate = PathBuf::from(&user).join(".local/bin/westock.exe");
        if candidate.exists() { return candidate; }
    }
    PathBuf::from("westock")
}
```

### 6.1 三级的顺序与理由

| 级别 | 位置 | 为什么排这个位置 |
|---|---|---|
| **1** | **与 exe 同目录** | **随包分发**——保证"装的版本"和"带的 CLI"是配套的 |
| **2** | **PATH** | 用户自己装的 |
| **3** | **`~/.local/bin/`** | 用户级安装的兜底 |
| **4** | **裸名 `"westock"`** | **交给操作系统在 PATH 里找** |

**第 1 级排最前，是一个正确的判断**：

> **随包分发的 CLI 优先于系统上的 CLI。**
>
> 理由：**版本必须配套**。
> 如果系统上装的是旧版 westock，而你的软件假设的是新版接口——
> **你会拿到一个"能跑但结果不对"的组合**。
> **而这种故障极难排查**（不报错，只是数据不对）。

### 6.2 一个可以指出的不足

**第 2 级只找 `westock.exe`，第 3 级也只找 `westock.exe`**——
**而第 1 级同时找 `.exe` 和无扩展名**。

**在非 Windows 平台，PATH 上的可执行文件通常没有 `.exe` 后缀**——
所以第 2 级在 Linux/macOS 上**实际上永远找不到**（除非 PATH 里有那个带 `.exe` 的怪文件）。

> **这是一个真实的小 bug**：
> **`locate_executable` 的 Windows 假设泄漏进了跨平台路径**。
>
> 修法很简单：**第 2、3 级也应该两个名字都试**，
> 或者**按平台用 `#[cfg]` 分开写**。
>
> **影响面**：上游是 Windows-only 的桌面应用（`#[cfg(windows)]` 用得很多），
> **所以这个 bug 在实际使用中不会暴露**——
> 但**它让"跨平台"这件事看起来比实际更成立**。
>
> **这与 [19 章](./19-路径安全与运行快照.md) §5.3 讲的
> "非 Windows 平台明确报错而不是静默降级"是同一条纪律**：
> **平台的差异要显式处理，不要让它悄悄变成一个坏路径。**

### 6.3 兜底的裸名

```rust
PathBuf::from("westock")
```

**这不是"找到了"，而是"交给操作系统"**——
`Command::new("westock")` 会走系统的 PATH 解析。

而 `call_raw` 里的检查有一个对应的例外：

```rust
if !self.executable.exists() && self.executable != PathBuf::from("westock") {
    return Err(DataError::ExecutableNotFound {
        path: self.executable.display().to_string(),
    });
}
```

**注意它显式豁免了裸名的情况**——
因为裸名的 `PathBuf::exists()` 一定是 false（它不是真实路径），
**如果不豁免，它会在每次调用前都报"找不到"**。

> **工程结论**：**"找不到可执行文件"与"可执行文件不可执行"是两种错误。**
>
> 上游的 `ExecutableNotFound` 是**调用前**的检查（路径存在性），
> 而**权限不足、格式不对、缺 DLL** 会在 `spawn` 时以 `Io` 错误出现。
> **这两种错误的用户处置完全不同**：
> 前者 → "请安装 westock"；后者 → "westock 装坏了"。
>
> **一个可以做的改进**：把 `spawn` 的 `Io` 错误**重新分类**——
> `ErrorKind::PermissionDenied` → "westock 存在但不可执行（权限？）"，
> `ErrorKind::NotFound` → "westock 已被移除或不在 PATH"。

---

## 7. 高层接口与 `kline_range` 的语义

```rust
/// 查询日 K 线（不带区间，上游默认返回最近一段，通常仅 100 条）。
pub fn kline(&self, symbol: &str, period: &str) -> Result<Value, DataError> {
    self.call_value(&["kline", symbol, "--period", period])
}

/// 查询 K 线（支持日期区间与条数上限）。
///
/// 上游语义：`--start/--end` 优先级高于 `--limit`，区间模式下 `--limit`
/// 仅作为返回条数保护。长周期回测（如 MA200、52 周新高）必须走本方法，
/// 否则只能拿到最近 100 条。
pub fn kline_range(
    &self, symbol: &str, period: &str,
    start: Option<&str>, end: Option<&str>, limit: Option<usize>,
) -> Result<Value, DataError> {
    let args = Self::kline_args(symbol, period, start, end, limit);
    let refs: Vec<&str> = args.iter().map(|s| s.as_str()).collect();
    self.call_value(&refs)
}
```

**注释里那句"否则只能拿到最近 100 条"是一个真实且致命的陷阱**：

> **如果你要做 MA200 或 52 周新高的策略，而你调用了 `kline()`（不带区间），
> 你会拿到 100 条 K 线——然后 `sma_series` 的前 199 项全是 NaN，
> 策略永远不产生信号，而你不知道为什么。**

**这正是 [14 章](./14-策略库六策略解剖.md) §4.5 讲的"静默"的一个上游侧成因**——
**数据不够，策略按"不伪造信号"纪律不下单，界面只说"条件未触发"。**

> **工程结论**：**"默认 API 会静默地给你不够的数据"是一类极其隐蔽的 API 设计缺陷。**
>
> **两种修法**：
> ① **让危险的那个 API 需要显式参数**（比如 `kline` 改名 `kline_recent`）；
> ② **在返回值里带上"实际覆盖范围"，让调用方能检查**。
>
> **上游选了"提供另一个方法 + 注释警告"**——
> **注释比改名弱**，但**在 CLI 的 `needs` 表（[25 章](./25-CLI与批量工作流.md) §4.3）里补上了这一层**，
> **两条合起来是可接受的**。

### 7.1 `kline_args` 独立成函数

```rust
/// 构造 kline 子命令参数（独立成函数，便于单测参数顺序与拼装）。
pub(crate) fn kline_args(
    symbol: &str, period: &str,
    start: Option<&str>, end: Option<&str>, limit: Option<usize>,
) -> Vec<String> {
```

**"独立成函数，便于单测"**——
这是 [20 章](./20-开发规则本体-31条禁止项与四段输出契约.md) §8.1 说的
**"命令拼装是可测的纯函数"**。

**为什么参数拼装要单测？** 因为它是**"上游契约"的镜像**——
**参数顺序错了、flag 拼错了，症状是"上游返回空"**，而这很难定位。

> **工程结论**：**所有"把参数翻译成外部命令格式"的代码都应该可单测。**
>
> **测试断言的不是"参数长什么样"，而是"参数顺序符合上游的约定"**——
> **而这个约定写在函数注释里，也就写在了测试旁边**。

---

## 8. 本章工程结论

1. **外部程序是一等公民**：超时 / 限流 / 改格式 / 乱码 / 不在 / 退出非零，
   **每一种在下游都有对应处置**。
2. **D-13 强制 `--json`**——**从"禁止你做"变成"让你不用做"**；
   **Markdown 解析最危险的是"部分成功"**。
3. **错误类型用具名变体**（`thiserror`），
   **因为它让"可重试"能写成一张穷举表**——
   **新增变体 = 编译错误 = 强制表态**。
4. **"可重试"应该是类型的一个函数，不是一个字段**——
   **字段的默认值往往是不重试，于是"该重试的不重试"静默发生**。
5. **"脏数据比没数据更危险"**——
   **判断一个失败是否可重试的标准是："同样的输入再来一次，结果会不同吗？"**
   不会 → **立即失败并告警**，不重试、不缓存。
6. **限流靠 stderr 文本识别**（三个关键词，含中文"频繁"）——
   **匹配失败时保守归类**（可重试），**分类错误的默认方向要选更保守的那个**。
7. **spawn 时 stdin/stdout/stderr 三个流都要显式指定**——
   **`inherit` 会让子进程等一个永远不会来的输入**。
8. **超时 kill + wait 两步**（kill 只是发信号）；
   **但"父进程被 SIGKILL"这条路径上游没覆盖**——**真正彻底的解法是进程组 / Job Object**。
9. **指数退避 + 保留 `last_err`**——**"重试耗尽"应该返回最后一次的真实错误**，
   **因为根因决定了调用方该做什么**（限流降并发 / schema 留样本 / 超时再等）。
10. **可执行文件三级探测，随包分发优先于 PATH**——
    **因为版本必须配套**（系统上的旧 CLI 会给出"能跑但结果不对"的组合）。
11. **`.exe` 后缀在第 2、3 级没做跨平台处理**——**平台差异要显式处理，别悄悄变成坏路径**。
12. **"找不到"与"不可执行"是两种错误**——
    **spawn 的 `Io` 错误可以重新分类成更有指导性的消息**。
13. **"默认 API 会静默给你不够的数据"是一类隐蔽缺陷**——
    `kline()` 只给 100 条，**足以让 MA200 策略永远静默**。
14. **参数拼装独立成可单测的纯函数**——
    **它是上游契约的镜像，错了的症状是"上游返回空"，很难定位**。

---

## 9. 资料出处

**代码**：上游 `Michael522020/quantagent`（MIT）：
`crates/core/src/data/client.rs`
（`DataError` 七变体 + `is_retryable`、`locate_executable` 三级探测、
`call_raw` 的进程管理 / 超时 / 退出码 / 限流识别、`call_json` 的指数退避、
`kline` vs `kline_range` 的语义差异、`kline_args` 独立可测）。

**契约**：上游 `docs/CONTRACT.md` §1.2（D-4 只有 data 能 spawn westock）、
§1.3（M-6 每个 C/C++ 返回值都要校验）、§4.3（F-4 上游 schema 不符 → 中止该分片采集）、
§5（超时与重试矩阵）、§6（C-3 父进程退出时子进程一并终止）。

**规则**：上游 `prompts/_rules.md` X-8（禁止解析 westock 的 Markdown 输出，必须用 `--json`）、
X-5（禁止在 `core/src/data` 之外 spawn westock）。

**上游的实测口径**：上游 `README.md`「常用命令」段——
「上游接口单次调用有 **20~55 秒固定开销**（实测与数据量关系不大）」。

**本章的判断**（非上游原文，已在正文标注）：
- §4.2 指出的"C-3 的孤儿进程路径未被当前实现覆盖"；
- §6.2 指出的"`.exe` 后缀在第 2、3 级未做跨平台处理"；
- §6.3 指出的"spawn 的 Io 错误可以重新分类"；
- §7.1 指出的"默认 API 静默给不足数据"这一类缺陷的两种修法；
- §5 关于"分类错误的默认方向要更保守"的推广。

---

**下一章** → 竞品解剖（vn.py / 掘金 / 聚宽 / BigQuant / TradingView / QuantConnect /
TradingAgents / RQAlpha）、基准套件与性能回归、测试报告与质量基线、PRD 解构
**四章待写**——进度见 [23 主线 README](./README.md) 的「📖 本目录文档」表。
　这四章要回答的问题是：**这张对照表的价值不在"谁更好"，而在"每家都做了哪些规则建模"。**
