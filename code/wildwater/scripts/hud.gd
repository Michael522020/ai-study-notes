# HUD：分数 / 连击 / 氧气条 / 计时 / 生命
extends Node2D

var score := 0
var combo := 1
var oxygen := 100.0
var time_left := 60.0
var hearts := 3
var state := "PLAYING"
var diving := false

var _font: SystemFont


func _ready() -> void:
	_font = SystemFont.new()
	_font.font_names = PackedStringArray([
		"Microsoft YaHei UI", "Microsoft YaHei", "SimHei",
		"Noto Sans CJK SC", "Segoe UI", "sans-serif",
	])
	_font.allow_system_fallback = true


func _text(pos: Vector2, s: String, size: int, color: Color) -> void:
	draw_string(_font, pos, s, HORIZONTAL_ALIGNMENT_LEFT, -1, size, color)


func _draw() -> void:
	var w := 1280.0
	# 顶部条
	draw_rect(Rect2(0, 0, w, 74), Color(0.02, 0.07, 0.12, 0.55))

	_text(Vector2(24, 48), "分数", 18, Color(0.62, 0.84, 0.95))
	_text(Vector2(78, 48), str(score), 30, Color(1.0, 0.95, 0.72))

	_text(Vector2(230, 48), "×" + str(combo), 26,
		Color(1.0, 0.78, 0.28) if combo > 1 else Color(0.45, 0.58, 0.68))

	# 计时
	var secs := int(ceil(maxf(0.0, time_left)))
	_text(Vector2(w * 0.5 - 60, 48), "%02d" % secs, 32,
		Color(1.0, 0.35, 0.30) if time_left <= 10.0 else Color(0.92, 0.97, 1.0))

	# 生命（心）
	for i in hearts:
		draw_circle(Vector2(w - 150 + i * 34, 40), 11.0, Color(0.95, 0.28, 0.34))
		draw_circle(Vector2(w - 150 + i * 34, 40), 11.0, Color(1.0, 0.6, 0.62, 0.35))
	for i in range(3 - hearts):
		draw_arc(Vector2(w - 150 + (hearts + i) * 34, 40), 11.0, 0.0, TAU, 18,
			Color(0.35, 0.42, 0.50, 0.7), 2.0)

	# 氧气条
	var bar := Rect2(24, 92, 260, 18)
	draw_rect(bar, Color(0.03, 0.11, 0.18, 0.75))
	var ratio := clampf(oxygen / 100.0, 0.0, 1.0)
	var fill := Color(0.35, 0.82, 0.95)
	if ratio < 0.25:
		fill = Color(0.95, 0.42, 0.28)
	draw_rect(Rect2(bar.position, Vector2(bar.size.x * ratio, bar.size.y)), fill)
	draw_rect(bar, Color(0.55, 0.80, 0.92, 0.6), false, 2.0)
	_text(Vector2(294, 107), "氧气" + ("  潜水中" if diving else ""), 17,
		Color(0.35, 0.82, 0.95) if diving else Color(0.60, 0.76, 0.86))

	# 潜水时的水下暗角
	if diving:
		draw_rect(Rect2(0, 0, w, 720), Color(0.02, 0.18, 0.36, 0.28))

	# 操作提示
	_text(Vector2(24, 700), "WASD/方向键 驾驶    按住空格 潜水    R 重开", 17,
		Color(0.55, 0.72, 0.84))

	if state == "GAME_OVER":
		draw_rect(Rect2(0, 0, w, 720), Color(0.01, 0.05, 0.10, 0.72))
		_text(Vector2(w * 0.5 - 150, 300), "游戏结束", 54, Color(1.0, 0.92, 0.70))
		_text(Vector2(w * 0.5 - 120, 360), "最终得分  " + str(score), 30, Color(0.90, 0.96, 1.0))
		_text(Vector2(w * 0.5 - 165, 410), "按 R 重新开始", 24, Color(0.60, 0.80, 0.90))
