from __future__ import annotations
import json, subprocess
from pathlib import Path, PureWindowsPath
import UnityPy
from PIL import Image, ImageDraw, ImageFont
import imageio_ffmpeg

ROOT=Path("payload/Games")
OUT=Path("review/BlueScreen-videos")
FRAMES=OUT/"frames"
FRAMES.mkdir(parents=True,exist_ok=True)
TARGETS={"Transition_VHSBlueScreen":"v1","LoopingBlueScreen":"v1.4.2"}
records=[]

for target,version in TARGETS.items():
    root=ROOT/version
    if not root.exists():
        raise SystemExit(f"Missing original version directory: {root}")
    env=UnityPy.load(str(root))
    found=False
    for obj in env.objects:
        if obj.type.name!="VideoClip": continue
        try:
            data=obj.read()
            name=str(getattr(data,"m_Name","") or "").strip()
            if name != target: continue
            ext=getattr(data,"m_ExternalResources",None)
            if ext is None: raise RuntimeError(f"{target} has no external video resource")
            source=str(getattr(ext,"m_Source","") or "")
            offset=int(getattr(ext,"m_Offset",0))
            size=int(getattr(ext,"m_Size",0))
            resource=next((p for p in root.rglob(PureWindowsPath(source).name) if p.is_file()),None)
            if resource is None: raise FileNotFoundError(f"Could not find Unity resource file {source}")
            with resource.open("rb") as fh:
                fh.seek(offset)
                video_bytes=fh.read(size)
            if len(video_bytes)!=size:
                raise RuntimeError(f"Short read for {target}: expected {size}, got {len(video_bytes)}")
            output=OUT/f"{target}-{version}.mp4"
            output.write_bytes(video_bytes)
            found=True
            records.append({"name":target,"version":version,"source_resource":str(resource.relative_to(root)),"offset":offset,"size_bytes":size,"extracted":str(output)})
            print(f"Extracted {target} from {version}: {size} bytes",flush=True)
            break
        except Exception as exc:
            raise RuntimeError(f"Could not extract target video {target}: {exc}") from exc
    if not found:
        raise SystemExit(f"VideoClip {target} not found in original {version} assets")

ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
for rec in records:
    video=Path(rec["extracted"])
    prefix=FRAMES/f"{rec['name']}-{rec['version']}"
    # Sample the video at 2 frames per second to inspect the full visual cycle.
    cmd=[ffmpeg,"-hide_banner","-loglevel","error","-i",str(video),"-vf","fps=2,scale=480:-2","-q:v","3","-y",str(prefix)+"-%03d.jpg"]
    result=subprocess.run(cmd,capture_output=True,text=True)
    if result.returncode:
        raise RuntimeError(f"ffmpeg could not decode {video.name}: {result.stderr[-2000:]}")
    files=sorted(FRAMES.glob(prefix.name+"-*.jpg"))
    if not files:
        raise RuntimeError(f"No frames extracted from {video.name}")
    rec["sample_frames"]=len(files)
    rec["preview_files"]=[str(p) for p in files]

# Contact sheet for direct visual confirmation.
thumbs=[]
for rec in records:
    for p in rec["preview_files"]:
        im=Image.open(p).convert("RGB")
        im.thumbnail((480,270),Image.Resampling.LANCZOS)
        thumbs.append((rec["name"]+" / "+rec["version"]+" / "+Path(p).stem.split("-")[-1],im))
cols=3
cell_w,cell_h=500,310
rows=(len(thumbs)+cols-1)//cols
canvas=Image.new("RGB",(cols*cell_w,rows*cell_h),(8,12,20))
draw=ImageDraw.Draw(canvas)
try: ft=ImageFont.truetype("arial.ttf",16)
except Exception: ft=ImageFont.load_default()
for i,(label,im) in enumerate(thumbs):
    x=(i%cols)*cell_w+10; y=(i//cols)*cell_h+8
    canvas.paste(im,(x,y))
    draw.text((x,y+274),label,fill=(255,255,255),font=ft)
canvas.save(OUT/"BlueScreen-video-contact-sheet.jpg",quality=92)
(OUT/"video-extraction-report.json").write_text(json.dumps(records,indent=2,ensure_ascii=False),encoding="utf-8")
print("Extracted and decoded both original blue-screen videos.",flush=True)
