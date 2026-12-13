extends Node3D

const PlayerController = preload("res://scripts/player.gd")
const TelevisionScript = preload("res://scripts/television.gd")
const ALL_VERSION_IDS: Array[String] = ["v1", "v1.1", "v1.2", "v1.3", "v1.4.2"]
const IMAGE_EXTENSIONS: Array[String] = ["png", "jpg", "jpeg", "webp"]
const AUDIO_EXTENSIONS: Array[String] = ["wav", "ogg", "mp3"]
const MODEL_EXTENSIONS: Array[String] = ["glb", "gltf", "obj", "fbx"]
const VIDEO_EXTENSIONS: Array[String] = ["ogv", "webm", "mp4", "mkv"]

var player: CharacterBody3D
var audio_player: AudioStreamPlayer
var version_ids: Array[String] = ["v1", "v1.1", "v1.2", "v1.3", "v1.4.2"]
var selected_version: String = "v1"

var ui_layer: CanvasLayer
var title_overlay: ColorRect
var title_panel: PanelContainer
var version_select: OptionButton
var game_hud: Label
var library_center: CenterContainer
var library_panel: PanelContainer
var library_title: Label
var library_summary: Label
var library_items: VBoxContainer

var game_started: bool = false
var recovery_manifest: Dictionary = {}


func _ready() -> void:
	_load_version_configuration()
	_load_recovery_manifest()
	add_to_group("game_root")
	_configure_input_map()
	_build_world()
	_build_player()
	_build_interface()
	_refresh_recovery_index()


func _load_recovery_manifest() -> void:
	var manifest_path := "res://assets/recovery_manifest.json"
	if not FileAccess.file_exists(manifest_path):
		push_warning("Recovery manifest is missing from the exported package.")
		return

	var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(manifest_path))
	if typeof(parsed) != TYPE_DICTIONARY:
		push_warning("Recovery manifest is invalid.")
		return

	recovery_manifest = parsed



func _load_version_configuration() -> void:
	var config_path := "res://build_versions.json"
	if not FileAccess.file_exists(config_path):
		return

	var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(config_path))
	if typeof(parsed) != TYPE_DICTIONARY:
		push_warning("build_versions.json is invalid; using all recovered versions.")
		return

	var configured: Variant = parsed.get("versions", [])
	if typeof(configured) != TYPE_ARRAY:
		push_warning("build_versions.json does not contain a versions array; using all recovered versions.")
		return

	var filtered: Array[String] = []
	for item in configured:
		var version_id := str(item)
		if ALL_VERSION_IDS.has(version_id) and not filtered.has(version_id):
			filtered.append(version_id)

	if filtered.is_empty():
		push_warning("No recognized Amanda version was configured; using all recovered versions.")
		return

	version_ids = filtered
	selected_version = version_ids[0]


func _configure_input_map() -> void:
	_bind_key("move_forward", KEY_W)
	_bind_key("move_backward", KEY_S)
	_bind_key("move_left", KEY_A)
	_bind_key("move_right", KEY_D)
	_bind_key("interact", KEY_E)


func _bind_key(action_name: String, key_code: int) -> void:
	if not InputMap.has_action(action_name):
		InputMap.add_action(action_name)
	var event := InputEventKey.new()
	event.physical_keycode = key_code
	InputMap.action_add_event(action_name, event)


func _build_world() -> void:
	var world := WorldEnvironment.new()
	var environment := Environment.new()
	environment.background_mode = Environment.BG_COLOR
	environment.background_color = Color(0.035, 0.043, 0.055, 1.0)
	environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	environment.ambient_light_color = Color(0.48, 0.48, 0.52, 1.0)
	environment.ambient_light_energy = 0.75
	world.environment = environment
	add_child(world)

	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-48.0, -28.0, 0.0)
	sun.light_energy = 1.15
	sun.shadow_enabled = false
	add_child(sun)

	_add_box("Floor", Vector3(12.0, 0.3, 12.0), Vector3(0.0, -0.15, 0.0), Color(0.22, 0.18, 0.15))
	_add_box("BackWall", Vector3(12.0, 4.0, 0.3), Vector3(0.0, 2.0, -6.0), Color(0.31, 0.27, 0.23))
	_add_box("LeftWall", Vector3(0.3, 4.0, 12.0), Vector3(-6.0, 2.0, 0.0), Color(0.27, 0.24, 0.22))
	_add_box("RightWall", Vector3(0.3, 4.0, 12.0), Vector3(6.0, 2.0, 0.0), Color(0.27, 0.24, 0.22))
	_add_box("Ceiling", Vector3(12.0, 0.25, 12.0), Vector3(0.0, 4.0, 0.0), Color(0.16, 0.16, 0.17))

	_add_box("TVStand", Vector3(2.8, 0.42, 0.9), Vector3(0.0, 0.42, -5.05), Color(0.16, 0.12, 0.10))
	var television := _add_box(
		"Television",
		Vector3(2.15, 1.42, 0.34),
		Vector3(0.0, 1.48, -5.25),
		Color(0.035, 0.04, 0.045),
		2,
		TelevisionScript
	)
	var screen := MeshInstance3D.new()
	var screen_mesh := BoxMesh.new()
	screen_mesh.size = Vector3(1.92, 1.18, 0.025)
	screen.mesh = screen_mesh
	screen.position = Vector3(0.0, 0.02, 0.185)
	var screen_material := StandardMaterial3D.new()
	screen_material.albedo_color = Color(0.025, 0.045, 0.055)
	screen_material.emission_enabled = true
	screen_material.emission = Color(0.025, 0.055, 0.06)
	screen.material_override = screen_material
	television.add_child(screen)

	_add_box("SideCabinet", Vector3(0.8, 1.1, 0.7), Vector3(-4.8, 0.55, -4.8), Color(0.19, 0.14, 0.12))
	_add_box("Rug", Vector3(4.0, 0.025, 2.7), Vector3(0.0, 0.012, 1.2), Color(0.27, 0.12, 0.12), 0)


func _add_box(
	object_name: String,
	box_size: Vector3,
	world_position: Vector3,
	color: Color,
	collision_layer: int = 1,
	attached_script: Script = null
) -> StaticBody3D:
	var body := StaticBody3D.new()
	body.name = object_name
	body.collision_layer = collision_layer
	body.collision_mask = 1
	if attached_script != null:
		body.set_script(attached_script)

	var collision := CollisionShape3D.new()
	var shape := BoxShape3D.new()
	shape.size = box_size
	collision.shape = shape
	body.add_child(collision)

	var visual := MeshInstance3D.new()
	var mesh := BoxMesh.new()
	mesh.size = box_size
	visual.mesh = mesh
	var material := StandardMaterial3D.new()
	material.albedo_color = color
	material.roughness = 0.88
	visual.material_override = material
	body.add_child(visual)

	add_child(body)
	body.global_position = world_position
	return body


func _build_player() -> void:
	player = CharacterBody3D.new()
	player.name = "Player"
	player.set_script(PlayerController)
	player.position = Vector3(0.0, 0.0, 3.3)
	# The TV is on collision layer 2 so the interaction ray can detect it.
	# Include that layer in the player's mask so movement cannot pass through it.
	player.collision_layer = 1
	player.collision_mask = 3

	var capsule := CollisionShape3D.new()
	var capsule_shape := CapsuleShape3D.new()
	capsule_shape.radius = 0.3
	capsule_shape.height = 1.75
	capsule.shape = capsule_shape
	capsule.position = Vector3(0.0, 0.88, 0.0)
	player.add_child(capsule)

	var head := Node3D.new()
	head.name = "Head"
	head.position = Vector3(0.0, 1.52, 0.0)
	player.add_child(head)

	var camera := Camera3D.new()
	camera.name = "Camera3D"
	camera.current = true
	camera.fov = 74.0
	head.add_child(camera)

	var interaction_ray := RayCast3D.new()
	interaction_ray.name = "InteractionRay"
	interaction_ray.target_position = Vector3(0.0, 0.0, -3.2)
	interaction_ray.collision_mask = 2
	interaction_ray.enabled = true
	camera.add_child(interaction_ray)

	add_child(player)


func _build_interface() -> void:
	ui_layer = CanvasLayer.new()
	add_child(ui_layer)

	var ui_root := Control.new()
	ui_root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ui_layer.add_child(ui_root)

	title_overlay = ColorRect.new()
	title_overlay.color = Color(0.015, 0.02, 0.03, 0.94)
	title_overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ui_root.add_child(title_overlay)

	var title_center := CenterContainer.new()
	title_center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	title_overlay.add_child(title_center)

	title_panel = PanelContainer.new()
	title_panel.custom_minimum_size = Vector2(620.0, 430.0)
	title_center.add_child(title_panel)

	var title_column := VBoxContainer.new()
	title_column.add_theme_constant_override("separation", 14)
	title_column.alignment = BoxContainer.ALIGNMENT_CENTER
	title_panel.add_child(title_column)

	var title := Label.new()
	title.text = "AMANDA"
	title.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	title.add_theme_font_size_override("font_size", 48)
	title_column.add_child(title)

	var subtitle := Label.new()
	subtitle.text = "PILOT EPISODES  •  RECONSTRUÇÃO INDEPENDENTE EM GODOT"
	subtitle.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	subtitle.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	subtitle_column_add(title_column, subtitle)

	var version_label := Label.new()
	version_label.text = "Versão dos recursos recuperados"
	version_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	title_column.add_child(version_label)

	version_select = OptionButton.new()
	version_select.custom_minimum_size = Vector2(360.0, 42.0)
	for version in version_ids:
		version_select.add_item("Amanda " + version)
	version_select.select(0)
	_on_version_selected(0)
	version_select.item_selected.connect(_on_version_selected)
	title_column.add_child(version_select)

	var start_button := Button.new()
	start_button.text = "INICIAR EXPLORAÇÃO"
	start_button.custom_minimum_size = Vector2(360.0, 52.0)
	start_button.pressed.connect(_start_game)
	title_column.add_child(start_button)

	var library_button := Button.new()
	library_button.text = "BIBLIOTECA DE RECURSOS RECUPERADOS"
	library_button.custom_minimum_size = Vector2(360.0, 44.0)
	library_button.pressed.connect(_open_library)
	title_column.add_child(library_button)

	var port_note := Label.new()
	port_note.text = "Protótipo técnico: ambiente 3D, controle em primeira pessoa e catálogo de recursos."
	port_note.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	port_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	title_column.add_child(port_note)

	game_hud = Label.new()
	game_hud.position = Vector2(22.0, 18.0)
	game_hud.text = "WASD mover  •  Mouse olhar  •  E interagir  •  ESC liberar o cursor"
	game_hud.add_theme_font_size_override("font_size", 16)
	game_hud.visible = false
	ui_root.add_child(game_hud)

	var reticle := Label.new()
	reticle.text = "+"
	reticle.set_anchors_and_offsets_preset(Control.PRESET_CENTER)
	reticle.position = Vector2(-8.0, -14.0)
	reticle.add_theme_font_size_override("font_size", 26)
	reticle.visible = false
	ui_root.add_child(reticle)

	library_center = CenterContainer.new()
	library_center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ui_root.add_child(library_center)

	library_panel = PanelContainer.new()
	library_panel.custom_minimum_size = Vector2(720.0, 500.0)
	library_panel.visible = false
	library_center.add_child(library_panel)

	var library_column := VBoxContainer.new()
	library_column.add_theme_constant_override("separation", 10)
	library_panel.add_child(library_column)

	library_title = Label.new()
	library_title.text = "BIBLIOTECA RECUPERADA"
	library_title.add_theme_font_size_override("font_size", 25)
	library_title.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	library_column.add_child(library_title)

	library_summary = Label.new()
	library_summary.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	library_column.add_child(library_summary)

	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size = Vector2(680.0, 340.0)
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	library_column.add_child(scroll)

	library_items = VBoxContainer.new()
	library_items.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(library_items)

	var close_button := Button.new()
	close_button.text = "VOLTAR"
	close_button.custom_minimum_size = Vector2(160.0, 42.0)
	close_button.pressed.connect(_close_library)
	library_column.add_child(close_button)

	audio_player = AudioStreamPlayer.new()
	add_child(audio_player)


func subtitle_column_add(parent: VBoxContainer, label: Label) -> void:
	parent.add_child(label)


func _on_version_selected(index: int) -> void:
	if index >= 0 and index < version_ids.size():
		selected_version = version_ids[index]


func _start_game() -> void:
	game_started = true
	title_overlay.visible = false
	library_panel.visible = false
	game_hud.visible = true
	player.set("controls_enabled", true)
	Input.mouse_mode = Input.MOUSE_MODE_CAPTURED


func _open_library() -> void:
	_show_library("BIBLIOTECA DE RECURSOS RECUPERADOS")


func open_tv() -> void:
	_show_library("TELEVISÃO  •  FITAS E RECURSOS RECUPERADOS")


func _show_library(heading: String) -> void:
	if player != null:
		player.set("controls_enabled", false)
	Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
	library_title.text = heading
	library_panel.visible = true
	_populate_library()


func _close_library() -> void:
	library_panel.visible = false
	if game_started:
		player.set("controls_enabled", true)
		Input.mouse_mode = Input.MOUSE_MODE_CAPTURED


func _input(event: InputEvent) -> void:
	# Accessible keyboard activation for the title-screen Start action.
	# This also allows reliable operation in keyboard-only environments.
	if game_started or title_overlay == null or not title_overlay.visible:
		return
	if event is InputEventKey and event.pressed and not event.echo:
		if event.keycode == KEY_ENTER or event.keycode == KEY_KP_ENTER or event.keycode == KEY_SPACE:
			_start_game()
			get_viewport().set_input_as_handled()


func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventKey and event.pressed and event.keycode == KEY_ESCAPE and library_panel.visible:
		_close_library()
		get_viewport().set_input_as_handled()


func _refresh_recovery_index() -> void:
	for version in version_ids:
		var files := _collect_files("res://assets/recovered/" + version)
		var counts := _count_asset_types(files)
		print("Amanda ", version, " recovered files: ", files.size(), " | ", counts)


func _populate_library() -> void:
	for child in library_items.get_children():
		child.queue_free()

	var base_path := "res://assets/recovered/" + selected_version
	var files := _collect_files(base_path)
	var counts := _count_asset_types(files)

	library_summary.text = "Versão: %s  |  Arquivos importados: %d  |  Imagens: %d  |  Áudio: %d  |  Modelos: %d  |  Vídeos: %d" % [
		selected_version,
		files.size(),
		counts["images"],
		counts["audio"],
		counts["models"],
		counts["videos"]
	]

	if files.is_empty():
		var empty_label := Label.new()
		empty_label.text = "Nenhum recurso foi importado nesta execução. O fluxo Linux baixa o pacote de recuperação e popula esta biblioteca durante a compilação."
		empty_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		library_items.add_child(empty_label)
		return

	var first_image := ""
	var audio_files: Array[String] = []
	for path in files:
		var extension := path.get_extension().to_lower()
		if first_image.is_empty() and IMAGE_EXTENSIONS.has(extension):
			first_image = path
		if AUDIO_EXTENSIONS.has(extension):
			audio_files.append(path)

	if not first_image.is_empty():
		var texture := load(first_image) as Texture2D
		if texture != null:
			var preview := TextureRect.new()
			preview.texture = texture
			preview.custom_minimum_size = Vector2(240.0, 140.0)
			preview.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
			preview.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
			preview.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
			library_items.add_child(preview)

	var heading := Label.new()
	heading.text = "Áudios recuperados"
	heading.add_theme_font_size_override("font_size", 18)
	library_items.add_child(heading)

	if audio_files.is_empty():
		var no_audio := Label.new()
		no_audio.text = "Nenhum arquivo de áudio exportado nesta versão."
		library_items.add_child(no_audio)
	else:
		for index in range(mini(audio_files.size(), 10)):
			var audio_path: String = audio_files[index]
			var play_button := Button.new()
			play_button.text = "▶  " + audio_path.get_file()
			play_button.pressed.connect(_play_audio.bind(audio_path))
			library_items.add_child(play_button)

	var info := Label.new()
	info.text = "A conversão das cenas, animações e sequências originais continua sendo uma etapa de port; a biblioteca mostra os recursos extraídos que já foram importados."
	info.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	library_items.add_child(info)


func _play_audio(resource_path: String) -> void:
	var stream := load(resource_path) as AudioStream
	if stream == null:
		library_summary.text = "Não foi possível abrir o áudio: " + resource_path.get_file()
		return
	audio_player.stop()
	audio_player.stream = stream
	audio_player.play()
	library_summary.text = "Reproduzindo: " + resource_path.get_file()


func _collect_files(folder_path: String) -> Array[String]:
	var result: Array[String] = []
	var recovered_prefix := "res://assets/recovered/"
	if not folder_path.begins_with(recovered_prefix):
		return result

	# Exported PCK packages do not behave like ordinary directories for
	# DirAccess enumeration. Read the build-time manifest instead.
	var version_id := folder_path.substr(recovered_prefix.length())
	var versions: Variant = recovery_manifest.get("versions", [])
	if typeof(versions) != TYPE_ARRAY:
		return result

	for version_entry in versions:
		if typeof(version_entry) != TYPE_DICTIONARY:
			continue
		if str(version_entry.get("version", "")) != version_id:
			continue

		var records: Variant = version_entry.get("files", [])
		if typeof(records) != TYPE_ARRAY:
			return result

		for record in records:
			if typeof(record) != TYPE_DICTIONARY:
				continue
			var relative_path := str(record.get("path", ""))
			if relative_path.is_empty():
				continue
			var resource_path := folder_path.path_join(relative_path)
			if FileAccess.file_exists(resource_path) or ResourceLoader.exists(resource_path):
				result.append(resource_path)
		return result

	return result


func _count_asset_types(files: Array[String]) -> Dictionary:
	var result := {"images": 0, "audio": 0, "models": 0, "videos": 0, "other": 0}
	for path in files:
		var extension := path.get_extension().to_lower()
		if IMAGE_EXTENSIONS.has(extension):
			result["images"] += 1
		elif AUDIO_EXTENSIONS.has(extension):
			result["audio"] += 1
		elif MODEL_EXTENSIONS.has(extension):
			result["models"] += 1
		elif VIDEO_EXTENSIONS.has(extension):
			result["videos"] += 1
		else:
			result["other"] += 1
	return result
