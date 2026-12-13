#!/usr/bin/env python3
"""Copy Godot-importable exports from the Amanda UnityRift recovery artifact."""

from __future__ import annotations

import argparse
import collections
import json
import shutil
import sys
from datetime import datetime, timezone
from pathlib import Path

VERSIONS = {
    "v1": "Amanda-v1",
    "v1.1": "Amanda-v1.1",
    "v1.2": "Amanda-v1.2",
    "v1.3": "Amanda-v1.3",
    "v1.4.2": "Amanda-v1.4.2",
}

# Formats that Godot 4.8 can import as project resources on the default build.
SUPPORTED_EXTENSIONS = {
    ".png", ".jpg", ".jpeg", ".webp", ".svg", ".tga", ".bmp",
    ".wav", ".ogg", ".mp3",
    ".glb", ".gltf", ".obj", ".mtl", ".fbx", ".dae",
    ".ttf", ".otf",
    ".ogv",
}

# These three recovered primitive OBJ files reference UV indices despite
# containing no UV-coordinate records. Godot's OBJ importer rejects them.
# The untouched originals remain in the deep-recovery artifact.
KNOWN_INVALID_OBJ_BASENAMES = {"icosahedron.obj", "icosphere.obj", "pyramid.obj"}


def find_export_dir(recovery_root: Path, folder_name: str) -> Path | None:
    expected_parent = recovery_root / folder_name / "UnityRift" / "exported-assets"
    if expected_parent.is_dir():
        return expected_parent

    # Handle artifact containers that add a top-level directory.
    for candidate in recovery_root.rglob("exported-assets"):
        if candidate.parent.name == "UnityRift" and candidate.parent.parent.name == folder_name:
            return candidate
    return None


def import_version(version: str, folder_name: str, source: Path, destination_root: Path) -> dict:
    export_dir = find_export_dir(source, folder_name)
    if export_dir is None:
        raise FileNotFoundError(
            f"Could not find {folder_name}/UnityRift/exported-assets under {source}"
        )

    destination = destination_root / version
    if destination.exists():
        shutil.rmtree(destination)
    destination.mkdir(parents=True, exist_ok=True)

    copied = 0
    skipped = 0
    skipped_invalid_obj: list[str] = []
    extensions: collections.Counter[str] = collections.Counter()
    records: list[dict] = []

    for item in sorted(export_dir.rglob("*")):
        if not item.is_file():
            continue
        extension = item.suffix.lower()
        if extension not in SUPPORTED_EXTENSIONS:
            skipped += 1
            continue
        if extension == ".obj" and item.name.lower() in KNOWN_INVALID_OBJ_BASENAMES:
            skipped += 1
            skipped_invalid_obj.append(item.relative_to(export_dir).as_posix())
            continue

        relative = item.relative_to(export_dir)
        target = destination / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(item, target)
        copied += 1
        extensions[extension or "(none)"] += 1
        records.append({
            "path": relative.as_posix(),
            "extension": extension,
            "size_bytes": item.stat().st_size,
        })

    if copied == 0:
        raise RuntimeError(
            f"{version}: UnityRift produced no Godot-importable assets in {export_dir}"
        )

    return {
        "version": version,
        "source": export_dir.as_posix(),
        "destination": destination.as_posix(),
        "files_copied": copied,
        "files_skipped": skipped,
        "invalid_obj_files_skipped": skipped_invalid_obj,
        "extensions": dict(sorted(extensions.items())),
        "files": records,
    }


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--recovery", type=Path, required=True)
    parser.add_argument("--project", type=Path, required=True)
    args = parser.parse_args()

    recovery_root = args.recovery.resolve()
    project_root = args.project.resolve()
    if not recovery_root.is_dir():
        raise SystemExit(f"Recovery directory does not exist: {recovery_root}")
    if not (project_root / "project.godot").is_file():
        raise SystemExit(f"Godot project.godot not found in {project_root}")

    destination_root = project_root / "assets" / "recovered"
    destination_root.mkdir(parents=True, exist_ok=True)

    imported = []
    for version, folder_name in VERSIONS.items():
        result = import_version(version, folder_name, recovery_root, destination_root)
        imported.append(result)
        print(
            f"{version}: copied {result['files_copied']} files; "
            f"skipped {result['files_skipped']} unsupported/invalid files"
        )
        for invalid_obj in result["invalid_obj_files_skipped"]:
            print(f"  skipped invalid OBJ (kept in raw recovery artifact): {invalid_obj}")

    manifest = {
        "project": "Amanda - Pilot Episodes (Godot Port)",
        "imported_at_utc": datetime.now(timezone.utc).isoformat(),
        "source_artifact": "Amanda-Deep-Recovery-UABEA-IL2CPP",
        "versions": imported,
    }
    manifest_path = project_root / "assets" / "recovery_manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    total = sum(item["files_copied"] for item in imported)
    print(f"Godot resource import complete: {total} files across {len(imported)} versions.")
    print(f"Manifest: {manifest_path}")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:  # Keep CI diagnostics readable.
        print(f"ERROR: {exc}", file=sys.stderr)
        raise
