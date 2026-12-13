# 水上摩托：水面疾驰 / 潜水躲避鲨鱼
extends Node2D

enum State { SURFACE, DIVE }

const THRUST := 1150.0
const MAX_SPEED_SURFACE := 430.0
const MAX_SPEED_DIVE := 215.0
const DRAG_SURFACE := 0.90
const DRAG_DIVE := 0.84
const RADIUS := 15.0
const TURN_RATE := 7.5

const OXYGEN_MAX := 100.0
const OXYGEN_DRAIN := 17.0
const OXYGEN_REFILL := 30.0
const DIVE_HOLD := 0.18

var velocity := Vector2.ZERO
var state: int = State.SURFACE
var oxygen := OXYGEN_MAX
var facing := 0.0
var alive := true
var invuln := 0.0
var hurt_flash := 0.0
var wake: Array = []

# 测试用：置 true 后由外部注入输入，保证 headless 仿真确定性
var input_override := Vector2.ZERO
var use_input_override := false
var dive_override := false


func reset(at: Vector2) -> void:
	position = at
	velocity = Vector2.ZERO
	state = State.SURFACE
	oxygen = OXYGEN_MAX
	facing = 0.0
	alive = true
	invuln = 0.0
	hurt_flash = 0.0
	wake.clear()


func is_diving() -> bool:
	return state == State.DIVE


func read_input() -> Vector2:
	if use_input_override:
		return input_override.limit_length(1.0)
	var v := Vector2.ZERO
	if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT):
		v.x -= 1.0
	if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT):
		v.x += 1.0
	if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP):
		v.y -= 1.0
	if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN):
		v.y += 1.0
	return v.limit_length(1.0)


func step(delta: float, currents: Array) -> void:
	if not alive:
		return

	invuln = maxf(0.0, invuln - delta)
	hurt_flash = maxf(0.0, hurt_flash - delta)

	var input := read_input()

	# 潜水切换：按住空格下沉，松开上浮；氧气耗尽强制上浮
	var want_dive := Input.is_key_pressed(KEY_SPACE)
	if use_input_override:
		want_dive = dive_override
	if want_dive and oxygen > 0.0:
		state = State.DIVE
		oxygen = maxf(0.0, oxygen - OXYGEN_DRAIN * delta)
	else:
		state = State.SURFACE
		oxygen = minf(OXYGEN_MAX, oxygen + OXYGEN_REFILL * delta)

	var top_speed := MAX_SPEED_SURFACE if state == State.SURFACE else MAX_SPEED_DIVE
	var drag := DRAG_SURFACE if state == State.SURFACE else DRAG_DIVE

	# 推力
	if input.length_squared() > 0.001:
		velocity += input.normalized() * THRUST * delta

	# 洋流推力
	for c in currents:
		var rect: Rect2 = c["rect"]
		if rect.has_point(position):
			var dir: Vector2 = c["dir"]
			velocity += dir * float(c["strength"]) * delta

	# 水阻
	velocity *= pow(drag, delta * 60.0)
	velocity = velocity.limit_length(top_speed)
	position += velocity * delta

	if velocity.length_squared() > 100.0:
		facing = lerp_angle(facing, velocity.angle(), TURN_RATE * delta)

	# 尾迹
	wake.push_front({"pos": position, "life": 1.0})
	for w in wake:
		w["life"] -= delta * 1.4
	while wake.size() > 0 and wake[0]["life"] <= 0.0:
		wake.pop_back()


func take_hit(from: Vector2) -> bool:
	if invuln > 0.0 or not alive:
		return false
	invuln = 1.6
	hurt_flash = 0.45
	var push := (position - from).normalized()
	if push.length_squared() < 0.001:
		push = Vector2.RIGHT
	velocity += push * 260.0
	return true


func _draw() -> void:
	# 尾迹（水花）
	for w in wake:
		var life: float = w["life"]
		if life <= 0.0:
			continue
		var p: Vector2 = w["pos"]
		draw_circle(p, 5.0 + 13.0 * (1.0 - life), Color(0.78, 0.94, 1.0, 0.22 * life))

	draw_set_transform(Vector2.ZERO, facing, Vector2.ONE)

	if hurt_flash > 0.0:
		draw_circle(Vector2.ZERO, RADIUS + 8.0, Color(1.0, 0.3, 0.3, 0.35 * hurt_flash))

	# 尾流喷溅
	draw_colored_polygon(PackedVector2Array([
		Vector2(-16, -6), Vector2(-30, -14), Vector2(-24, 0), Vector2(-30, 14), Vector2(-16, 6),
	]), Color(0.75, 0.93, 1.0, 0.40))

	# 船体
	var hull := PackedVector2Array([
		Vector2(27, 0), Vector2(8, -12), Vector2(-12, -10),
		Vector2(-21, 0), Vector2(-12, 10), Vector2(8, 12),
	])
	draw_colored_polygon(hull, Color(0.96, 0.44, 0.10))
	draw_polyline(PackedVector2Array([
		Vector2(27, 0), Vector2(8, -12), Vector2(-12, -10),
		Vector2(-21, 0), Vector2(-12, 10), Vector2(8, 12), Vector2(27, 0),
	]), Color(1.0, 0.80, 0.38), 2.2)

	# 座舱
	draw_colored_polygon(PackedVector2Array([
		Vector2(6, 0), Vector2(-4, -7), Vector2(-13, 0), Vector2(-4, 7),
	]), Color(0.14, 0.18, 0.26))

	# 骑手
	draw_circle(Vector2(-4, 0), 8.0, Color(0.16, 0.21, 0.31))
	draw_circle(Vector2(-4, -7), 5.0, Color(0.92, 0.84, 0.72))
	draw_circle(Vector2(-4, -7), 5.0, Color(0.95, 0.35, 0.25, 0.35))

	# 潜水时加一圈气泡
	if state == State.DIVE:
		draw_arc(Vector2.ZERO, RADIUS + 9.0, 0.0, TAU, 28, Color(0.6, 0.9, 1.0, 0.65), 2.5)

	draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
