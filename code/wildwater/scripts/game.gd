# 疯狂水世界 —— 主控制器
extends Node2D

const WORLD := Rect2(0, 0, 1920, 1080)
const ROUND_SECONDS := 60.0
const PEARL_COUNT := 9
const SHARK_COUNT := 5
const COMBO_WINDOW := 2.5
const COMBO_MAX := 8

const PlayerScript = preload("res://scripts/player.gd")
const SharkScript = preload("res://scripts/shark.gd")
const PearlScript = preload("res://scripts/pearl.gd")
const WorldViewScript = preload("res://scripts/world_view.gd")
const HudScript = preload("res://scripts/hud.gd")

var rng := RandomNumberGenerator.new()
var round_seed := 20261213

var player: Node2D = null
var sharks: Array = []
var pearls: Array = []
var currents: Array = []
var world_view: Node2D = null
var hud: Node2D = null
var camera: Camera2D = null

var score := 0
var combo := 1
var combo_timer := 0.0
var time_left := ROUND_SECONDS
var hearts := 3
var state := "PLAYING"
var elapsed := 0.0

# 截图支持：godot --path <项目> -- --screenshot <输出路径> [--shot-delay <帧数>]
var _shot_path := ""
var _shot_delay := 45
var _shot_frames := -1


func _ready() -> void:
	_build_world()
	start_round()
	_parse_screenshot_args()


func _parse_screenshot_args() -> void:
	var args := OS.get_cmdline_user_args()
	for i in args.size():
		if args[i] == "--screenshot" and i + 1 < args.size():
			_shot_path = args[i + 1]
		elif args[i] == "--shot-delay" and i + 1 < args.size():
			_shot_delay = int(args[i + 1])
	if _shot_path != "":
		_shot_frames = _shot_delay


func _process(_delta: float) -> void:
	if _shot_frames < 0:
		return
	if _shot_frames > 0:
		_shot_frames -= 1
		return
	_shot_frames = -1
	_take_screenshot()


func _take_screenshot() -> void:
	var img := get_viewport().get_texture().get_image()
	var err := img.save_png(_shot_path)
	print("SHOT_SAVED=", _shot_path, " err=", err)
	get_tree().quit()


func _build_world() -> void:
	world_view = WorldViewScript.new()
	world_view.world_rect = WORLD
	add_child(world_view)

	currents = [
		{"rect": Rect2(120, 180, 640, 150), "dir": Vector2.RIGHT, "strength": 150.0},
		{"rect": Rect2(1160, 250, 640, 170), "dir": Vector2.LEFT, "strength": 165.0},
		{"rect": Rect2(600, 640, 760, 150), "dir": Vector2.DOWN, "strength": 140.0},
		{"rect": Rect2(300, 330, 520, 140), "dir": Vector2.UP, "strength": 120.0},
	]
	world_view.currents = currents

	player = PlayerScript.new()
	add_child(player)

	for i in SHARK_COUNT:
		var s = SharkScript.new()
		add_child(s)
		sharks.append(s)

	for i in PEARL_COUNT:
		var p = PearlScript.new()
		add_child(p)
		pearls.append(p)

	camera = Camera2D.new()
	camera.enabled = true
	camera.position_smoothing_enabled = true
	camera.position_smoothing_speed = 6.0
	camera.limit_left = 0
	camera.limit_top = 0
	camera.limit_right = int(WORLD.size.x)
	camera.limit_bottom = int(WORLD.size.y)
	add_child(camera)

	var layer := CanvasLayer.new()
	add_child(layer)
	hud = HudScript.new()
	layer.add_child(hud)


func start_round() -> void:
	rng.seed = round_seed
	score = 0
	combo = 1
	combo_timer = 0.0
	time_left = ROUND_SECONDS
	hearts = 3
	state = "PLAYING"
	elapsed = 0.0

	player.reset(Vector2(WORLD.size.x * 0.5, WORLD.size.y * 0.5))
	player.use_input_override = false
	player.dive_override = false

	for s in sharks:
		s.setup(_random_point(), WORLD, rng)
	for p in pearls:
		_spawn_pearl(p)

	if camera:
		camera.global_position = player.position


func _random_point() -> Vector2:
	return Vector2(
		rng.randf_range(80.0, WORLD.size.x - 80.0),
		rng.randf_range(80.0, WORLD.size.y - 80.0))


func _spawn_pearl(p: Node2D) -> void:
	var golden := rng.randf() < 0.22
	p.setup(_random_point(), 30 if golden else 10, rng)
	p.visible = true
	p.alive = true


func _physics_process(delta: float) -> void:
	step(delta)


func step(delta: float) -> void:
	if state == "GAME_OVER":
		if Input.is_key_pressed(KEY_R):
			start_round()
		return

	elapsed += delta
	time_left -= delta
	if time_left <= 0.0:
		time_left = 0.0
		_end_round()
		return

	# 连击窗口
	if combo > 1:
		combo_timer -= delta
		if combo_timer <= 0.0:
			combo = 1

	player.step(delta, currents)
	player.position.x = clampf(player.position.x, 24.0, WORLD.size.x - 24.0)
	player.position.y = clampf(player.position.y, 24.0, WORLD.size.y - 24.0)

	var diving: bool = player.is_diving()
	for s in sharks:
		s.step(delta, player.position, diving)
		if s.try_hit(player.position):
			if player.take_hit(s.position):
				hearts -= 1
				combo = 1
				combo_timer = 0.0
				if hearts <= 0:
					player.alive = false
					_end_round()

	for p in pearls:
		if p.alive:
			p.step(delta)
			if p.position.distance_to(player.position) < 24.0:
				_collect(p)
		else:
			p.respawn -= delta
			if p.respawn <= 0.0:
				_spawn_pearl(p)

	if camera:
		camera.global_position = player.position

	_sync_hud()


func _collect(p: Node2D) -> void:
	if combo_timer > 0.0:
		combo = mini(combo + 1, COMBO_MAX)
	else:
		combo = 1
	combo_timer = COMBO_WINDOW
	score += int(p.value) * combo
	p.collect()


func _end_round() -> void:
	state = "GAME_OVER"
	_sync_hud()


func _sync_hud() -> void:
	if hud == null:
		return
	hud.score = score
	hud.combo = combo
	hud.oxygen = player.oxygen
	hud.time_left = time_left
	hud.hearts = hearts
	hud.state = state
	hud.diving = player.is_diving()
	hud.queue_redraw()
	if world_view:
		world_view.time = elapsed
		world_view.queue_redraw()


# ── 无头测试用的探针接口 ────────────────────────────────────────────────
func snapshot() -> Dictionary:
	return {
		"score": score,
		"combo": combo,
		"hearts": hearts,
		"time_left": time_left,
		"state": state,
		"oxygen": player.oxygen,
		"player_x": player.position.x,
		"player_y": player.position.y,
		"diving": player.is_diving(),
		"alive_pearls": _count_alive_pearls(),
		"shark_modes": _shark_modes(),
	}


func _count_alive_pearls() -> int:
	var n := 0
	for p in pearls:
		if p.alive:
			n += 1
	return n


func _shark_modes() -> Array:
	var m := []
	for s in sharks:
		m.append(s.mode)
	return m
