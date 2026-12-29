'use strict';
// node tests/stroll-clip.cjs
// Render a silent, normal-speed comparison from two isolated offline pages.
// Capture only the stage canvases. No camera, microphone or desktop APIs.
const assert=require('node:assert/strict');
const {execFileSync,spawn}=require('node:child_process');
const {once}=require('node:events');
const {writeFileSync}=require('node:fs');
const {join}=require('node:path');
const run=require('../../tests/chromium.cjs');
const {scene,hash,preview,viewport,fps}=require('./stroll-stage.cjs');
const path=ext=>join(preview,'Stroll'+ext);
const total=234;
function capture(i){
  if(i)window.tick(i);
  const d=document.body.dataset,actor=document.getElementById('actor');
  if(+d.frames!==i+1||d.ready!=='true'||d.outfit!=='lab')throw Error('Lab frame '+i);
  return {image:actor.toDataURL(),x:actor.getBoundingClientRect().x,facing:d.facing,travel:d.stroll,i};
}
function prepare(){
  const canvas=document.createElement('canvas'),stage=document.createElement('canvas');
  const width=1920,height=innerHeight;
  canvas.width=stage.width=width;canvas.height=stage.height=height;
  const bg=stage.getContext('2d',{alpha:false}),g=canvas.getContext('2d',{alpha:false});
  const sky=bg.createLinearGradient(0,0,width,height);
  sky.addColorStop(0,'#b7bce0');sky.addColorStop(.48,'#c0d5eb');sky.addColorStop(1,'#8cbfd2');
  bg.fillStyle=sky;bg.fillRect(0,0,width,height);
  const light=bg.createRadialGradient(0,height,0,0,height,1460);
  light.addColorStop(0,'rgba(245,213,222,.68)');light.addColorStop(1,'rgba(245,213,222,0)');
  bg.fillStyle=light;bg.fillRect(0,0,width,height);
  bg.fillStyle='rgba(255,255,255,.42)';bg.fillRect(width/2,52,1,height-104);
  bg.fillStyle='rgba(255,255,255,.18)';bg.fillRect(0,height-46,width,46);
  const actor=document.getElementById('actor'),d=document.body.dataset;
  // The only edit to the framing is a fixed horizontal crop. The actor's
  // actual CSS displacement and the contact shadow come from the stage.
  const left=Math.round(width/4-innerWidth/2+840*height/4680);
  const lab=new Image();
  window.combine=async ({image,x,facing,travel,i})=>{
    if(i)window.tick(i);
    const at=actor.getBoundingClientRect().x;
    if(+d.frames!==i+1||d.ready!=='true'||d.outfit!=='classic'||d.stroll!==travel||
        d.facing!==facing||Math.abs(at-x)>.02)throw Error('Mismatched frame '+i);
    if(left+x<0||left+x+actor.width>width/2)throw Error('Crop crossed an actor');
    lab.src=image;await lab.decode();
    g.drawImage(stage,0,0);
    g.drawImage(lab,left+x,0);g.drawImage(actor,left+width/2+at,0);
    return canvas.toDataURL().split(',')[1];
  };
}
run(async browser=>{
  const errors=[],bundle=hash();
  const [lab,classic]=await Promise.all(['lab','classic'].map(name=>scene(browser,name,errors)));
  await classic.evaluate(prepare);
  const encoder=spawn('ffmpeg',['-hide_banner','-loglevel','error','-nostdin','-y','-framerate',String(fps),
    '-f','image2pipe','-vcodec','png','-i','pipe:0','-an','-c:v','libx264','-threads','3','-crf','14',
    '-preset','fast','-pix_fmt','yuv420p','-movflags','+faststart',path('.mp4')],
    {windowsHide:true,stdio:['pipe','ignore','inherit']});
  const done=once(encoder,'exit');
  try{
    for(let i=0;i<total;i++){
      const raw=await lab.evaluate(capture,i);
      const frame=Buffer.from(await classic.evaluate(data=>window.combine(data),raw),'base64');
      // The two ankles are at different stages of the return stride.
      if(i===178)writeFileSync(path('-clip.png'),frame);
      if(!encoder.stdin.write(frame))await once(encoder.stdin,'drain');
    }
  }finally{encoder.stdin.end()}
  assert.equal((await done)[0],0);
  assert.equal(bundle,hash());
  assert.deepEqual(errors,[]);
  const {streams}=JSON.parse(execFileSync('ffprobe',['-v','error','-count_frames','-show_entries',
    'stream=codec_type,codec_name,width,height,r_frame_rate,nb_read_frames,duration','-of','json',path('.mp4')],{windowsHide:true}));
  assert.equal(streams.length,1);
  const s=streams[0];
  assert.deepEqual([s.codec_type,s.codec_name,s.width,s.height,s.r_frame_rate,+s.nb_read_frames,+s.duration],
    ['video','h264',1920,viewport.height,fps+'/1',total,total/fps]);
  console.log({bundle,...s});
}).catch(e=>{console.error(e);process.exitCode=1});
