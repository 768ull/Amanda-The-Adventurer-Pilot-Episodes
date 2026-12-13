from __future__ import annotations

import hashlib
import json
import shutil
import subprocess
import wave
from pathlib import Path, PureWindowsPath

import cv2
import imageio_ffmpeg
import numpy as np
import UnityPy
from PIL import Image

GAMES = Path("payload/Games")
ASSETS = Path("windows/launcher/Assets")
REVIEW = Path("review/collection-art")
ASSETS.mkdir(parents=True, exist_ok=True)
REVIEW.mkdir(parents=True, exist_ok=True)

VIDEO_VERSION = "v1.4.2"
VIDEO_CLIP_NAME = "LoopingBlueScreen"
VIDEO_TIME_SECONDS = 1.5
AUDIO_VERSION = "v1.4.2"
AUDIO_CLIP_NAME = "Daro the Explaro Loop"
GAME_ROOT = GAMES / VIDEO_VERSION


def extract_video_bytes() -> tuple[bytes, dict]:
    env = UnityPy.load(str(GAME_ROOT))
    matches = []
    for obj in env.objects:
        if obj.type.name != "VideoClip":
            continue
        clip = obj.read()
        if str(getattr(clip, "m_Name", "") or "").strip() == VIDEO_CLIP_NAME:
            matches.append(clip)

    if len(matches) != 1:
        raise RuntimeError(
            f"Expected exactly one Unity VideoClip named {VIDEO_CLIP_NAME}, found {len(matches)}"
        )

    clip = matches[0]
    ext = getattr(clip, "m_ExternalResources", None)
    if ext is None:
        raise RuntimeError(f"{VIDEO_CLIP_NAME} has no external Unity resource metadata")

    source = str(getattr(ext, "m_Source", "") or "")
    offset = int(getattr(ext, "m_Offset", 0))
    size = int(getattr(ext, "m_Size", 0))
    if not source or offset < 0 or size <= 0:
        raise RuntimeError("The Unity VideoClip resource reference is invalid.")

    resource_name = PureWindowsPath(source).name
    resource = next((p for p in GAME_ROOT.rglob(resource_name) if p.is_file()), None)
    if resource is None:
        raise FileNotFoundError(f"Unity video resource was not found: {source}")

    with resource.open("rb") as handle:
        handle.seek(offset)
        video = handle.read(size)
    if len(video) != size:
        raise RuntimeError(f"Short read while extracting {VIDEO_CLIP_NAME}.")

    return video, {
        "original_game_version": VIDEO_VERSION,
        "unity_video_clip": VIDEO_CLIP_NAME,
        "resource_file": str(resource.relative_to(GAME_ROOT)),
        "resource_offset": offset,
        "resource_size_bytes": size,
        "frame_timestamp_seconds": VIDEO_TIME_SECONDS,
    }


def remove_tv_overlay(source_path: Path, output_path: Path) -> dict:
    frame = cv2.imread(str(source_path), cv2.IMREAD_COLOR)
    if frame is None:
        raise RuntimeError("FFmpeg frame could not be opened as an image.")

    height, width = frame.shape[:2]
    if (width, height) != (540, 360):
        raise RuntimeError(f"Unexpected original TV frame size: {width}x{height}")

    # Exact OSD zones in the original 540x360 video frame:
    # PLAY, timecode, channel number and SLP tape indicator.
    mask = np.zeros((height, width), dtype=np.uint8)
    overlay_boxes = [
        (34, 24, 145, 83),    # PLAY
        (276, 27, 414, 77),   # --:--
        (31, 247, 160, 299),  # CH 03
        (30, 294, 120, 340),  # SLP
    ]
    for x1, y1, x2, y2 in overlay_boxes:
        cv2.rectangle(mask, (x1, y1), (x2, y2), 255, thickness=-1)

    # Inpaint only those on-screen display regions. The rest of the original
    # blue VHS static frame remains pixel-for-pixel untouched.
    cleaned = cv2.inpaint(frame, mask, 9, cv2.INPAINT_TELEA)
    if cleaned is None or cleaned.shape != frame.shape:
        raise RuntimeError("TV overlay removal did not produce a valid image.")

    # Verify that bright OSD glyphs are no longer present in their original zones.
    rgb = cv2.cvtColor(cleaned, cv2.COLOR_BGR2RGB)
    test_rois = [
        rgb[24:83, 34:145],
        rgb[27:77, 276:414],
        rgb[247:299, 31:160],
        rgb[294:340, 30:120],
    ]
    residual = 0
    for roi in test_rois:
        residual += int(np.count_nonzero((roi[:, :, 0] > 90) & (roi[:, :, 1] > 90)))
    if residual > 900:
        raise RuntimeError(f"Bright TV overlay pixels remain after cleanup: {residual}")

    cv2.imwrite(str(output_path), cleaned, [cv2.IMWRITE_PNG_COMPRESSION, 6])
    with Image.open(output_path) as img:
        img.verify()
    return {
        "source_frame": str(source_path),
        "output_file": str(output_path),
        "width": width,
        "height": height,
        "removed_overlays": ["PLAY", "timecode", "CH 03", "SLP"],
        "inpainting_method": "OpenCV Telea; original frame outside the OSD masks is preserved",
        "residual_bright_pixels_in_OSD_zones": residual,
        "output_size_bytes": output_path.stat().st_size,
    }


def extract_menu_music() -> dict:
    game_root = GAMES / AUDIO_VERSION
    env = UnityPy.load(str(game_root))
    matches = []
    for obj in env.objects:
        if obj.type.name != "AudioClip":
            continue
        clip = obj.read()
        if str(getattr(clip, "m_Name", "") or "").strip() == AUDIO_CLIP_NAME:
            matches.append(clip)

    if len(matches) != 1:
        raise RuntimeError(
            f"Expected exactly one original AudioClip named {AUDIO_CLIP_NAME}, found {len(matches)}"
        )

    samples = matches[0].samples
    if not samples:
        raise RuntimeError(f"The original AudioClip {AUDIO_CLIP_NAME} has no extractable sample.")

    sample_name, sample_bytes = next(iter(samples.items()))
    sample_bytes = bytes(sample_bytes)
    if len(sample_bytes) < 100_000:
        raise RuntimeError("Original soundtrack sample is unexpectedly small.")

    extracted = REVIEW / "menu-original-audio"
    extracted.mkdir(parents=True, exist_ok=True)
    suffix = Path(str(sample_name)).suffix.lower() or ".wav"
    source_audio = extracted / f"original-track{suffix}"
    source_audio.write_bytes(sample_bytes)

    output_audio = ASSETS / "Menu-Music.wav"
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()

    # MCI's waveaudio device needs a standard PCM WAV. If UnityPy already
    # returned that format, preserve the sample bytes; otherwise convert it.
    is_pcm_wav = False
    try:
        with wave.open(str(source_audio), "rb") as wav:
            is_pcm_wav = (
                wav.getcomptype() == "NONE"
                and wav.getnchannels() in (1, 2)
                and wav.getsampwidth() in (1, 2, 3, 4)
            )
            source_params = {
                "channels": wav.getnchannels(),
                "sample_rate": wav.getframerate(),
                "sample_width_bytes": wav.getsampwidth(),
                "duration_seconds": round(wav.getnframes() / wav.getframerate(), 3),
                "compression": wav.getcomptype(),
            }
    except (wave.Error, EOFError):
        source_params = {}

    # Attenuate the original track to a medium level and normalize it to PCM
    # so Windows' waveform-audio device can play it without a volume API.
    command = [
        ffmpeg, "-hide_banner", "-loglevel", "error",
        "-i", str(source_audio), "-vn", "-af", "volume=0.44",
        "-ac", "2", "-ar", "48000", "-c:a", "pcm_s16le",
        "-y", str(output_audio)
    ]
    process = subprocess.run(command, capture_output=True, text=True)
    if process.returncode != 0:
        raise RuntimeError(f"Could not convert the original music to medium-volume PCM WAV:\n{process.stderr[-3000:]}")

    with wave.open(str(output_audio), "rb") as wav:
        duration = wav.getnframes() / wav.getframerate()
        details = {
            "channels": wav.getnchannels(),
            "sample_rate": wav.getframerate(),
            "sample_width_bytes": wav.getsampwidth(),
            "duration_seconds": round(duration, 3),
            "compression": wav.getcomptype(),
        }
        if wav.getcomptype() != "NONE" or duration < 45:
            raise RuntimeError(f"Unexpected menu music WAV format or duration: {details}")

    return {
        "original_game_version": AUDIO_VERSION,
        "unity_audio_clip": AUDIO_CLIP_NAME,
        "unity_sample_name": str(sample_name),
        "original_sample_sha256": hashlib.sha256(sample_bytes).hexdigest(),
        "original_sample_size_bytes": len(sample_bytes),
        "source_wav_details": source_params,
        "installed_file": str(output_audio),
        "installed_file_size_bytes": output_audio.stat().st_size,
        "installed_wav_details": details,
        "playback": "original track attenuated to 44% PCM volume; MCI waveform audio is restarted at end-of-file; M toggles it",
    }


def main() -> None:
    video_bytes, video_metadata = extract_video_bytes()
    extracted_video = REVIEW / "LoopingBlueScreen-original.mp4"
    extracted_video.write_bytes(video_bytes)

    source_frame = REVIEW / "LoopingBlueScreen-original-frame.png"
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    command = [
        ffmpeg, "-hide_banner", "-loglevel", "error",
        "-ss", str(VIDEO_TIME_SECONDS),
        "-i", str(extracted_video),
        "-map", "0:v:0", "-frames:v", "1", "-an", "-y", str(source_frame)
    ]
    result = subprocess.run(command, capture_output=True, text=True)
    if result.returncode != 0:
        raise RuntimeError(f"FFmpeg could not decode the original TV frame:\n{result.stderr[-3000:]}")

    background_metadata = remove_tv_overlay(source_frame, ASSETS / "TV-Static.png")
    music_metadata = extract_menu_music()

    report = {
        "background": {**video_metadata, **background_metadata},
        "music": music_metadata,
        "verification": "Both assets were extracted from original Unity resources. The TV overlay text was removed; the soundtrack bytes come from the original AudioClip."
    }
    (ASSETS / "Artwork-selection-report.json").write_text(
        json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8"
    )
    print(json.dumps(report, indent=2, ensure_ascii=False), flush=True)


if __name__ == "__main__":
    main()
