# 背景：水面波纹 + 洋流带
extends Node2D

var world_rect := Rect2(0, 0, 1920, 1080)
var currents: Array = []
var time := 0.0


func _draw() -> void:
	var w := world_rect.size.x
	var h := world_rect.size.y

	# 深水底色
	draw_rect(Rect2(Vector2.ZERO, world_rect.size), Color(0.043, 0.165, 0.271))

	# 横向波纹带：正弦扰动 + 缓慢滚动，给出「水在流动」的观感
	var band_h := 34.0
	var rows := int(h / band_h) + 2
	for r in rows:
		var base_y := r * band_h
		var pts := PackedVector2Array()
		var cols := 22
		for c in cols + 1:
			var x := w * float(c) / float(cols)
			var y := base_y + sin(time * 0.7 + x * 0.009 + r * 0.8) * 9.0 \
				+ sin(time * 0.41 + x * 0.021 - r * 1.3) * 4.0
			pts.append(Vector2(x, y))
		var t := float(r) / float(rows)
		draw_polyline(pts, Color(0.10 + 0.05 * t, 0.34 + 0.10 * t, 0.52 + 0.12 * t, 0.32), 2.0)

	# 浮游微粒
	for i in 90:
		var px := fmod(float(i) * 271.3, w)
		var py := fmod(float(i) * 613.7 + time * 9.0, h)
		draw_circle(Vector2(px, py), 1.6, Color(0.75, 0.93, 1.0, 0.13))

	# 洋流带
	for c in currents:
		var rect: Rect2 = c["rect"]
		var dir: Vector2 = c["dir"]
		draw_rect(rect, Color(0.30, 0.85, 0.95, 0.10))
		draw_rect(rect, Color(0.45, 0.95, 1.0, 0.30), false, 2.0)
		# 流向箭头（滚动）
		var perp := Vector2(-dir.y, dir.x)
		var spacing := 110.0
		var horizontal := absf(dir.x) > absf(dir.y)
		var along := rect.size.x if horizontal else rect.size.y
		var count := int(along / spacing)
		for i in count:
			var s := fmod(time * 70.0 + i * spacing, along)
			var p := Vector2.ZERO
			if horizontal:
				p = Vector2(rect.position.x + s, rect.get_center().y)
			else:
				p = Vector2(rect.get_center().x, rect.position.y + s)
			var tip := p + dir * 22.0
			var l := p - dir * 12.0
			draw_line(tip, l + perp * 13.0, Color(0.55, 0.96, 1.0, 0.55), 3.5)
			draw_line(tip, l - perp * 13.0, Color(0.55, 0.96, 1.0, 0.55), 3.5)

	# 边界框
	draw_rect(Rect2(Vector2.ZERO, world_rect.size), Color(0.35, 0.70, 0.90, 0.45), false, 4.0)
