# IPC 前端封装与桌面视图：双模式桥接、演示数据与"前端只展示不计算"

> **这一章要回答的问题**：一个 Rust 内核 + React 前端的桌面应用，
> 前端那一层应该长什么样？
> 答案有三块：**① 一个能在浏览器里独立跑起来的双模式桥接层
> ② 一套"只展示不计算"的组件纪律　③ 一份与后端语义严格对齐的数据契约。**
> 本章还记下一处**演示数据与真实算法不一致**的具体发现。

---

## 0. 前端的三层

上游 `src/` 的结构：

```
src/
├─ App.tsx                    应用外壳与视图切换
├─ main.tsx                   入口
├─ app.css                    应用级样式
├─ tokens.css                 设计令牌（颜色 / 字号 / 间距变量）
├─ ipc.ts                     ★ IPC 桥接层
├─ components/
│  ├─ SignalCard.tsx          信号卡片
│  └─ StatusBadge.tsx         状态徽章
└─ views/
   ├─ DataView.tsx            数据视图
   ├─ FactorView.tsx          因子视图
   ├─ BacktestView.tsx        回测视图
   ├─ DecisionView.tsx        决策监控视图
   ├─ RiskView.tsx            风控视图
   ├─ ComplianceView.tsx      合规视图
   └─ SettingsView.tsx        设置视图
```

**三层职责**：

| 层 | 职责 | 数量 |
|---|---|---|
| **桥接层**（`ipc.ts`） | **与后端对话**——唯一的出口 | 1 个文件 |
| **组件层**（`components/`） | **可复用的展示单元** | 2 个 |
| **视图层**（`views/`） | **一个页面 = 一个业务场景** | 7 个 |

> **工程结论**：**"前端只展示不计算"要靠结构保证，不能靠约定。**
>
> **结构上的保证是**：**所有与后端的交互都收敛到一个文件**（`ipc.ts`）。
> 于是"前端能不能算仓位"这个问题**有了一个确定的答案**：
> **能算的只有 `ipc.ts` 里的 `demoInvoke`（它不算业务，只是返回固定数据）**。
>
> 这与 [18 章](./18-CLI与桌面视图.md) §8 讲的
> "API 的形状会决定前端的做法"是同一条原理：
> **"只展示不计算"要有落地形态，最强的形态是"没有能算的地方"。**

---

## 1. IPC 桥接层：双模式

上游 `src/ipc.ts`：

```typescript
/**
 * Tauri IPC 桥接层。
 *
 * 在 Tauri 窗口内走真实 invoke；在浏览器 dev 模式返回演示数据，
 * 这样前端可以在没有后端的情况下独立开发与验收。
 */

export const isTauri = (): boolean =>
  typeof (window as unknown as { __TAURI_INTERNALS__?: unknown }).__TAURI_INTERNALS__ !== "undefined";

/** 调用后端命令。浏览器模式下由 demo 处理器接管。 */
export async function invoke<T>(cmd: string, args: Record<string, unknown> = {}): Promise<T> {
  if (isTauri()) {
    // 用官方 API，避免与 Tauri 内部的 Window 类型声明冲突
    const { invoke: tauriInvoke } = await import("@tauri-apps/api/core");
    // 类型断言：不同 Tauri 2 小版本的 InvokeArgs 签名有差异
    const invokeFn = tauriInvoke as unknown as (c: string, a: Record<string, unknown>) => Promise<unknown>;
    return (await invokeFn(cmd, args)) as T;
  }
  return demoInvoke<T>(cmd, args);
}
```

### 1.1 三个设计

**① 运行时探测，而不是构建时开关。**

```typescript
typeof (window as unknown as { __TAURI_INTERNALS__?: unknown }).__TAURI_INTERNALS__ !== "undefined"
```

**探测的是"Tauri 的内部标记是否存在"**，而不是某个编译期常量。

> **工程结论**：**运行时探测 vs 构建时开关，决定了"一份代码能不能两处用"。**
>
> | 做法 | 浏览器开发 | 桌面运行 | 代价 |
> |---|---|---|---|
> | **构建时开关**（`import.meta.env.DEV`） | ✅ | ✅ | **要构建两次**，且容易构建错 |
> | **运行时探测**（上游） | ✅ | ✅ | **一次构建** |
>
> **"一次构建两处跑"的价值不只是省事**——
> **它意味着"浏览器里看到的"和"桌面里跑的"是同一份代码**，
> **不会有一份"只在浏览器里跑通"的代码路径**。

**② 动态 import。**

```typescript
const { invoke: tauriInvoke } = await import("@tauri-apps/api/core");
```

**Tauri 的 API 是动态加载的**——这有两个好处：

| 好处 | 说明 |
|---|---|
| **浏览器模式不需要这个包** | 纯前端开发环境不必安装 Tauri 依赖 |
| **不影响首屏** | 动态 import 的模块不在初始 bundle 里 |

**这直接服务于冷启动 ≤ 3 秒的预算**（[21 章](./21-实施计划解剖-里程碑Gate与验收标准.md) §1.1）。

**③ 类型断言带注释。**

```typescript
// 类型断言：不同 Tauri 2 小版本的 InvokeArgs 签名有差异
const invokeFn = tauriInvoke as unknown as (c: string, a: Record<string, unknown>) => Promise<unknown>;
```

**注释说明了"为什么需要这个断言"**——
这是本库反复表扬的那种注释：**解释"为什么"，而不是"做了什么"**。

### 1.2 事件订阅的对称处理

```typescript
export async function listen<T>(
  event: string,
  handler: (payload: T) => void
): Promise<() => void> {
  if (isTauri()) {
    const { listen } = await import("@tauri-apps/api/event");
    return listen<T>(event, (e) => handler(e.payload));
  }
  // 浏览器模式：不推送
  return () => {};
}
```

**浏览器模式返回一个空退订函数**——**而不是抛错或返回 `undefined`**。

> **工程结论**：**"没有这个能力"和"这个能力返回空"应该是同一件事。**
>
> **返回空退订函数**让调用方的代码路径完全一致：
> ```typescript
> const unlisten = await listen("EVENT_FILL", onFill);
> // ... 用完
> unlisten();     // ← 浏览器模式下是 no-op，桌面模式下真退订
> ```
> **而如果浏览器模式返回 `undefined`，调用方就要写 `unlisten?.()`**——
> **每个调用点多一个分支，每个分支都是一个潜在的 bug**。
>
> 这与 [13 章](./13-数据层与本地存储.md) §1.3 讲的
> "`Option` 让编译器强制你处理缺失"是同一条原理，
> **只是这里用的是"空实现"而不是 `Option`**。

---

## 2. 演示数据：价值与隐患

```typescript
function demoInvoke<T>(cmd: string, _args?: Record<string, unknown>): Promise<T> {
  const demo: Record<string, unknown> = {
    get_version: () => "0.1.0-演示模式",
    list_symbols: () => [
      { symbol: "sh600519", name: "贵州茅台", close: 1423.5, change_pct: 1.28 },
      ...
    ],
    ...
  };
  const fn = demo[cmd];
  return Promise.resolve((typeof fn === "function" ? fn() : fn) as T);
}
```

### 2.1 演示数据的三个价值

| 价值 | 说明 |
|---|---|
| **前端可独立开发** | 不需要编译 Rust、不需要打包 Tauri、不需要上游数据 |
| **前端可独立验收** | **视觉与交互的验收不需要后端在线**——这对设计密集的工作（视觉规范）尤其重要 |
| **确定性** | 演示数据是硬编码的，**每次都一样**——可以写快照测试 |

**第三条特别重要**：上游的 M5（桌面端，24 人日）里有一大块是**视觉系统**，
而视觉的验收**必须能在没有后端的情况下进行**。

### 2.2 演示数据是一份"契约声明"

**一个容易被忽略的事实**：**演示数据定义了前端眼中的后端契约**。

前端开发者写代码时参照的是**演示数据的形状**，而不是后端的 Rust 定义。

> **这意味着演示数据一旦与后端不一致，**
> **前端就会在错误的世界里开发和验收**——
> **而它可能一直到联调才发现**。

**这正是本章下一节要讲的那处发现。**

### 2.3 演示数据的自我标注

```typescript
get_version: () => "0.1.0-演示模式",
```

**版本号里带"演示模式"**——
**界面顶部会显示这个字符串**（顶栏有"产品名"）。

> **工程结论**：**演示模式必须自我标注，而且要标注在用户看得到的地方。**
>
> 否则会出现的真实事故是：
> **有人截了一张界面图当宣传图，而那是演示数据。**
>
> **"0.1.0-演示模式"比一个 `isDemo` 布尔值好得多**——
> **因为它直接出现在界面上，任何截图都带着它。**

---

## 3. 一处演示数据与真实算法不一致

### 3.1 演示数据里的那条决策

```typescript
get_decisions: () => [
  {
    id: "D-20261201-001",
    time: "14:35:20",
    symbol: "sh600519",
    side: "观望",
    confidence: 0.42,
    agents: [
      { role: "多头", view: "看涨", confidence: 0.68 },
      { role: "空头", view: "看跌", confidence: 0.51 },
      { role: "风控", view: "观望", confidence: 0.42 },
    ],
    reasoning: "多空置信度差 0.17 < 阈值 0.3，聚合为观望。引用：ma_5 上穿 ma_20，rsi_14 为 58.2。",
  },
],
```

### 3.2 真实聚合逻辑

上游 `crates/core/src/agent/orchestrator.rs` 的 `aggregate()`：

```rust
// 分歧检测
let gap = (bull_conf - bear_conf).abs();
let turned_hold = gap > self.aggregate.confidence_gap;   // 阈值 0.3

// 取置信度更高的方向
let (_side, conf, intent) = if bull_conf >= bear_conf {
    (TradeSide::Buy, bull_conf, bull.and_then(|t| t.intent.clone()))
} else {
    (TradeSide::Sell, bear_conf, bear.and_then(|t| t.intent.clone()))
};
```

**代入演示数据的三个置信度**：

| 量 | 值 |
|---|---|
| `bull_conf` | 0.68 |
| `bear_conf` | 0.51 |
| `gap` | \|0.68 − 0.51\| = **0.17** |
| `confidence_gap`（阈值） | 0.30 |
| `turned_hold` | 0.17 **> 0.30？** → **否** |

**因为 `gap = 0.17 < 0.3`，分歧不成立，`turned_hold = false`**，
所以 `turned_hold && side != TradeSide::Hold` 那个分支**不会执行**，
最终 `side` 保持为 `TradeSide::Buy`（因为 `bull_conf >= bear_conf`），
`confidence` 为 **`bull_conf` = 0.68**。

### 3.3 三处不一致

| # | 演示数据 | 真实算法 | 性质 |
|---|---|---|---|
| **1** | `side: "观望"` | **`"买入"`** | **方向相反** |
| **2** | `confidence: 0.42` | **0.68** | **数值不同**（0.42 是风控 Agent 的置信度） |
| **3** | reasoning 说「多空置信度差 **0.17 < 阈值 0.3**，聚合为**观望**」 | **条件说反了**——差**小于**阈值是"**没有分歧**"，应该照常买 | **文字与逻辑相反** |

### 3.4 为什么这是一个值得记录的发现

**它同时踩了三条纪律**：

| 纪律 | 被踩的方式 |
|---|---|
| **演示数据必须与后端一致**（§2.2） | 三处不一致 |
| **"转观望"的条件不能搞反**（[05 章](./05-多Agent决策与意图校验.md) §7.2） | **把 `gap > 0.3` 写成了 `gap < 0.3`** |
| **置信度来自多头/空头，不是风控**（同上） | 用了风控 Agent 的 0.42 |

**第 3 条尤其值得警惕**：**"演示数据的 reasoning 文字把条件说反了"**，
意味着**写这段文字的人对聚合逻辑的理解是反的**。

> **工程结论**：**演示数据是"用文字写出来的规格"，它比类型更容易骗人。**
>
> **类型签名骗不了人**（编译器会检查），
> **但一句"置信度差 0.17 < 0.3 聚合为观望"骗得了所有人**——
> **包括写它的人自己在读的时候。**
>
> **可执行的改进**（成本极低）：
> ① **把演示数据也做成可校验的**——
>    用同一份 Rust 逻辑（`aggregate()`）生成期望值，
>    **或者写一条测试断言"演示数据的 side/confidence 与算法一致"**；
> ② **更彻底的做法**：**让演示模式调用一个真的 Rust 实现**——
>    把聚合逻辑做成 WASM 或一个小 CLI，浏览器模式调它；
> ③ **最低成本的兜底**：**在演示数据旁边写注释说明每个值的来源**
>    （"side 由 `aggregate()` 在 gap=0.17 时得出"），
>    **这样读代码的人能自己去核对**。
>
> **注意第 ① 条的一个前提**：
> **演示数据与真实数据的等价性，只有在"同一份逻辑"的前提下才可能自动保证。**
> 如果演示数据是手写的，**那就必须有校验机制**，
> **否则它就是一个随时会腐烂的影子契约**。

---

## 4. 信号卡片：双重编码的落地

上游 `src/components/SignalCard.tsx`：

```tsx
export type Signal = "buy" | "sell" | "hold";

const signalMeta: Record<Signal, { label: string; glyph: string; cls: string }> = {
  buy: { label: "买入信号", glyph: "▲", cls: "up" },
  sell: { label: "卖出信号", glyph: "▼", cls: "down" },
  hold: { label: "观望", glyph: "—", cls: "flat" },
};

/**
 * 信号卡片。
 *
 * 纪律（AC-51）：
 *   - 涨跌双重编码：颜色 + 符号，色盲用户也能区分
 *   - AI 研判未就绪时显示占位态，不编造内容
 */
```

### 4.1 三重编码

| 通道 | buy | sell | hold |
|---|---|---|---|
| **颜色类** | `up` | `down` | `flat` |
| **字形** | `▲` | `▼` | `—` |
| **文字** | 买入信号 | 卖出信号 | 观望 |

**规范里只要求"色块 + 文字双重编码"（[22 章](./22-金融终端视觉规范与前端架构.md) §7.2），
而实现做到了三重**——**多了一个字形**。

**而字形这一重恰好是最重要的**：

```tsx
<span aria-hidden="true">{meta.glyph}</span> {meta.label}
```

**注意 `aria-hidden="true"`**——**字形对屏幕阅读器是无意义的**，
所以要**主动隐藏它**，避免读出"上三角 买入信号"这种重复信息。

> **工程结论**：**为冗余编码设计的元素，要对辅助技术隐藏。**
>
> **"▲ 买入信号"对视力正常的人是"图标 + 文字"**，
> **对屏幕阅读器是"重复"**。
>
> **正确做法**：`aria-hidden="true"` 挂在字形上，**只让文字被朗读**。
>
> 这与 [22 章](./22-金融终端视觉规范与前端架构.md) §8.1 讲的
> "图表要有 aria-label 摘要"是同一族：
> **为不同感官通道设计不同的信息密度。**

### 4.2 缺失的处理

```tsx
{confidence !== undefined && (
  <div className="confidence">
    <span>置信度</span>
    <div className="confidence-bar">
      <div className="confidence-fill" style={{ width: `${confidence * 100}%` }} />
    </div>
    <span className="num">{(confidence * 100).toFixed(0)}%</span>
  </div>
)}
```

**`confidence !== undefined &&` 守卫**——**置信度可选，缺失时整块不渲染**。

**注意它没有渲染成 0%**——
**这与 [13 章](./13-数据层与本地存储.md) §2 的"缺失不填 0"是同一条纪律**，
而且**这里的实现是对的**（用 `undefined` 而非 0 表示缺失）。

### 4.3 三种研判态

```tsx
<div className="reasoning ai-reasoning">
  {aiPending ? (
    <span className="ai-placeholder">研判生成中…</span>
  ) : reasoning ? (
    reasoning
  ) : (
    <span className="ai-placeholder">暂无研判</span>
  )}
</div>
```

**三个分支**：

| 条件 | 显示 | 语义 |
|---|---|---|
| `aiPending` | **「研判生成中…」** | **L2 正在跑** |
| `reasoning` 有值 | 原文 | **研判完成** |
| 都没有 | **「暂无研判」** | **没有研判** |

**两种占位态用了不同的文案**——**这正是 [19 章](./19-路径安全与运行快照.md) §2.4 讲的
"空态与加载态必须分开"**。

**而且 `aiPending` 的判断在最前面**——
**它优先于 `reasoning`**，因为"L2 还在跑"比"有一个旧的研判文本"更重要
（**新信号不该显示上一轮的研判**）。

### 4.4 置信度条：宽度是算出来的，但不是业务计算

```tsx
<div className="confidence-fill" style={{ width: `${confidence * 100}%` }} />
```

**这确实是一个"前端计算"**——
但它算的是**"把 0~1 的比例变成 0~100% 的宽度"**，
**是纯粹的呈现变换，不是业务判断**。

> **工程结论**：**"前端不计算"的边界是"业务语义的计算"，不是"任何算术"。**
>
> **前端必须算的**：
> - 比例 → 百分比字符串（`toFixed`）
> - 置信度 → 进度条宽度（× 100%）
> - 数值 → 千分位（`toLocaleString`）
> - 颜色类名（`changePct > 0 ? "up" : ...`）—— **但这算"分类"还是"判断"？**
>
> **前端绝不能算的**：
> - 仓位（能买多少股）
> - 费用
> - 风控是否通过
> - 指标值（均线、RSI）
>
> **`changePct > 0 ? "up" : "down"` 这一行是一个边界情况**——
> **它在按数值选颜色类，而颜色类对应"涨/跌"这个语义**。
> **严格说这是"呈现映射"，不是"业务判断"**，
> 因为**"涨"这个事实是后端给的**（`change_pct` 的符号），
> 前端只是**把符号映射成视觉**。
>
> **但注意**：**如果后端连符号都不给，前端就得自己比较**——
> **那就是越界了**。
> **上游的 `Signal` 结构里 `change_pct` 由后端给，前端只做映射**——**边界是对的**。

---

## 5. 合规视图：一个"只读"视图的自我表达

上游 `src/views/ComplianceView.tsx`：

```tsx
/** 合规视图：决策链完整性、审计包导出（T-5.7 / AC-30） */
export function ComplianceView() {
  const [stats, setStats] = useState<ComplianceStats | null>(null);
  const [exporting, setExporting] = useState(false);
  useEffect(() => {
    invoke<ComplianceStats>("get_compliance").then(setStats);
  }, []);

  const exportAudit = async () => {
    setExporting(true);
    await new Promise((r) => setTimeout(r, 700));
    setExporting(false);
  };

  const ok = (stats?.incomplete ?? 1) === 0;
  ...
}
```

### 5.1 三个设计

**① `ok` 的默认值是"不 ok"。**

```tsx
const ok = (stats?.incomplete ?? 1) === 0;
```

**数据还没加载时（`stats` 是 `null`），`incomplete` 取 `1`**，
于是 `ok = false` ——**界面显示"存在缺口"，而不是"决策链完整"**。

> **工程结论**：**"未知"必须被当作"最坏的那个可能"来显示。**
>
> **如果默认值取 0**，`stats` 为 null 时会显示"决策链完整"——
> **而实际上你什么都不知道**。
>
> **在合规场景里，"显示完整但其实未检查"是危险的**——
> 用户会据此认为审计没问题。
>
> **这与 [08 章](./08-决策链审计与可重放.md) §2 的
> "缺一不可，fail-closed"是同一条纪律**，
> **只是这里体现在"UI 的默认状态"上**。

**② 缺口按类型分开统计。**

```tsx
<Stat label="缺快照" value={stats?.missing_snapshots ?? "—"} />
<Stat label="缺提示词版本" value={stats?.missing_prompts ?? "—"} />
<Stat label="缺推理记录" value={stats?.missing_reasoning ?? "—"} />
<Stat label="可回放" value={stats?.complete ?? "—"} />
```

**四个缺口分类正好对应决策四要素**：
快照 / 提示词版本 / 完整推理 / 风控链——
**外加一个"可回放"**。

**`?? "—"`**（破折号）而不是 `?? 0`——
**未加载时显示"—"，不显示"0"**。

> **工程结论**：**"未加载"用破折号、"零"用 0、"无"用"无"——三者必须能区分。**
>
> 这与 [20 章](./20-开发规则本体-31条禁止项与四段输出契约.md) §5.4 的
> "没有待确认项时写'无'，不要留空"是同一条纪律。
>
> **在合规界面上尤其重要**：
> **"缺 0 条"和"还没检查"是天壤之别。**

**③ 导出按钮有中间态。**

```tsx
<button className="primary" onClick={exportAudit} disabled={exporting}>
  {exporting ? "打包中…" : "导出审计包"}
</button>
```

**"打包中…"** + `disabled`——
**长任务必须要有中间态**（[22 章](./22-金融终端视觉规范与前端架构.md) §7.4）。

### 5.2 一个可以指出的简化

```tsx
const exportAudit = async () => {
  setExporting(true);
  await new Promise((r) => setTimeout(r, 700));
  setExporting(false);
};
```

**这个导出是假的**——它只是等 700 ms，然后恢复。
**没有真的调用 `audit.export_package` 命令**。

**在演示模式（浏览器）里这是合理的**——
但**在 Tauri 模式下它也是假的**，因为这个函数**没有区分模式**。

> **工程结论**：**演示模式的假实现不应该泄漏到真实模式。**
>
> 两种正确做法：
> ① **在 `ipc.ts` 里提供 `demoInvoke` 的同名命令**，
>    让 `ComplianceView` 照常调用 `invoke("audit.export_package", ...)`，
>    **由桥接层决定真演示**——**视图代码完全一致**；
> ② **在视图里显式判断 `isTauri()`**，
>    真模式调后端、演示模式才用 `setTimeout`。
>
> **上游选的是第三条路（视图里直接写假实现）**——
> **后果是：真实模式下点"导出审计包"也没有反应。**
>
> 这与 §3 的演示数据不一致是**同一类问题的两个实例**：
> **演示与真实的边界没有收在桥接层里。**

---

## 6. 前端层的三条纪律

把这一章的观察汇总成三条：

| # | 纪律 | 上游的状态 |
|---|---|---|
| **1** | **所有后端交互收敛到一个桥接层** | ✅ `ipc.ts` 是唯一出口 |
| **2** | **演示与真实的边界收在桥接层** | ⚠️ **部分泄漏**（合规视图的导出是假实现） |
| **3** | **演示数据的语义必须与后端一致** | ❌ **三处不一致**（§3） |

**第 2、3 条是同一个根因**：**演示逻辑没有被收在桥接层里**。

> **工程结论**：**"双模式"的正确形态是"模式切换只发生在桥接层"。**
>
> ```
> 视图层        ──永远只调 invoke(cmd, args)──┐
>                                          │
> 桥接层  ── isTauri() ? 真后端 : demo ────┤
>                                          │
> 后端 / 演示实现 ────────────────────────┘
> ```
>
> **如果视图里出现了 `isTauri()` 分支或者 `setTimeout` 假实现，
> 就说明这条边界破了。**
>
> **一个可以立刻用的检查**：
> **在 `src/views/` 和 `src/components/` 里 grep `isTauri`**——
> **命中数应该是 0。**
>
> 这与 [22 章](./22-金融终端视觉规范与前端架构.md) §9.1 的
> "组件内零硬编码色值"是**完全同构的检查**——
> **凡是能用 grep 查的纪律，就该配一个 grep 检查。**

---

## 7. 本章工程结论

1. **前端三层**：桥接层（1 个文件）/ 组件层（2 个）/ 视图层（7 个）——
   **"只展示不计算"的结构保证是"所有后端交互收敛到一个文件"**。
2. **运行时探测（`__TAURI_INTERNALS__`）优于构建时开关**——
   **一次构建两处跑**，避免"只在浏览器里跑通的代码路径"。
3. **动态 import Tauri API**——浏览器模式不需要这个包，且不影响首屏（服务于冷启动预算）。
4. **"没有这个能力"要表现为"空实现"，不是 `undefined`**——
   让调用方只有一条代码路径。
5. **演示数据的三个价值**：前端可独立开发 / 可独立验收 / 确定性；
   **它最大的价值是让视觉验收不需要后端在线**。
6. **演示数据是"用文字写出来的规格"，比类型更容易骗人**——
   **类型签名骗不了人，一句"置信度差 0.17 < 0.3 聚合为观望"骗得了所有人**。
7. **发现了三处演示数据与真实算法的不一致**：
   `side` 应为"买入"而非"观望"、`confidence` 应为 0.68（多头）而非 0.42（风控）、
   **reasoning 把 `gap > 0.3` 的条件说反了**。
   **可执行的改进：让演示数据由同一份逻辑生成，或加一条一致性测试。**
8. **三重编码（颜色 + 字形 + 文字）**，且**字形要 `aria-hidden="true"`**——
   **为冗余编码设计的元素要对辅助技术隐藏**。
9. **缺失用 `undefined` 而非 0**（`confidence !== undefined &&`）——
   **缺失的整块不渲染**，而不是渲染成 0%。
10. **三种研判态分三个分支**（`aiPending` 优先于 `reasoning`）——
    **"研判生成中…"与"暂无研判"是不同语义**；
    **且新信号不该显示上一轮的研判**。
11. **`changePct > 0 ? "up" : "down"` 是"呈现映射"不是"业务判断"**——
    **前提是后端给了符号**；若后端不给符号，前端自己比较就越界了。
12. **`ok` 的默认值是"不 ok"**（`stats?.incomplete ?? 1`）——
    **"未知"要显示成最坏的那个可能**，尤其在合规界面。
13. **"未加载"用 `—`、"零"用 0、"无"用"无"**——三者必须能区分。
14. **导出按钮要有中间态**（"打包中…" + disabled）。
15. **发现合规视图的导出是假实现**（`setTimeout(700)`），
    **且没有区分 Tauri 模式**——**演示逻辑泄漏到了真实模式**。
16. **"双模式"的正确边界：模式切换只发生在桥接层**。
    **可执行的检查：在 `src/views/` 与 `src/components/` 里 grep `isTauri`，命中数应为 0。**

---

## 8. 资料出处

**代码**：上游 `Michael522020/quantagent`（MIT）：
- `src/ipc.ts`（`isTauri()` 运行时探测、动态 import、双模式 `invoke` / `listen`、演示数据）；
- `src/components/SignalCard.tsx`（三重编码、`aria-hidden`、置信度可选、三种研判态）；
- `src/views/ComplianceView.tsx`（只读视图、`ok` 的默认值、四类缺口统计、导出中间态）。

**交叉引用**：上游 `crates/core/src/agent/orchestrator.rs`（`aggregate()` 的真实语义）、
`docs/API.md` §1.1（响应包络）与 §7（事件推送契约）、
`docs/design/视觉设计规范.md` §5.2（信号卡片）与 §7（可访问性）、
`prompts/_rules.md`（X-11 禁止 `innerHTML`、X-17 前端不计算）。

**本章的判断**（非上游原文，已在正文标注）：
- §3 指出的三处演示数据不一致（方向 / 置信度 / reasoning 条件说反），
  **及"演示数据比类型更容易骗人"这一观察**；
- §4.1 指出的"字形要 `aria-hidden`"；
- §4.4 指出的"`changePct` 映射的边界取决于后端是否给符号"；
- §5.1 指出的"`ok` 默认值为假的合规意义"；
- §5.2 指出的"合规视图导出是假实现且泄漏到真实模式"；
- §6 指出的"用 grep `isTauri` 检查模式边界"的检查方法。

---

**下一章** → [25-CLI 与批量工作流](./25-CLI与批量工作流.md)
　桌面端之外的第二个入口：**静默分类打印**与**无密钥自测路径**。
