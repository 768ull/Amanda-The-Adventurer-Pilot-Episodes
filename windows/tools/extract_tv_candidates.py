from __future__ import annotations
import hashlib, json, math, re, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import UnityPy

ROOT = Path("payload/Games")
OUT = Path("review")
CAND = OUT / "tv-candidates"
CAND.mkdir(parents=True, exist_ok=True)

def font(size=14):
    try: return ImageFont.truetype("arial.ttf", size)
    except Exception: return ImageFont.load_default()

candidates=[]
seen=set()
for version_dir in sorted(p for p in ROOT.iterdir() if p.is_dir()):
    print(f"Scanning Unity assets: {version_dir.name}", flush=True)
    env=UnityPy.load(str(version_dir))
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        try:
            tex=obj.read()
            im=tex.image
            if im is None or im.width < 96 or im.height < 64:
                continue
            im=im.convert("RGB")
            ratio=im.width/im.height
            sample=im.resize((48, max(1, round(48/ratio))))
            px=list(sample.getdata())
            n=len(px)
            blue=sum(1 for r,g,b in px if b > 28 and b > r*1.10 and b > g*1.02)/n
            blue_mean=sum(b for r,g,b in px)/n
            variance=sum((b-blue_mean)**2 for r,g,b in px)/n
            # Blue CRT imagery tends to be strongly blue-weighted, landscape, and textured.
            score=blue*100 + min(variance/500, 18)
            if 1.45 <= ratio <= 2.05: score += 20
            if 1.70 <= ratio <= 1.85: score += 12
            if im.width >= 512: score += 6
            name=str(getattr(tex, "name", "") or "unnamed")
            if re.search(r"tv|television|static|snow|noise|screen|crt|blue", name, re.I): score += 20
            raw=im.tobytes()
            digest=hashlib.sha1(raw).hexdigest()
            if digest in seen: continue
            seen.add(digest)
            candidates.append((score,version_dir.name,name,im.copy(),(im.width,im.height),digest))
        except Exception as e:
            print(f"Texture skipped ({version_dir.name}): {e}", flush=True)

candidates.sort(key=lambda x:x[0], reverse=True)
top=candidates[:48]
if not top:
    raise SystemExit("No extractable Unity Texture2D image found.")

rows=[]
for index,(score,version,name,im,size,digest) in enumerate(top,1):
    filename=f"TV-candidate-{index:02d}.png"
    # Keep the original resolution of candidates for a later exact selection.
    im.save(CAND/filename)
    rows.append({"rank":index,"score":round(score,2),"version":version,"name":name,"size":size,"sha1":digest,"file":filename})

# 8 candidates per sheet, each preview 320x180 plus label.
for sheet in range(math.ceil(len(top)/8)):
    subset=top[sheet*8:(sheet+1)*8]
    canvas=Image.new("RGB",(4*340,2*220),(10,14,24))
    d=ImageDraw.Draw(canvas)
    for j,item in enumerate(subset):
        score,version,name,im,size,digest=item
        thumb=im.copy()
        thumb.thumbnail((320,180),Image.Resampling.LANCZOS)
        x=(j%4)*340+10; y=(j//4)*220+8
        canvas.paste(thumb,(x,y))
        label=f"#{sheet*8+j+1:02d} {version} | {size[0]}x{size[1]}"
        d.text((x,y+183),label,fill=(255,255,255),font=font(13))
        d.text((x,y+198),name[:42],fill=(130,210,255),font=font(11))
    canvas.save(OUT/f"TV-contact-sheet-{sheet+1:02d}.jpg",quality=90)

(OUT/"TV-candidate-index.json").write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding="utf-8")
(OUT/"TV-extraction-report.txt").write_text(
    f"Scanned all original Windows releases: {len(list(ROOT.iterdir()))} game version folders.\n"
    f"Unique extractable Texture2D images: {len(candidates)}\n"
    f"Top-ranked candidates saved at original resolution: {len(top)}\n"
    "NOTE: ranking is only a visual-search aid; the exact TV static frame must be visually confirmed before packaging.\n",
    encoding="utf-8")
print(f"Extracted {len(candidates)} unique textures; saved {len(top)} top candidates.",flush=True)
