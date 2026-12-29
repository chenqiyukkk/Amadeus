from exprData import *
from PIL import ImageDraw
import sys
meta=load('expression')
atlas=Image.open(meta['src']).convert('RGBA')
out=Image.new('RGB',(4*236,140*len(meta['clips'])),'#93acbf')
draw=ImageDraw.Draw(out)
report={}
for row,(c,entries) in enumerate(meta['clips'].items()):
    d=clips[c];sheet=Image.open(d['src'])
    assert len(entries)==d['count']
    eyeMin=10000;mouthMin=10000;maxError=0
    for i,e in enumerate(entries):
        cell=e['cell'];x=e['x'];y=e['y'];h=e['split']
        u=cell%meta['cols']*meta['width'];v=cell//meta['cols']*meta['height']
        assert 0<=x<=384 and 0<=y<=720 and h==40
        sx=i%d['cols']*480;sy=i//d['cols']*800
        base=sheet.crop((sx+x,sy+y,sx+x+96,sy+y+80))
        combined=base.copy()
        variants=[base]
        for j in range(2):
            patch=atlas.crop((u,v+j*h,u+96,v+j*h+h))
            assert patch.getchannel('A').getextrema()[0]==0
            result=base.copy();result.alpha_composite(patch,(0,j*h))
            combined.alpha_composite(patch,(0,j*h))
            variants.append(result)
            changed=np.max(abs(np.asarray(base,dtype='int16')-np.asarray(result)),axis=2)>25
            if j==0:eyeMin=min(eyeMin,int(changed.sum()))
            else:mouthMin=min(mouthMin,int(changed.sum()))
            if '--source' in sys.argv:
                source=Image.open(work/f"{c}{i}{['eye','mouth'][j]}.png").resize((240,280),Image.Resampling.LANCZOS)
                target=source.crop((x-120,y,x-24,y+80))
                diff=np.max(abs(np.asarray(target,dtype='int16')-np.asarray(result)),axis=2)
                maxError=max(maxError,int(diff[np.asarray(target)[:,:,3]==255].max(initial=0)))
        variants.append(combined)
        if i=={'nod':7,'shake':11,'idle':0,'bow':12}.get(c,len(entries)//2):
            for col,im in enumerate(variants):
                thumb=im.resize((144,120),Image.Resampling.LANCZOS)
                out.paste(thumb,(236*col+48,140*row+20),thumb)
                draw.text((236*col+47,140*row+2),f"{c} {i}  "+['base','eye','mouth','both'][col],fill='#172b45')
    assert mouthMin>=10
    if c=='idle':assert eyeMin>100
    report[c]=dict(count=len(entries),minEyePixels=eyeMin,minMouthPixels=mouthMin)
    if '--source' in sys.argv:report[c]['maxOpaqueChannelError']=maxError
    print(c,report[c],flush=True)
out.save('expression-preview.png')
Path('expression-check.json').write_text(json.dumps(report,indent=2))
