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

#### 实测：一条完整可用的 Unity 系 AI 闭环

本机在团结引擎 1.11.3 上实测跑通了这条链路（**激活免费个人许可之后**）：

**第一步**——工程里放一个编辑器脚本（`Assets/Editor/Probe.cs`）：

```csharp
using UnityEditor;
using UnityEngine;

public static class Probe
{
    public static void Run()
    {
        Debug.Log("PROBE_ENGINE_VERSION=" + Application.unityVersion);
        Debug.Log("PROBE_GRAPHICS_DEVICE=" + SystemInfo.graphicsDeviceName);
        Debug.Log("PROBE_GRAPHICS_API=" + SystemInfo.graphicsDeviceType);
        Debug.Log("PROBE_GRAPHICS_MEM_MB=" + SystemInfo.graphicsMemorySize);
        Debug.Log("PROBE_CPU=" + SystemInfo.processorType);
        Debug.Log("PROBE_RAM_MB=" + SystemInfo.systemMemorySize);
        Debug.Log("PROBE_OS=" + SystemInfo.operatingSystem);

        // 确定性算术检查：同样输入必须每次同样输出
        int acc = 0;
        for (int i = 1; i <= 1000; i++) { acc = (acc * 31 + i) % 1000003; }
        Debug.Log("PROBE_HASH_1000=" + acc);

        EditorApplication.Exit(0);
    }
}
```

**第二步**——无头执行：

```bash
Unity.exe -batchmode -quit -nographics -projectPath <项目目录> \
          -executeMethod Probe.Run -logFile -
```

**实测输出**：

```
PROBE_ENGINE_VERSION=2022.3.62t19
PROBE_GRAPHICS_DEVICE=Intel(R) Iris(R) Xe Graphics
PROBE_GRAPHICS_API=Direct3D11
PROBE_GRAPHICS_MEM_MB=16246
PROBE_CPU=13th Gen Intel(R) Core(TM) i5-13500H
PROBE_RAM_MB=32492
PROBE_OS=Windows 11  (10.0.26300) 64bit
PROBE_HASH_1000=630221
```

**三次运行，输出逐字节一致。**

#### 三个必须注意的细节

| 细节 | 说明 |
|---|---|
| **`-logFile -` 把日志打到 stdout** | 不加它，日志进文件，**Agent 读不到**。这是 Unity 系最容易忘的一步 |
| **`-nographics` 会让图形信息变成 `Null Device`** | 实测 `-nographics` 下 `PROBE_GRAPHICS_DEVICE=Null Device`、`API=Null`、显存只剩 128 MB。**要拿真实显卡信息就得去掉这个开关**；但用它能跑编译与测试 |
| **`EditorApplication.Exit(0)` 不能省** | Unity **构建失败也可能退出 0**。要可靠地表达「成功」，就在脚本里显式退出码 |

> **这套的代价明显高于 Godot 的无头模式**：Unity 系要先把工程导入一遍（`Library/` 首次生成很慢）、要编译 C#、要许可证。**Godot 那边是改完 GDScript 直接跑，秒级反馈。**
> 但换来的是**真正的 C# 与完整编辑器 API**——要写 Editor 扩展、要打包原生插件、要接企业工具链时，只有这条路走得通。

### 5.3 但许可证是硬门槛

**Unity 编辑器在 batchmode 下同样需要有效许可证**，没有绕过办法。报错的两种形态：

```
No valid Unity Editor license found
BatchMode: Unity has not been activated with a valid License.
```

> **本机实测（团结引擎 1.11.3）**：无许可证时 batchmode 的确切行为是
> `No valid Unity Editor license found. Please activate your license.`，**退出码 1**，
> **连 `-createProject` 都不会创建工程**。许可客户端本身是好的（握手 2.55 秒成功、机器指纹采集正常）——
> **缺的是授权，不是组件**。而且它要的 entitlement 里包含 **`com.unity.editor.headless`**：
> **无头模式要的授权比 GUI 模式还多一层。**

激活路径：

| 场景 | 做法 |
|---|---|
| **免费个人版（本机走的这条）** | **团结 Hub 图形界面**：启动 Hub → 账号登录 → 偏好设置 → Licenses → 添加 → 个人版激活。**实测成功**，`Product Name: Unity Personal` |
| 本机交互（国际版） | `unity auth login`（浏览器 OAuth 一次）→ `unity license activate` → `unity license status` |
| 本机经典 | `Unity.exe -quit -batchmode -serial <序列号> -username <账号> -password <密码>` |
| 离线 CI | `-createManualActivationFile` 生成 `.alf` → 上传到 `license.unity3d.com/manual`（团结是 `license.tuanjie.cn/manual`）→ 下载 `.ulf` → `-manualLicenseFile` 导入 |
| CI 服务账号 | `UNITY_SERVICE_ACCOUNT_ID` / `UNITY_SERVICE_ACCOUNT_SECRET` 环境变量 + `unity license activate` |

**Unity Personal 许可证在多数 CI 环境里激活不了**——它要求一次交互式浏览器会话。真要跑 CI，得用 Pro / Build Server / 浮动许可证。

> **⚠️ 两个实测出来的坑**：
>
> 1. **网页手动上传那条路对免费个人版不友好。** `license.tuanjie.cn/manual` 的表单是**以序列号为主**的（序列号格式 `xx-xxxx-xxxx-xxxx-xxxx-xxxx` 五段），免费个人版没有序列号可填。**本机实测就是卡在这里**——最后走 Hub 图形界面才成。**所以：免费个人版直接用 Hub，别绕网页上传。**
> 2. **免费个人版是限期的。** 许可文件带 `Expiration Date`，entitlement 清单里有 `com.unity.editor.time-limited-license`。**到期后 batchmode 会原样重演上面那个失败**（`No valid Unity Editor license found`）。**长跑的 CI 必须周期性让许可客户端联网续期**，否则某天构建会突然全挂。

### 5.4 批处理的五个坑（每一条都会让 CI 假绿）

| 坑 | 现象 | 对策 |
|---|---|---|
| **构建失败也退出 0** | Unity 在某些失败路径上返回 0 | **不要信退出码**。在编辑器脚本里显式 `EditorApplication.Exit(1)`，并在 CI 里同时校验日志里有 `Build Finished` + `Result: Success` + 产物文件存在 |
| **`-nographics` 会破坏 GPU 相关流程** | `-nographics` 适合编译与测试，但 **GI 烘焙、RenderTexture、材质编译会出错** | 截图 / 烘焙类任务**不要**加 `-nographics` |
| **同一项目不能同时开两个编辑器** | GUI 开着项目时 batchmode 报 "another Unity instance is running" | 批处理前先 `unity close .` |
| **非 ASCII 用户目录会搞挂 Gradle** | Android 构建报 `Could not find or load main class com.google.prefab.cli.AppKt` | 把 `GRADLE_USER_HOME` 指到项目内（如 `Library/Gradle`）。**本机用户目录是 ASCII，不受影响**；但很多人会踩 |
| **`-password` 出现在进程列表里** | 凭据泄露 | 用凭据管理器 / secret 注入，别放命令行 |

---

## 6. 团结引擎的 AI 接入：Tuanjie CLI

团结引擎（Unity 中国版）有一套**自己的官方命令行工具**，架构上与 Unity CLI 的 Pipeline 同构。

> **产品名写作 `Tuanjie CLI`，实际命令是小写的 `tuanjie`。**
> **它内置在「团结 Cowork」里，无需单独安装**——在「设置 > 对话」中开启 Tuanjie CLI 模式即可。

### 6.1 两种模式

| 模式 | Agent 怎么操作编辑器 | 适用场景 |
|---|---|---|
| **Bridge 模式** | 用 Cowork 的内置 Unity 工具 | **在已打开的项目里边看边改**：调组件、排查报错、用 TJGenerators 生成素材后放进场景 |
| **Tuanjie CLI 模式** | 用 `tuanjie` 命令操作编辑器 | **在多个项目 / 多个编辑器实例间指定目标**，或把「编辑器操作 + 模块管理 + batchmode 构建测试」串到一次会话里 |

**两种模式都能做的事**：查场景层级、改对象、**执行 C#**、读控制台日志、**截图**。

**操作已打开的编辑器时，工程需要加载 Codely Bridge。** 让 Agent 为当前工程安装 Bridge（会写入工程的依赖清单），重开项目生效；然后查一次引擎状态，返回 `state: ready` 就说明通了。

**Hub 管理与 batchmode 构建测试不需要 Bridge。**

### 6.2 各能力对应的操作

| 能力 | 说明 |
|---|---|
| **登录与许可** | **设备授权**：打开浏览器完成确认；浏览器没弹出时，Agent 会把授权地址贴出来让你手动打开。验证码**约 15 分钟有效** |
| **项目管理** | 注册、打开项目；**打开项目时 Agent 自己从工程文件读出引擎版本与架构**，不需要你指定 |
| **编辑器与模块** | 安装编辑器、装模块（如 Android 构建支持） |
| **场景与对象** | 读场景层级、批量改属性；Agent 会先确认引擎当前状态，再执行修改并回报**影响了多少对象** |
| **执行 C#** | 对没有现成命令的操作，Agent **直接在编辑器主线程上执行 C#**（如批量调整资源设置） |
| **控制台与阻塞处理** | 清空控制台 → 复现 → 取日志。**若编辑器主线程被模态对话框卡住，Agent 会走后台通道列出任务并点击对话框，而不是干等** |
| **batchmode 构建** | 拉起独立的 headless 引擎进程；**构建入口必须是工程内真实脚本里的静态方法** |
| **跨项目 / 多实例** | 会话不被绑定在某个工程；开了多个编辑器时 Agent 先列出全部运行中实例再精确指向 |

### 6.3 五个必须知道的限制

| # | 限制 | 后果 |
|---|---|---|
| 1 | **Play Mode 与脚本编译期间无法写入场景** | 要先退出 Play Mode |
| 2 | **C# 执行无中断** | **死循环会卡住编辑器且无法取消**——先用只读探测确认范围再动手 |
| 3 | **batchmode 默认超时 600 秒** | `run` 透传引擎退出码；`build` / `test` 失败返回 **exit 1**（这里比 Unity 国际版诚实，Unity 会假绿） |
| 4 | **设备授权验证码约 15 分钟有效** | 过期要重新发起 |
| 5 | ⚠️ **CLI 由 Cowork 会话内的 Agent 驱动，在 Cowork 之外的终端直接调用会被拦截** | **外部流水线不要依赖直接调用它**——这条直接否掉了「拿 Tuanjie CLI 当通用 CI 工具」的想法 |

### 6.4 平台差异

macOS 与 Windows 的安装包**附带原生许可组件**；Linux 是单文件分发，因此 **Hub 域能力（项目、编辑器、认证、许可）在 Linux 上不可用**，但引擎交互不受影响。

### 6.5 对本机的意义

> 团结引擎是**唯一一条在这台机器上下载得通、又能用 Unity 系全套工具链的路径**（见 [01 章 §4.4](./01-本机游戏开发环境实测.md#44-绕过去的办法团结引擎)）。
> 它的 Bridge 架构（CLI ↔ 编辑器 API）与 Unity CLI 的 Pipeline 几乎同构，**第 2 章的命令心智模型可以平移**。
>
> **但有两个关键差异**：
>
> 1. ⚠️ **限制 5 意味着 Tuanjie CLI 是「Cowork 里的 Agent 工具」，不是「CI 里的通用 CLI」**。要做无人值守的自动化流水线，**要么走 Unity 国际版 CLI（本机装不上编辑器），要么绕开 `tuanjie` 命令、直接用 batchmode 调编辑器 + 自己写脚本**。
> 2. ⚠️ **团结引擎 1.11.x 的底子是 Unity 2022.3 LTS**（版本串 `2022.3.62t19.git.tuanjie/1.11`，见 [01 章 §4.5](./01-本机游戏开发环境实测.md#45-团结引擎装完之后实测)）。**Unity 6 的新特性与新文档不能直接套用**——查资料时要先确认是哪一代的 API。
>
> **实测结论**：团结引擎编辑器**无头启动正常**（版本串与构建行都取到了），但 **batchmode 卡在许可证**——许可客户端连得上、握手成功，**缺的是账号授权**。这一步需要浏览器里做一次设备授权，**Agent 代替不了**。

> **注意**：本节为**官方文档转述**（`codely-docs.tuanjie.cn`，2026-12-13）+ **本机实测**。团结引擎版本迭代很快（1.11.0 → 1.11.3 只用了三周），**具体命令名、包名与限制请以你手上版本的官方文档为准**。底层模型为 **GLM-5.2 Max**（Day-0 接入），并支持私有化部署（企业版）。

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
| **网页手动上传激活卡在「要序列号」** | 免费个人版没有序列号可填 | **免费版直接用团结 Hub 图形界面**；网页上传这条路是给有序列号的人用的 |
| **免费个人许可到期后 batchmode 全挂** | 突然全部报 `No valid Unity Editor license found` | 个人版**限期**，CI 要周期性联网续期；别把这当成「环境坏了」 |
| **日志没加 `-logFile -`** | Agent 什么都读不到 | Unity 系默认把日志写文件；**必须显式打到 stdout** |
| **`-nographics` 让图形信息变 `Null Device`** | 拿不到真实显卡与 API | 要显卡信息就**去掉**这个开关；但编译与测试可以加 |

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
