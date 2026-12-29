extends SceneTree

# Headless E2E wrapper: runs the normal Main scene, then prints bounded status
# lines from the viewer's own AudioServer / NetAudio state and exits cleanly
# when --e2e-stop <file> appears. Only used by tools/e2e.sh so the second
# instance (whose MCP port is taken by the host) is observable.

const STATUS_INTERVAL_MS := 500

var _main: Node
var _sc: Node
var _net: Node
var _stop_path := ""
var _last_status_ms := 0
var _stopped := false


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	for i in range(args.size() - 1):
		if args[i] == "--e2e-stop":
			_stop_path = args[i + 1]
	var scene: PackedScene = load("res://Main.tscn")
	if scene == null:
		print("[e2e-probe] failed to load Main.tscn")
		quit(1)
		return
	_main = scene.instantiate()
	root.add_child(_main)
	await _run()

func _run() -> void:
	while true:
		await process_frame
		if _stopped:
			return
		_sc = root.get_node_or_null("Main/StageController")
		_net = _find_net(_sc)
		if _stop_path != "" and FileAccess.file_exists(_stop_path):
			_stopped = true
			print("[e2e-probe] stop requested")
			quit(0)
			return
		var now := Time.get_ticks_msec()
		if _sc != null and now - _last_status_ms >= STATUS_INTERVAL_MS:
			_last_status_ms = now
			_print_status()

func _find_net(sc: Node) -> Node:
	if sc == null:
		return null
	for child in sc.get_children():
		var script: Script = child.get_script()
		if script != null and script.resource_path.ends_with("NetAudio.cs"):
			return child
	return null

func _captures() -> Array:
	var out: Array = []
	var pid := OS.get_process_id()
	for bus in range(AudioServer.get_bus_count()):
		var bus_name := AudioServer.get_bus_name(bus)
		for i in range(AudioServer.get_bus_effect_count(bus)):
			var eff := AudioServer.get_bus_effect(bus, i)
			if eff is AudioEffectCapture:
				out.append("%d:%s:%d" % [pid, bus_name, eff.get_instance_id()])
	out.sort()
	return out

func _print_status() -> void:
	var music := AudioServer.get_bus_index("Music")
	var peak_db := -999.0
	if music >= 0:
		peak_db = max(AudioServer.get_bus_peak_volume_left_db(music, 0), AudioServer.get_bus_peak_volume_right_db(music, 0))
	var show_players := 0
	var voice_players := 0
	var show_playing := false
	if _net != null:
		for child in _net.get_children():
			if child is AudioStreamPlayer3D:
				voice_players += 1
			elif child is AudioStreamPlayer and child.bus == "Music" and child.stream is AudioStreamGenerator:
				show_players += 1
				if child.playing:
					show_playing = true
	var frames := 0
	var total_frames := 0
	if _net != null:
		frames = int(_net.get("ShowReceivedFrames"))
		total_frames = int(_net.get("ReceivedFrames"))
	print("[e2e-probe] pid=%d show_frames=%d total_frames=%d bpm=%s conf=%s tempo_updates=%d peak_db=%.2f source_players=%d show_playing=%s voice_players=%d captures=%s" % [
		OS.get_process_id(),
		frames,
		total_frames,
		str(_sc.get("CurrentBpm")),
		str(_sc.get("TempoConfidence")),
		int(_sc.get("TempoUpdates")),
		peak_db,
		show_players,
		"true" if show_playing else "false",
		voice_players,
		",".join(_captures()),
	])
