# 疯狂水世界 —— 团结引擎（C#）版

> 与 [`21-AI游戏开发与引擎自动化`](../../21-AI游戏开发与引擎自动化/) 主线配套的**同款游戏的第二实现**：
> [Godot 版](../wildwater/) 用 GDScript，这里用 C# + 团结引擎（Unity 中国版，底子是 Unity 2022.3 LTS）。
>
> **玩法逐条对齐**（洋流、鲨鱼三态 AI、潜水与氧气、连击、生命与无敌帧、60 秒回合），
> **测试断言逐条移植**（同样 27 项，同样 `TEST_OK:` / `TEST_FAIL:` 输出格式）。

![截图](screenshot.png)

---

## 玩法

一局 60 秒的街机式生存竞技。你驾着水上摩托在洋流密布的水世界里穿行，收集珍珠、躲避鲨鱼、靠潜水甩掉追击。

| 操作 | 作用 |
|---|---|
| `WASD` / 方向键 | 驾驶水上摩托（有水阻，不是瞬移） |
| **按住 `空格`** | **潜水** —— 鲨鱼咬不到你，但氧气持续消耗、速度大减 |
| `R` | 重新开始 |

**三条核心机制**：**洋流**推着你走；**鲨鱼**在 340 px 内追击浮在水面上的你，**你潜下去它只能绕圈封锁**；**连击** 2.5 秒窗口内最高 ×8。金色珍珠价值 30，普通 10。3 条命，被撞后 1.6 秒无敌帧。

---

## 怎么跑

### 无头回归测试（27 项断言）

```bash
"<团结引擎路径>\Editor\Tuanjie.exe" -batchmode -quit -nographics \
  -projectPath <本工程> \
  -executeMethod Wildwater.EditorTools.WildwaterTests.RunAll -logFile -
```

输出与 Godot 版**完全同格式**：

```
TEST_OK: 初始分数为 0
...
TEST_SUMMARY checks=27 failures=0
TEST_RESULT=PASS
```

退出码 `0` = 全过，`1` = 有失败项。

### 生成场景 + 导出 Windows 版

```bash
"<团结引擎路径>\Editor\Tuanjie.exe" -batchmode -quit -nographics \
  -projectPath <本工程> \
  -executeMethod Wildwater.EditorTools.BuildScript.BuildWindows -logFile -
```

场景是**用代码生成再存盘**的（`BuildScript.BuildScene`），仓库里因此只有一个可读的 `.cs`，
而不是一大坨带 `fileID` 引用的 `.unity` YAML。

### 截图回归

```bash
"<可执行文件>" --screenshot shot.png --shot-delay 90
```

跑 N 帧后自动截图并退出。

---

## 目录结构

```
Assets/
  Scripts/
    GameSim.cs         纯逻辑核心（**不依赖 MonoBehaviour / 场景 / 渲染**）
    ShapeSprites.cs    程序化生成贴图（圆形 / 环形 / 多边形 / 背景）
    WorldRenderer.cs   把 GameSim 的状态用 IMGUI 画出来
    GameBootstrap.cs   入口：相机、输入、驱动、绘制、HUD
  Editor/
    WildwaterTests.cs  27 项无头断言（-executeMethod）
    BuildScript.cs     生成场景 + 出包
Packages/manifest.json
ProjectSettings/ProjectVersion.txt
```

**仍然零美术资源** —— 所有图形都是运行时生成的贴图（多边形用射线法栅格化成 `Texture2D`）。

> **为什么不用 GL immediate mode**：它在打包后会因为内置着色器 `Hidden/Internal-Colored`
> 被剔除而**整个静默失效** —— `OnPostRender` 照常触发、零报错、零像素。
> IMGUI 走引擎自己的 UI 管线，**不依赖任何打包期资源**，稳得多。

---

## 与 Godot 版的对照

| 维度 | Godot 版 | 团结引擎（C#）版 |
|---|---|---|
| 脚本语言 | GDScript | C#（.NET Standard 2.1） |
| 渲染 | `_draw()` 内置 | **IMGUI + 运行时生成贴图**（GL immediate mode 在打包后会静默失效） |
| 逻辑与表现耦合度 | 逻辑挂在节点上 | **逻辑抽成纯 C# 类**（`GameSim`），表现只读它 |
| 无头测试入口 | `--script res://tests/sim_test.gd` | `-executeMethod ...RunAll` |
| 测试输出格式 | `TEST_OK:` / `TEST_SUMMARY` | **完全相同** |
| 中文 HUD | `SystemFont` + 字体名 | `Font.CreateDynamicFontFromOSFont` |
| 渲染管线 | `gl_compatibility` | **Built-in + DX11**（核显实测 `Direct3D11`） |
| 确定性随机源 | `RandomNumberGenerator` | `System.Random`（**必须写全名**，否则与 `UnityEngine.Random` 歧义） |
| 迭代一轮耗时 | **~1.5 分钟** | 见笔记第 06 章实测 |

**两个版本共享同一个设计**：逻辑层不知道渲染的存在，所以同一套断言可以原样移植。
这也是「换一个引擎重做同一个东西」时最值得抄的一条。

---

## 许可

本工程代码可用 MIT 协议使用。团结引擎 / Unity Editor 本身遵循 Unity 的许可条款。
