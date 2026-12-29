from pathlib import Path
from PIL import Image, ImageChops
import json,os
os.chdir(Path(__file__).parent)
def metadata(c):
    return json.loads(Path('work/'+c+'.json').read_text())
info=metadata('idle')['info']
w,h=info['width'],info['height']
clips={}
summary={}
samples=Image.new('RGB',(8*144,7*240),'#a5b9c8')
def frame(c,i):
    return Image.open(f'work/{c}{i}.png').convert('RGBA').resize((w,h),Image.Resampling.LANCZOS)
def same(a,b):
    return ImageChops.difference(a,b).getbbox(alpha_only=False) is None
for row,(c,n) in enumerate(info['counts'].items()):
    data=metadata(c)['data']
    assert len(data)==n+1
    cols=4 if c=='idle' else 6 if n<=24 else 8
    sheet=Image.new('RGBA',(cols*w,((n+cols-1)//cols)*h))
    assert max(sheet.size)<=4096
    clips[c]=dict(src=c+'.webp',cols=cols,count=n)
    boxes=[]
    for i in range(n):
        img=frame(c,i)
        a=img.getchannel('A')
        assert a.getextrema()==(0,255)
        x,y,r,b=a.getbbox()
        assert min(x,y,w-r,h-b)>0
        boxes.append((x,y,r,b))
        sheet.paste(img,(i%cols*w,i//cols*h))
    if c.startswith('walk'):
        stride=.64*info['scale']
        clips[c]['stridePx']=stride
        sign=-1 if c.endswith('Left') else 1
        err=max(abs(data[i][s][0]-data[k][s][0]+sign*(i-k)*stride/n)
                for k,s in [(0,'R' if sign<0 else 'L'),(12,'L' if sign<0 else 'R')] for i in range(k,k+13))
        assert err<1
        print(c,'stance drift',round(err,3))
        summary[c]={'driftPx':round(err,3)}
    else:
        assert same(frame(c,0),frame('idle',0)),c
    if c.startswith('turn'):
        assert same(frame(c,n-1),frame(c.replace('turn','walk'),0)),c
    else:
        assert same(frame(c,0),frame(c,n if c=='idle' or c.startswith('walk') else n-1)),c
    if c=='reach':
        Path('palm.json').write_text(json.dumps(dict(contact=19,xy=[d['palm'] for d in data[:n]])))
    assert all(z[3]==783 for z in boxes)
    target=Path(c+'.webp')
    if not target.exists() or not same(Image.open(target).convert('RGBA'),sheet):
        tmp=Path('work')/target
        sheet.save(tmp,lossless=True,exact=True,method=2)
        tmp.replace(target)
    decoded=Image.open(c+'.webp').convert('RGBA')
    assert same(decoded,sheet)
    for j in range(8):
        k=round(j*(n-1)/7)
        x,y=k%cols*w,k//cols*h
        thumb=decoded.crop((x,y,x+w,y+h)).resize((144,240),Image.Resampling.LANCZOS)
        samples.paste(thumb,(144*j,240*row),thumb)
    summary.setdefault(c,{}).update(size=sheet.size,frames=n,bottom=[min(z[3] for z in boxes),max(z[3] for z in boxes)],padding=min(min(x,y,w-r,h-b) for x,y,r,b in boxes))
    print(c,summary[c],flush=True)
samples.save('preview.jpg',quality=94)
Path('verification.json').write_text(json.dumps(summary,indent=2))
Path('manifest.js').write_text('window.AMA_BODY = '+json.dumps(dict(width=w,height=h,fps=24,clips=clips),indent=2)+';\n')

