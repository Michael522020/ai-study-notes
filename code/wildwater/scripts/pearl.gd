# 珍珠：漂在水面，碰到就得分
extends Node2D

const RADIUS := 8.0

var value := 10
var life := 1.0
var bob := 0.0
var alive := true
var respawn := 0.0
var golden := false


func setup(at: Vector2, val: int, rand: RandomNumberGenerator) -> void:
	position = at
	value = val
	bob = rand.randf() * TAU
	alive = true
	respawn = 0.0
	golden = val > 20


func collect() -> void:
	alive = false
	respawn = 1.4
	visible = false


func step(delta: float) -> void:
	bob += delta * 3.2
	life = minf(1.0, life + delta * 0.5)


func _draw() -> void:
	var pulse := 0.75 + 0.25 * sin(bob)
	var body := Color(0.93, 0.99, 1.0)
	var glow := Color(0.65, 0.95, 1.0, 0.18 * pulse)
	if golden:
		body = Color(1.0, 0.86, 0.42)
		glow = Color(1.0, 0.80, 0.30, 0.26 * pulse)
	draw_circle(Vector2.ZERO, RADIUS + 9.0 * pulse, glow)
	draw_circle(Vector2.ZERO, RADIUS, body)
	draw_circle(Vector2(-2, -2), RADIUS * 0.4, Color(1.0, 1.0, 1.0, 0.9))
