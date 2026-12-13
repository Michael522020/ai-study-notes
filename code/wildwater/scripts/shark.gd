# 鲨鱼：常驻水下，玩家浮在水面时会追击，潜水时只能盘旋
extends Node2D

enum Mode { PATROL, CHARGE, CIRCLE }

const RADIUS := 19.0
const PATROL_SPEED := 74.0
const CHARGE_SPEED := 214.0
const CIRCLE_SPEED := 96.0
const ACCEL := 3.4
const AGGRO_RANGE := 340.0

var velocity := Vector2.ZERO
var mode: int = Mode.PATROL
var target := Vector2.ZERO
var patrol_point := Vector2.ZERO
var heading := 0.0
var tail_phase := 0.0
var strike := 0.0

var bounds := Rect2(0, 0, 1920, 1080)
var rng := RandomNumberGenerator.new()


func setup(at: Vector2, area: Rect2, rand: RandomNumberGenerator) -> void:
	position = at
	bounds = area
	rng = rand
	patrol_point = _random_point()
	target = patrol_point
	velocity = Vector2.ZERO
	mode = Mode.PATROL


func _random_point() -> Vector2:
	return Vector2(
		rng.randf_range(bounds.position.x + 60.0, bounds.end.x - 60.0),
		rng.randf_range(bounds.position.y + 60.0, bounds.end.y - 60.0))


func step(delta: float, player_pos: Vector2, player_diving: bool) -> void:
	tail_phase += delta * 9.0
	strike = maxf(0.0, strike - delta)

	var to_player := player_pos - position
	var dist := to_player.length()

	if player_diving:
		# 玩家在水下：追不到，转为绕圈封锁
		if mode != Mode.CIRCLE:
			mode = Mode.CIRCLE
			target = player_pos
	else:
		if dist < AGGRO_RANGE and mode != Mode.CHARGE:
			mode = Mode.CHARGE
			target = player_pos
		elif mode == Mode.CHARGE and dist > AGGRO_RANGE * 1.6:
			mode = Mode.PATROL
			patrol_point = _random_point()
			target = patrol_point

	if mode == Mode.PATROL:
		if position.distance_to(patrol_point) < 70.0:
			patrol_point = _random_point()
			target = patrol_point
	elif mode == Mode.CIRCLE:
		# 绕玩家转圈，切向速度
		var radial := to_player.normalized()
		var tangent := Vector2(-radial.y, radial.x)
		target = player_pos + tangent * 120.0

	var desired := (target - position)
	if desired.length_squared() > 1.0:
		desired = desired.normalized()
	else:
		desired = Vector2.ZERO

	var speed := PATROL_SPEED
	if mode == Mode.CHARGE:
		speed = CHARGE_SPEED
	elif mode == Mode.CIRCLE:
		speed = CIRCLE_SPEED

	velocity = velocity.lerp(desired * speed, clampf(ACCEL * delta, 0.0, 1.0))
	position += velocity * delta
	position.x = clampf(position.x, bounds.position.x + 30.0, bounds.end.x - 30.0)
	position.y = clampf(position.y, bounds.position.y + 30.0, bounds.end.y - 30.0)

	if velocity.length_squared() > 4.0:
		heading = lerp_angle(heading, velocity.angle(), 5.0 * delta)


func try_hit(player_pos: Vector2) -> bool:
	if strike > 0.0:
		return false
	if position.distance_to(player_pos) < RADIUS + 15.0:
		strike = 0.9
		return true
	return false


func _draw() -> void:
	draw_set_transform(Vector2.ZERO, heading, Vector2.ONE)

	# 尾鳍摆动（月牙形）
	var wag := sin(tail_phase) * 9.0
	draw_colored_polygon(PackedVector2Array([
		Vector2(-17, -8), Vector2(-34, -21 + wag), Vector2(-27, -2),
		Vector2(-34, 15 + wag), Vector2(-17, 8),
	]), Color(0.17, 0.24, 0.31))

	# 背鳍
	draw_colored_polygon(PackedVector2Array([
		Vector2(2, -11), Vector2(-8, -24), Vector2(12, -12),
	]), Color(0.24, 0.32, 0.40))

	# 身体
	var body := PackedVector2Array([
		Vector2(31, 0), Vector2(12, -14), Vector2(-12, -11),
		Vector2(-21, 0), Vector2(-12, 11), Vector2(12, 14),
	])
	draw_colored_polygon(body, Color(0.32, 0.41, 0.50))
	draw_polyline(PackedVector2Array([
		Vector2(31, 0), Vector2(12, -14), Vector2(-12, -11),
		Vector2(-21, 0), Vector2(-12, 11), Vector2(12, 14), Vector2(31, 0),
	]), Color(0.66, 0.78, 0.88), 2.0)

	# 腹部
	draw_colored_polygon(PackedVector2Array([
		Vector2(14, 1), Vector2(4, -5), Vector2(-6, -3),
		Vector2(-6, 3), Vector2(4, 5),
	]), Color(0.90, 0.93, 0.96))

	# 眼 + 牙
	draw_circle(Vector2(15, -7), 3.0, Color(0.12, 0.12, 0.14))
	draw_circle(Vector2(16, -8), 1.1, Color(1.0, 0.95, 0.90))
	draw_colored_polygon(PackedVector2Array([
		Vector2(27, 4), Vector2(24, 9), Vector2(21, 4),
	]), Color(1.0, 1.0, 1.0))

	# 追击时头顶警示
	if mode == Mode.CHARGE:
		draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
		draw_arc(Vector2.ZERO, RADIUS + 10.0, 0.0, TAU, 22, Color(1.0, 0.3, 0.25, 0.8), 2.5)

	draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
