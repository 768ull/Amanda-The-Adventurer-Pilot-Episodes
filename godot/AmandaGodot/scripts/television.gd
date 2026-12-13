extends StaticBody3D
class_name AmandaTelevision


func interact() -> void:
	var roots := get_tree().get_nodes_in_group("game_root")
	if not roots.is_empty() and roots[0].has_method("open_tv"):
		roots[0].open_tv()
