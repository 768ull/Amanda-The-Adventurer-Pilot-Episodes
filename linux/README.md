# Amanda - reconstructed Unity projects for Linux

The five files attached to the original Amanda release are compiled Windows Unity builds, not original Unity Editor source projects.

The workflow .github/workflows/reconstruct-unity-projects.yml uses the official AssetRipper 2.0.0 release to attempt reconstruction of one editable Unity project from each original ZIP package.

The result is a reconstructed project, not a byte-for-byte recovery of the original source. Asset extraction and scene reconstruction can work, but source scripts, project settings, plugins, shaders, and video assets may need manual repair.

## Next stage

1. Confirm the Unity Editor version recovered in each ProjectSettings/ProjectVersion.txt.
2. Open each project in a matching Unity Editor version.
3. Repair missing scripts, materials, shaders, and platform-specific plugins.
4. Fix the TV/cartoon video playback for Linux.
5. Build Linux x86_64 players.
6. Package the tested builds as AppImage.

No Wine or Proton runtime is part of the planned Linux build.
