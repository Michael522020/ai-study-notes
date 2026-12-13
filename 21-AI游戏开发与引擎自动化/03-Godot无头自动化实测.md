# 03 · Godot 无头自动化实测

> **核心问题**：没有显示器、或者不想盯着编辑器的时候，怎么让引擎跑起来并把结果告诉 AI？
>
> **本机实测日期：2026-12-13。** Godot **4.4.1-stable**（官方 Windows x64 构建），机器见 [01 章](./01-本机游戏开发环境实测.md)。

---

## 0. 为什么从 Godot 做起

不是因为 Godot 比 Unity 好，是因为**它在本机这个网络环境下能立刻跑通**——而「能立刻跑通」是验证「AI 驱动引擎」这件事的前提条件。

三条理由：

1. **零门槛安装**：69 MB 的 zip，解压即用，不装注册表组件、不装 VS 集成、不需要账号。
2. **项目即文本**：`.tscn` / `.tres` / `.gd` 全是明文，模型可以直接读写，不需要编辑器在线。
3. **官方无头模式**：`--headless` 是从 3.x 就有的成熟能力，有明确的 CI 惯例。

---

## 1. 下载与安装（本机实测）

GitHub Release 在本机**下不动**（见 [01 章 §4.2](./01-本机游戏开发环境实测.md#42-通不了的)），必须走官方对象存储镜像：

```bash
# 注意：downloads.godotengine.org 会 307 到 godot-releases.nbg1.your-objectstorage.com
curl -sL -o Godot.zip \
  "https://downloads.godotengine.org/?version=4.4.1&flavor=stable&slug=win64.exe.zip&platform=windows.64"

unzip -q Godot.zip
ls
# Godot_v4.4.1-stable_win64.exe            ← 图形版
# Godot_v4.4.1-stable_win64_console.exe   ← 控制台版，stdout 会走终端
```

> **⚠️ 一定要用 `_console.exe` 那份。** 非控制台版是 GUI 子系统程序，`print()` 的输出**不会出现在你的终端里**。做自动化时这一点能让人debug 一整天。
>
> 顺带一提，最新的稳定版不是 4.4.1——截至 2026-12-13，`4.4.1 / 4.5.2 / 4.6.x / 4.7.2` 都在下载页的历史版本里，选哪个看你要不要新特性。

---

## 2. 三种无头运行形态

| 形态 | 命令 | 用途 |
|---|---|---|
| **A. 跑主场景** | `--headless --path <项目>` | 跑完整游戏循环，适合集成测试 |
| **B. 跑脚本** | `--headless --path <项目> --script res://x.gd` | 脚本 `extends SceneTree`，**没有场景、没有窗口**，最适合工具化 |
| **C. 导入** | `--headless --editor --quit --path <项目>` | 只做资源导入与脚本编译，**CI 的第一步** |

安全网：`--quit-after N`（跑 N 帧后强制退出）。**任何自动化跑引擎都建议默认带上**，否则脚本里一个 bug 就能让 CI 挂到超时。

---

## 3. 实测：一个能被 AI 驱动的物理回归测试

### 3.1 项目结构

```
<项目目录>/
  project.godot
  main.tscn
  main.gd
```

`project.godot`（**渲染器指定为 Compatibility，见 §5.1**）：

```ini
config_version=5

[application]

config/name="ClaudeDriveProof"
run/main_scene="res://main.tscn"
config/features=PackedStringArray("4.4", "GL Compatibility")

[rendering]

renderer/rendering_method="gl_compatibility"
renderer/rendering_method.mobile="gl_compatibility"
```

`main.gd` —— **注意每一条注释都是 `#` 开头**（见 §6 坑 1）：

```gdscript
# Claude-driven Godot proof: run the real physics engine headless, deterministically.
extends Node2D

const FRAMES := 300


func _ready() -> void:
	print("PROOF_INIT_GODOT=", Engine.get_version_info().string)
	print("PROOF_RENDERER=", ProjectSettings.get_setting("rendering/renderer/rendering_method"))

	# Floor + ceiling as static bodies so the ball actually bounces.
	_add_wall(Vector2(320, 0), Vector2(640, 24))
	_add_wall(Vector2(320, 576), Vector2(640, 24))

	var mat := PhysicsMaterial.new()
	mat.bounce = 0.9
	mat.friction = 0.2

	var ball := RigidBody2D.new()
	ball.position = Vector2(320, 100)
	ball.mass = 1.0
	ball.physics_material_override = mat
	add_child(ball)
	var ball_shape := CollisionShape2D.new()
	var circle := CircleShape2D.new()
	circle.radius = 16.0
	ball_shape.shape = circle
	ball.add_child(ball_shape)

	# A static obstacle in the middle for the ball to collide with.
	_add_wall(Vector2(320, 288), Vector2(120, 24))

	var frames_run := 0
	var bounces := 0
	var max_speed := 0.0
	var prev_vy := ball.linear_velocity.y

	for i in FRAMES:
		await get_tree().physics_frame
		frames_run += 1
		var v := ball.linear_velocity
		max_speed = maxf(max_speed, v.length())
		if signf(prev_vy) != signf(v.y) and absf(v.y) > 1.0:
			bounces += 1
		prev_vy = v.y

	print("PROOF_FRAMES=%d" % frames_run)
	print("PROOF_BOUNCES=%d" % bounces)
	print("PROOF_MAX_SPEED=%.4f" % max_speed)
	print("PROOF_FINAL_POS=%.4f,%.4f" % [ball.position.x, ball.position.y])
	print("PROOF_GRAVITY_APPLIED=%s" % ("YES" if ball.position.y > 100.0 else "NO"))
	print("PROOF_COLLISION_HANDLED=%s" % ("YES" if bounces > 0 else "NO"))
	get_tree().quit(0)


func _add_wall(pos: Vector2, size: Vector2) -> void:
	var wall := StaticBody2D.new()
	wall.position = pos
	add_child(wall)
	var cs := CollisionShape2D.new()
	var rect := RectangleShape2D.new()
	rect.size = size
	cs.shape = rect
	wall.add_child(cs)
```

`main.tscn`：

```
[gd_scene load_steps=2 format=3]

[ext_resource type="Script" path="res://main.gd" id="1_main"]

[node name="Main" type="Node2D"]
script = ExtResource("1_main")
```

### 3.2 实测输出

```bash
$ Godot_v4.4.1-stable_win64_console.exe --headless --path "<项目目录>"
Godot Engine v4.4.1.stable.official.49a5bc7b6 - https://godotengine.org

PROOF_INIT_GODOT=4.4.1-stable (official)
PROOF_RENDERER=gl_compatibility
PROOF_FRAMES=300
PROOF_BOUNCES=13
PROOF_MAX_SPEED=555.7625
PROOF_FINAL_POS=320.0000,219.8922
PROOF_GRAVITY_APPLIED=YES
PROOF_COLLISION_HANDLED=YES
$ echo $?
0
```

**这不是模拟，是真的物理引擎**：300 个 `physics_frame`、13 次碰撞反弹、速度峰值 555.76、最终坐标 320.0000 / 219.8922。

### 3.3 确定性验证（这才是能给 AI 用的关键）

连跑两次，逐行比对：

```bash
for i in 1 2; do
  Godot_v4.4.1-stable_win64_console.exe --headless --path <项目> 2>&1 | grep "^PROOF_" > run$i.txt
done
diff run1.txt run2.txt    # → 无差异
```

实测结果：**两次输出完全一致**（`IDENTICAL`）。

> **为什么确定性这么重要**：AI 驱动的闭环是「改代码 → 跑 → 看结果 → 再改」。**如果结果有随机性，AI 每次拿到的反馈都不一样，就学不到东西**，也无法用「上一次是 13 次弹跳，这次变成 12 次」来做回归判断。
>
> Godot 的物理步进是确定性的（固定时间步），所以这个闭环天然成立。**这是选 Godot 做 AI 驱动的一个实打实的理由。**

### 3.4 无头导入（CI 第一步）

```bash
$ Godot_v4.4.1-stable_win64_console.exe --headless --editor --quit --path <项目>
Godot Engine v4.4.1.stable.official.49a5bc7b6

first_scan_filesystem: begin: 项目初始化 steps: 5
	first_scan_filesystem: step 0: 正在扫描文件结构……
	first_scan_filesystem: step 1: 正在加载全局类名……
	...
	first_scan_filesystem: step 5: 正在启动文件扫描……
first_scan_filesystem: end
update_scripts_classes: begin: 正在注册全局类…… steps: 2
update_script_paths_documentation: begin: 正在更新脚本文档 steps: 2
	update_script_paths_documentation: step 0: main.gd
```

**这一步会在导入阶段报出所有脚本的解析错误**——是 CI 里最便宜的「编译检查」。

### 3.5 真实 GPU 路径：Forward+ / Vulkan 实跑

无头模式用的是 **dummy 渲染驱动**，所以 `--rendering-driver vulkan` 在 `--headless` 下**不生效**。要验证真实 GPU 路径，必须开窗口跑一次：

```bash
$ Godot_v4.4.1-stable_win64_console.exe --path <项目> --rendering-driver vulkan --quit-after 120
Godot Engine v4.4.1.stable.official.49a5bc7b6

Vulkan 1.3.250 - Forward+ - Using Device #0: Intel - Intel(R) Iris(R) Xe Graphics

PROOF_FWD_INIT_GODOT=4.4.1-stable (official)
PROOF_FWD_ADAPTER=Intel(R) Iris(R) Xe Graphics
PROOF_FWD_DRIVER=vulkan
PROOF_FWD_API=forward_plus
PROOF_FWD_PROJECT_METHOD=forward_plus
```

**Godot 4 最高画质渲染器（Forward+）在本机的 Intel 核显上实跑成功**，用的是 Vulkan 1.3.250。

---

## 4. 把引擎变成 AI 的工具

### 4.1 最小闭环

```
模型写/改 .gd
   ↓
godot --headless --editor --quit --path <项目>     # 编译检查
   ↓  解析错误 → 模型修 → 再来一遍
godot --headless --path <项目>                     # 跑，stdout 拿断言
   ↓  PROOF_* 不符合预期 → 模型改 → 再来一遍
git diff  → 人工审查 → 合并
```

**关键设计**：把结果**打印成 `KEY=value` 形式**（`PROOF_BOUNCES=13`），而不是人话句子。这样 CI 能直接 `grep`/`diff`，模型也能直接读到结构化事实。

### 4.2 建议的输出规范

| 规范 | 例子 | 为什么 |
|---|---|---|
| **前缀分组** | `PROOF_` / `TEST_` / `BENCH_` | 一条 `grep "^PROOF_"` 就能捞出全部断言 |
| **键值而非散文** | `PROOF_BOUNCES=13` | 模型解析成本最低，CI 能 diff |
| **布尔用 YES/NO** | `PROOF_GRAVITY_APPLIED=YES` | 比 `true` 更不容易被 LLM 误读成字符串 |
| **浮点定精度** | `PROOF_MAX_SPEED=555.7625` | 定点小数才能做逐字节 diff |
| **结尾显式退出** | `get_tree().quit(0)` / `quit(0)` | 不要依赖引擎自然退出 |

### 4.3 CI 模式

```bash
set -euo pipefail

# 1) 导入 + 编译检查
godot --headless --editor --quit --path "$PROJECT" 2>&1 | tee import.log
grep -q "SCRIPT ERROR" import.log && { echo "编译失败"; exit 1; }

# 2) 跑测试，输出留档
godot --headless --path "$PROJECT" --quit-after 600 2>&1 | tee run.log
grep "^PROOF_" run.log > proof.txt

# 3) 与基线比对
diff -u baseline.txt proof.txt    # 有差异 → 行为变了，需要人看
```

> **⚠️ 第 1 步的 `grep "SCRIPT ERROR"` 是必须的**：Godot 的导入阶段报了脚本错误，**运行阶段不一定跟着失败**（见 §6 坑 5）。只看运行阶段的退出码会漏掉一半问题。

---

## 5. 渲染器的选择

### 5.1 三条路径与本机状态

| 渲染器 | 图形后端 | 本机 | 代价 |
|---|---|---|---|
| **Forward+**（默认） | Vulkan 1.0+ | ✅ **实测跑通** | 画质最好；老机器上启动慢、显存吃紧 |
| **Mobile** | Vulkan 1.0+ | ✅ | 折中 |
| **Compatibility** | OpenGL 3.3 / D3D11 | ✅ | **功能最少**（无光追、无 SDFGI、体积雾受限），但兼容性最好 |

Godot 官方文档明确：**Compatibility 渲染器只需要 OpenGL 3.3**，Intel HD 2500（Ivy Bridge）这种老核显都能跑。**这意味着「Godot 装不上 / 开不了」这类问题，绝大多数是驱动与后端选择问题，不是硬件问题。**

### 5.2 为什么本项目选 Compatibility

不是因为它更好，而是**因为要的是无头物理，渲染路径根本不重要**。选最低依赖的渲染器，可以保证 CI 上不因为图形驱动问题随机失败。

> **工程结论**：**CI 与自动化固定用 Compatibility（或干脆 `--headless`），只在需要看画面时切 Forward+。** 渲染后端是自动化 flaky 的头号来源。

### 5.3 无头 vs 有头的选择

| 需求 | 形态 |
|---|---|
| 物理 / 逻辑 / 数值回归 | `--headless` |
| 资源导入、脚本编译检查 | `--headless --editor --quit` |
| **截图、视觉回归、GPU 冒烟** | **必须开窗口**（`--quit-after N` 兜底） |

---

## 6. 六个实测踩坑

> 这六条全部是本次实跑踩到的，不是从文档抄的。**其中坑 5 最恶心。**

### 坑 1：GDScript 的注释是 `#`，不是 `;`

```gdscript
; 这行注释会导致：Parse Error: Unexpected ";" in class body.
```

`;` 在 GDScript 里是**语句分隔符**，不是注释。报错信息是 `Unexpected ";" in class body`，报在**第 1 行**——因为它把整行当语句解析了。

### 坑 2：Godot 4 的 `PhysicsServer2D` 不是带静态方法的类

```gdscript
PhysicsServer2D.space_get_active()   # ❌ Godot 3 写法
PhysicsServer2D.shape_create()       # ❌
PhysicsServer2D.space_step(space, dt) # ❌
```

Godot 4 里 `PhysicsServer2D` 暴露成 `GDScriptNativeClass`，**这几个静态方法不存在**。报错形态：

```
SCRIPT ERROR: Parse Error: Static function "space_get_active()" not found in base "GDScriptNativeClass".
```

> 需要直接操作物理服务端时，用 `get_world_2d().direct_space_state` 或干脆用高层 API（`RigidBody2D` 等），别去碰服务端 RID。

### 坑 3：`collision_shape` 不是属性，是子节点

```gdscript
wall.collision_shape = _box_shape(size)   # ❌ Invalid assignment of property
```

`CollisionShape2D` 是一个**节点**，必须 `add_child`：

```gdscript
wall.add_child(cs)   # ✅
```

### 坑 4：反弹系数不在刚体上，在物理材质上

```gdscript
ball.bounce = 0.9   # ❌ Invalid assignment of property 'bounce'
```

正确写法：

```gdscript
var mat := PhysicsMaterial.new()
mat.bounce = 0.9
mat.friction = 0.2
ball.physics_material_override = mat   # ✅
```

### 坑 5：脚本解析失败 → 场景照常加载 → **进程永远挂着，一行输出都没有**

这是最坑的一条。复现过程：

1. `main.gd` 里有解析错误
2. 跑 `godot --headless --path <项目>` → **场景能加载（引擎侧没问题），但脚本没挂上去**
3. 进程**不退出、不打印任何东西**，看起来像「引擎卡住了」

我在这里卡掉了整整一轮排查。

**唯一可靠的诊断手段**：跑一次导入步骤，它会把错误打在导入日志里：

```bash
godot --headless --editor --quit --path <项目>
# SCRIPT ERROR: Parse Error: ... at: GDScript::reload (res://main.gd:1)
```

> **工程结论**：**无头跑引擎之前，先跑一次 `--headless --editor --quit`。** 这是最便宜的「编译检查」，能把这类静默失败变成显式报错。

### 坑 6：无头模式下 `--rendering-driver` 不生效

```bash
godot --headless --rendering-driver vulkan --path <项目>
# → 输出仍然是 PROOF_RENDERER=gl_compatibility
```

无头模式用 **dummy 渲染驱动**，命令行传的渲染驱动参数被忽略。想验证真实 GPU 路径，**必须开窗口跑**（见 §3.5）。

---

## 7. Godot 的 MCP 选项（需要「精细操纵编辑器」时）

Godot **没有官方 MCP**——下面全部是社区项目，需要自己评估与维护。

| 项目 | 星数 | 架构 | 特点 |
|---|---|---|---|
| [`Coding-Solo/godot-mcp`](https://github.com/Coding-Solo/godot-mcp) | 7,032 | **CLI / headless** | 启停编辑器、跑项目、抓 debug 输出、建场景、导出 MeshLibrary、UID 管理。Godot 4.4+，Node 18+ |
| `elfensky/godot-mcp` | — | 编辑器插件 + MCP | 61 个工具 / 11 类；只读 `godot://` 资源；可视化叠加层 |
| `alexmeckes/godot-mcp` | — | 编辑器 + 运行时 | 99 个工具 / 13 类；内置 Godot API 文档；配套 `godot-claude-skills` |
| `godot-mcp-runtime` | — | 运行时 UDP 桥（9900 端口） | 截图、输入模拟、UI 发现、**实时执行 GDScript**——「Godot 的 Playwright MCP」 |

安装形态（Claude Code 读的是**启动目录下的 `.mcp.json`**，所以要在游戏项目根目录放）：

```bash
claude mcp add godot -e GODOT_PATH=<Godot 可执行文件路径> -- npx -y @coding-solo/godot-mcp@0.1.1
```

> **注意**：Claude Code 从**你启动它的那个目录**读 `.mcp.json`。**不是 MCP 仓库的目录。** 这个细节经常让人白折腾。
>
> 另外，**务必钉版本号**（`@0.1.1` 而不是 `@latest`）——社区包自动更新意味着你不知道哪天代码就变了。

### 7.1 CLI 型 vs 编辑器插件型，怎么选

| | CLI / headless 型 | 编辑器插件型 |
|---|---|---|
| 能做的 | 跑项目、读输出、建场景（落盘） | 实时场景树、调试器、断点、截图、profiler |
| 推理难度 | **低** | 高 |
| 风险 | 低（改的是磁盘上的文件，可 diff） | **高**（可能改到你没让它改的东西） |

> **建议**：**先用 CLI 型**。当你确认需要「在打开的编辑器里实时看效果」时，再上插件型。

---

## 8. 工程结论

1. **Godot 是本机验证「AI 驱动引擎」的最快路径**：69 MB 下载、零账号、装完 3 分钟就能跑通完整闭环。
2. **无头模式 + `KEY=value` 输出 + 逐字节 diff = 可用的 AI 回归测试基线**。本机实测两次运行结果完全一致。
3. **每次跑之前先 `--headless --editor --quit`**。这是把静默失败变成显式报错的最低成本手段。
4. **用 `_console.exe` 版本**，否则看不到 `print()`。
5. **CI 固定 Compatibility 渲染器 + `--quit-after` 兜底**，图形后端留在开发时切。
6. **六个坑里有五个是 API 迁移遗留**（Godot 3 → 4），一个是注释符号。**AI 写 GDScript 也会踩同样的坑**——这恰恰说明为什么「跑一遍、看输出」这一环不能省。

---

## 🔗 相关

- [01 · 本机游戏开发环境实测](./01-本机游戏开发环境实测.md)
- [02 · Unity / 团结引擎接入 Claude 的四条路径](./02-Unity与团结引擎接入Claude的四条路径.md)
- [04 · 引擎选型对照与落地路线](./04-引擎选型对照与落地路线.md)
- [20 · AI 平台工程与本地基础设施 · 02 可观测性栈](../20-AI平台工程与本地基础设施/02-可观测性栈的落地与选型.md)（把引擎当服务观测：进程、端口、退出码）
