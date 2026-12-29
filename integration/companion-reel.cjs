'use strict';
// One timing source and one unaltered actor canvas per take. The camera at
// left is fixed in world coordinates. The inset at right follows the root.
// node integration/companion-reel.cjs [--stills] [--trial] [--interrupt | --sequence]
const {spawn,execFileSync}=require('node:child_process');
const {once}=require('node:events');
const {createHash}=require('node:crypto');
const {readFileSync,mkdirSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const assert=require('node:assert/strict');
const run=require('../avatar/tests/chromium.cjs');
const trial=process.argv.includes('--trial'),stills=process.argv.includes('--stills');
const interrupt=process.argv.includes('--interrupt');
const sequence=process.argv.includes('--sequence');
assert(!(sequence&&interrupt));
const dir=join(__dirname,'test-output/movement-review');
const path=join(__dirname,trial?'../avatar/kurisu2d/preview/_stage/bundle.js':'../desktop/actor-baked.js');
const actorHash=()=>createHash('sha256').update(readFileSync(path)).digest('hex');
const filename=(trial?'Trial-':'')+(sequence?'Sequence':interrupt?'Midstep':'Walk-and-stance');
const file=suffix=>join(dir,filename+suffix);
mkdirSync(dir,{recursive:true});
const root=join(__dirname,'../avatar/kurisu2d');
const routes=new Map([['/index.html',join(root,'index.html')],['/style.css',join(root,'style.css')],['/bundle.js',path]]);
function clock(){
  let n=0,t=1000;
  performance.now=()=>t;
  Math.random=()=>.16;Date.now=()=>1787047595012;
  const frames=new Map();
  requestAnimationFrame=fn=>{frames.set(++n,fn);return n};
  cancelAnimationFrame=id=>frames.delete(id);
  window.advance=i=>{
    t=1000+i*1000/30;
    const callbacks=[...frames.values()];frames.clear();
    for(const fn of callbacks)fn(t);
  };
}
function setup({outfit,direction,interrupt,sequence}){
  const actor=document.querySelector('#actor'),d=document.body.dataset;
  const emit=(type,detail)=>dispatchEvent(new CustomEvent('amadeus:'+type,{detail}));
  emit('fps',{fps:30,paused:false});
  const canvas=()=>{
    const c=document.createElement('canvas');c.width=1920;c.height=1080;
    return c.getContext('2d',{alpha:false});
  };
  const g=canvas(),bg=canvas();
  const fill=bg.createLinearGradient(140,0,1800,1030);
  fill.addColorStop(0,'#b7bbdf');fill.addColorStop(.62,'#bdd8eb');fill.addColorStop(1,'#8ebcd5');
  bg.fillStyle=fill;bg.fillRect(0,0,1920,1080);
  const light=bg.createRadialGradient(70,980,0,70,980,1190);
  light.addColorStop(0,'#f5d6e5cf');light.addColorStop(1,'#ebdced00');
  bg.fillStyle=light;bg.fillRect(0,0,1920,1080);
  bg.fillStyle='#ffffff21';bg.fillRect(928,0,992,1080);
  bg.fillStyle='#fcfeff9c';bg.fillRect(928,45,1.5,990);
  bg.fillStyle='#465276';
  bg.font='600 18px "Segoe UI", sans-serif';
  bg.fillText('AMADEUS',45,51);
  bg.fillStyle='#263457';
  bg.font='600 25px "Microsoft YaHei UI", sans-serif';
  bg.fillText(sequence?'先向左走，再向右走，最后挥手':outfit==='lab'?'白大褂':'经典常服',43,94);
  g.imageSmoothingEnabled=true;g.imageSmoothingQuality='high';
  const body=actor.height/4680,mid=innerWidth/2;
  let cue=-1,firstRest=-1,turned=false,arrived=0,returned=0,crossing=false;
  function hips(){
    // Same command and utterance as the native gesture router.
    emit('state',{action:'hands_on_hips',state:'speaking',text:'哼，想看我生气的样子？'});
  }
  window.shoot=({i,save})=>{
    if(i===16&&window.amadeusStroll.start(direction)!=='started')throw Error('No walk');
    if(sequence){
      if(firstRest>=0&&i===firstRest+3){
        if(window.amadeusStroll.advance(1)!=='started')throw Error('Second leg refused');
        crossing=true;
      }
      if(crossing&&d.stroll==='rest'&&cue<0){
        if(+d.centerX<=mid)throw Error('Did not cross the starting point');
        emit('state',{action:'wave',state:'idle',text:''});cue=i;
      }
    }else if((interrupt&&i===58)||(!interrupt&&cue<0&&firstRest>=0&&i>=firstRest+10)){
      hips();cue=i;
    }
    if(!sequence&&cue>=0&&i===cue+125)emit('state',{action:'none',state:'idle',text:''});
    if(i)advance(i);
    if(d.ready!=='true'||+d.frames!==i+1||d.outfit!==outfit)throw Error('Clock or outfit mismatch at '+i);
    if(d.stroll==='rest'&&firstRest<0)firstRest=i;
    if(d.facing==='profile')turned=true;
    if(firstRest>0&&d.stroll==='return'&&!arrived)arrived=i;
    if(arrived&&d.stroll==='home'&&!returned)returned=i;
    const pos=(+d.centerX-mid)/body;
    const result={i,phase:d.stroll,outfit,turned,cue,firstRest,arrived,returned,action:d.action,center:pos};
    if(save){
      g.drawImage(bg.canvas,0,0);
      // Independent views of the same frame. No mirror, warp, body crop
      // in the wide shot, or interpolation between poses.
      const wide=(sequence?790:1040)/4680,cx=464+wide*(sequence?pos:pos-direction*840);
      const w=actor.width*wide/body;
      if(cx-w/2<0||cx+w/2>928)throw Error('Wide camera crop');
      if(sequence){
        const active=returned?4:arrived?3:cue>=0?2:crossing?1:0;
        ['向左走','向右走','挥手','回到原位'].forEach((label,index)=>{
          const x=48+index*213;
          g.fillStyle=active===index?'#173753':'#516480';
          g.font='600 22px "Microsoft YaHei UI", sans-serif';
          g.fillText(label,x,1017);
          g.fillStyle=index<=active?'#167a80':'#ffffffa8';
          g.fillRect(x,964,193,5);
        });
        g.drawImage(actor,cx-w/2,144,w,790);
      }else g.drawImage(actor,cx-w/2,24,w,1040);
      const close=1080/2160,x=1424-actor.width*close/body/2;
      g.save();g.beginPath();g.rect(929,0,991,1080);g.clip();
      g.drawImage(actor,x,-56,actor.width*close/body,4680*close);
      g.restore();
      result.image=g.canvas.toDataURL('image/png').split(',')[1];
    }
    return result;
  };
}
run(async browser=>{
  const hash=actorHash(),fps=30,errors=[],log=[];
  const encoder=stills?null:spawn('ffmpeg',['-hide_banner','-loglevel','error','-nostdin','-y',
    '-f','image2pipe','-vcodec','png','-framerate','30','-i','pipe:0','-an','-c:v','libx264','-threads','3',
    '-crf','15','-preset','fast','-pix_fmt','yuv420p','-movflags','+faststart',file('.mp4')],
    {windowsHide:true,stdio:['pipe','ignore','inherit']});
  const end=encoder?once(encoder,'exit'):null;
  let frameCount=0;
  try{
    for(const [outfit,direction] of (sequence?[['lab',-1]]:[['lab',-1],['classic',1]])){
      const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',viewport:{width:3400,height:2520}});
      page.on('pageerror',e=>errors.push(e.message));
      page.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,240))});
      await page.route('**/*',r=>{
        const u=new URL(r.request().url());
        if(u.origin==='https://amadeus.invalid'&&routes.has(u.pathname))return r.fulfill({path:routes.get(u.pathname)});
        errors.push('Unknown resource '+u.pathname);return r.abort();
      });
      await page.addInitScript(clock);
      await page.goto('https://amadeus.invalid/index.html?fps=60&captions=0&view=full&outfit='+outfit);
      await page.waitForFunction(()=>document.body.dataset.ready!==undefined,null,{polling:35});
      await page.evaluate(setup,{outfit,direction,interrupt,sequence});
      let state;
      const snapshots=new Map([[23,'turn'],[45,'step']]);
      for(let i=0;i<(sequence?620:420);i++){
        const label=snapshots.get(i);
        const {image,...s}=await page.evaluate(arg=>shoot(arg),{i,save:!stills||!!label});
        if(s.cue===i)snapshots.set(i+(interrupt?58:44),'stance');
        if(s.arrived===i)snapshots.set(i+9,'back');
        if(image){
          const bytes=Buffer.from(image,'base64');
          if(label)writeFileSync(file('-'+outfit+'-'+label+'.png'),bytes);
          if(encoder&&!encoder.stdin.write(bytes))await once(encoder.stdin,'drain');
        }
        state=s;frameCount++;
        if(s.returned&&i>=s.returned+17)break;
      }
      assert(state.turned&&state.firstRest>0&&state.cue>0&&state.arrived>0&&state.returned>0);
      assert.equal(state.phase,'home');
      assert.equal(state.action,'none');
      assert.equal(state.center,0);
      log.push({...state,start:frameCount-state.i-1});
      console.log(outfit,state.i+1,'frames, cue',state.cue,'home',state.returned);
      await page.close();
    }
  }finally{if(encoder)encoder.stdin.end()}
  assert.deepEqual(errors,[]);
  assert.equal(actorHash(),hash);
  if(encoder){
    assert.equal((await end)[0],0);
    const {streams}=JSON.parse(execFileSync('ffprobe',['-v','error','-count_frames','-show_entries',
        'stream=codec_type,codec_name,width,height,r_frame_rate,nb_read_frames,duration','-of','json',file('.mp4')],{windowsHide:true}));
    assert.equal(streams.length,1);
    const s=streams[0];
    assert.deepEqual([s.codec_type,s.codec_name,s.width,s.height,s.r_frame_rate,+s.nb_read_frames],
      ['video','h264',1920,1080,'30/1',frameCount]);
    assert(Math.abs(+s.duration-frameCount/fps)<.001);
    writeFileSync(file('.json'),JSON.stringify({actor:hash,fps,frameCount,shots:log,stream:s},null,2)+'\n');
    console.log(JSON.stringify({...s,actor:hash}));
  }
}).catch(e=>{console.error(e);process.exitCode=1});
