"""Check decoded 8-bit film and isolated frames in the same shot.
The numerical checks are technical gates, not a substitute for the art review."""
from pathlib import Path
import numpy as np, json,sys
import cv2,subprocess,os
cv2.setNumThreads(2)
root=Path(__file__).resolve().parents[2]
paths={'Scene':'Amadeus-15s','Full':'Full-15s','Turn':'Turntable-360'}
locations={k:k for k in paths}
for take,title in [('Shirt','Shirt'),('Laboratory','Labcoat'),('Winter','Winter'),('Fitting','Base')]:
    paths[take]=title+'-360'
    locations[take]='Outfits/'+take
    if take!='Fitting':
        paths[take+'-Motion']=title+'-15s'
        locations[take+'-Motion']='Outfits/'+take+'/Motion'
for shot in sys.argv[1:] or list(paths):
    # Decode with the container's colour matrix. On this machine
    # VideoCapture's default conversion treated BT.709 as BT.601.
    vid=subprocess.Popen([os.environ['FFMPEG'],'-v','error','-threads','3','-i',
         str(root/(paths[shot]+'.mp4')),'-an','-f','rawvideo','-pix_fmt','bgr24','-'],
         stdout=subprocess.PIPE,bufsize=8*1024**2)
    meta=json.loads((root/'Frames'/locations[shot]/'meta0.json').read_text())
    height=meta['0']['options']['height'];width=meta['0']['options']['width']
    summaries=[]
    i=0
    while True:
        data=vid.stdout.read(height*width*3)
        if not data: break
        frame=np.frombuffer(data,dtype=np.uint8).reshape(height,width,3)
        source=cv2.imread(str(root/'Frames'/locations[shot]/f'{i:03}.png'),cv2.IMREAD_UNCHANGED)
        assert source.shape[:2]==frame.shape[:2] and source.shape[2]==4
        # Compare against the interior of the frame, away from any backdrop or soft shadow.
        a=source[:,:,3]
        mask=cv2.erode(a,np.ones((9,9),np.uint8))[::5,::5]>252
        rgb=source[::5,::5,:3]
        diff=cv2.absdiff(rgb,frame[::5,::5])[mask]
        assert len(diff)>500
        avg=diff.mean()
        # Test the registration of fine detail independently of the backdrop.
        y1=cv2.cvtColor(rgb,cv2.COLOR_BGR2GRAY)
        y2=cv2.cvtColor(frame[::5,::5],cv2.COLOR_BGR2GRAY)
        edge=cv2.absdiff(y1,y2)[mask]
        angle=meta[str(i)]['headDeg']
        summaries.append([i,angle,float(avg),float(edge.mean()),float(np.percentile(edge,99))])
        i+=1
    vid.stdout.close()
    assert vid.wait()==0
    res=np.array(summaries)
    assert len(res)==len(meta)
    indices=np.argsort(-res[:,3])[:8]
    report=dict(frames=len(res),worstFrame=int(indices[0]),maxInteriorMAE=float(res[:,2].max()),meanInteriorMAE=float(res[:,2].mean()),maxLumaMAE=float(res[:,3].max()),maxLumaP99=float(res[:,4].max()))
    print(shot,report,flush=True)
    p=root/'audit'
    (p/f'playback-{shot}.json').write_text(json.dumps(report,indent=2))
    np.savetxt(p/f'playback-{shot}.csv',res,fmt='%.5f',delimiter=',',comments='',header='frame,headAngle,interiorMAE,lumaMAE,lumaP99')
    assert report['maxLumaMAE']<5 and report['maxInteriorMAE']<7
