# 代码：AI Agent、AI 招聘应用与游戏引擎自动化的可运行实现

> 与 [`07-Agent与智能体`](../07-Agent与智能体/) 、[`08-AI招聘应用`](../08-AI招聘应用/) 、
> [`21-AI游戏开发与引擎自动化`](../21-AI游戏开发与引擎自动化/) 三条主线配套。
> **笔记讲的是「为什么这么做」，这里的代码是「照着做一遍」。**

## 四个可运行项目

| 目录 | 对应笔记 | 跑什么 |
|---|---|---|
| `agent-lab/` | 07 章（AI Agent / Agent Bot / Super Agent） | 三种 Agent 形态的运行时、工具层、离线评测集 |
| `hr-agent/` | 08 章（简历筛查 / 模拟面试） | JD 能力模型、筛查流水线、模拟面试引擎、偏差审计 |
| `wildwater/` | 21 章（AI 驱动游戏引擎） | **一个完整可玩的游戏**（Godot 4）：水上摩托 + 洋流 + 鲨鱼 + 潜水 + 连击，**27 项无头断言** |
| `wildwater-unity/` | 21 章（同一游戏的第二实现） | **同一个游戏用 C# 重做一遍**（团结引擎 / Unity 2022.3 LTS 底子），**同样 27 项断言、同样输出格式** |

前两者共用 `agentkit/` 里的 provider 抽象、成本核算、轨迹记录与 JSON Schema 校验。

后两者是**同一个游戏的两个实现** —— 用来证明一件事：**那 27 项断言约束的是游戏设计，不是实现语言**。
`wildwater/` 是 Godot + GDScript，`wildwater-unity/` 是团结引擎 + C#，
**唯一的共同点是同一种纪律：输出必须机器可读。**

## 零依赖跑起来

```bash
# 离线评测（不需要 API key，不需要 pip install）
python code/agent-lab/run.py eval
python code/hr-agent/run.py eval

# 看一份完整的筛查报告与面试报告
python code/hr-agent/run.py eval --show-report
```

Windows 控制台默认编码是 ACP=936，中文会花屏。脚本里已经 `reconfigure(encoding="utf-8")`，
如果仍然乱码，加一个环境变量：

```bash
PYTHONIOENCODING=utf-8 python code/hr-agent/run.py eval
```

## 跑那个游戏（Godot 版）

`wildwater/` 需要 [Godot 4.4.1](https://godotengine.org)（或任何 4.x）：

```bash
# 启动游戏
godot --path code/wildwater

# 无头跑 27 项回归测试（退出码 0 = 全过）
godot --headless --path code/wildwater --script res://tests/sim_test.gd
```

游戏本身不需要任何素材与依赖，**所有图形都是 `_draw()` 程序化绘制**。
导出 Windows 版需要先装导出模板（**目录在 `%APPDATA%\Godot\export_templates\<版本>\`，不在 Local**）：

```bash
godot --headless --path code/wildwater \
      --export-release "Windows Desktop" code/wildwater/build/疯狂水世界.exe
```

## 跑那个游戏（团结引擎 C# 版）

`wildwater-unity/` 需要团结引擎 1.11.x（或 Unity 2022.3 LTS 系）。**不需要任何素材与依赖**，
所有图形都是运行时生成的贴图（多边形用射线法栅格化成 `Texture2D` 再 `GUI.DrawTexture`）。

```bash
# 无头跑 27 项回归测试（退出码 0 = 全过）
"<团结引擎路径>\Editor\Tuanjie.exe" -batchmode -quit -nographics \
  -projectPath code/wildwater-unity \
  -executeMethod Wildwater.EditorTools.WildwaterTests.RunAll -logFile -

# 生成场景 + 导出 Windows 版
"<团结引擎路径>\Editor\Tuanjie.exe" -batchmode -quit -nographics -buildTarget Win64 \
  -projectPath code/wildwater-unity \
  -executeMethod Wildwater.EditorTools.BuildScript.BuildWindows -logFile -
```

> ⚠️ **团结引擎的 batchmode 需要有效许可证**（免费个人版即可，但要先用 Hub 登录并激活）。
> **Godot 没有这个问题** —— 这是两套栈最实际的差别之一。
>
> ⚠️ 仓库**不含导出的二进制**（两版各 97 MB，不适合进 git）；
> `.godot/` / `Library/` / `build/` / `Temp/` 都已 gitignore。

## 跑真实模型

```bash
pip install -r code/requirements.txt
export ANTHROPIC_API_KEY=sk-ant-...        # Windows PowerShell: $env:ANTHROPIC_API_KEY="..."
python code/agent-lab/run.py chat --profile bot
python code/agent-lab/run.py chat --profile superagent
```

`chat` 里的 Super Agent 会问「目标」和「验收标准」，然后自己拆解、执行、验收。

## 跑测试

```bash
cd code
python -m pytest            # pyproject.toml 里已配好 pythonpath
```

当前基线：**agent-lab 21 项 + hr-agent 25 项测试全绿**；
两套离线评测 `pass_rate = 1.0`，hr-agent 的硬门槛判对率、证据可回指率、偏差不变性均为 100%。

**游戏侧**：Godot 与团结引擎**各 27 项无头断言全过**（`TEST_RESULT=PASS`），
断言文案与输出格式**完全相同**，含**同种子两次完整运行的状态逐字段一致**。

---

## ⚠️ 关于「离线评测」的重要边界

这套离线评测用 `ScriptedProvider` 替代模型：**工具是真的在跑、账是真的在算、轨迹是真的在写**，
只有「模型这一步会做什么」是写死的脚本。

所以它能证明：

- 编排逻辑正确（工具分发、错误回喂、闸门触发、停止条件）；
- 账目正确（步数、工具调用、成本的累计与上限）；
- 状态语义正确（`ok` / `error` / `blocked` / `needs_human` 的划分）；
- 结论一致性正确（屏蔽前后得分必须相等、证据必须能回指原文）。

它**不能**证明模型能力够。模型答得好不好，必须用真实 API 跑同一套断言 ——
那一栏指标（答案质量、真实延迟、真实成本）在离线报表里是空的，这是刻意的。

## 目录

```
code/
├── agentkit/              共享内核
│   ├── config.py          配置 + 预算闸门
│   ├── costs.py           定价表与成本核算
│   ├── provider.py        AnthropicProvider（真实） / ScriptedProvider（离线）
│   ├── schema.py          JSON Schema 严格化与校验
│   ├── tracing.py         JSONL 轨迹
│   └── types.py           provider 无关的数据类型
├── agent-lab/
│   ├── agentlab/
│   │   ├── tools.py       工具层：定义即契约
│   │   ├── runtime.py     手写 agentic loop
│   │   ├── profiles/      bot / agent / superagent
│   │   └── evals/         离线评测集
│   └── tests/
├── hr-agent/
│   ├── hragent/
│   │   ├── extract.py     txt / md / docx / pdf 文本抽取
│   │   ├── rules.py       能力图谱 + 敏感字段词典
│   │   ├── jd.py          JD → 能力模型
│   │   ├── matching.py    能力匹配 + 证据回指校验
│   │   ├── screening.py   筛查流水线
│   │   ├── bias.py        敏感字段屏蔽与偏差审计
│   │   ├── interview.py   模拟面试引擎
│   │   ├── report.py      Markdown 报告
│   │   └── evals/         合成夹具与评测
│   └── tests/
├── wildwater/             Godot 4 游戏（AI 驱动引擎自动化的实战 Demo）
│   ├── project.godot      gl_compatibility 渲染器（核显可跑）
│   ├── main.tscn          唯一场景
│   ├── scripts/
│   │   ├── game.gd        回合 / 计分 / 碰撞 / 截图入口
│   │   ├── player.gd      水上摩托：推力 / 水阻 / 潜水状态机
│   │   ├── shark.gd       鲨鱼：巡逻 / 追击 / 绕圈三态 AI
│   │   ├── pearl.gd       拾取物
│   │   ├── world_view.gd  波纹 / 洋流 / 浮游微粒
│   │   └── hud.gd         分数 / 连击 / 氧气 / 计时 / 生命
│   └── tests/
│       └── sim_test.gd    27 项无头断言
├── wildwater-unity/       同一游戏的团结引擎 C# 版
│   ├── Assets/
│   │   ├── Scripts/
│   │   │   ├── GameSim.cs       纯逻辑核心（不依赖 MonoBehaviour / 场景 / 渲染）
│   │   │   ├── ShapeSprites.cs  运行时生成贴图（圆 / 环 / 多边形 / 背景）
│   │   │   ├── WorldRenderer.cs IMGUI 绘制
│   │   │   └── GameBootstrap.cs 入口：相机 / 输入 / 驱动 / 绘制 / HUD
│   │   └── Editor/
│   │       ├── WildwaterTests.cs 27 项无头断言
│   │       └── BuildScript.cs    生成场景 + 出包
│   ├── Packages/manifest.json
│   └── ProjectSettings/ProjectVersion.txt
└── pyproject.toml         pytest 的 pythonpath 配置
```

## 依赖

- **离线模式**：只需要 Python 3.10+（标准库即可跑通全部测试与评测）。
- **真实模式**：`anthropic>=2.7`（`requirements.txt`）。
- `hr-agent` 的 PDF 抽取是自带的尽力实现，**只处理有文本层的 PDF**；
  扫描件会返回 `needs_ocr`，不会静默返回空字符串。
- **游戏侧零依赖**：两个工程都不需要任何美术资源或第三方包。

## 数据声明

`hr-agent` 中的 JD 与简历**全部为合成虚构数据**，不含任何真实个人信息、
不来自任何真实招聘渠道，仅用于跑通流程与回归测试。
