from __future__ import annotations

import json
import subprocess
from pathlib import Path, PureWindowsPath

import imageio_ffmpeg
import UnityPy
from PIL import Image

GAMES = Path("payload/Games")
ASSETS = Path("windows/launcher/Assets")
REVIEW = Path("review/collection-art")
ASSETS.mkdir(parents=True, exist_ok=True)
REVIEW.mkdir(parents=True, exist_ok=True)

VERSION = "v1.4.2"
CLIP_NAME = "LoopingBlueScreen"
FRAME_TIME_SECONDS = 1.5
GAME_ROOT = GAMES / VERSION


def read_video_clip() -> tuple[bytes, dict]:
    if not GAME_ROOT.exists():
        raise FileNotFoundError(f"Missing original game files: {GAME_ROOT}")

    env = UnityPy.load(str(GAME_ROOT))
    matches = []
    for obj in env.objects:
        if obj.type.name != "VideoClip":
            continue
        data = obj.read()
        name = str(getattr(data, "m_Name", "") or "").strip()
        if name == CLIP_NAME:
            matches.append(data)

    if len(matches) != 1:
        raise RuntimeError(
            f"Expected exactly one original Unity VideoClip named {CLIP_NAME}, found {len(matches)}"
        )

    clip = matches[0]
    ext = getattr(clip, "m_ExternalResources", None)
    if ext is None:
        raise RuntimeError(f"{CLIP_NAME} has no external Unity resource metadata")

    source = str(getattr(ext, "m_Source", "") or "")
    offset = int(getattr(ext, "m_Offset", 0))
    size = int(getattr(ext, "m_Size", 0))
    if not source or offset < 0 or size <= 0:
        raise RuntimeError(
            f"Invalid Unity video resource metadata: source={source!r}, offset={offset}, size={size}"
        )

    resource_name = PureWindowsPath(source).name
    resource_file = next((p for p in GAME_ROOT.rglob(resource_name) if p.is_file()), None)
    if resource_file is None:
        raise FileNotFoundError(f"Could not locate original Unity video resource: {source}")

    with resource_file.open("rb") as handle:
        handle.seek(offset)
        video_bytes = handle.read(size)

    if len(video_bytes) != size:
        raise RuntimeError(
            f"Could not read the complete video stream: wanted {size} bytes, got {len(video_bytes)}"
        )

    metadata = {
        "original_game_version": VERSION,
        "unity_video_clip": CLIP_NAME,
        "original_video_path": str(getattr(clip, "m_OriginalPath", "") or ""),
        "resource_file": str(resource_file.relative_to(GAME_ROOT)),
        "resource_offset": offset,
        "resource_size_bytes": size,
        "frame_timestamp_seconds": FRAME_TIME_SECONDS,
    }
    return video_bytes, metadata


def main() -> None:
    video_bytes, metadata = read_video_clip()
    temporary_video = REVIEW / "LoopingBlueScreen-original.mp4"
    temporary_video.write_bytes(video_bytes)

    output_image = ASSETS / "TV-Static.png"
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    command = [
        ffmpeg,
        "-hide_banner",
        "-loglevel", "error",
        "-ss", str(FRAME_TIME_SECONDS),
        "-i", str(temporary_video),
        "-map", "0:v:0",
        "-frames:v", "1",
        "-an",
        "-y", str(output_image),
    ]
    process = subprocess.run(command, capture_output=True, text=True)
    if process.returncode != 0:
        raise RuntimeError(f"FFmpeg failed to extract the original frame:\n{process.stderr[-4000:]}")

    if not output_image.exists() or output_image.stat().st_size < 10_000:
        raise RuntimeError("The original TV frame PNG is missing or unexpectedly small.")

    with Image.open(output_image) as frame:
        frame.verify()
    with Image.open(output_image) as frame:
        metadata["frame_width"] = frame.width
        metadata["frame_height"] = frame.height
        metadata["frame_format"] = frame.format
        if (frame.width, frame.height) != (540, 360):
            raise RuntimeError(
                f"Unexpected original frame dimensions: {frame.width}x{frame.height}; expected 540x360"
            )

    metadata["output_file"] = str(output_image)
    metadata["output_size_bytes"] = output_image.stat().st_size
    metadata["verification"] = "Decoded directly from the original Unity VideoClip resource; no generated replacement."
    (ASSETS / "Artwork-selection-report.json").write_text(
        json.dumps(metadata, indent=2, ensure_ascii=False), encoding="utf-8"
    )
    print(json.dumps(metadata, indent=2, ensure_ascii=False), flush=True)


if __name__ == "__main__":
    main()
