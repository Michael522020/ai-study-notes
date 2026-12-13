# 疯狂水世界 —— 水上摩托生存挑战

> 与 [`21-AI游戏开发与引擎自动化`](../../21-AI游戏开发与引擎自动化/) 主线配套的**可运行 Demo**。
> **这一章的结论不是「我们说能做」，而是「这里有一个做出来的」** —— 全程由 AI 驱动，27 项无头断言全过。

![截图](screenshot.png)

---

## 玩法

一局 60 秒的街机式生存竞技。你驾着水上摩托在洋流密布的水世界里穿行，收集珍珠、躲避鲨鱼、靠潜水甩掉追击。

| 操作 | 作用 |
|---|---|
| `WASD` / 方向键 | 驾驶水上摩托（有水阻，不是瞬移） |
| **按住 `空格`** | **潜水** —— 鲨鱼咬不到你，但氧气持续消耗、速度大减 |
| `R` | 重新开始 |

**三条核心机制**：

1. **洋流** —— 场上有 4 条洋流带，进入后会被推着走。想抢珍珠就得学会借流，也得学会躲流。
2. **鲨鱼** —— 5 条鲨鱼在水下游弋。你**浮在水面**时，340 像素内的鲨鱼会转入追击；**你潜下去它们就咬不到**，只会绕着你转圈封锁。
3. **连击** —— 2.5 秒内连续吃到珍珠，连击 +1（最高 ×8），分数是 `珍珠价值 × 连击`。金色珍珠价值 30，普通 10。

**胜负**：60 秒倒计时结束结算分数；被撞 3 次提前结束。撞到后有 1.6 秒无敌帧。

> **设计说明**：本作是**原创**。市面上叫「疯狂水世界」的同名手游至少 3~4 个（海上末日生存 / 水上乐园经营 / 卡牌竞技），
> 彼此机制并不一致。本作取的是其中最有「水世界」味的一条核心玩法（水上摩托 + 潜水 + 鲨鱼 + 洋流），
> **不是任何一款现有游戏的复刻**。

---

## 怎么跑

### 直接玩

需要 [Godot 4.4.1](https://godotengine.org)（或任何 4.x，渲染器用 `gl_compatibility`，核显可跑）：

```bash
godot --path code/wildwater
```

### 导出成 exe

先装好导出模板（**注意目录在 `Roaming` 不在 `Local`**）：

```bash
# 模板目录：%APPDATA%\Godot\export_templates\<版本>\
godot --headless --path code/wildwater \
      --export-release "Windows Desktop" code/wildwater/build/疯狂水世界.exe
```

> 本仓库**不包含导出的二进制**（97 MB，不适合进 git）。自己导一份即可。

---

## 无头自动化测试

这是这个工程里最值钱的部分 —— **游戏逻辑可以在没有显示器的情况下被完整验证**：

```bash
godot --headless --path code/wildwater --script res://tests/sim_test.gd
```

输出形如：

```
TEST_OK: 初始分数为 0
...
TEST_SUMMARY checks=27 failures=0
TEST_RESULT=PASS
```

退出码 `0` = 全过，`1` = 有失败项。**27 项断言覆盖**：初始状态、驾驶位移、计时器、
潜水的氧气消耗与回升、珍珠拾取与连击、鲨鱼命中与无敌帧、NaN 防护、边界约束、
回合结束、以及**同种子两次完整运行的状态逐字段一致**（确定性）。

### 截图回归

```bash
godot --path code/wildwater -- --screenshot shot.png --shot-delay 90
```

跑 N 帧后自动截图并退出，可以用来做视觉回归或出宣传图。

---

## 目录结构

```
project.godot          工程配置（gl_compatibility 渲染器）
main.tscn              唯一场景：一个挂着 game.gd 的 Node2D
scripts/
  game.gd              主控制器：回合、计分、碰撞、截图入口
  player.gd            水上摩托：推力、水阻、潜水状态机、尾迹
  shark.gd             鲨鱼：巡逻 / 追击 / 绕圈三态 AI
  pearl.gd             珍珠：拾取物
  world_view.gd        背景：波纹带、洋流带、浮游微粒
  hud.gd               HUD：分数 / 连击 / 氧气条 / 计时 / 生命
tests/
  sim_test.gd          无头回归测试（27 项断言）
export_presets.cfg     Windows 导出预设
```

**没有一张图片资源** —— 所有图形都是 `_draw()` 里的程序化绘制，所以整个工程
只有约 950 行代码、零素材依赖，也就不存在「资源丢失」这类问题。

---

## 这个工程是怎么被做出来的

它就是 [`21-AI游戏开发与引擎自动化`](../../21-AI游戏开发与引擎自动化/) 那条「AI 驱动引擎」路线的**第一次完整实践**：

```
写/改 GDScript
    ↓
godot --headless --editor --quit --path .        # 导入 + 编译检查
    ↓  有报错 → 修 → 再来一遍
godot --headless --path . --script tests/sim_test.gd   # 27 项断言
    ↓  失败 → 读 TEST_FAIL 行 → 修 → 再来一遍
godot --path . -- --screenshot shot.png           # 看画面
    ↓  不满意 → 改绘制代码 → 再来一遍
godot --headless --path . --export-release "Windows Desktop" build/疯狂水世界.exe
```

**关键点**：每一步的输出都是**机器可读的文本**（`TEST_OK:` / `TEST_FAIL:` / `SHOT_SAVED=`），
所以「改代码 → 跑 → 看结果 → 再改」这个闭环不需要人盯着。

**实测迭代一轮 ≈ 1.5 分钟。** 完整过程与踩到的七个坑，见
[`21-AI游戏开发与引擎自动化/05-实战：让AI独立做完一个小游戏.md`](../../21-AI游戏开发与引擎自动化/05-实战：让AI独立做完一个小游戏.md)。

---

## 许可

本工程代码可用 MIT 协议使用。Godot Engine 本身为 MIT 协议。
