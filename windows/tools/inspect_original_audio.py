from __future__ import annotations

import hashlib
import json
import re
from pathlib import Path
from typing import Any

import UnityPy
from mutagen import File as MutagenFile

ROOT = Path("payload/Games")
OUT = Path("review/original-audio")
OUT.mkdir(parents=True, exist_ok=True)
CANDIDATE_DIR = OUT / "named-candidates"
CANDIDATE_DIR.mkdir(parents=True, exist_ok=True)

KEYWORDS = re.compile(r"end|ending|final|credit|theme|music|song|track|bgm|ost|victory|complete|menu", re.I)


def safe_name(value: str) -> str:
    cleaned = re.sub(r"[^A-Za-z0-9._-]+", "_", value).strip("._-")
    return cleaned[:90] or "unnamed-audio"


def duration_seconds(path: Path) -> float | None:
    try:
        media = MutagenFile(path)
        if media is not None and getattr(media, "info", None) is not None:
            length = getattr(media.info, "length", None)
            return round(float(length), 3) if length is not None else None
    except Exception:
        pass
    return None


def main() -> None:
    inventory: list[dict[str, Any]] = []
    hashes: dict[str, str] = {}
    errors: list[dict[str, str]] = []
    for version_dir in sorted(p for p in ROOT.iterdir() if p.is_dir()):
        print(f"Scanning AudioClip assets in {version_dir.name}...", flush=True)
        env = UnityPy.load(str(version_dir))
        for index, obj in enumerate(env.objects):
            if obj.type.name != "AudioClip":
                continue
            try:
                clip = obj.read()
                clip_name = str(getattr(clip, "m_Name", "") or f"AudioClip-{index}")
                samples = clip.samples
                if not samples:
                    inventory.append({
                        "version": version_dir.name,
                        "name": clip_name,
                        "asset_index": index,
                        "status": "no-extractable-samples",
                        "channels": getattr(clip, "m_Channels", None),
                        "frequency": getattr(clip, "m_Frequency", None),
                        "sample_count": getattr(clip, "m_SampleCount", None),
                        "compression": getattr(clip, "m_CompressionFormat", None),
                    })
                    continue

                for sub_index, (sample_name, raw) in enumerate(samples.items()):
                    data = bytes(raw)
                    digest = hashlib.sha256(data).hexdigest()
                    ext = Path(str(sample_name)).suffix.lower()
                    if ext not in {".wav", ".ogg", ".m4a"}:
                        ext = ".audio"
                    relpath = hashes.get(digest)
                    if relpath is None:
                        filename = f"{safe_name(version_dir.name)}_{safe_name(clip_name)}_{index:04d}_{sub_index:02d}{ext}"
                        target = CANDIDATE_DIR / filename
                        target.write_bytes(data)
                        relpath = str(target.relative_to(OUT)).replace("\\", "/")
                        hashes[digest] = relpath
                        audio_duration = duration_seconds(target)
                        if target.stat().st_size == 0:
                            raise RuntimeError("extracted audio file is empty")
                    else:
                        target = OUT / relpath
                        audio_duration = duration_seconds(target)

                    inventory.append({
                        "version": version_dir.name,
                        "name": clip_name,
                        "sample_name": str(sample_name),
                        "asset_index": index,
                        "sample_index": sub_index,
                        "format": ext.lstrip("."),
                        "size_bytes": len(data),
                        "sha256": digest,
                        "duration_seconds": audio_duration,
                        "channels": getattr(clip, "m_Channels", None),
                        "frequency": getattr(clip, "m_Frequency", None),
                        "sample_count": getattr(clip, "m_SampleCount", None),
                        "compression": getattr(clip, "m_CompressionFormat", None),
                        "exported_file": relpath,
                        "name_matches_end_music_keywords": bool(KEYWORDS.search(clip_name + " " + str(sample_name))),
                    })
            except Exception as exc:
                message = str(exc)[:1000]
                errors.append({"version": version_dir.name, "asset_index": str(index), "error": message})
                inventory.append({
                    "version": version_dir.name,
                    "asset_index": index,
                    "status": "extract-error",
                    "error": message,
                })

    inventory.sort(key=lambda row: (
        not bool(row.get("name_matches_end_music_keywords")),
        -(row.get("duration_seconds") or 0),
        -int(row.get("size_bytes") or 0),
    ))
    (OUT / "audio-inventory.json").write_text(
        json.dumps(inventory, indent=2, ensure_ascii=False), encoding="utf-8"
    )
    (OUT / "audio-inventory.txt").write_text(
        "\n".join(
            f"{row.get('version')} | {row.get('name')} | {row.get('duration_seconds')} s | "
            f"{row.get('format')} | {row.get('size_bytes')} bytes | "
            f"candidate={row.get('name_matches_end_music_keywords')} | {row.get('exported_file')}"
            for row in inventory
        ),
        encoding="utf-8",
    )
    (OUT / "audio-extraction-errors.json").write_text(
        json.dumps(errors, indent=2, ensure_ascii=False), encoding="utf-8"
    )
    print(
        f"Found {len(inventory)} AudioClip sample entries, exported {len(hashes)} unique files, "
        f"with {len(errors)} extraction errors.",
        flush=True,
    )


if __name__ == "__main__":
    main()
