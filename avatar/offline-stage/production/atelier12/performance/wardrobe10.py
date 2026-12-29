"""Validate the independent, transparent wardrobe sequences at matching time codes."""
from pathlib import Path
import os,sys,json,csv,hashlib
import cv2,numpy as np
cv2.setNumThreads(2)
base=Path(__file__).resolve().parents[2]
root=base/'Frames'
audit=base/'audit'
def load(x):
    return json.loads(x.read_text(encoding='utf-8'))
def getframe(d,i):
    im=cv2.imread(str(d/f'{i:03d}.png'),cv2.IMREAD_UNCHANGED)
    assert im is not None and im.shape==(1800,1080,4),(d,i)
    return im
def face(m,im):
    x,y,_=m['pivot'];u=m['options']['meter']
    return im[int(y-.230*u):int(y-.059*u),int(x-.076*u):int(x+.076*u)].copy()
def bbox(im):
    alpha=cv2.compare(np.ascontiguousarray(im[:,:,3]),127,cv2.CMP_GT)
    x,y,w,h=cv2.boundingRect(alpha)
    return [x,y,x+w-1,y+h-1],alpha
sid=load(root/'Turn'/'camera.json')['idHash']
for key in ['Full','Scene','Closure']:
    assert load(root/key/'camera.json')['idHash']==sid
ref=load(root/'Full'/'meta0.json')
selected=sys.argv[1:] or ['Shirt','Laboratory','Winter','Fitting']
refcrops=[]
if any(n!='Fitting' for n in selected):
    for j in range(450):refcrops.append(face(ref[str(j)],getframe(root/'Full',j)))
for part in selected:
    code={'Fitting':'form','Shirt':'shirt','Laboratory':'labcoat','Winter':'winter'}[part]
    for acting in ([False,True] if part!='Fitting' else [False]):
        d=root/'Outfits'/part
        tag=part
        if acting:
            d=d/'Motion';tag+='-Motion'
        camera=load(d/'camera.json')
        assert camera['idHash']==sid and camera['wear']==code
        meta=load(d/'meta0.json')
        n=450 if acting else 360
        assert len(meta)==n and len(list(d.glob('???.png')))==n
        prior=None
        rows=[]
        for i in range(n):
            m=meta[str(i)];opt=m['options']
            if acting:
                assert opt==ref[str(i)]['options'],(i,'camera or pose mismatch')
                assert max(abs(a-b) for a,b in zip(ref[str(i)]['pivot'],m['pivot']))<1e-6
            else:
                assert opt['orbit']==i
            im=getframe(d,i)
            box,mask=bbox(im)
            x,y,u,v=box
            assert min(x,y,1079-u,1799-v)>0
            area=cv2.countNonZero(mask)
            assert area>34000
            if i==0:
                start=mask.copy()
            xor=0 if prior is None else cv2.countNonZero(cv2.bitwise_xor(mask,prior))/area
            prior=mask
            mismatches=0
            if acting:
                crop=face(m,im)
                mismatches=int(np.count_nonzero(cv2.absdiff(crop,refcrops[i]).max(axis=2)))
            rows.append([i,round(m['headDeg'],4),*box,area,round(xor,7),mismatches])
        if not acting:rows[0][-2]=round(cv2.countNonZero(cv2.bitwise_xor(mask,start))/rows[0][-3],7)
        with (audit/(tag+'-coverage.csv')).open('w',newline='') as f:
            wr=csv.writer(f)
            wr.writerow(['index','headYaw','left','top','right','bottom','area','xorPixelsOverArea','headCentreDifferences'])
            wr.writerows(rows)
        report=dict(take=tag,frames=n,rig=sid,
                    source='schedule10 / Full' if acting else 'one degree per frame',
                    alphaThreshold=127,
                    xRange=[min(s[2] for s in rows),max(s[4] for s in rows)],
                    floorRange=[min(s[5] for s in rows),max(s[5] for s in rows)],
                    largestSilhouetteChanges=[[l[0],l[-2]] for l in sorted(rows,key=lambda l:-l[-2])[:5]])
        if acting:report.update(headTest='x = pivot + [-76,76]mm, y = pivot + [-230,-59]mm, compared with classic Full',headMismatches=sum(r[-1] for r in rows))
        (audit/(tag+'-check.json')).write_text(json.dumps(report,indent=2))
        print(tag,n,report['xRange'],report['floorRange'],'head diff',report.get('headMismatches','n/a'),flush=True)
        assert report['floorRange'][1]-report['floorRange'][0]<=1
        assert report.get('headMismatches',0)==0
