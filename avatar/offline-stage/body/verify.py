from pathlib import Path
from PIL import Image,ImageChops
import json,os
os.chdir(Path(__file__).parent)
m=json.loads(Path('manifest.js').read_text().split('=',1)[1].strip().rstrip(';'))
w,h=m['width'],m['height']
ends={}
for c,d in m['clips'].items():
    sheet=Image.open(d['src'])
    n,k=d['count'],d['cols']
    assert sheet.size==(w*k,h*((n+k-1)//k)) and max(sheet.size)<=4096
    assert sheet.mode=='RGBA'
    for i in range(n):
        x,y=i%k*w,i//k*h
        frame=sheet.crop((x,y,x+w,y+h))
        a=frame.getchannel('A')
        l,t,r,b=a.getbbox()
        assert a.getextrema()==(0,255) and min(l,t,w-r,h-b)>0 and b==783
        if i==0: start=frame
    ends[c]=start,frame
    print(c,n,sheet.size)
for c in ['turnLeft','turnRight','wave','reach']:
    assert ends[c][0].tobytes()==ends['idle'][0].tobytes()
    goal=c.replace('turn','walk') if c.startswith('turn') else 'idle'
    assert ends[c][1].tobytes()==ends[goal][0].tobytes()
p=json.loads(Path('palm.json').read_text())
assert len(p['xy'])==m['clips']['reach']['count']
print('OK',sum(d['count'] for d in m['clips'].values()),p['xy'][p['contact']])
