# 01 · OpenAI Skydive 产品解剖与范式转变

> **一句话**：Skydive 把「AI 操作电脑」从**回合制截图循环**改成**连续桌面视频流 + 音频 token 流**，
> 这不是一次优化，而是一次**交互范式的替换**——2026-12-14 随 ChatGPT macOS 桌面端发布，三天后就炸出十几个开源复刻。

本章只基于**一手材料**：OpenAI 官方发布稿（`openai.com/index/meet-skydive/`）与官方帮助中心（`help.openai.com/en/articles/20001745`），
两者都是 2026-12-14/15 上线后抓取。媒体二手转述与第三方逆向推测会**单独标注来源等级**，不与官方口径混用。

---

## 0. 先把三个事实钉死

| 事实 | 内容 | 来源等级 |
|---|---|---|
| **发布时间** | 2026-12-14（OpenAI 官网发布稿日期） | 【官方】 |
| **形态** | **不是模型，是界面**：ChatGPT macOS 桌面端里的一个新图标 | 【官方】 |
| **首发范围** | macOS 26+，Pro 100/200/500（EEA/英国/瑞士除外）+ 全球 Business Premium | 【官方】 |

> **「Skydive 是模型」是个常见误解。** 官方发布稿的标题是 *Meet Skydive*，正文第一句把它定义成
> "a new interface for your computer that turns words into actions"（一个把话变成动作的**计算机界面**）。
> 底座是 GPT-6 家族，**不允许换模型**，**没有开发者 API**。这一点决定了后面所有生态行为（§5）。

---

## 1. 官方发布稿逐段精读

### 1.1 入口与交互

【官方】原文要点：

- 首次使用点 ChatGPT 桌面端**左下角头像右边的新图标**；
- 之后从 ChatGPT 里的 Skydive 图标、**Dock 里的图标**或**键盘快捷键**启动；
- 快捷键默认 **Control + Space**（可在设置里改），会打开一个**置顶的 Skydive 浮窗**，可以拖到屏幕顶部任一角；
- **Command + D 在语音与文字输入之间切换**（同一个会话内随时切）；
- 再按一次快捷键或点浮窗的 **X** 是最小化，**不是**停止；
- 完全退出：右键 Dock 图标 → Quit。

【官方】帮助中心还给了两个容易被忽略的细节：

1. **「停止」有两种**：点 **Stop** 结束当前任务（不关闭 Skydive）；**1 秒内连按两次 Esc** 也能停。
   但如果输入框里光标在闪，Esc 会清空草稿——这时要用 Stop。
2. **「暂停」不等于「停止」**：官方原文是 "Moving your mouse or typing **can pause** Skydive,
   **but some actions may continue**. When you stop moving your mouse, Skydive **may take control of the pointer again**."
   也就是说**你不动鼠标，它可能重新抢回指针**。这是本章最容易被媒体简化掉、也最影响日常使用的一条。

### 1.2 「两轴速度」：Action speed 与 Model speed 是分开的

【官方】帮助中心原文：

> "Changing Action speed doesn't change Model speed. For example, on Pro 500 you can slow down clicks
> and typing while keeping Model speed set to Fastest."

于是官方其实有**两个正交的速度旋钮**：

| 轴 | 取值 | 控制什么 | 代价 |
|---|---|---|---|
| **Model speed** | Default / Fastest（Fastest 仅 Pro 500） | 模型推理档位 | **额度消耗速率 ×10**（§1.4） |
| **Action speed** | Deliberate / Balanced（默认）/ Fast | 鼠标移动与打字的快慢 | 不额外消耗额度 |

**为什么这条值得单独拎出来**：所有「Skydive 快不快」的讨论几乎都在比 Model speed，
但**Action speed 才是你日常真正会拧的旋钮**——它控制光标移动的快慢，
直接决定「你能不能跟得上它在干什么」。用 Fast 档追一个正在滚动的界面，会让人完全失去接管能力。

### 1.3 权限是两段授权，不是一段

【官方】帮助中心的 setup 步骤：

1. **Screen Recording** —— 让 Skydive **看见**你的屏幕、找到控件；
2. **Accessibility 或 Device Control and Data Access** —— 让 Skydive **点击和输入**；
   如果列表里看不到 Skydive，要把图标从 setup 窗口**拖进列表**再打开开关；
3. **Microphone** —— 只在你打算说话时才需要（纯打字可以跳过）。

**工程含义**：macOS 把「读」和「写」拆成两个独立授权，这是一个**权限最小化的正确设计**。
第 04 章会讲，Windows 上没有对应的天然两段授权，防护得自己重建。

### 1.4 额度模型：这是整个产品最反直觉的地方

【官方】发布稿给的「把额度全花给 Skydive 能用多久」：

| 套餐 | Default | Fastest |
|---|---|---|
| Pro 100 | 5 小时/周 | — |
| Pro 200 | 10 小时/周 | — |
| Pro 500 | 25 小时/周 | **2.7 小时/周** |
| Business Premium | 5 小时/周 | — |

【官方】帮助中心补充的计费规则：

- **额度与 ChatGPT Work、Codex 共享**；
- **「Usage starts when you type or Skydive begins listening」—— 后台监听同样计费，即使你没在说话**；
- 用完额度后可以**按秒**用 credits 续：Default 档 **50 credits/分钟**，
  Fastest 档 **2,500 credits/5 分钟 = 500 credits/分钟**；
- 用量达到 **5 小时额度或周额度的 50%** 时，Skydive 会**暂停任务、停止监听**并询问是否继续；
  10/20/30/40% 只是 20 秒后自动消失的通知，不打断任务；60/70/80/90% 在你确认过一次后也自动消失。

**把三个数字放一起，能算出一个媒体都没提的结论**：

```
Fastest / Default 的额度燃烧速率比 = 500 / 50 = 10×
Pro 500 的 Fastest / Default 可用时长比 = 2.7 / 25 = 0.108 ≈ 1/9.3×
```

这两个数几乎相等——**说明 Fastest 档不是「白送」的时间，而是把你一周的**墙钟时长**压到原来的 1/10**。
所以：

> **Fastest 只在「你必须更快」而不是「你要更多总时长」的时候才划算。**
> 它的 26× 是**单步动作时延**的改善；如果你只是想让 agent 多干一会儿，Fastest 是**双倍浪费**。
> 这一条比「17×/26×」这个大数字更有决策价值。

**另一个被忽略的成本项**：监听即计费，意味着**开着 Skydive 挂机**比**一次性用完就关**贵得多。
最省钱的姿势是：需要时用、用完立刻 Stop 或直接退出。

### 1.5 隐私：官方口径有三层，不是「什么都不存」

【官方】帮助中心的原文分两层，比发布稿更精确：

> "We do not retain any video or audio data from the Skydive app, and we do not train on any data from the Skydive app."
> "The Skydive app can only see what you can see on your computer screen at any given moment,
> and it can only hear audio **when it's on and in listening mode**."

但紧接着有一条**例外**，发布稿里没有：

> "**If the Skydive app opens a chat in ChatGPT or Codex, that conversation is still subject to the same
> training settings as regular ChatGPT.**"

【官方】发布稿还说了：屏幕图像、视频、麦克风音频「never stored or retained」；
但如果**安全检查标记了疑虑**，可能保留「提示/语音的转录、屏幕的文本摘要、动作记录」。

**翻译成一句可用的话**：

> Skydive 的实时流**不进留存、不进训练**；但**它给你开的那个 ChatGPT/Codex 对话，回到普通 ChatGPT 的训练与留存规则**。
> 也就是说：**如果你让它在 ChatGPT 里开一个会话，那个会话是普通的、可能被训练的**。

---

## 2. 范式转变：回合制截图循环 → 连续音视频流

这是本章的核心，也是整个 2026 年 GUI Agent 领域最重要的一次架构变更。

### 2.1 官方自己写清楚了「旧」是什么样

【官方】发布稿 "How we built this" 段：

> "In past iterations of computer use, models would operate in a loop of asking to take a screenshot,
> sending that screenshot to the model, then asking to take a new screenshot to see what happened after their actions.
> **Skydive instead sends a live video feed of the entire desktop** so the model can see the screen continuously,
> **including while actions are running**. When talking out loud to Skydive, **your voice goes straight into the model
> as a stream of audio tokens**."

拆成两句工程语言：

1. **画面侧**：`screenshot → reasoning → action → wait → screenshot`
   变成 **持续的视频帧流**，且**动作执行期间画面仍然在进模型**；
2. **语音侧**：`麦克风 → ASR 转文字 → 拼进 prompt`
   变成 **音频 token 直接进模型**（不经转写）。

### 2.2 旧范式的三个结构性缺陷（不只是慢）

| # | 缺陷 | 后果 |
|---|---|---|
| ① | **延迟按步累加** | 每一步都要付一次「截图 + 推理 + 回传」的完整往返；N 步任务就是 N 倍往返 |
| ② | **模型看不到两次截图之间发生了什么** | 动画、加载进度、一闪而过的弹窗——模型只能靠猜和重试 |
| ③ | **人插不上话** | 必须等整个回合跑完才能改变方向；用户反馈只能等 |

新范式分别对应解掉：

| 新能力 | 官方措辞 | 解掉哪个缺陷 |
|---|---|---|
| **连续感知** | "grant the model understanding of the **passage of time**" | ② 按钮是否变灰、动画是否播完、页面是否加载完、鼠标是否到位 |
| **实时视听协作** | "create new opportunities for **real-time audio-visual collaboration**" | ③ 边说边做 |
| **动作期间可观测** | "including **while actions are running**" | ② 执行中的中间态也能被看到 |

### 2.3 三条「不该从官方稿里读出来」的推论

官方没有公开架构图与 API。下面三条是**从官方叙述反推**的工程必然，写清楚是为了让读者知道哪些是事实、哪些是推断。

**推论一：连续流要求采集与推理并发，而不是串行。**
如果采集必须等推理结束才继续，帧就会堆积；必须有一条独立的采集管线，
帧要么丢弃、要么增量复用。「持续视频流」这个描述本身就要求并发。

**推论二：帧必须去重/增量，否则带宽与 token 成本会失控。**
一个 1080p 桌面按 30fps 连续推，即使做视觉 token 化，量级也会爆。
生态里所有实现都收敛到了同一个做法：**只在画面变化时推送**（Freefall 叫 *change-gated*，
NanoSkydive 叫 *change-gated, downscaled stream*）。**这是从 Skydive 的行为反推出来的必要条件**，
不是某个作者的偏好。

**推论三：动作需要一个「坐标是否过期」的判定机制。**
回合制下，截图与坐标是一一对应的；连续流下，模型给出的坐标可能对应的是几百毫秒前的画面。
所以必须有一个「这张帧是不是我看到的那个状态」的栅栏。生态里的对应物叫 **envelope fencing**
（DeskDive 明确写了这个词）、**stale-screen check**（SkydiveKit）。

> ⚠️ **来源等级提醒**：社区分析中广泛出现的「Skydive 走 **WebRTC** 全双工通道、桌面推流约 **30fps**、
> 音频用原生 ScreenCaptureKit 采集」等说法，**来自第三方逆向与推测，不是官方口径**。
> 官方发布稿只说 "live video feed" 与 "stream of audio tokens"，**没有点名任何传输协议或帧率**。
> 本库引用这类说法时会单独标注，不与官方数字并列。

---

## 3. 性能数字怎么读：四个口径，别混

这是全篇最容易被转述错的部分。官方一共给了**三组**不同含义的数字。

### 3.1 官方原文与口径拆解

【官方】发布稿：

> "To measure action speed, we tested how quickly the model **can see new information and click based on what it sees**.
> We found that Skydive's response time is **17× faster on our Default tier, or 26× faster on our Fastest tier**,
> compared to using **the same model with existing ChatGPT computer use (GPT-6.1 Terra on the Fast tier)**."

> "We evaluated it on **OSWorld 2.1**... While **accuracy was similar to** that of the same model (GPT-6.1 Terra)
> in the existing ChatGPT computer use feature, Skydive takes **around 2 minutes per task compared to 11 minutes before**
> — meaning it completed these tasks **over 5× faster**. For context, the reported median human time is **1.6 hours per task**."

拆成四行，**每行的分母都不一样**：

| 数字 | 测的是什么 | 对照组 | 分母/参照 |
|---|---|---|---|
| **17×**（Default） | **感知→点击**的响应时延 | **同一模型** GPT-6.1 Terra，跑在**现有 ChatGPT computer use 的 Fast 档** | 不是"从零到一"，是"同一模型换通道" |
| **26×**（Fastest） | 同上 | 同上 | 同上 |
| **5×**（端到端） | **一道题做完**的总耗时 | 旧通道 | OSWorld 2.1：11 分钟 → 约 2 分钟 |
| **1.6 小时** | 人类中位耗时 | —— | 只作参照，不是对比项 |

### 3.2 三条必须一起讲的结论

**结论一：加速没有换来精度。** 官方用的词是 "accuracy was **similar to**"——**持平，不是更高**。
Skydive 买到的是**时间**，不是**更少的错误**。这决定了它在有明确验收标准的工作上，
价值在于「快」，而错误率还得靠别的手段压。

**结论二：17×/26× 与 5× 是两件事，不能互相引用。**
26× 是**单步感知-动作时延**，5× 是**端到端任务完成时间**。
为什么差距这么小？因为**模型管不了的部分跑不掉**：网页要加载、应用要渲染、弹窗要等人点。
官方自己在 "Limitations" 里写了：

> "Skydive still has to wait for apps and websites to respond just as you do. If a page is slow to load
> or an app takes a while to render a preview, that may limit how fast Skydive can go.
> **Some apps may also put a limit on how fast users can operate them.**"

> **一句话**：**Skydive 加速的是 agent，不是被操作的对象。** 任何把 26× 当成「端到端快 26 倍」的说法都是错的。

**结论三：对照组是「同一模型的旧通道」，不是「人」。**
17×/26× 的分母是 GPT-6.1 Terra 在旧通道上的表现，所以这个数字**衡量的是架构变更的收益**，
而不是「Skydive 有多强」。要衡量绝对水平，得看 1.6 小时那个人类中位数。

### 3.3 官方没有给的数字（研究时要注意的空白）

- **单步动作时延的绝对值**（多少 ms 从看到画面到点下去）——只给了倍数；
- **OSWorld 2.1 上的准确率绝对值**——只说"与同模型持平"；
- **每分钟动作次数**——媒体口径的「约 300 次点击/分钟（Fastest）」**未在官方页面出现**，
  【媒体】级别，引用时必须标注；
- **单位任务成本**——官方只给额度时长，不给美元/任务。

### 3.4 为什么 Skydive 必须换架构：一个来自基准论文的数字

OSWorld 2.0 的论文（arXiv **2606.29537**，2026-06-28 提交，v2 更新于 2026-12-17）里有这么一句：

> "Each task represents a realistic end-to-end workflow that takes human users **a median of about 1.6 hours**
> to complete and requires an average of **318 tool calls** with Claude Opus 4.7 using maximum thinking,
> compared with about **30** in OSWorld 1.0."

三个数字放在一起看：

| 数字 | 值 | 意义 |
|---|---|---|
| 人类中位耗时 | **约 1.6 小时/题** | **与 OpenAI 官方发布稿给的参照值完全一致**——两份独立材料交叉印证 |
| 平均工具调用数 | **318 次**（OSWorld 1.0 只有约 30 次） | **任务长度翻了十倍** |
| 基准规模 | **108 个**长流程工作流 | 覆盖日常与专业场景 |

**318 这个数字把架构问题量化了**：

| 口径 | 旧通道（截图循环） | Skydive（连续流） |
|---|---|---|
| OpenAI 官方的单题耗时 | 约 **11 分钟** | 约 **2 分钟** |
| 粗略折算到 318 次动作 | ≈ **2.1 秒/步** | ≈ **0.38 秒/步** |
| 倍数 | — | ≈ **5.5×**，与官方「over 5×」吻合 |

> **这就是 Skydive 必须换架构的原因**：在长任务里，**「每一步的往返」就是主要成本**。
> 318 步 × 每步 2 秒 ≈ 11 分钟——**这 11 分钟里，95% 以上的时间是在等往返，不是在等任务本身完成**。
>
> 于是只剩两条路：**要么把每次往返压到 0.4 秒**（连续流 + 增量预填 + 流式 KV Cache），
> **要么这类任务根本跑不完**。
> **这不是「优化」，是长任务基准下的唯一解。**

> ⚠️ **口径提醒**：318 是 **Claude Opus 4.7（最大思考档）**的调用数，**不是 GPT-6.1 Terra 的**；
> 上表是**按官方总耗时做的粗略折算**，用来说明量级关系，**不是官方公布的每步耗时**。

### 3.5 一处版本口径不一致（引用前必须知道）

官方发布稿与帮助中心说的评测基准是 **OSWorld 2.1**；
而可公开检索到的对应论文是 **OSWorld 2.0**（arXiv 2606.29537，2026-06-28 提交，v2 更新于 2026-12-17），
**该论文正文与摘要中均未出现「2.1」字样**。

→ **「OSWorld 2.1」与「OSWorld 2.0」之间的版本关系，官方未在论文中说明。**

这直接导致两个空白：

1. **准确率绝对值无处可查**——官方只说「与同模型（GPT-6.1 Terra）持平」，
   没给数字，也就**无法判断「持平」是 40% 还是 80%**；
2. **任务集到底是哪一版无从核对**——引用「Skydive 在 OSWorld 2.1 上的表现」时，
   读者无法回到原始论文逐题检查。

**这是本主线没有解开的两个空白之一**（另一个是官方未公开的准确率绝对值，见 §3.3）。

---

## 4. 安全栈：官方设计里的三个关键词

【官方】发布稿 "A faster safety stack" 段：

> "Because Skydive can fast, we redesigned our safety systems to keep up. Our safeguards are able to
> **check what Skydive is about to say or do in real time**. If something looks unsafe, a safeguard can
> **block the response or stop the action before it happens**."

> "Skydive is made to work alongside you. You can adjust the speed of its cursor or **interrupt it**—
> **Skydive will always prioritize user inputs over agent inputs**, so you can take control at any time by moving your mouse.
> It will also **ask for your review and pause for a few seconds before taking certain actions**,
> like **sending a message or permanently deleting files**."

三个关键词，按工程强度排序：

| # | 机制 | 强度 | 说明 |
|---|---|---|---|
| 1 | **用户输入优先** | **硬** | 移动鼠标即接管；这是**物理层**的，不依赖模型判断 |
| 2 | **动作前复核** | 中 | 发消息 / 永久删除前暂停数秒等确认 |
| 3 | **实时内容安全检查** | 中 | 可阻断回应、可在动作发生前叫停 |

**第 1 条是整个设计的锚点**。注意官方措辞的强度差别：

- 机制 1 是"**always** prioritize user inputs over agent inputs"——**优先级规则**，
  语义上就是「用户事件插队」，实现上通常是事件源优先级，而不是提示词里的叮嘱；
- 机制 2、3 都带"can"、"some"、"looks unsafe"——**判断型**机制，
  强度依赖模型与阈值。

**所以一句话概括官方安全栈：物理接管是硬的，语义拦截是软的。**
第 04 章会拿社区各实现来对比，看它们把闸门放在哪一层。

【官方】另有一条指向更详细的材料：**GPT-6.1 Terra 系统卡的 Skydive 附录**。
本章**未逐条核对**该附录，因此不对其中的评测结论作任何断言。

---

## 5. 官方没说清楚 / 值得追的七件事

这七条决定了「Skydive 值不值得用、值不值得等」，也是第 02 章生态爆发的直接原因。

| # | 空白 | 原文依据 | 影响 |
|---|---|---|---|
| 1 | **没有开发者 API** | 发布稿只讲 ChatGPT 桌面端；官方另发"Dots"（结构化连接器的异步 agent）作为对照 | **无法自建、无法嵌入、无法二次开发** |
| 2 | **没有 Windows 版** | 帮助中心："If you use Windows, **upgrading your plan won't give you access** to Skydive on that computer." | Windows 用户完全用不了；官方只说 "coming soon" |
| 3 | **EEA / 英国 / 瑞士的 Pro 用不了** | 发布稿 + 帮助中心 | 欧洲约五分之一的付费用户被排除在外 |
| 4 | **不允许换模型** | 官方只说 GPT-6 家族 | 无法降本、无法本地化、无法合规迁移 |
| 5 | **没有 Plus / Business Standard** | 帮助中心 | 覆盖不到个人轻量用户 |
| 6 | **架构未公开** | 发布稿无架构图、无协议、无帧率 | 只能黑盒使用，无法针对其瓶颈优化 |
| 7 | **macOS 26+ 门槛** | 帮助中心 | 比社区复刻（普遍 macOS 14+）高一代系统 |

【官方】发布稿末尾还明确了两件事：

- **Windows 与 EEA/UK/CH 的 Pro 用户「正在努力推进」**（"We're working to bring it to Pro users in these areas, and to Windows, soon."）；
- 官方在结尾提了一句定位：**"For a long time, getting an idea onto a screen has meant knowing which software to open,
  which buttons to click, and what shortcuts to use."**——把 Skydive 定位成**消除 GUI 操作门槛**的界面层，
  而不是又一个 Agent 框架。

---

## 6. 把官方叙述翻译成工程语言

这一节是本章的「可操作部分」：如果要在自己的系统里做类似的事，官方这段话隐含了哪些**必要条件**。

### 6.1 一个「实时桌面 Agent」的最小必要条件

| # | 必要条件 | 少了会怎样 | 生态里的实现 |
|---|---|---|---|
| 1 | **采集与推理并发** | 变成串行，退回回合制 | 采集线程 + 长连接推理 |
| 2 | **帧去重 / 变化门控** | 带宽与 token 成本爆炸 | change-gated stream |
| 3 | **动作与帧的过期栅栏** | 点到旧位置 | envelope fencing / stale-screen check |
| 4 | **语音旁路（不转写）** 或强 ASR | 延迟 + 一层失真 | 音频 token 流 / 本地 ASR + 增量 |
| 5 | **用户输入可抢占** | 用户失去控制 | 物理接管 / deadband |
| 6 | **动作级安全闸** | 一次误点不可逆 | 执行前规则闸 + 高危二次确认 |

### 6.2 与传统 GUI Agent 的三种形态对照

| 形态 | 画面输入 | 动作输出 | 典型延迟 | 生态对应 |
|---|---|---|---|---|
| **回合制截图** | 单帧 PNG | 坐标 click/type | 每步一次完整往返 | 绝大多数旧 computer-use |
| **变化门控 + 逐行执行** | 变化时的一帧 | 文本命令逐行 | 省掉「等整段回复」 | NanoSkydive / Freefall / open-skydive |
| **连续视频流 + 音频 token** | 连续帧 | 连续动作 | 官方口径 17×/26× | Skydive 本体 |

**中间那一档是生态的主战场**——它用「单帧 + 逐行执行」拿到了 Skydive 一部分收益，
但没有音频旁路与时间连续性。实测数字见第 02 章。

---

## 7. 工程结论

1. **Skydive 是一次架构替换，不是速度优化。**
   「截图→推理→点击」换成「连续帧流 + 音频 token 流」，
   换来的是**时间连续性感知**与**可被打断的实时协作**。任何按「截图循环只是慢一点」来理解的评测都会看错它。

2. **三个数字必须分开口径引用**：17×/26× 是**单步时延**、5× 是**端到端**、1.6 小时是**人类参照**。
   官方**没有**给出准确率绝对值——**加速不涨精度**是它自己的表述。

3. **Fastest 档要按「墙钟时长」而不是「速度」来选。**
   它把周可用时间从 25 小时压到 2.7 小时（≈1/10），与额度燃烧速率 10× 完全吻合。
   **除非你必须更快，否则用 Default。**

4. **「后台监听也计费」是最容易被忽略的成本项。**
   用完就关（Stop / Quit），不要挂着。Pro 100 的 5 小时/周，**开着不用也会掉**。

5. **安全栈的强度分层要记住**：物理接管是硬的（always prioritize user inputs），
   语义拦截是软的（can block / looks unsafe）。**依赖前者，别把后者当保证。**

6. **Windows 用户现在只有一个选择：等官方，或用社区复刻。**
   第 02 章是生态全景，第 04 章是 Windows 11 上的可行路径。

---

## 📎 出处

| 资料 | 类型 | 取用日期 |
|---|---|---|
| `openai.com/index/meet-skydive/`（*Meet Skydive*，2026-12-14） | 【官方】发布稿 | 2026-12-17 |
| `help.openai.com/en/articles/20001745`（*Using Skydive on your Mac*） | 【官方】帮助中心 | 2026-12-17 |
| `openai.com/index/advancing-computer-use-with-ironclad/`（2026-10-06） | 【官方】相邻研究 | 2026-12-17 |
| arXiv **2606.29537**（*OSWorld 2.0: Benchmarking Computer Use Agents on Long-Horizon Real-World Tasks*，2026-06-28，v2 2026-12-17） | 【一手】基准论文 | 2026-12-17 |

> **本章不含任何本机实测数据。** 官方数字为官方口径，社区数字见第 02 章（标注为项目自测），
> 源码级拆解见第 03 章（本机阅读开源仓库源码所得）。
