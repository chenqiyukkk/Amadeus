"""Read-only release checks for both 2D rigs and the bundled speech."""
from pathlib import Path
from PIL import Image
import hashlib, json, wave, struct
import numpy as np
base=Path(__file__).resolve().parents[1]
def data(name):
    s=(base/name).read_text(encoding='utf-8-sig')
    return json.loads(s.split('=',1)[1].strip().rstrip(';'))
def stamp(img):
    return hashlib.sha256(img.tobytes()).digest()
desc=data('body/manifest.js')
assert (desc['width'],desc['height'],desc['fps'])==(480,800,24)
clips={**desc['clips'],**data('body/extra.js')}
ends={}
total=0
for name,c in clips.items():
    atlas=Image.open(base/'body'/c['src'])
    n,cols=c['count'],c['cols']
    assert atlas.size==(cols*480,800*((n+cols-1)//cols)) and atlas.mode=='RGBA'
    samples=[]
    for i in range(n):
        x,y=i%cols*480,i//cols*800
        f=atlas.crop((x,y,x+480,y+800))
        a,b,r,d=f.getchannel('A').getbbox()
        assert a>0 and b>0 and r<480 and d==783,(name,i,a,b,r,d)
        samples.append(stamp(f))
    assert len(set(samples))>=n//3,(name,len(set(samples)))
    ends[name]=(samples[0],samples[-1])
    total+=n
    atlas.close()
assert total==478 and len(clips)==15
for name,(first,last) in ends.items():
    if not name.startswith('walk'):assert first==ends['idle'][0],name
    if name.startswith('turn'):assert last==ends['walk'+name[4:]][0],name
    elif name!='idle' and not name.startswith('walk'):assert first==last,name
palm=data('palm.js')
assert palm==json.loads((base/'body/palm.json').read_text(encoding='utf-8-sig'))
assert palm['contact']==19 and len(palm['xy'])==clips['reach']['count']
print('PASS 15 body clips, 478 RGBA frames, ground=783, contact=19 and all pose boundaries',flush=True)
poses=set()
for j in range(7):
    with Image.open(base/'portrait'/('p%d.webp'%j)) as atlas:
        assert atlas.size==(3200,2000) and atlas.mode=='RGBA'
        for k in range(7):
            x,y=k%4*800,k//4*1000
            f=atlas.crop((x,y,x+800,y+1000))
            poses.add(stamp(f))
            a,b,r,d=f.getchannel('A').getbbox()
            assert a>0 and b>0 and r<800
            u,v=2400+k%2*400,1000+k//2*210
            aux=atlas.crop((u,v,u+400,v+210))
            diff=np.abs(np.asarray(aux,dtype=np.int16)-np.asarray(f.crop((200,250,600,460)),dtype=np.int16)).max(axis=2)
            assert (diff[5:108]>64).sum()>22 and (diff[108:]>64).sum()>5,(j,k)
assert len(poses)==49
print('PASS 49 distinct orientations, blink and mouth overlays')
lines=data('lines.js')
for name,m in lines.items():
    for lang in ['ja-JP','zh-CN']:
        line=m[lang]
        file=base/'sound'/line['file']
        with wave.open(str(file),'rb') as wav:
            assert wav.getsampwidth()==2 and wav.getnchannels()==1
            assert abs(len(line['mouth'])/line['hz']-wav.getnframes()/wav.getframerate())<.04
            pcm=wav.readframes(wav.getnframes())
        meta=file.read_bytes()[44+len(pcm):]
        record=json.loads(meta[8:8+struct.unpack('<I',meta[4:8])[0]])
        assert record['id']==name and record['locale']==lang and record['text']==line['text']
        assert record['sha256']==hashlib.sha256(pcm).hexdigest()
        assert max(line['mouth'])>50
assert len(lines)==6
print('PASS 12 PCM files, localized subtitles, SHA-256 checks and timed amplitude samples')
