"""Audit the uncompressed transparent sequence, its seams and the preserved head."""
import hashlib, json, csv, os
from pathlib import Path
import cv2
import numpy as np
cv2.setNumThreads(2)
p=Path(__file__).resolve().parent
base=p.parents[1]
origin=Path(os.environ['BASE9'])
other=origin/'production'/'performance'
audit=base/'audit'
def sha(x):return hashlib.sha256(x.read_bytes()).hexdigest()
files=['volume.bin','volume.json','stations.json','angles.js','paint.glsl','vertex.glsl','shade.js','../character/hand.js']+['controls/'+str(n)+'.bin' for n in json.loads((p/'stations.json').read_text())]
heads={k:sha(p/k) for k in files}
assert all(x==sha(other/k) for k,x in heads.items())
oldshot=json.loads((other/'schedule9.json').read_text())
shots=json.loads((p/'schedule10.json').read_text())
def headtrack(job):
    return [{k:v for k,v in row.items() if k!='targets'} for row in job['poses']]
assert all(headtrack(oldshot[a])==headtrack(shots[b]) and len(shots[b]['poses'])==450 for a,b in [(1,1),(0,2)])
items={}
historic=json.loads((origin/'Frames'/'Full'/'meta0.json').read_text())
renderer9=json.loads((origin/'Frames'/'Full'/'camera.json').read_text())['info'][2]
renderer11=json.loads((base/'Frames'/'Full'/'camera.json').read_text())['info'][2]
track=('mouth','eyeA','eyeB','forehead','neck')
localErr=yawErr=shift=0.
registered=[]
curve=[]
maxHeadMean=0.
maxHeadLarge=0.
for folder,n in [('Turn',360),('Full',450),('Scene',450)]:
    d=base/'Frames'/folder
    meta=json.loads((d/'meta0.json').read_text())
    assert len(meta)==n
    summary=[];previous=None;original=None;errors=[];samples=0
    for index in range(n):
        line=meta[str(index)]
        f=d/f'{index:03d}.png'
        img=cv2.imread(str(f),cv2.IMREAD_UNCHANGED)
        h,w,_=img.shape
        assert h==line['options']['height'] and w==line['options']['width'] and img.shape[-1]==4
        alpha=np.ascontiguousarray(img[:,:,3])
        mask=cv2.compare(alpha,127,cv2.CMP_GT)
        x,y,b,r=cv2.boundingRect(mask)
        area=cv2.countNonZero(mask)
        assert area>=20000
        if folder!='Scene':assert x>0 and y>0 and b+x<w and r+y<h
        if previous is None:original=mask.copy()
        step=0 if previous is None else cv2.countNonZero(cv2.bitwise_xor(mask,previous))/area
        previous=mask
        diff=0
        if folder=='Full':
            ref=historic[str(index)]
            def ctrl(x):return {k:v for k,v in x['options'].items() if k!='targets'}
            assert ctrl(line)==ctrl(ref),('lens/expression',index)
            def local(x,k):return np.array(x[k])-x['pivot']
            err=max(float(np.max(np.abs(local(line,k)-local(ref,k)))) for k in track)
            yaw=abs(line['headDeg']-ref['headDeg'])
            dx,dy,dz=np.array(line['pivot'])-ref['pivot']
            dist=max(abs(dx),abs(dy))
            assert err<1e-6 and yaw<1e-6,(index,err,yaw)
            localErr=max(localErr,err);yawErr=max(yawErr,yaw);shift=max(shift,float(dist))
            curve.append([index,dx,dy,dz,yaw,err,dist<1e-7])
            diff=None
        if folder=='Full' and dist<1e-7:
            registered.append(index)
            old=cv2.imread(str(origin/'Frames'/folder/f.name),cv2.IMREAD_UNCHANGED)
            assert old.shape==img.shape
            a,c,_=line['pivot'];u=line['options']['meter']
            l=int(round(a-.084*u));rr=int(round(a+.084*u))
            top=max(0,int(c-.239*u));btm=int(c-.022*u)
            delta=cv2.absdiff(img[top:btm,l:rr],old[top:btm,l:rr])
            samples+=(btm-top)*(rr-l)
            diff=int(np.count_nonzero(delta.max(axis=2)))
            if diff:
                errors.append([index,diff,int(delta.max())])
                maxHeadMean=max(maxHeadMean,float(delta.mean()))
                maxHeadLarge=max(maxHeadLarge,float(np.mean(delta.max(axis=2)>8)))
        summary.append([index,round(line['headDeg'],3),x,y,x+b-1,y+r-1,area,round(step,7),diff])
    if folder=='Turn':
        summary[0][-2]=round(cv2.countNonZero(cv2.bitwise_xor(mask,original))/summary[0][6],7)
    with (audit/(folder+'-coverage.csv')).open('w',newline='') as f:
        wr=csv.writer(f);wr.writerow(['frame','yaw','left','top','right','bottom','area','xorPixelsOverArea','headPixelsChanged']);wr.writerows(summary)
    ranks=sorted(summary,key=lambda l:-l[-2])
    report=dict(frames=n,canvas=[w,h],extents=[min(l[2] for l in summary),min(l[3] for l in summary),max(l[4] for l in summary),max(l[5] for l in summary)],groundRange=[min(l[5] for l in summary),max(l[5] for l in summary)],largestSilhouetteChanges=[[l[0],l[-2]] for l in ranks[:8]])
    if folder=='Full':report.update(comparableFrames=len(registered),registeredFrames=registered,headCropPixels=samples,headCropDefinition='x = pivot + [-84,84]mm, y = pivot + [-239,-22]mm (screen down)',headMismatchingFrames=len(errors),differentPixels=sum(r[1] for r in errors),mismatches=errors)
    if folder=='Turn':report.update(loopTransition=summary[0][-2],medianTransition=float(np.median([l[-2] for l in summary])))
    items[folder]=report
    print(folder,{k:v for k,v in report.items() if k!='mismatches'},errors[:5],flush=True)
for i,v in enumerate([0,0,0,90,180,270]):
    assert sha(base/'Frames'/'Closure'/f'{i:03d}.png')==sha(base/'Frames'/'Turn'/f'{v:03d}.png'),i
items['headComparison']={'source':renderer9,'candidate':renderer11,'matchingControls':True,'matchingHeadChannels':True,'matchedFrames':len(curve),'localLandmarks':list(track),
    'maxLocalLandmarkErrorPx':localErr,'maxYawErrorDeg':yawErr,'maxHeadTranslationPx':shift,
    'cropScope':'Pixel comparison only for coincident on-screen pivots. All 450 frames compared in head-local coordinates.',
    'maxFrameMeanAbsRGBA':maxHeadMean,'maxFrameFractionOver8':maxHeadLarge,'byteExactCrop':items['Full']['differentPixels']==0}
with (audit/'Head-registration.csv').open('w',newline='') as csvfile:
    wr=csv.writer(csvfile);wr.writerow(['index','dx','dy','dz','yawErrorDeg','maxLocalPx','pixelAligned']);wr.writerows(curve)
items.update(identicalControls=heads,identicalTimingAndHeadAnimation=True,closure=[360,-360,0,90,180,270])
(audit/'FrameReview.json').write_text(json.dumps(items,indent=2))
