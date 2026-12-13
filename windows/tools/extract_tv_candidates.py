from __future__ import annotations
import hashlib, json, math, re, collections
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import UnityPy

ROOT = Path("payload/Games")
OUT = Path("review")
CAND = OUT / "tv-candidates"
CAND.mkdir(parents=True, exist_ok=True)
INVENTORY = []
OBJECTS = collections.Counter()
NAMED_OBJECTS = []
candidates=[]
seen=set()

def font(size=13):
    try: return ImageFont.truetype("arial.ttf", size)
    except Exception: return ImageFont.load_default()

def add_image(version, name, im, source_type):
    if im is None or im.width < 64 or im.height < 48: return
    im = im.convert("RGB")
    ratio=im.width/im.height
    sample=im.resize((48, max(1, round(48/ratio))))
    px=list(sample.getdata())
    n=len(px)
    blue=sum(1 for r,g,b in px if b > 28 and b > r*1.10 and b > g*1.02)/n
    blue_mean=sum(b for r,g,b in px)/n
    variance=sum((b-blue_mean)**2 for r,g,b in px)/n
    score=blue*100 + min(variance/500, 18)
    if 1.45 <= ratio <= 2.05: score += 20
    if 1.70 <= ratio <= 1.85: score += 12
    if im.width >= 512: score += 6
    if re.search(r"tv|television|static|snow|noise|screen|crt|blue|monitor|broadcast", name, re.I): score += 20
    digest=hashlib.sha1(im.tobytes()).hexdigest()
    if digest in seen: return
    seen.add(digest)
    candidates.append((score,version,name,im.copy(),(im.width,im.height),digest,source_type))

# Inventory loose files, especially StreamingAssets and media.
for version_dir in sorted(p for p in ROOT.iterdir() if p.is_dir()):
    print(f"Scanning files and Unity assets: {version_dir.name}", flush=True)
    for f in version_dir.rglob("*"):
        if not f.is_file(): continue
        rel=str(f.relative_to(version_dir))
        size=f.stat().st_size
        ext=f.suffix.lower()
        if ext in {".mp4",".webm",".mov",".ogv",".avi",".m4v",".ogv",".mpg",".mpeg",".mkv"} or re.search(r"tv|static|snow|noise|screen|monitor|intro|menu|video", rel, re.I):
            INVENTORY.append({"version":version_dir.name,"path":rel,"size":size,"extension":ext})
        if ext in {".png",".jpg",".jpeg",".bmp",".tga",".gif",".webp"}:
            try: add_image(version_dir.name,rel,Image.open(f),"loose-file")
            except Exception: pass
    env=UnityPy.load(str(version_dir))
    for obj in env.objects:
        kind=obj.type.name
        OBJECTS[kind]+=1
        try:
            data=obj.read()
            name=str(getattr(data,"name",None) or getattr(data,"m_Name",None) or "")
            if re.search(r"tv|television|static|snow|noise|screen|crt|blue|monitor|broadcast|menu|intro|video",name,re.I):
                attrs=[x for x in dir(data) if not x.startswith("_")]
                NAMED_OBJECTS.append({"version":version_dir.name,"type":kind,"name":name,"attrs":attrs[:90]})
            if kind in {"Texture2D","Sprite","RenderTexture","Cubemap"}:
                im=getattr(data,"image",None)
                if im is not None:
                    add_image(version_dir.name,name or "unnamed",im,kind)
            if kind=="VideoClip":
                attrs={k:repr(getattr(data,k,None))[:600] for k in ["name","m_Name","m_OriginalPath","m_VideoData","m_ExternalResources"]}
                NAMED_OBJECTS.append({"version":version_dir.name,"type":kind,"name":name,"video_fields":attrs})
        except Exception as e:
            if kind in {"VideoClip","Sprite","RenderTexture"}:
                NAMED_OBJECTS.append({"version":version_dir.name,"type":kind,"error":str(e)[:300]})

candidates.sort(key=lambda x:x[0], reverse=True)
top=candidates[:81]
rows=[]
for index,(score,version,name,im,size,digest,source_type) in enumerate(top,1):
    filename=f"TV-candidate-{index:02d}.png"
    im.save(CAND/filename)
    rows.append({"rank":index,"score":round(score,2),"version":version,"name":name,"source_type":source_type,"size":size,"sha1":digest,"file":filename})

for sheet in range(math.ceil(len(top)/8)):
    subset=top[sheet*8:(sheet+1)*8]
    canvas=Image.new("RGB",(4*340,2*220),(10,14,24))
    d=ImageDraw.Draw(canvas)
    for j,item in enumerate(subset):
        score,version,name,im,size,digest,source_type=item
        thumb=im.copy(); thumb.thumbnail((320,180),Image.Resampling.LANCZOS)
        x=(j%4)*340+10; y=(j//4)*220+8
        canvas.paste(thumb,(x,y))
        d.text((x,y+183),f"#{sheet*8+j+1:02d} {version} | {size[0]}x{size[1]} | {source_type}",fill=(255,255,255),font=font(12))
        d.text((x,y+198),name[:42],fill=(130,210,255),font=font(11))
    canvas.save(OUT/f"TV-contact-sheet-{sheet+1:02d}.jpg",quality=90)

(OUT/"TV-candidate-index.json").write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding="utf-8")
(OUT/"Unity-object-types.json").write_text(json.dumps(dict(OBJECTS.most_common()),ensure_ascii=False,indent=2),encoding="utf-8")
(OUT/"Unity-named-TV-video-objects.json").write_text(json.dumps(NAMED_OBJECTS,ensure_ascii=False,indent=2),encoding="utf-8")
(OUT/"loose-media-and-named-files.json").write_text(json.dumps(INVENTORY,ensure_ascii=False,indent=2),encoding="utf-8")
(OUT/"TV-extraction-report.txt").write_text(
    f"Original game version folders scanned: {len(list(ROOT.iterdir()))}\\n"
    f"All image candidates found (Unity textures/sprites/render textures plus loose images): {len(candidates)}\\n"
    f"Image candidates saved at original resolution: {len(top)}\\n"
    f"Unity object types: {len(OBJECTS)}\\n"
    f"Video/suspicious loose files: {len(INVENTORY)}\\n"
    f"Unity objects with relevant names or video metadata: {len(NAMED_OBJECTS)}\\n"
    "Ranking is a search aid only; final TV frame still requires visual confirmation.\\n",
    encoding="utf-8")
print(f"Extracted {len(candidates)} unique images; counted {sum(OBJECTS.values())} Unity objects.",flush=True)
