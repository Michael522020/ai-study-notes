# 02 · Unity / 团结引擎接入 Claude 的四条路径

> **核心问题**：让 Claude Code 真正操作一个 Unity 系引擎，有哪几种接法？各自的边界在哪？
>
> **本机实测日期：2026-12-13。** Unity CLI 1.0.0（Windows x64）在本机安装并运行成功；社区 MCP 项目的版本与星数为 2026-12-13 通过 GitHub API 实测。

---

## 0. 先说一个 2026 年的变化（很多人还没更新）

**Unity 已经弃用了编辑器内置的 MCP 服务器。**

过去那种「装 `com.unity.ai.assistant` 包 → Project Settings → AI → Unity MCP → 打开 Unity Bridge」的路径，**在 Unity AI 开放测试版（2026-05 起）被标记为 deprecated**。现在官方推的是：

```
Unity CLI（1.0.0，2026-11-12 发布）
   └─ com.unity.pipeline 包（Pipeline package）
        └─ unity mcp configure claude-code
```

**这条路径没被弃用，明确「remains fully supported」。**

而且 Unity 官方自己给了一条更激进的建议：**能直接跑 shell 的 Agent（Claude Code、Codex）应该优先用 `unity` / `unity eval` 命令，而不是 MCP**。理由很实在——MCP 工具 schema 是要进上下文窗口的，有人实测过 48 个工具约合 23,280 token；而命令行走的是普通 shell 输出。

> **对 Claude Code 的直接影响**：你是能跑 shell 的那一类。**MCP 是「让不方便跑 shell 的客户端也能用」的兜底，不是首选。**

---

## 1. 四条路径总览

| 路径 | 装什么 | 能干什么 | 本机可行性 |
|---|---|---|---|
| **A. 官方 Unity CLI** | 45 MB 单文件 | 装/管编辑器、建项目、连编辑器跑命令、编译、测试、构建、MCP 配置 | ✅ **已实测装成并运行** |
| **B. 官方 Agent 插件 / Skills** | 一个 Claude Code 插件 + skills 仓库 | 教 Agent「Unity 项目该怎么组织、URP 怎么写、GC 怎么避」 | ✅ 纯文本/插件，不受 Editor 下载影响 |
| **C. 社区 MCP 服务器** | Python 或 Node 包 | 直接读写场景树、资产、Prefab、跑 Test Runner | ✅ 依赖同 A（要有 Editor） |
| **D. 不用 MCP：文件直改 + batchmode** | 什么都不用装 | 模型直接编辑 `.cs` / `.unity` / `.prefab` 文本，命令行批处理验证 | ✅ 最轻，但**必须先解决许可证** |

**推荐组合：A + D 为主，C 按需，B 几乎必装。**

理由：A 给你与编辑器通信的正规通道，D 给你一条不依赖任何插件的兜底通路（CI 友好），C 在需要「精细操纵场景树」时才上，B 的成本极低而收益明显。

---

## 2. 路径 A：官方 Unity CLI（推荐）

### 2.1 安装

见 [01 章 §6](./01-本机游戏开发环境实测.md#6-装引擎的推荐顺序按本机实测)。要点：

- 官方脚本 `irm https://unity.com/install.ps1 | iex` 需要临时放宽 PowerShell 执行策略
- **不想动策略就手工三步**：取 `latest.json` → 按 `filename` + `sha256` 下载 → 校验后放到 `<Unity CLI 安装目录>\bin\unity.exe`
- 本机实测 SHA-256 与官方清单逐字符一致：`1bca103f...07c73`（45,564,336 bytes）

### 2.2 命令面（本机 `--help` 实测）

```
Editor 命令：      editor | editors(e) | install(i) | install-modules(im) | install-path(ip)
                  license | modules | terms | releases | uninstall(u)
项目与构建：      open | close | projects(p) | templates(t) | assets | build | run
                  recompile | test | watch
编辑器自动化：    job | mcp | pipeline(pipe) | command(cmd) | recompile | status
云与账号：        auth(a) | cloud | context
初始化：          analytics | cache | completion | config | hub | language | plugin
                  self-uninstall | setup | shell | skill | self-update
诊断：            bug | changelog | diagnose | docs | doctor | env | logs | commands | version
```

几个**特别值得记住**的命令：

| 命令 | 干什么 | 为什么重要 |
|---|---|---|
| `unity install <ver> --module <ids>` | 装编辑器与模块 | `--dry-run` 可以**只看要下什么，不真装** |
| `unity install-modules -e <ver> -m ios` | 事后补模块 | 不用重装整个编辑器 |
| `unity install-path --set <path>` | 改安装根目录 | 默认在 C 盘，**核显机器要装大盘** |
| `unity build` / `unity test` / `unity run` | 构建 / 测试 / 运行 | 这三个是 CI 的入口 |
| `unity recompile` | 触发重编译并回报编译错误 | **AI 闭环的关键**：改完代码立刻拿到错误 |
| `unity command <cmd>` | 对**已连接**的编辑器发命令 | 需要编辑器在跑 |
| `unity status` | 看哪些编辑器连着 | 排查「为什么 Agent 看不到编辑器」 |
| `unity eval "return Application.version;"` | 在编辑器主线程执行 C# 表达式 | **Roslyn 编译后执行**，比 MCP 轻 |
| `unity doctor` | 环境体检 | 有 `checks.N.id / status / messageKey` 结构化输出 |
| `unity skill show` | 读 Unity 官方的 Agent skill | **免费的领域知识**，见路径 B |
| `unity mcp configure <client>` | 给 MCP 客户端写配置 | 见 §2.4 |
| `unity setup` | 一键给 Agent 配好 Unity | 「不知道从哪开始」时的入口 |

### 2.3 退出码表（本机 `--help` 实测，AI 自动化必看）

Unity CLI 定义了**非常细的退出码**。让 Agent 判断「成功还是失败」时，**不要只看退出码是不是 0**，要用这个表：

| 码 | 含义 | 可重试 |
|---|---|---|
| 0 | SUCCESS | |
| 1 | ERROR（未预期状态） | |
| 2 | BAD_ARGS（参数错） | |
| 3 | AUTH_ERROR（未登录 / 会话过期 / 权限不足） | |
| 4 | NEEDS_CONFIG（缺初始化） | |
| 6 | COMMAND_FAILED | |
| 7 | NETWORK_UNREACHABLE | ✅ |
| 8 | TESTS_FAILED（测试跑了且有失败） | |
| 9 | INSTALL_LOCKED（别的进程占着安装锁） | ✅ |
| 10 | READY_TIMEOUT（编辑器没及时就绪） | ✅ |
| 11 | NOT_FOUND | |
| 12 | EDITOR_UNREACHABLE（没有编辑器应答） | ✅ |
| 13 | REMOTE_COMMAND_FAILED（编辑器不认识这个命令） | |
| 14 | TIMEOUT | ✅ |
| 15 | RUN_FAILED（构建或 job 失败） | |
| 16 | JOB_SUSPENDED（job 在等人工恢复/批准） | |
| 17 | UNAVAILABLE（目标正忙） | ✅ |
| 18 | AWAITING_INPUT（目标在等一个人来点） | |
| 130 / 141 / 143 | INTERRUPTED / OUTPUT_CLOSED / TERMINATED | |

> **工程结论**：**8 ≠ 0** 是最容易被忽略的——测试失败了退出码是 8，但不会让 shell 报错。CI 里必须显式判 8。

### 2.4 MCP 配置（实测 `--list`）

`unity mcp configure --list` 本机实测支持的客户端：

```
claude              → Claude Desktop          claude_desktop_config.json
claude-code         → Claude Code CLI         （无文件 — 委托/手动）
cursor / vscode / vscode-insiders / copilot-cli / windsurf / cline
codex / kiro / kimi / trae / openclaw / antigravity / zed / continue / inspect
```

几个实用选项：

| 选项 | 作用 |
|---|---|
| `--dry-run` | **只打印将要写入的配置，不落盘**。改配置前先跑这个 |
| `--replace-legacy` | 清理旧的（已弃用的）AI Assistant MCP 条目 |
| `--server <editor\|issue-tracker>` | 选哪个服务器 |
| `--project-path <path>` | 把入口钉在某个项目上 |
| `--tools` / `--exclude-tools` | **裁剪工具列表**——省 token 的关键 |
| `--cli-tools` | 额外暴露只读 CLI 工具（status / 已装编辑器 / 项目 / releases / doctor），**不需要编辑器在跑** |

> **`claude-code` 这一行值得注意**：Unity CLI 对 Claude Code 的处理是「**委托/手动**」——它不会替你写 `~/.claude.json`，而是给你一段配置让你自己贴。贴完用 `claude mcp list` 验证。

---

## 3. 路径 B：官方 Agent 插件与 Skills

这是**成本最低、收益最高**的一层，而且**完全不受 Editor 下载问题影响**（纯文本 / 插件包）。

| 仓库 | 星数（2026-12-13 实测） | 内容 |
|---|---|---|
| [`Unity-Technologies/unity-agent-plugin`](https://github.com/Unity-Technologies/unity-agent-plugin) | 737 | 面向第三方 Agent 平台的 **Claude Code 插件**，约 29 个 Unity Agent Skill |
| [`Unity-Technologies/skills`](https://github.com/Unity-Technologies/skills) | 1382 | 面向 AI 编码 Agent 的可复用 skill 集合（提示词、斜杠命令、工具） |

安装方式（CLI 自带）：

```bash
unity skill install claude-code      # 把 Unity CLI 的 skill 装进 Claude Code
unity skill refresh                   # 升级 Unity 后重渲染已跟踪的安装
unity skill show                      # 直接读这份 skill 的内容
```

`Unity-Technologies/skills` 仓库里的 `unity-cli/references/` 子目录本身就带一份**高质量 CLI 命令速查**（含 `--format human|json|tsv|ndjson|github`、`UNITY_*` 环境变量、退出码表），值得直接读。

> **官方也鼓励先读 skill 再动手**：`unity skill show` 打印的是一份面向 Agent 的任务导向指南，不是给人看的长文档。

---

## 4. 路径 C：社区 MCP 服务器

Unity 官方那条路要 Unity 6.0 LTS + Pipeline 包。**如果你要用 2021.3 LTS / 5.x，或者不想装 Pipeline 包，社区服务器是主流选择。**

| 项目 | 星数（2026-12-13 实测） | 许可 | 依赖 | 特点 |
|---|---|---|---|---|
| [`CoplayDev/unity-mcp`](https://github.com/CoplayDev/unity-mcp) | **16,640** | MIT | Python 3.10+（推荐 uv） | **最大众**。约 50 个聚焦的工具；支持 Unity 2021.3 LTS → 6.x |
| [`IvanMurzak/Unity-MCP`](https://github.com/IvanMurzak/Unity-MCP) | 4,838 | Apache-2.0 | Node（`npm i -g unity-mcp-cli`） | 70+ 工具；自定义 C# 工具特性；RQL 查询；Roslyn 编译；**运行时**工具（在被构建的游戏里跑） |
| `CoderGamester/mcp-unity` | ~2,000 | MIT | Node 18+ | WebSocket 桥（默认 8090 端口）；能跑 MenuItem、Test Runner、装包 |

### 4.1 安装形态

CoplayDev 的典型流程（社区 README）：

```
1. 在 Unity 项目里安装 MCP 包
2. 用 uv 跑 MCP 服务器（Python 3.10+，uv 管理依赖）
3. 在 Claude Code 的项目级 .mcp.json 里注册
```

IvanMurzak 的是 `npm i -g unity-mcp-cli`，Node 一条命令装完。

### 4.2 选哪条：三个实际问题

**问题一：上下文预算。** 工具越多，每次对话烧掉的 token 越多。Unity CLI 给了 `--tools` / `--exclude-tools` 做裁剪；社区 MCP 通常也有类似开关。**开工先把工具列表裁到只剩你要用的那 10~15 个。**

**问题二：传输安全。** 社区服务器默认走 `ws://localhost:8090` 这类**明文 WebSocket**。在本机 loopback 上问题不大，**但一旦改成局域网地址或用 FRP 暴露出去，就是裸奔**。规则很简单：**只绑 loopback**。

**问题三：工具权限是不对称的。** 这类服务器给 Agent 的能力通常是：读场景树、读资产、跑测试、改脚本、**改场景 / 改 Prefab / 触发构建**。最后那几项会实打实改坏你的工程。

> **工程结论**：给 Agent 的引擎工具集，**默认只开读 + 测试 + 编译**；写场景 / 改 Prefab / 出包这三类**单独一个 Agent 会话**，并且在会话开始前先 `git commit`。

---

## 5. 路径 D：不用 MCP——文件直改 + 批处理

这是**最容易被低估、但对自动化最友好**的一条。

### 5.1 原理：Unity 项目就是一堆文本

| 内容 | 格式 | 说明 |
|---|---|---|
| C# 脚本 | `.cs` | 普通文本，IDE 友好，模型改起来最顺 |
| 场景 | `.unity` | **YAML**，带 `fileID` 引用，改动需谨慎 |
| Prefab | `.prefab` | **YAML** |
| 资产 | `.asset` / `.mat` / `.anim` | YAML |
| 项目设置 | `ProjectSettings/*.asset` | YAML |
| 版本 | `ProjectSettings/ProjectVersion.txt` | 纯文本，一行 |

**结论**：模型完全可以在**不启动编辑器**的情况下改脚本、改场景、改项目设置，然后用命令行让编辑器去编译、去测试、去构建。**这正是 AI 驱动游戏开发最稳的形态**——因为每一步都可回滚（git）、可复查（diff）、可复现（CI）。

### 5.2 Unity 的批处理入口

```bash
# 编译并跑 EditMode 测试，结果写 XML
Unity.exe -nographics -runTests -testPlatform EditMode -testResults artifacts/editmode.xml -projectPath <项目目录>

# 执行编辑器脚本里的某个静态方法（构建、校验、生成数据都走这条）
Unity.exe -quit -projectPath <项目目录> -executeMethod MyEditor.Build.Run -buildTarget Win64 -logFile artifacts/build.log

# 手动激活（离线 CI 用）
Unity.exe -batchmode -createManualActivationFile
Unity.exe -batchmode -manualLicenseFile <路径>.ulf
```

### 5.3 但许可证是硬门槛

**Unity 编辑器在 batchmode 下同样需要有效许可证**，没有绕过办法。报错的两种形态：

```
No valid Unity Editor license found
BatchMode: Unity has not been activated with a valid License.
```

激活路径：

| 场景 | 做法 |
|---|---|
| 本机交互 | `unity auth login`（浏览器 OAuth 一次）→ `unity license activate` → `unity license status` |
| 本机经典 | `Unity.exe -quit -batchmode -serial <序列号> -username <账号> -password <密码>` |
| 离线 CI | `-createManualActivationFile` 生成 `.alf` → 上传到 `license.unity3d.com/manual` → 下载 `.ulf` → `-manualLicenseFile` 导入 |
| CI 服务账号 | `UNITY_SERVICE_ACCOUNT_ID` / `UNITY_SERVICE_ACCOUNT_SECRET` 环境变量 + `unity license activate` |

**Unity Personal 许可证在多数 CI 环境里激活不了**——它要求一次交互式浏览器会话。真要跑 CI，得用 Pro / Build Server / 浮动许可证。

### 5.4 批处理的五个坑（每一条都会让 CI 假绿）

| 坑 | 现象 | 对策 |
|---|---|---|
| **构建失败也退出 0** | Unity 在某些失败路径上返回 0 | **不要信退出码**。在编辑器脚本里显式 `EditorApplication.Exit(1)`，并在 CI 里同时校验日志里有 `Build Finished` + `Result: Success` + 产物文件存在 |
| **`-nographics` 会破坏 GPU 相关流程** | `-nographics` 适合编译与测试，但 **GI 烘焙、RenderTexture、材质编译会出错** | 截图 / 烘焙类任务**不要**加 `-nographics` |
| **同一项目不能同时开两个编辑器** | GUI 开着项目时 batchmode 报 "another Unity instance is running" | 批处理前先 `unity close .` |
| **非 ASCII 用户目录会搞挂 Gradle** | Android 构建报 `Could not find or load main class com.google.prefab.cli.AppKt` | 把 `GRADLE_USER_HOME` 指到项目内（如 `Library/Gradle`）。**本机用户目录是 ASCII，不受影响**；但很多人会踩 |
| **`-password` 出现在进程列表里** | 凭据泄露 | 用凭据管理器 / secret 注入，别放命令行 |

---

## 6. 团结引擎的 AI 接入

团结引擎（Unity 中国版）有自己的 AI 编程智能体体系，**架构上与 Unity CLI 的 Pipeline 是同构的**，值得单独说：

| 组件 | 作用 |
|---|---|
| **Codely CLI** | 命令行入口，适合自动化与 CI/CD |
| **Codely Bridge** | 引擎内嵌包（`cn.tuanjie.codely.bridge`），通过 `Window → Tuanjie AI → Open Bridge Window` 打开，**是 CLI 与编辑器通信的桥梁**，Unity Tools 全部经它调用编辑器 API |
| **团结 Cowork** | 桌面端（Windows / macOS），可直接打开 Unity / 团结引擎项目上下文 |
| **IDE 插件** | VS Code / Visual Studio / JetBrains |

底层模型走的是 **GLM-5.2 Max**（Day-0 接入），并支持私有化部署（企业版）。

> **对本机的意义**：团结引擎是**唯一一条在这台机器上下载得通、又能用 Unity 系全套工具链的路径**。它的 Bridge 架构（CLI ↔ 编辑器 API）与 Unity CLI 的 Pipeline 几乎同构，所以第 2 章的命令心智模型**可以平移**。
>
> **注意**：以上为公开资料转述（2026-12-13），团结引擎的 AI 功能版本迭代很快（1.11.0 → 1.11.3 用了三周），**具体命令名与包名请以你手上版本的官方文档为准**。

---

## 7. 给 Agent 写游戏项目的通用约定

不管走哪条路径，这几条都值得先定下来：

### 7.1 写一份 `CLAUDE.md`，把「人话规矩」翻译成机器可查的

至少写清：

```markdown
# 项目约定
- 渲染管线：URP（Forward），不使用 HDRP
- 输入系统：Input System 包，不用旧 Input Manager
- 目录约定：Assets/Scripts/{Gameplay,UI,Core}/，每个目录一个 asmdef
- 命名：GameObject 用 PascalCase，私有字段用 _camelCase
- 禁止：静态字段持有场景引用；每帧 new；未标记的字符串拼接
```

### 7.2 每次会话前先存档

Agent 改场景和 Prefab 会产生**很难手动回滚**的改动（YAML 里是 `fileID` 图，改一处可能牵连一片）。规矩：**开 Agent 会话前先 `git commit`**，会话结束后 `git diff` 复查。

### 7.3 一个会话一件事

Unity 的 MCP/CLI 是**按连接实例**工作的，多个 Agent 同时连一个编辑器会互相踩。让每个会话只干一件事（只改脚本 / 只跑测试 / 只出包）。

### 7.4 把「读」和「写」拆成两个工具集

- **读工具集**：场景树、资产、编译错误、测试结果、Profiler → 可以随便开
- **写工具集**：改场景、改 Prefab、装包、出包 → 单独会话 + 手动确认

这与 [07 主线的「两阶段确认」](../07-Agent与智能体/11-工具调用的权限边界-邮件工具实战.md)是同一个道理：**能给 Agent 的写权限，必须配一个不靠 Agent 自己确认的确认点。**

### 7.5 闭环的三个必须动作

| 动作 | 命令 | 拿到什么 |
|---|---|---|
| 重编译并读错误 | `unity recompile` | C# 编译错误列表 |
| 跑测试 | `unity test --project <path>` | 通过/失败数、失败详情 |
| 读引擎日志 | `unity logs` / 编辑器 Console | 运行时异常 |

**没有这三步，AI 改引擎代码就是闭眼写。**

---

## 8. 本章踩坑清单

| 坑 | 现象 | 处理 |
|---|---|---|
| 找旧教程装 `com.unity.ai.assistant` 的 MCP | 官方已弃用 | 改用 `unity mcp configure claude-code`；社区 MCP 不受影响 |
| `unity mcp configure claude-code` 说「委托/手动」 | CLI 不替 Claude Code 写配置 | 手动贴配置，然后用 `claude mcp list` 验证 |
| MCP 工具列表吃掉大量上下文 | 48 个工具约 23,280 token | 用 `--tools` / `--exclude-tools` 裁剪；优先用 `unity eval` 而不是 MCP |
| `unity` 不在 PATH | 命令找不到 | 加用户 PATH；注意 `setx PATH` 会截断 |
| 配置文件写错位置 | CLI 提示「未找到文件」 | `unity mcp configure --list` 会打印每个客户端的**实际**配置路径 |
| 只在编辑器 GUI 开着时 batchmode | 报 "another Unity instance is running" | 先 `unity close .` |
| 测试失败但退出码是 0 | CI 假绿 | 按退出码表显式判 8；或看报告 XML |

---

## 9. 工程结论

1. **默认走 `unity` 命令，不走 MCP**——你是能跑 shell 的 Agent，命令更轻、更省 token、更容易调试。
2. **MCP 留给「精细操纵场景树」的场景**，并且**先裁剪工具列表**。
3. **Unity CLI 与团结引擎的命令心智模型可以互认**——前者是 `unity` 命令 + Pipeline 包，后者是 Codely CLI + Bridge 包。
4. **许可证是所有 Unity 系自动化方案的硬门槛**，且 Personal 许可证在 CI 里基本用不了。**没有许可证，batchmode 一切免谈。**
5. **先写 `CLAUDE.md`、先 commit、一个会话一件事**——这三条比接哪个 MCP 更能决定成败。

---

## 🔗 相关

- [01 · 本机游戏开发环境实测](./01-本机游戏开发环境实测.md)
- [03 · Godot 无头自动化实测](./03-Godot无头自动化实测.md)
- [07 · Agent 与智能体 · 11 工具调用的权限边界](../07-Agent与智能体/11-工具调用的权限边界-邮件工具实战.md)
- [20 · AI 平台工程与本地基础设施 · 01 服务拓扑](../20-AI平台工程与本地基础设施/01-自建AI平台解剖与服务拓扑.md)
