"""Build only the opt-in desktop renderer. Never patch the installed actor."""
import sys, json,hashlib,base64
from pathlib import Path
here=Path(__file__).resolve().parent
root=Path(sys.argv[1]) if len(sys.argv)>1 else here.parents[2]
dest=Path(sys.argv[2]) if len(sys.argv)>2 else here/'trial.js'
src=(root/'desktop/actor-baked.js').read_bytes()
assert hashlib.sha256(src).hexdigest()=='ae8ad25bf8ce1e24ff55d34fc1da610ab7d05e4534030cf83bb837f0c75f0998','Review the changed base renderer before rebuilding.'
js=src.decode()
body=root/'avatar/offline-stage/body'
def read(name):
    return json.loads((body/name).read_text(encoding='utf-8-sig').split('=',1)[1].strip().rstrip(';'))
def asset(name):
    return 'data:image/webp;base64,'+base64.b64encode((body/name).read_bytes()).decode('ascii')
clips={**read('manifest.js')['clips'],**read('extra.js')}
palm=json.loads((body/'palm.json').read_text(encoding='utf-8-sig'))['xy']
images={k:asset(c['src']) for k,c in clips.items()}
expressions=None
if (body/'expression.js').is_file() and (body/'expression.webp').is_file():
    expressions=read('expression.js')
    assert len(expressions['clips']['idle'])==20 and expressions['src']=='expression.webp'
    images['expression']=asset('expression.webp')
assets=json.dumps(dict(clips=clips,images=images,palm=palm,expressions=expressions),separators=(',',':'))
def replace(a,b):
    global js
    assert js.count(a)==1,(a,js.count(a))
    js=js.replace(a,b)
replace('function makeStrollController(data,reduced,getView,isPaused) {','function makeStrollController(data,reduced,getView,isPaused,study) {')
replace('const walking=makeStrollController(data,reduced,()=>view,()=>paused);',
    'const study=makeSpriteStudy(data,reduced,icon);\n  const walking=makeStrollController(data,reduced,()=>view,()=>paused,study);')
replace('trip={from,to,x:from,time:0,rest:0,home};',
    'trip={from,to,x:from,time:0,rest:0,home,study:study.enabled()?study.begin(from,to):null};')
replace('const min=510, normal=ambient?1440:1680;','const min=study.enabled()?study.stepSize:510, normal=study.enabled()?study.stepSize:ambient?1440:1680;')
replace('const goal=x*d<0?(room<510?0:Math.min(1680,room)):Math.min(room,x*d+1680);',
    """if(study.enabled() && d*x>0)return 'blocked';
    const goal=study.enabled()?(room>=study.stepSize?study.stepSize:0):
      x*d<0?(room<510?0:Math.min(1680,room)):Math.min(room,x*d+1680);""")
replace('    const busy=data.state','    if(!!trip.study!==study.enabled()){stop();return null;}\n    const busy=data.state')
replace('    dt=Math.min(dt,trip.time?1/20:1/30);',"""    if(trip.study){
      const w=study.sample(trip,dt,busy);
      trip.x=w.x;
      if(w.done){
        if(trip.home)stop();else rest(1.35);
        return null;
      }
      if(place(w.x)===false){stop();return null;}
      pose(w);p.active=true;return w;
    }
    dt=Math.min(dt,trip.time?1/20:1/30);""")
replace('if(walk)drawWalk(g,p,walk,draw);\n      else draw(g,p,p.art);',
    'const drawnFromSheet=study.draw(g,p,walk,dt);\n      if(!drawnFromSheet){if(walk)drawWalk(g,p,walk,draw);else draw(g,p,p.art);}')
replace('      if(p.item){','      if(!drawnFromSheet&&p.item){')
replace("(pose==='folded'?1120:1920)*s","(pose==='folded'?1120:pose==='full'?2740:1920)*s")
replace('    draw=makeCharacter(art);\n    frame(performance.now());','    draw=makeCharacter(art);\n    return study.ready.then(()=>frame(performance.now()));')
replace('\nrunStage();','\n'+(here/'native-sprites.js').read_text(encoding='utf8').strip().replace('\r\n','\n')+'\nconst offlineAssets='+assets+';\nrunStage();')
out=js.encode()
dest.write_bytes(out)
print(dest,len(out),hashlib.sha256(out).hexdigest().upper(),'expressions',list(expressions['clips']) if expressions else [],flush=True)
