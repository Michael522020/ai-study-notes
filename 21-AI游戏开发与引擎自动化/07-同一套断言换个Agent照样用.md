# 07 · 同一套断言，换个 Agent 照样用

> **核心问题**：前面六章一直在用 Claude Code 驱动引擎。这是不是「只有 Claude Code 能做」？换个工具（Cursor、Codex、Windsurf…）还成立吗？
>
> **本机实测日期：2026-12-13。** 本章的结论基于本机实测 + 官方文档与社区 MCP 项目的公开信息。

---

## 0. 结论先行

**成立，而且不需要改一行代码。**

原因不在于「某个 Agent 特别强」，而在于**这套工程从设计起就没绑死任何工具**。它只依赖三样东西：

| 契约 | 具体形态 | 谁都能满足吗 |
|---|---|---|
| **① 入口是命令行** | `godot --headless --script ...` / `<Editor> -executeMethod ...` | ✅ 任何能跑 shell 的工具 |
| **② 输出是机器可读文本** | `TEST_OK:` / `TEST_FAIL:` / `TEST_SUMMARY` / `TEST_RESULT=PASS` | ✅ 任何能读 stdout 的工具 |
| **③ 退出码有语义** | `0` = 全过，`1` = 有失败项 | ✅ 任何能看进程退出码的工具 |

> **这三条就是「AI 驱动引擎」的最小接口。** 满足它们，工具是 Claude Code 还是 Cursor 还是 Codex 还是一个你自己写的脚本，**没有区别**。
>
> 反过来说：**如果你的引擎自动化接口输出的是「人话」或者依赖 GUI 点击，那它就绑死了某个工具。**
> 本仓库 `code/` 下那两个工程的接口就是按这三条设计的 —— 这也是为什么它们能被随手换掉驱动方。

---

## 1. Cursor 怎么接

### 1.1 路线一：纯终端（最省事，零配置）

Cursor 的**前台** Agent 能跑命令并读 stdout。直接用上面那两条命令就行：

```bash
# Godot 版
godot --headless --path code/wildwater --script res://tests/sim_test.gd

# 团结引擎版
"<团结引擎路径>\Editor\Tuanjie.exe" -batchmode -quit -nographics \
  -projectPath code/wildwater-unity \
  -executeMethod Wildwater.EditorTools.WildwaterTests.RunAll -logFile -
```

两版输出完全一致，Cursor 读它没有任何障碍：

```
TEST_OK: 初始分数为 0
...
TEST_SUMMARY checks=27 failures=0
TEST_RESULT=PASS
```

### 1.2 路线二：Unity 官方 CLI → Cursor（本机实测）

Unity 的官方 CLI **原生把 Cursor 当成一等客户端**。本机实测 `unity mcp configure --list`：

```
cursor             Cursor                         <用户目录>\.cursor\mcp.json  – 未配置
claude-code        Claude Code CLI                （无文件 — 委托/手动）
windsurf           Windsurf                       <用户目录>\.codeium\windsurf\mcp_config.json
cline              Cline (VS Code)                ...\cline_mcp_settings.json
codex              OpenAI Codex CLI               <用户目录>\.codex\config.toml
kiro / kimi / trae / openclaw / antigravity / zed / continue / inspect / vscode / copilot-cli ...
```

所以只要一条命令：

```bash
unity mcp configure cursor
```

就会写好 `<用户目录>\.cursor\mcp.json`。**这一步是官方支持的，不用自己拼配置。**

> 顺带一提：**Claude Code 那行标注的是「委托/手动」** —— 也就是说 Unity CLI 不会替 Claude Code 写 `~/.claude.json`，
> 得自己贴。**Cursor 反而是自动写的。** 这种小差别在换工具时值得先 `--list` 看一眼。

### 1.3 路线三：Godot 社区 MCP → Cursor

Godot **没有官方 MCP**（截至 2026 年底，Godot 基金会未背书任何 MCP 项目）。社区主流是 CLI 驱动型：

```jsonc
// .cursor/mcp.json
{
  "mcpServers": {
    "godot": {
      "command": "npx",
      "args": ["-y", "@coding-solo/godot-mcp@0.1.1"],
      "env": { "GODOT_PATH": "<Godot 可执行文件路径>" }
    }
  }
}
```

**「Godot not found」九成是 `GODOT_PATH` 没设。**

| 社区 MCP | 形态 | 备注 |
|---|---|---|
| `Coding-Solo/godot-mcp` | CLI 驱动 | 最主流；启停编辑器、跑项目、抓 debug 输出、建场景 |
| `hi-godot`（Godot AI） | 编辑器插件 + Python | Godot 4.7+，走 `uv` |
| 编辑器插件型（hybridindie / tomyud1 等） | 插件 + 服务端 | 能直接操作**开着的编辑器**，但**更容易改到你没让它改的东西** |

> **选型建议**：**先用 CLI 驱动型**。编辑器插件型能力强但风险高 —— 它能在你正看着的场景里动手。
> 确认需要「边看边改」再上插件型。

---

## 2. Cursor 在游戏开发上的优势与三个坑

### 2.1 优势：IDE 原生

| | Cursor | Claude Code |
|---|---|---|
| 引擎编辑器同屏 | ✅ **Agent 在 IDE 里跑，引擎在旁边开着**，场景层级 / Inspector / Console 一个窗口 | ❌ 终端里看不到引擎 |
| 改组件数值 | ✅ 直接看 Inspector 改 | 只能改代码 |
| C# 智能感知 | ✅ VS Code 内核，C# 支持好 | 靠外部工具 |
| 纯 CLI 自动化 | ✅ 可以 | ✅ 原生，迭代更顺 |

**一句话**：**改代码 + 看场景 → Cursor；跑测试 + 出包 + CI → 终端 agent。**

### 2.2 坑 1：Cloud Agents 跑不了本机这套

Cursor 的 **Cloud Agents**（原名 Background Agents，2026 年改名）每个 Agent 分配一个**隔离的 Ubuntu VM**：

- 你的引擎在 `F:\`、许可证在你机器上、路径全是 Windows 路径 —— **VM 里一样都没有**
- 团结引擎**没有 Linux 发行版**；Unity 有，但许可又是另一套
- 好处是它**自动执行终端命令**（IDE 里的前台 Agent 要逐条批准）
- 代价：**会话之间不共享记忆**、强制 MAX 模式（约 20% 额度加价）、免费版与 Plus 不含

> **结论：引擎自动化不要交给 Cloud Agents，用 IDE 里的前台 Agent。**
> 这条和「编辑器只能开一个项目」是同一个道理 —— **Agent 要能碰到你的引擎和许可证，就得在你能碰到它们的地方跑。**

### 2.3 坑 2：Unity 的 VS Code 扩展在 Cursor 上是降级的

Microsoft 的 **C# Dev Kit** 与 **Unity VS Code 扩展**只授权给 **Visual Studio / VS Code**，**不在 Open VSX**（Cursor 的插件源）上。
所以在 Cursor 里：Unity 的**调试与智能感知会退化**。团结引擎更没有 VS Code 扩展。

### 2.4 坑 3：许可证不是「装好就有」

团结引擎的 batchmode 需要**有效许可证**。本机已用**免费个人版**激活（Hub 图形界面 → 设备授权，浏览器点一次）。
**换机器 / 重装引擎就要重来一遍** —— 这是 Unity 系相对 Godot 最实际的一处硬门槛。

> ⚠️ 顺带记一个实测的细节：**免费个人版是限期的**，许可文件带 `Expiration Date`，
> entitlement 里有 `time-limited-license`。**到期后 batchmode 会原样重演那个失败**
> （`No valid Unity Editor license found`，退出码 1）。长跑的 CI 必须周期性联网续期。

---

## 3. 换 Agent 时的通用工程约定

以下六条是**工具无关**的 —— 换 Claude Code、Cursor、Codex 都照抄。

### 3.1 断言输出格式

```
TEST_OK: <断言文案>          # 通过
TEST_FAIL: <断言文案>        # 失败
TEST_SUMMARY checks=<n> failures=<m>
TEST_RESULT=PASS|FAIL
```

**为什么是这个格式**：

- **可 grep**：CI 里 `grep -E "^TEST_(OK|FAIL|SUMMARY|RESULT)"` 一把抓
- **可 diff**：两版断言文案一致，所以「同一次游戏逻辑」在两个引擎上的输出可以直接对比
- **模型友好**：Agent 读 `TEST_FAIL: 无敌帧内即使换一条鲨鱼也不会重复掉血` 比读一段散文快得多

### 3.2 退出码语义

| 码 | 含义 |
|---|---|
| `0` | 全部通过 |
| `1` | 有失败项 / 有错误 |
| 其他 | 留给「环境问题」与「业务失败」区分 |

> ⚠️ **Unity 的退出码有个坑**：测试失败是 `8`，而构建失败**可能仍是 `0`**。
> **所以 CI 必须显式判 8，并且不能只信退出码。**

### 3.3 一个会话一件事

引擎 MCP / CLI 都是**按连接实例**工作的。两个 Agent 同时连一个编辑器会互相踩。
**规矩：每个会话只做一类事**（只改脚本 / 只跑测试 / 只出包）。

### 3.4 会话前先存档

Agent 改场景与 Prefab 会产生**很难手工回滚**的改动（YAML 里的 `fileID` 引用图）。
**规矩：开会话前先 `git commit`，会话后 `git diff` 复查。**

### 3.5 引擎目录不碰

| 引擎 | 不要碰 |
|---|---|
| Godot | `.godot/`（导入缓存） |
| 团结 / Unity | `Library/`、`Temp/`、`Obj/`、`Logs/`、`Build/`、`*.csproj`、`*.sln` |

**这类目录不进版本库，也不该被 Agent 编辑。**

### 3.6 写一份规则文件

任何 Agent 都需要知道「这个工程怎么跑、怎么测、哪些别碰」。内容可以很短：

```markdown
# 项目约定
- 引擎：团结引擎 1.11.x（Unity 2022.3 LTS 底子），渲染管线 Built-in
- 语言：C#；逻辑全在 Assets/Scripts/GameSim.cs（**纯逻辑，不依赖 MonoBehaviour**）
- 主场景：Assets/Scenes/Main.unity（**由 Editor 脚本生成，不要手改**）
- 跑测试：<Editor> -batchmode -quit -nographics -projectPath . \
           -executeMethod Wildwater.EditorTools.WildwaterTests.RunAll -logFile -
- 出包：  <Editor> -batchmode -quit -nographics -buildTarget Win64 -projectPath . \
           -executeMethod Wildwater.EditorTools.BuildScript.BuildWindows -logFile -
- 断言输出：TEST_OK / TEST_FAIL / TEST_SUMMARY / TEST_RESULT=PASS
- 不要碰：Library/、Temp/、Obj/、Logs/、*.csproj、*.sln
- 改场景前先 git commit；改完 git diff 复查
```

> **这份文件是「换 Agent」成本最低的那一步** —— 换工具时**只有这段文字需要重写**，代码和命令一行都不用改。

---

## 4. 各 Agent 对照表

| 工具 | 怎么接本仓库的引擎 | 配置落在哪 | 备注 |
|---|---|---|---|
| **Claude Code** | 直接跑上面两条命令；或 `claude mcp add godot -e GODOT_PATH=... -- npx -y @coding-solo/godot-mcp@0.1.1` | `.mcp.json`（项目级） | ⚠️ Unity CLI 对它是「委托/手动」，要自己贴配置 |
| **Cursor** | `unity mcp configure cursor`（自动写）；Godot 用 `.cursor/mcp.json` | `~/.cursor/mcp.json` | 前台 Agent 就行；**别用 Cloud Agents** |
| **Codex CLI** | `unity mcp configure codex` | `~/.codex/config.toml` | 终端原生 |
| **Windsurf** | `unity mcp configure windsurf` | `~/.codeium/windsurf/mcp_config.json` | 终端原生 |
| **Cline** | `unity mcp configure cline` | `cline_mcp_settings.json` | VS Code 插件 |
| **Copilot CLI** | `unity mcp configure copilot-cli` | `~/.copilot/mcp-config.json` | |
| **Zed / Continue / Kiro / Kimi / Trae / Antigravity** | `unity mcp configure <client>` | 各自路径 | Unity CLI 直接支持 |
| **任何脚本** | 直接调那两条命令 + grep 输出 | 无 | **这条最稳**：CI 里不依赖任何 Agent |

> **最后一行值得强调**：**CI 根本不需要 Agent。**
> 两条命令 + 一个 grep 就是一个完整的回归门禁。**Agent 是开发期的加速器，不是流水线的必需品。**
> 把这两件事分开，是「AI 驱动工程」能长期跑下去的关键。

---

## 5. 边界与不成立的情况

这套「换个 Agent 照样用」的前提是**接口够干净**。它**不成立**的情况：

| 情况 | 为什么不行 | 怎么办 |
|---|---|---|
| 引擎只有 GUI 操作 | 没有命令行入口 | 换引擎，或接受人工 |
| 输出是人话散文 | Agent 解析不稳定，CI 没法用 | 改成 `KEY=value` / `TEST_OK:` 规范 |
| 退出码永远 0 | 分不清「过」和「挂」 | 脚本里显式退出码（`EditorApplication.Exit(1)`） |
| 编辑器只能开一个项目 | 两个 Agent 必然打架 | **一个会话一件事**；或用 CLI 型而非编辑器插件型 MCP |
| Agent 拿不到许可证 | batchmode 直接退出码 1 | 先用 Hub 激活；或换不需要许可的引擎（Godot） |
| 任务需要「看着画面改」 | 纯终端 agent 看不到渲染结果 | **加截图回归**（`--screenshot`），把视觉变成可断言的信号 |

> 最后一行是本次实践里最有用的一条心得：
> **「AI 看得见图」是靠把画面导出成 PNG 实现的，不是靠给它一个 IDE。**
> 所以「换 Agent 不影响闭环」—— 截图是文件，任何工具都能读。

---

## 6. 工程结论

1. **接口干净，工具就无关。** 三条最小契约（命令行入口 / 机器可读输出 / 有语义的退出码）满足了就换谁都行。
2. **Cursor 在「改代码 + 看场景」上比终端 agent 强，在「跑测试 + 出包 + CI」上不如终端 agent。** 分工用，别二选一。
3. **别用 Cursor 的 Cloud Agents 跑引擎自动化** —— 隔离 VM 里没有你的引擎、许可证和路径。
4. **Unity 系的 VS Code 扩展在 Cursor 上是降级的**（Microsoft 只授权给 VS / VS Code）；团结引擎更没有扩展。
5. **换 Agent 时唯一要重写的是那份规则文件。** 命令、断言、退出码规范全部照抄。
6. **CI 里不需要 Agent。** 两条命令 + 一个 grep 就是完整门禁 —— **把「开发期加速」和「流水线门禁」分开**，是这套方法论能长期活下来的关键。
7. **许可证是 Unity 系绕不过的前置条件**（本机已用免费个人版激活），Godot 没有这个问题。

---

## 🔗 相关

- [03 · Godot 无头自动化实测](./03-Godot无头自动化实测.md)（`KEY=value` 输出规范与六个坑）
- [05 · 实战：让 AI 独立做完一个小游戏](./05-实战：让AI独立做完一个小游戏.md)（接口是怎么设计的）
- [06 · 实战：同一个游戏，用 C# 在团结引擎上重做一遍](./06-实战：同一个游戏用C%23在团结引擎上重做一遍.md)（同一套断言跨栈成立的证据）
- [07 · Agent 与智能体 · 05 工具调用与 MCP 协议](../07-Agent与智能体/05-工具调用与MCP协议.md)（MCP 的工具层设计）
- [02 · Unity / 团结引擎接入 Claude 的四条路径](./02-Unity与团结引擎接入Claude的四条路径.md)（Unity CLI 的完整命令面与退出码表）
