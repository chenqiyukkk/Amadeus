from pathlib import Path
from PIL import Image,ImageDraw
from concurrent.futures import ThreadPoolExecutor
import json,os,sys
os.chdir(Path(__file__).parent)
work=Path('work/extra')
verify='--verify' in sys.argv
w,h=480,800
idle=Image.open('idle.webp').crop((0,0,w,h)).convert('RGBA')
if verify:
    clips=json.loads(Path('extra.js').read_text().split('=',1)[1].strip().rstrip(';'))
else:
    counts=json.loads((work/'nod.json').read_text())['info']['counts']
    clips={c:dict(src=c+'.webp',cols=(n+4)//5,count=n) for c,n in counts.items()}
def process(c):
    d=clips[c]
    k,n=d['cols'],d['count']
    path=Path(d['src'])
    size=(k*w,((n+k-1)//k)*h)
    assert max(size)<=4096
    if not verify:
        sheet=Image.new('RGBA',size)
        for i in range(n):
            with Image.open(work/f'{c}{i}.png') as frame:
                f=frame.convert('RGBA').resize((w,h),Image.Resampling.LANCZOS)
                sheet.paste(f,(i%k*w,i//k*h))
        if not path.exists() or Image.open(path).convert('RGBA').tobytes()!=sheet.tobytes():
            path=work/path
            sheet.save(path,lossless=True,exact=True,method=2)
    decoded=Image.open(path)
    assert decoded.mode=='RGBA' and decoded.size==size
    if not verify: assert decoded.tobytes()==sheet.tobytes()
    strip=Image.new('RGB',(8*180,318),'#b7cbd4')
    draw=ImageDraw.Draw(strip)
    samples=[round(f*(n-1)) for f in [0,.14,.24,.35,.5,.64,.81,1]]
    pad=480
    for i in range(n):
        x,y=i%k*w,i//k*h
        img=decoded.crop((x,y,x+w,y+h))
        alpha=img.getchannel('A')
        l,t,r,b=alpha.getbbox()
        assert alpha.getextrema()==(0,255) and b==783 and min(l,t,w-r,h-b)>0,(c,i,l,t,r,b)
        pad=min(pad,l,t,w-r,h-b)
        if i in (0,n-1): assert img.tobytes()==idle.tobytes(),(c,i)
        if i in samples:
            x=samples.index(i)*180
            thumb=img.resize((180,300),Image.Resampling.LANCZOS)
            strip.paste(thumb,(x,18),thumb)
            draw.text((x+7,3),f'{c}  {i:02}',fill='#1f3545')
    if not verify and path.parent==work: path.replace(d['src'])
    print(c,n,size,pad,flush=True)
    return strip,dict(frames=n,size=size,minPadding=pad,footBaseline=783,exactIdleEndpoints=True)
out=Image.new('RGB',(1440,len(clips)*318))
stats={}
with ThreadPoolExecutor(2) as pool:
    for row,(c,(strip,report)) in enumerate(zip(clips,pool.map(process,clips))):
        out.paste(strip,(0,row*318))
        stats[c]=report
if not verify:
    out.save('extra-preview.jpg',quality=94)
    Path('extra-verification.json').write_text(json.dumps(stats,indent=2))
    Path('extra.js').write_text('window.AMA_EXTRA='+json.dumps(clips,indent=2)+';\n')
print('OK',sum(s['frames'] for s in stats.values()))
