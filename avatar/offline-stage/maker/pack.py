"""Serialize Blender's untouched RGBA frames, expression tiles and bundled PCM metadata.
No rendering, image synthesis, network requests or cloud audio at runtime.
"""
from pathlib import Path
import json, argparse, struct, wave, hashlib, shutil
import numpy as np
from PIL import Image
arg=argparse.ArgumentParser()
arg.add_argument('cache',type=Path)
arg.add_argument('project',type=Path,nargs='?',default=Path(__file__).resolve().parents[3])
arg.add_argument('--assets-only',action='store_true')
a=arg.parse_args()
out=Path(__file__).resolve().parents[1]
g=out/'portrait';g.mkdir(exist_ok=True)
def write(name,obj):
    (out/(name+'.js')).write_text('window.AMA_'+name.upper()+' = '+json.dumps(obj,ensure_ascii=False,separators=(',',':'))+';\n', encoding='utf-8')
palm=json.loads((a.project/'avatar/offline-stage/body/palm.json').read_text(encoding='utf-8-sig'))
write('palm',palm)
shutil.copyfile(a.project/'art-review/Kurisu-2D/portrait/front.png',g/'source.png')
v=out/'sound';v.mkdir(exist_ok=True)
def voice(key,locale):
    name=key+'.'+locale+'.wav'
    f=a.project/'conversation/.voice_cache/gsv-v5turbo-v1'/name
    raw=f.read_bytes()
    with wave.open(str(f),'rb') as wav:
        assert wav.getnchannels()==1 and wav.getsampwidth()==2
        rate=wav.getframerate()
        pcm=wav.readframes(wav.getnframes())
    offset=44+len(pcm)
    assert raw[offset:offset+4]==b'amds'
    size=struct.unpack('<I',raw[offset+4:offset+8])[0]
    record=json.loads(raw[offset+8:offset+8+size])
    assert record['id']==key and record['locale']==locale
    assert record['sha256']==hashlib.sha256(pcm).hexdigest()
    w=np.frombuffer(pcm,dtype='<i2').astype('float32')/32768.
    width=rate//30
    energy=np.array([np.sqrt(np.mean(s*s)) for s in (w[i:i+width] for i in range(0,len(w),width))])
    assert np.amax(energy)>.001 and np.any(energy>.001)
    envelope=np.clip((energy/np.percentile(energy,87)-.035)*1.13,0,1)**.65
    shutil.copyfile(f,v/name)
    return dict(file=name,text=record['text'],mouth=np.rint(envelope*100).astype(int).tolist(),hz=30,rate=rate)
write('lines',{key:{locale:voice(key,locale) for locale in ('ja-JP','zh-CN')} for key in ('wave','raise_hand','nod','offline.rest','offline.experiment','welcome')})
if a.assets_only:raise SystemExit()
W,H=800,1000
# Slots 0..6 are poses; last slot stores seven 400 x 210 overlays.
def load_frame(name):
    img=Image.open(a.cache/name)
    assert img.size==(W,H) and img.mode=='RGBA'
    return np.array(img)
for page in range(7):
    packed=np.zeros((H*2,W*4,4),dtype=np.uint8)
    for i in range(7):
        f=i+page*7
        rgb=load_frame('turn%02d.png'%f)
        aux=load_frame('aux%02d.png'%f)
        assert rgb[0,:,3].max()==0 and rgb[:,0,3].max()==0 and rgb[:,-1,3].max()==0
        assert rgb[:,:,3].mean()>24
        x=(i%4)*W;y=(i//4)*H
        packed[y:y+H,x:x+W]=rgb
        cx=3*W+(i%2)*400;cy=H+(i//2)*210
        packed[cy:cy+210,cx:cx+400]=aux[250:460,200:600]
        delta=np.max(np.abs(aux.astype(np.int16)-rgb),axis=2)
        assert (delta[255:358,200:600]>64).sum()>22, ('blink',f)
        assert (delta[358:460,200:600]>64).sum()>5, ('mouth',f)
    path=g/('p%d.webp'%page)
    Image.fromarray(packed).save(path,lossless=True,quality=85,method=4,exact=True)
    decoded=np.array(Image.open(path))
    assert np.array_equal(decoded,packed)
    print(page,'packed and byte-checked',path.stat().st_size,flush=True)
shutil.copyfile(a.cache/'Portrait-study.blend',out/'maker/Portrait-study.blend')
print('49 poses + 49 overlay pairs exported')
