# Recovered assets

The Linux build workflow populates `recovered/<version>/` from the successful UnityRift recovery artifact. Each version remains isolated. `recovery_manifest.json` records the imported files and source paths.

Only file formats Godot can import are copied into the runtime project. Original raw Unity object dumps, managed assemblies and decompilation logs remain in the recovery artifact and are not bundled into the game executable.
