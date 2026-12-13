extends Node3D
## Game Shop 3D (Free): a small game store corner built from the free .glb models in res://Models/.
## Press Play (F5). Orbit-free demo: the camera slowly swings left and right.
## Command line (after "--"): --shot=<png> --res=<w>x<h> --cam=px,py,pz,tx,ty,tz[,fov] --still

var res := Vector2i(1280, 720)
var world: Node3D
var cam: Camera3D
var sub: SubViewport
var _target := Vector3(-0.3, 0.75, -1.15)
var _cam_off := Vector3.ZERO
var _still := false
var _shot := ""
var _frames := 0
var _t := 0.0


func _ready() -> void:
	var cam_arg := ""
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--shot="): _shot = a.substr(7)
		elif a == "--still": _still = true
		elif a.begins_with("--res="): res = Vector2i(int(a.substr(6).split("x")[0]), int(a.substr(6).split("x")[1]))
		elif a.begins_with("--cam="): cam_arg = a.substr(6)
	sub = SubViewport.new()
	sub.size = res
	sub.msaa_3d = Viewport.MSAA_8X
	sub.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(sub)
	var rect := TextureRect.new()
	rect.texture = sub.get_texture()
	rect.stretch_mode = TextureRect.STRETCH_SCALE
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	var cl := CanvasLayer.new()
	add_child(cl)
	cl.add_child(rect)
	world = Node3D.new()
	sub.add_child(world)
	_environment()
	_corner()
	cam = Camera3D.new()
	world.add_child(cam)
	cam.fov = 44.0
	cam.position = Vector3(2.0, 1.9, 2.9)
	if cam_arg != "":
		var v := cam_arg.split(",")
		cam.position = Vector3(float(v[0]), float(v[1]), float(v[2]))
		_target = Vector3(float(v[3]), float(v[4]), float(v[5]))
		if v.size() > 6: cam.fov = float(v[6])
	cam.look_at(_target)
	_cam_off = cam.position - _target


func _environment() -> void:
	var env := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()                        # a plain gradient backdrop behind the corner
	sm.sky_top_color = Color("27407a")
	sm.sky_horizon_color = Color("7fb0e6")
	sm.ground_horizon_color = sm.sky_horizon_color
	sm.ground_bottom_color = Color("27407a")
	sm.sun_angle_max = 1.0
	sm.sky_curve = 0.25
	sky.sky_material = sm
	env.sky = sky
	env.background_mode = Environment.BG_SKY
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("d0dcf2")
	env.ambient_light_energy = 0.62
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.ssao_enabled = true
	env.ssao_radius = 0.5
	env.ssao_intensity = 1.5
	env.adjustment_enabled = true
	env.adjustment_contrast = 1.08
	env.adjustment_saturation = 1.06
	var we := WorldEnvironment.new()
	we.environment = env
	world.add_child(we)
	var sun := DirectionalLight3D.new()
	sun.light_color = Color("fff0d8")
	sun.light_energy = 1.05
	sun.rotation_degrees = Vector3(-50, 52, 0)
	sun.shadow_enabled = true
	sun.shadow_blur = 1.5
	sun.directional_shadow_max_distance = 30.0
	world.add_child(sun)
	var lamp := OmniLight3D.new()                                # warm shop light inside the corner
	lamp.position = Vector3(-0.6, 2.6, -0.6)
	lamp.light_color = Color("ffe2b8")
	lamp.light_energy = 1.2
	lamp.omni_range = 5.0
	world.add_child(lamp)


func _put(model: String, p: Vector3, yaw_deg := 0.0) -> Node3D:
	# every model: origin at the bottom centre, front facing +Z, sizes in metres
	var n: Node3D = load("res://Models/" + model + ".glb").instantiate()
	n.position = p
	n.rotation_degrees.y = yaw_deg
	world.add_child(n)
	return n


func _corner() -> void:
	# room: 6 x 4 m floor of 2 m tiles, back wall (z = -2) and left wall (x = -3) of wall pieces
	for i in 3:
		for j in 2:
			_put("room/floor_tile", Vector3(-2.0 + i * 2.0, -0.05, -1.0 + j * 2.0))
	_put("room/wall_panel", Vector3(-2.0, 0, -2.06))
	_put("room/wall_window", Vector3(0.0, 0, -2.06))
	_put("room/wall_panel", Vector3(2.0, 0, -2.06))
	_put("room/wall_panel", Vector3(-3.06, 0, -1.0), 90.0)
	_put("room/wall_panel", Vector3(-3.06, 0, 1.0), 90.0)
	# a low game shelf with games, a handheld and the card terminal on top, a poster above it
	_put("store/game_shelf_low", Vector3(-1.9, 0, -1.76))
	var top := 1.03
	_put("games/game_stack", Vector3(-2.3, top, -1.74), 12.0)
	for k in 4:
		_put("games/game_case", Vector3(-2.02 + k * 0.15, top, -1.8), -4.0 + k * 3.0)
	_put("games/cart_box", Vector3(-1.38, top, -1.82), 8.0)
	_put("games/cartridge", Vector3(-1.38, top, -1.62), -10.0)
	_put("hardware/handheld", Vector3(-1.62, top, -1.6), 18.0)
	_put("store/card_terminal", Vector3(-2.38, top, -1.55), 25.0)
	_put("decor/poster_a", Vector3(-1.9, 1.5, -2.0))
	# the TV corner under the window: a tube TV and a console on shipping boxes, a controller on the floor
	_put("store/shipping_box", Vector3(-0.05, 0, -1.62))
	_put("hardware/crt_tv", Vector3(-0.05, 0.34, -1.6), 6.0)
	_put("store/shipping_box", Vector3(0.6, 0, -1.6), -8.0)
	_put("hardware/console_classic", Vector3(0.6, 0.34, -1.58), -14.0)
	_put("hardware/controller", Vector3(0.3, 0, -0.95), 30.0)
	_put("games/game_case_open", Vector3(0.75, 0, -0.85), -20.0)
	_put("games/disc", Vector3(1.05, 0, -0.65))
	# right side: plant, open sign on the wall, a basket with a price gun, the door mat
	_put("decor/plant", Vector3(2.5, 0, -1.6))
	_put("decor/open_sign", Vector3(1.8, 1.55, -1.99))
	_put("store/shopping_basket", Vector3(1.75, 0, -0.55), -25.0)
	_put("store/price_gun", Vector3(1.4, 0, -0.15), 70.0)
	_put("decor/door_mat", Vector3(1.4, 0, 1.2))


func _process(delta: float) -> void:
	_t += delta
	if not _still and _shot.is_empty():
		cam.position = _target + _cam_off.rotated(Vector3.UP, sin(_t * 0.25) * 0.18)
		cam.look_at(_target)
	_frames += 1
	if not _shot.is_empty() and _frames == 30:
		sub.get_texture().get_image().save_png(_shot)
		get_tree().quit()
