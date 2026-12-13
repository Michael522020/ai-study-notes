# 无头自动化测试：不依赖显示器、不依赖输入，直接驱动游戏逻辑并断言不变量。
# 运行： Godot_v4.4.1-stable_win64_console.exe --headless --path <项目> --script res://tests/sim_test.gd
extends SceneTree

const GameScene = preload("res://main.tscn")
const STEP := 1.0 / 60.0

var checks := 0
var failures: Array = []
var _started := false


func check(cond: bool, label: String) -> void:
	checks += 1
	if cond:
		print("TEST_OK: ", label)
	else:
		failures.append(label)
		print("TEST_FAIL: ", label)


# 用 _process 的第一帧而不是 _initialize()：
# 在 _initialize() 阶段节点还没走完 _ready()，此时 game.player 还是 null。
func _process(_delta: float) -> bool:
	if _started:
		return false
	_started = true
	_run_all_tests()
	return false


func _make_game() -> Node2D:
	var g = GameScene.instantiate()
	root.add_child(g)
	# 只用手动 step 驱动仿真，关掉引擎自己的物理帧，避免双重推进
	g.set_physics_process(false)
	return g


func _run_all_tests() -> void:
	var game = _make_game()
	if game.player == null:
		print("TEST_FAIL: 游戏未初始化（player 为空）")
		print("TEST_SUMMARY checks=1 failures=1")
		print("TEST_RESULT=FAIL")
		quit(1)
		return
	game.player.use_input_override = true

	# ── T1 初始状态 ──────────────────────────────────────────────
	var s0 = game.snapshot()
	check(s0["score"] == 0, "初始分数为 0")
	check(s0["hearts"] == 3, "初始生命为 3")
	check(s0["state"] == "PLAYING", "初始状态为 PLAYING")
	check(s0["alive_pearls"] == 9, "初始有 9 颗珍珠")
	check(s0["shark_modes"].size() == 5, "初始有 5 条鲨鱼")
	check(absf(s0["oxygen"] - 100.0) < 0.001, "初始氧气满格")
	check(absf(s0["time_left"] - 60.0) < 0.001, "初始 60 秒")

	# ── T2 推进 → 玩家移动，计时器走表 ────────────────────────────
	var x0: float = s0["player_x"]
	game.player.input_override = Vector2.RIGHT
	for i in 120:
		game.step(STEP)
	var s1 = game.snapshot()
	check(s1["player_x"] > x0 + 50.0, "按住右方向键 2 秒后向右移动")
	check(s1["time_left"] < 59.0, "计时器随时间递减")
	check(not s1["diving"], "未按空格时不在水下")

	# ── T3 潜水：氧气下降、状态切换 ───────────────────────────────
	var oxy_before: float = s1["oxygen"]
	game.player.dive_override = true
	game.player.input_override = Vector2.ZERO
	for i in 60:
		game.step(STEP)
	var s2 = game.snapshot()
	check(s2["diving"], "按住空格进入潜水中")
	check(s2["oxygen"] < oxy_before - 10.0, "潜水 1 秒氧气明显下降")
	check(s2["oxygen"] >= 0.0, "氧气不会变成负数")

	# ── T4 上浮：氧气回升 ─────────────────────────────────────────
	game.player.dive_override = false
	for i in 60:
		game.step(STEP)
	var s3 = game.snapshot()
	check(not s3["diving"], "松开空格回到水面")
	check(s3["oxygen"] > s2["oxygen"], "上浮后氧气回升")

	# ── T5 吃珍珠：分数上涨、连击建立、珍珠减少 ──────────────────
	var score_before: int = s2["score"]
	var alive_before: int = s2["alive_pearls"]
	var target = game.pearls[0]
	game.player.position = target.position
	game.step(STEP)
	var s4 = game.snapshot()
	check(s4["score"] > score_before, "碰到珍珠后分数上涨")
	check(s4["alive_pearls"] == alive_before - 1, "珍珠被吃掉后场上少一颗")
	check(s4["combo"] == 1, "首次吃珍珠连击为 1")

	# 连续吃第二颗 → 连击应为 2
	var t2 = game.pearls[1]
	game.player.position = t2.position
	game.step(STEP)
	var s5 = game.snapshot()
	check(s5["combo"] == 2, "连击窗口内连续吃珍珠连击升到 2")
	check(s5["score"] > s4["score"], "连击让第二次得分更高")

	# ── T6 被鲨鱼撞到：掉血 ───────────────────────────────────────
	var hearts_before: int = s5["hearts"]
	var shark = game.sharks[0]
	shark.strike = 0.0
	game.player.invuln = 0.0
	game.player.position = shark.position
	game.step(STEP)
	var s6 = game.snapshot()
	check(s6["hearts"] == hearts_before - 1, "被鲨鱼撞到后掉一条命")

	# ── T7 无敌帧：换一条鲨鱼（它的冷却已好）也打不掉血 ─────────────
	# 注意：这里**不能**把 player.invuln 清零，否则测的就不是无敌帧了
	var hearts2: int = s6["hearts"]
	var shark2 = game.sharks[1]
	shark2.strike = 0.0
	game.player.position = shark2.position
	game.step(STEP)
	var s7 = game.snapshot()
	check(s7["hearts"] == hearts2, "无敌帧内即使换一条鲨鱼也不会重复掉血")

	# ── T8 位置不产生 NaN ─────────────────────────────────────────
	var finite := true
	for i in 240:
		game.player.input_override = Vector2(0.6, -0.4)
		game.step(STEP)
		var sp = game.snapshot()
		if not is_finite(sp["player_x"]) or not is_finite(sp["player_y"]):
			finite = false
			break
	check(finite, "长时间运行后位置不会出现 NaN")
	check(game.player.position.x >= 0.0 and game.player.position.x <= 1920.0, "玩家被限制在世界范围内")

	# ── T9 回合结束（先重开一轮，保证是干净的 PLAYING 状态） ────────
	game.start_round()
	game.set_physics_process(false)
	game.time_left = 0.02
	game.step(STEP)
	game.step(STEP)
	var s9 = game.snapshot()
	check(s9["state"] == "GAME_OVER", "计时归零后进入 GAME_OVER")
	check(absf(s9["time_left"]) < 0.0001, "结束后计时停在 0")

	# ── T10 确定性：同种子跑两遍，末态逐字段一致 ──────────────────
	var run_a = _scripted_run()
	var run_b = _scripted_run()
	check(run_a == run_b, "相同种子的两次完整运行结果完全一致")

	print("TEST_SUMMARY checks=%d failures=%d" % [checks, failures.size()])
	if failures.size() == 0:
		print("TEST_RESULT=PASS")
		quit(0)
	else:
		for f in failures:
			print("TEST_FAILED_ITEM: ", f)
		print("TEST_RESULT=FAIL")
		quit(1)


# 一段固定的输入脚本，返回结束时的状态快照（用于确定性比对）
func _scripted_run() -> Dictionary:
	var game = _make_game()
	game.player.use_input_override = true
	game.round_seed = 777

	var script := [
		[Vector2.RIGHT, false], [Vector2.DOWN, false], [Vector2.LEFT, false],
		[Vector2.UP, false], [Vector2.RIGHT, true], [Vector2.ZERO, false],
	]
	for phase in script:
		var dir: Vector2 = phase[0]
		var dive: bool = phase[1]
		game.player.input_override = dir
		game.player.dive_override = dive
		for i in 40:
			game.step(STEP)
	var snap = game.snapshot()
	# 取整化，避免浮点尾差影响比对
	snap["player_x"] = snappedf(snap["player_x"], 0.001)
	snap["player_y"] = snappedf(snap["player_y"], 0.001)
	snap["oxygen"] = snappedf(snap["oxygen"], 0.001)
	snap["time_left"] = snappedf(snap["time_left"], 0.001)
	game.queue_free()
	return snap
