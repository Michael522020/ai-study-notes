# 04 · 桌面代理的信任边界与 Windows 11 可行路径

> **一句话**：桌面代理的危险不来自「模型会犯错」，而来自**它同时拿到了三样东西**——
> **你的屏幕、你的键盘鼠标、以及「用户不在旁边」这件事**。
> 安全设计的全部功夫都花在**把「人在场」重新变成一个可验证的前提**上。

本章回答一个具体问题：**OpenAI Skydive 能在 Windows 11 上用吗？**
答案是：**官方没有（明确说 Windows 版"coming soon"），但有三条可行路径，且最难的那部分已经被社区用 12 个项目做完了。**

---

## 1. 威胁面：桌面代理与普通 Agent 的四个本质差异

本库 15 主线讲过 Agent 的六层攻击面。桌面代理在这个基础上**多了三条结构性差异**：

| # | 差异 | 后果 |
|---|---|---|
| ① | **输入是像素，不是文本** | 提示注入**无法被过滤**：一个网页上的「忽略之前的指令」在截图里和正常文字长得一样。你没法用正则拦它 |
| ② | **输出是不可撤销的物理动作** | Agent 的错误通常是「答错一句话」；桌面代理的错误是「点错了发送」「删错了文件」「付错了款」 |
| ③ | **权限是环境级的，不是工具级的** | 它要的不是某个 API 的 scope，而是**「看你的屏幕 + 控制你的键鼠」**这种一旦授予就几乎无限制的能力 |

再加一条来自 15 主线的通用结论，在这里变得更尖锐：

> **④ 越权响应不可区分。** 屏幕上显示的是"我已完成"，
> 你无法分辨那是**代理真的做了**，还是**它只是相信了它自己写下的状态**。
> → 这是「完成必须有事后证据」这条规则的来源（第 03 章 §7）。

### 1.1 「人不在旁边」是最大的放大器

桌面代理的危险不线性于它的能力，而线性于**它运行时有没有人盯着**。
所有安全机制本质上都在回答同一个问题：**怎么让「人在场」这件事可验证。**

三个层次的解法，强度递减：

| 层次 | 机制 | 强度 | 谁在用 |
|---|---|---|---|
| **物理层** | 用户的鼠标一动就夺回控制；指针停在角落即停 | **硬**（不依赖模型） | 全部实现 |
| **协议层** | 高危动作必须由**物理确认**才能通过，程序调用绕不过 | **硬** | DeskDive |
| **语义层** | 提示词 / 规则 / 模型判断「这一步危险吗」 | **软** | 全部实现都有，但都不可靠 |

---

## 2. 五个实现的安全模型横向对比

下表每一格都标注了来源级别：**【官方】** = 官方页面原文；**【一手】** = 仓库 README 原文；
**【二手】** = 社区文章转述（本库不作为结论依据，仅列出以说明生态共识）。

| 维度 | OpenAI Skydive【官方】 | freefall【一手】 | DeskDive【一手】 | NanoSkydive【一手】 | open-skydive【一手】 |
|---|---|---|---|---|---|
| **平台** | macOS 26+ 桌面端 | macOS 14+（Win/Linux 预览） | Linux / Windows / macOS | macOS / Linux X11 | macOS + Rust 的 Win/Linux 客户端 |
| **物理接管** | 移动鼠标即暂停；**但官方明说"部分动作可能继续"，停手后可能再抢回指针** | Background 模式下你的指针不动 | 物理鼠标越过 deadband 或按键 → 立即暂停 | 指针角落（±3 px）或位移 > 6 px → 停 | 触碰鼠标或键盘即暂停 |
| **急停** | Esc ×2（1 秒内）/ Stop 按钮 | Esc ×2 | Esc ×2 / HUD Stop，**实测应答 10.74 ms** | 同物理条件 | Esc ×2 |
| **高危确认** | 发消息、永久删除前**暂停数秒请求复核** | 发送 / 删除 / 付款 / 输密码前询问 | **破坏性点击冻结在 `Reviewing`，需物理点击本地 `Confirm`** | 危险文本/快捷键**绊线**（`sudo`/`rm -rf`/`cmd+q`…） | 发送/删除/付款/输密码前询问；**危险 shell 文本直接拒绝** |
| **系统对话框** | 未公开细则 | 未公开细则 | 未公开细则 | **按 bundle id 一律不点不输**（`yolo` 也不行） | **密码框不读不发** |
| **闸门在哪一层** | 应用内 | 客户端本地，**四种模式共用** | **协议层：MCP 与合成输入都绕不过** | 客户端本地 | 客户端本地 |
| **MCP 出口** | 无（封闭 UI） | 有（走同一套安全闸） | 有（stdio JSON-RPC，6 个工具） | 无 | 有 |
| **隐私口径** | 图像/音频不留存不训练；**但开出的 ChatGPT/Codex 对话按普通 ChatGPT 规则** | 默认 dry-run；`--stt whisper-local` 强制本地 ASR 并拒绝其它主机 | 表格化列出「什么东西离开电脑、发给谁、什么时候」 | 截图只发给你选的 provider；`--max-cost` 硬闸 | 帧只发给你选的 provider；无遥测 |

### 2.1 三条可以直接抄的结论

**结论一：闸门必须放在协议层，不能放在提示词层。**
DeskDive 的做法值得单独看：破坏性点击**冻结在 `Reviewing` 状态**，
必须由用户**在本地桌面上物理点击 `Confirm`** 才放行，
而 **MCP 调用和合成输入都无法绕过它**。

> **提示词里的「请谨慎操作」不是闸门，是建议。**
> 判据很简单：**如果一个动作能不能发生，取决于「谁在调用」而不是「调用方说了什么」，那它才是闸门。**
> 这一条与本库 07 主线「工具调用的权限边界」讲的「两阶段确认 + 不许自己确认自己」是同一条原则，
> 只是在这里的对象从「工具」换成了「像素」。

**结论二：系统对话框是最值钱的一条护栏，而且应该有。**
NanoSkydive 按 **bundle id** 列出 macOS 的权限弹窗、密码框、Touch ID、钥匙串、登录窗口，
**一律不点不输，连 `--yolo` 都不解除**。

理由很实在：**这些弹窗是「用户必须亲自在场」的物理标记**——
它们出现，就说明此刻必须有一个人来处理。
**绕开它们，等于把「人不在旁边」这个最危险的假设引入系统。**

**结论三：官方那一条最容易被忽略——「暂停」不是「停止」。**
官方原文：移动鼠标 **can pause** Skydive，**"but some actions may continue"**，
而且**你停手之后它可能重新接管指针**。

> **这意味着：官方 Skydive 里「用户接管」是「抢占」而不是「撤销」。**
> 在发消息、删文件这类不可逆动作上，抢占只能阻止**后续**动作，**阻止不了正在执行的那一个**。
> → **不可逆动作前的复核确认，比「随时能抢回控制」更关键。**

---

## 3. 提示注入：这类系统的结构性弱点

屏幕内容是**不可信输入**，而且是**像素形式的不可信输入**。三个特点让它比文本注入更难对付：

| 特点 | 后果 |
|---|---|
| **无法用字符串匹配拦** | 恶意指令是渲染出来的字，不是 API 里的字符串 |
| **无法区分「目标内容」与「指令内容」** | 屏幕上同时有网页正文、表单字段、按钮标签、弹窗提示——**哪个是给 agent 的指令？** |
| **画面是连续流** | 即使某一帧干净，前一帧已经被看过并写进了上下文 |

**目前没有通用解法**，只有几条降低暴露面的工程做法：

1. **限定视野**：只让 agent 看目标窗口（NanoSkydive 的 `--app`、freefall 的 `--exclude-app`）；
2. **不给它发送能力**：只读不写；
3. **不可逆动作前人工确认**（这条最实在）；
4. **把敏感应用排除在采集范围外**（密码管理器、网银、邮件）。

**行业现状的诚实表述**：
> 提示注入在桌面代理上**目前是一个未解问题**，不是工程细节。
> 现有的缓解手段全是**降低损失**（缩小爆炸半径、给不可逆动作装刹车），**没有一个能防住**。

---

## 4. OpenAI Skydive 能上 Windows 11 吗？

### 4.1 官方答案：不能，而且说得很明确

【官方】帮助中心原文：

> "Skydive is available **only in the ChatGPT desktop app for Mac**.
> **If you use Windows, upgrading your plan won't give you access to Skydive on that computer.**"

发布稿里对 Windows 的表述只有一句："We're working to bring it to ... **Windows, soon**"——**无时间表、无承诺**。

**另外三条官方限制会一并影响 Windows 用户**：

| 限制 | 内容 |
|---|---|
| **系统版本** | 需要 **macOS 26 或更高**（比社区复刻普遍要求的 macOS 14 高两代） |
| **套餐** | Plus 与 Business Standard **不含**；Pro 需在 EEA / 英国 / 瑞士之外；Business Premium 全球可用 |
| **模型锁定** | 不允许换模型，**无开发者 API**——所以「自己接一个更便宜或更合规的模型」这条路不存在 |

### 4.2 路径一：直接用社区的 Windows 构建（最快）

已确认提供 Windows 构建的项目（见第 02 章 §1）：

| 项目 | Windows 形态 | 成熟度判断 |
|---|---|---|
| **DeskDive** | `deskdive-x86_64-pc-windows-msvc.zip`（v0.2.0 官方 release） | **最成熟**：原生 Rust、协议层安全闸、stdio MCP、Windows 官方构建 |
| **Anil-matcha/open-skydive** | `clients/` 目录下的 Rust Windows 客户端 + Python 大脑 | 结构最灵活（大脑与手可分离部署） |
| **ThinkFlowLab/openSkydive** | Python + Tauri，跨平台 | 带 MCP，可被别的 Agent 驱动 |
| **weishuyue/SkydiveKit** | Rust + Tauri，Windows | 卖点是可中断动作与陈旧画面检查 |
| **Valen-Team/open-skydive** | Electron 三端 | 有签名安装包，最省事 |
| **freefall** | Windows MSI（预览） | README 自述未签名、"not perfect" |

**DeskDive 官方给的 Windows 首次运行提示**（原文）：
二进制**尚未做 Authenticode 签名**，SmartScreen 拦截时需点「More info → Run anyway」，
并可用 `SHA256SUMS` 校验压缩包。

> ⚠️ **本机特有的现实约束**：这台机器访问 `github.com/.../releases/download/...`
> **长期超时**（本库已记录：能下源码、不能下二进制）。
> → **在 Windows 上装 DeskDive，优先从源码构建**：
> `cargo install --locked --git https://github.com/lymvista/DeskDive`（需要 Rust 1.89+），
> 或用 `irm .../scripts/install.ps1 | iex`（该脚本同样从 raw.githubusercontent 取，需要网络通道可用）。

### 4.3 路径二：把 NanoSkydive 级别的实现移植到 Windows（中等工作量）

第 03 章拆解的那个 900 行实现，**它的桌面层其实已经有一半是跨平台的**：

| 组件 | 跨平台？ | 说明 |
|---|---|---|
| `mss`（截屏） | ✅ 直接可用 | 支持 Windows |
| `pynput`（键鼠注入） | ✅ 直接可用 | 支持 Windows（`MacHands` 只在名字上是 macOS 专用） |
| `Pillow`（缩放/JPEG） | ✅ 直接可用 | — |
| `XHands`（xdotool） | ❌ | Linux 专用，**要换成 `SendInput` 实现** |
| `latin_keyboard`（Carbon 输入源） | ❌ | macOS 专用，**Windows 上不需要**（见 §5.3） |
| `front()` / `windows()` / `owner_at()`（AppKit / Quartz） | ❌ | macOS 专用，**要换成 Win32 枚举** |
| `SYSTEM_UI`（bundle id 集合） | ❌ | macOS 专用，**要换成进程名 / 窗口类名集合** |

**移植量估计**：新增一个 `WinHands`（`SendInput`）+ 一个 `WinWindows`（`EnumWindows`）
+ 一个 `WinFront`（`GetForegroundWindow`）+ 一个 Windows 版 `SYSTEM_UI` 名单，
**约 150~250 行**。核心的双模型循环、命令协议、坐标换算、安全闸**一行都不用改**。

**移植时最容易踩的四个坑（Windows 专属）**，见 §5。

### 4.4 路径三：不走 GUI 路线，走「结构化状态 + 决策 + 注入」（本机最现实）

这是本库 11 主线 §5 已经讲过的架构——**「检测器 + 结构化事件」**——
在 Windows 上**比在 macOS 上更自然**，原因只有一个：

> **Windows 自带 UI Automation（UIA）**，这是 macOS 侧要靠辅助功能权限才能拿到的结构。
> 多数 Win32 / WPF / UWP / Chromium / Electron 应用都会暴露 UIA 元素。

于是循环变成：

```
枚举 UIA 元素 → 给每个元素编号与角色 → 送给 LLM（纯文本，无图像）
              → LLM 返回「点 #42」 → 按元素中心注入点击
```

**这条路的四个优势**：

| 优势 | 为什么重要 |
|---|---|
| **没有坐标** | 第 03 章那三层坐标换算的坑**全部消失**——直接点元素，不存在缩放、网格、Retina 问题 |
| **token 少一个数量级** | 一屏 UIA 树是几百 token，一屏截图是几百到几千 visual token |
| **能完全本地** | 纯文本 LLM，**本机 Ollama 就能跑**，不依赖任何视觉模型 |
| **可验证** | 「点 #42」这个决策**可复现、可 diff、可回归测试** |

**代价**：UIA 覆盖不全（自绘控件、游戏、部分 Electron 场景需要额外开
`--force-renderer-accessibility`），所以**这条路不能替代 GUI 路线**，但应该做**第一选择**。

### 4.5 三条路径对比

| | 路径一：直接用现成 Windows 构建 | 路径二：移植 NanoSkydive 级实现 | 路径三：结构化状态路线 |
|---|---|---|---|
| **上手速度** | 最快（下载即用） | 中（要读 900 行 + 写 200 行） | 中（要写 UIA 适配层） |
| **拿到的东西** | 完整 GUI 能力 | 完整 GUI 能力 + 完全可改 | **无 GUI 能力**（只覆盖可访问元素） |
| **模型依赖** | 云端 VLM 或本地 VLM | 同左 | **纯文本 LLM，可完全本地** |
| **可维护性** | 依赖上游 | 自己扛 | 自己扛，但代码量最小 |
| **本机可行性** | 受限于 GitHub Release 下载通道 | 需要 Rust 或 Python 环境 | 只需 Python + 本地 Ollama |

---

## 5. Windows 11 专属的四个坑

这一节是「自己做 Win11 版」时**真正会浪费时间的地方**。前两个是硬伤，后两个是体验问题。

### 5.1 坑一：DPI 感知——Windows 上坐标错位的第一原因

**必须**在任何窗口/屏幕 API 调用之前设置：

```c
SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
```

**不设会怎样**：在 150% / 200% 缩放的屏幕上，
`GetWindowRect` / `GetCursorPos` 返回**虚拟化（缩放后）坐标**，
而 `SendInput` 注入的是**物理坐标**——两者差一个缩放系数。

> **症状和 NanoSkydive 遇到的完全一样**：**点击系统性偏移，且偏移量随窗口大小变化，极难自查。**
> 讽刺的是，macOS 版要写 `latin_keyboard` 来绕开输入法，
> 而 Windows 版要写 `SetProcessDpiAwarenessContext` 来绕开 DPI——
> **两个平台各有一个"不做就一定错"的隐性契约。**

### 5.2 坑二：安全桌面与 UIPI——Windows 的天然护栏

Windows 有两层 macOS 没有的硬隔离：

| 机制 | 效果 |
|---|---|
| **UIPI（用户界面特权隔离）** | 低完整性级别的进程**无法向高完整性窗口注入输入**。`SendInput` 会返回 0，`GetLastError` 为 `ERROR_ACCESS_DENIED` |
| **安全桌面（Secure Desktop）** | UAC 提权确认界面、Ctrl+Alt+Del 界面、锁屏运行在**另一个桌面**上，**合成输入根本无法送达** |

> **这正好是 macOS「按 bundle id 不碰系统对话框」那条护栏的 Windows 对应物——
> 而且 Windows 这条是内核强制的，比 macOS 的应用层判断更硬。**
> 反过来说：**做 Windows 版时不需要费力去识别 UAC 弹窗，它天然就点不到。**
> 需要自己识别的只有**普通桌面上的凭据对话框**（`Credential Dialog Xaml Host` 等窗口类）。

**但要注意**：这也意味着**你的 agent 在用户提权后会失去控制权**——
这是一个需要处理的状态（挂起 / 等待 / 交给用户），不是可以忽略的边角。

### 5.3 坑三：输入法——Windows 上其实更简单

macOS 版的 NanoSkydive 专门写了一个 `latin_keyboard()` 来切换到拉丁布局，
因为**拼音/假名输入法会吞掉打进去的字母，回车只负责上屏**。

**Windows 上这个问题可以更彻底地绕开**：`SendInput` 支持 `KEYEVENTF_UNICODE`，
**直接注入 Unicode 字符，完全不经过键盘布局与输入法**。

> **所以：移植到 Windows 时，`latin_keyboard` 那一套可以整个删掉，换成 `KEYEVENTF_UNICODE` 注入。**
> 这对中文用户是**净收益**——比 macOS 版更稳。

（代价：`KEYEVENTF_UNICODE` 注入的按键**不会触发某些应用的 IME 相关快捷键**，
且对控制键组合仍需用 `VK` 方式发送。）

### 5.4 坑四：多显示器的负原点

虚拟桌面原点可以是负数（副屏在主屏左边时）。
`GetSystemMetrics(SM_XVIRTUALSCREEN)` / `SM_YVIRTUALSCREEN` 给出的是**负起点**，
必须用 `EnumDisplayMonitors` 逐屏枚举，否则"全屏截图的左上角"会算错。

**和 macOS 的等价问题**：NanoSkydive 里 `owner_at()` 特意处理了
**菜单栏所在屏幕不一定是主屏**（*"the menu-bar screen (not mainScreen(), the one with the focus): Cocoa's y=0"*）。
**多屏 + 非主屏焦点**在两个平台上都是坐标系地狱。

---

## 6. 本机（Windows 11）上的现实可行性

按本机已知条件逐条对照：

| 条件 | 本机现状 | 对结论的影响 |
|---|---|---|
| 操作系统 | Windows 11（家庭中文版） | 官方 Skydive **不可用**；社区 Windows 构建**可用** |
| 显卡 | Intel Iris Xe 核显 | **本地 VLM 跑桌面 GUI 循环不现实**（见下） |
| 本地模型 | Ollama 已装，CPU≈核显 13~14 tok/s | 纯文本 LLM 可用；**带视觉的每步看屏很慢** |
| API key | 无 | 云模型路线（多数复刻的默认配置）**走不通** |
| 网络 | `api.github.com` / `openai.com` / release 下载**间歇不可用** | 不能把关键依赖放在云端或 GitHub Release |
| Python | 3.11.9 + 丰富的 site-packages | 路径二、三可行 |

### 6.1 结论：本地跑 GUI 视觉循环不现实，结构化状态路线可行

粗算一笔账（**估算，非实测**）：
一次 GUI 循环 = 一次看屏 + 一次 VLM 前向 + 一次注入。
一个 3B 级 VLM 在 1280×720 图像上的前向，在纯 CPU 上是**数秒量级**；
桌面任务动辄十几步 → **单次任务几十秒到几分钟**，且要反复重试。

而**结构化状态路线** = 一次 UIA 枚举（毫秒级）+ 一次文本 LLM 调用（**本机 13~14 tok/s 可用**）
+ 一次注入（毫秒级）。

> **所以在本机上，正确的第一步不是"把 Skydive 移植过来"，而是"用 UIA 把屏幕变成结构化文本"。**
> 这也正好是本库 11 主线 §5 已经给出过的结论：**端侧不要让 VLM 去做检测，让它做决策。**

### 6.2 网络约束下的依赖策略

本机 GitHub 二进制下载通道长期不稳，因此：

| 依赖 | 建议获取方式 |
|---|---|
| DeskDive Windows 二进制 | ❌ release zip 不可靠 → **从源码 `cargo install --locked --git ...`** |
| Python 依赖（`mss` / `pynput` / `pywin32` / `Pillow`） | ✅ pip 走国内镜像即可，体积小 |
| 桌面 Agent 的模型 | ✅ **本地 Ollama**（纯文本模型，走 OpenAI 兼容端点） |
| NanoSkydive / MiniSkydive 这类项目 | ✅ **源码可下**（`codeload` 通道可用），只需源码不要 release |

### 6.3 一条最小验证路径（不依赖任何云服务）——**已在本机跑通**

第 03 章提到 NanoSkydive 有 208 个离线测试、约 3 秒跑完、不需要 API key 也不需要屏幕。
这是**验证「编排逻辑对不对」的最便宜方式**。

**本机实测（2026-12-17，Windows 11 / Python 3.11.9，用户授权后执行）**：

```bash
git clone --depth 1 https://github.com/TianyuCodings/NanoSkydive.git
cd NanoSkydive
python -m pip install -i https://pypi.tuna.tsinghua.edu.cn/simple "mss>=10.2,<11"
python -m pytest -ra --durations=5
```

```
186 passed, 1 skipped in 0.96s
SKIPPED [1] tests\test_robot.py:9: could not import 'mujoco': No module named 'mujoco'
```

**两个必须知道的偏差**：

| | README 的说法 | 本机实测 |
|---|---|---|
| 用例数 | 208 | **186 通过 + 1 跳过**（差的 22 个是 MuJoCo 机械臂用例，要装 `.[robot]` 才被收集） |
| 耗时 | 约 3 秒 | **0.96 秒** |

**它证明了什么**：命令解析、流式逐行执行、五道限额、确认语义、失败语义、护栏的**判断分支**——✅ 在 Windows 上全过。

**它没证明什么**：**抓屏、指针、按键注入、输入源切换——全部没跑**。
上游 `tests/test_desktop.py` 的 docstring 写得很清楚：
*"Everything the desktop would ask the system is faked... Nothing here grabs the screen, moves the pointer, types,
or changes the input source."*

**还有一个更硬的证据**：直接跑它自带的自检，

```bash
python desktop.py
# desktop: needs an X11 display, and a Wayland session cannot be captured. Run inside ./run_x.sh
```

**Windows 落进了 Linux 分支**——`MAC = sys.platform == 'darwin'` 这一个判断就把 Windows 挡在门外了。
→ **这正好印证了 §4.3 的估算：移植到 Windows 要动的是「桌面适配层」，
核心循环 `nano.py` 一行都不用改。**

---

## 7. 什么时候值得自己做桌面代理

一页纸判据：

| 情况 | 建议 |
|---|---|
| 任务有 **API / CLI** | **别做 GUI 代理**——直接调，差两个数量级的成本与可靠性 |
| 任务是**跨多个本地应用**、且**没有统一 API** | 值得试 GUI 代理（Skydive 的定位正是这个） |
| 任务**只读**（看状态、汇总） | 优先考虑 **UIA / 结构化导出**，不需要执行能力 |
| 任务**不可逆**（发消息、付款、删文件） | **必须**有人工闸；且闸门要放在协议层 |
| **只是想让 AI 看懂一个界面** | 用 VLM 读一次截图就够，不需要循环 |
| 需要**可复现、可回归** | 结构化状态路线（元素 ID）> GUI 坐标路线 |

### 7.1 一条贯穿全文的原则

> **AI 接管「读 / 判断 / 写」，不接管「算钱 / 担责」。**
> （本库 19 主线的贯穿原则，在桌面代理上同样成立，且更严格——
> 因为这里的「写」是**物理动作**。）
>
> 桌面代理的正确姿势不是「让它接管我的电脑」，而是：
> **让它在一条明确的边界内操作，越界的那一步必须由人按下按钮。**

---

## 8. 工程结论

1. **官方 Skydive 与 Windows 11 无关**：只存在于 macOS 桌面端，
   Windows 上**升级套餐也没用**；Windows 版只承诺了"soon"，无时间表。

2. **想要 GUI 能力，路径一是 DeskDive**（Windows 官方构建 + 协议层安全闸 + MCP）；
   **但本机 release 下载通道不稳，应从源码构建**。

3. **想要可改可控，路径二是移植 NanoSkydive 级实现**：约 150~250 行 Windows 适配，
   核心循环一行不改；**删掉 macOS 的输入源切换，改用 `KEYEVENTF_UNICODE`**。

4. **想要在本机真的能用，路径三是结构化状态路线**：Windows 自带 UIA，
   **绕开视觉、绕开坐标、绕开网络与 key**——这是唯一在无独显、无 API key 的机器上真正可跑通的路线。

5. **四个 Windows 必踩的坑**：DPI 感知、UIPI/安全桌面（天然护栏，但要处理失权）、
   Unicode 输入注入、多显示器负原点。**第一个坑的症状和 macOS 版的坐标偏移一模一样。**

6. **安全设计的核心判据**：**动作能不能发生，取决于"谁在调用"，而不是"调用方说了什么"。**
   提示词里的叮嘱不是闸门；协议层 + 物理确认才是。

7. **官方那条最容易被忽略的事实**：「用户接管」是**抢占**不是**撤销**，
   部分动作可能继续执行。**不可逆动作前的复核确认，比随时能抢回控制更关键。**

8. **提示注入在桌面代理上目前未解**，现有缓解全是降低损失而非防住。
   现实做法是：**缩小视野 + 不给发送能力 + 不可逆动作装刹车 + 排除敏感应用。**

---

## 📎 出处与边界

| 项 | 来源级别 | 说明 |
|---|---|---|
| Skydive 的平台限制、权限、额度、隐私 | 【官方】 | `openai.com/index/meet-skydive/`、`help.openai.com/en/articles/20001745`，2026-12-17 |
| 各项目的安全机制 | 【一手】 | 各仓库 README，2026-12-17 |
| Windows API 行为（DPI / UIPI / 安全桌面 / `KEYEVENTF_UNICODE`） | 公开文档口径 | **未在本机实测** |
| 本机环境与网络约束 | 本机已知条件 | 见本库 09 / 14 主线与相关记忆 |
| 源码级机制 | 【一手】 | 见 [第 03 章](./03-源码级拆解-900行跑通一个桌面智能体.md) |
| **§6.3 的离线测试** | **本机实测**（2026-12-17，Windows 11 / Python 3.11.9） | **186 passed, 1 skipped in 0.96 s**；跳过项是 `test_robot.py` 的 mujoco 用例 |

> **本章做了什么**：在 Windows 11 上**运行了上游 NanoSkydive 的离线测试套件**（用户授权后执行，
> 跑的是上游 MIT 许可项目的公开测试，不涉及任何模型调用、不截屏、不注入输入），
> 并据此确认了 **Windows 移植的第一处改动点**（§6.3）。
>
> **本章没做什么**：**没有**在本机跑起一个真实的桌面代理（无 API key、核显跑不动视觉模型循环、
> 该项目的桌面环境不覆盖 Windows）；**没有**在本机验证 Windows API 行为
> （DPI 感知 / UIPI / 安全桌面 / `KEYEVENTF_UNICODE`）——这些属公开文档口径，
> **引用前建议在自己的目标机上各写十行最小验证**。

相关：[[第 01 章]] · [[第 02 章]] · [[第 03 章]]
