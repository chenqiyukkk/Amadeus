"""Read-only reproducibility check for the public camera and rig code."""
from pathlib import Path
import json,sys,hashlib
def compare(a,b):
    renders=list(a.glob('*/*/take.json'))
    assert renders
    total=0
    for p in renders:
        f=p.relative_to(a)
        q=b/f
        src=json.loads(p.read_text('utf8'));dst=json.loads(q.read_text('utf8'))
        assert src['idHash']==dst['idHash'],(f,src['idHash'],dst['idHash'])
        for prop in ('cam','clip','wear'):assert src[prop]==dst[prop],(f,prop)
        for key in src['frames']:
            assert src['frames'][key]==dst['frames'][key],(key,'pose')
            img=key+'.png'
            assert hashlib.sha256((p.parent/img).read_bytes()).digest()==hashlib.sha256((q.parent/img).read_bytes()).digest(),(f,img)
            total+=1
    print('Same rig, frames and PNG bytes',len(renders),total,src['idHash'])
if __name__=='__main__':compare(*[Path(m) for m in sys.argv[1:]])
