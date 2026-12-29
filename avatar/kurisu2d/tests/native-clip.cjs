'use strict';
// Compare the actual MP4 presentation timestamps with the recorded WebView
// paint trace, allowing for the encoder warmup trimmed by the desktop team.
const assert=require('node:assert/strict');
const fs=require('node:fs');
const {join}=require('node:path');
const {execFileSync}=require('node:child_process');
const {createHash}=require('node:crypto');
const preview=join(__dirname,'../preview');
const both=process.argv.includes('--both');
const prefix=both?'Both':process.argv.includes('--wrist')?'Wrist':null;
const trace=JSON.parse(fs.readFileSync(join(preview,prefix?prefix+'-trace.json':'centered-4k-captured.json'),'utf8').replace(/^\uFEFF/,''));
const round=x=>+x.toFixed(3);

function inspect(name,w,h){
  const path=join(preview,name);
  const probe=JSON.parse(execFileSync('ffprobe',['-v','error','-show_entries',
    'stream=codec_name,codec_type,width,height,duration,nb_frames:frame=best_effort_timestamp_time','-of','json',path],{windowsHide:true}));
  assert.equal(probe.streams.length,1);
  const s=probe.streams[0];
  assert.deepEqual([s.codec_type,s.codec_name,s.width,s.height],['video','h264',w,h]);
  const t=probe.frames.map(f=>Number(f.best_effort_timestamp_time)*1000);
  assert.equal(t.length,+s.nb_frames);
  assert(t.every((x,i)=>i===0||x>t[i-1]));
  return {name,sha256:createHash('sha256').update(fs.readFileSync(path)).digest('hex'),
    size:[w,h],seconds:+s.duration,frameCount:t.length,t:t.map(x=>round(x-t[0]))};
}
const {t,...full}=inspect((prefix||'Kurisu-centered')+'-4K.mp4',3840,2160);
const {t:crop,...detail}=inspect((prefix||'Kurisu-centered')+'-close.mp4',1280,1280);
assert.deepEqual(crop,t);
const samples=trace.frames;
const name=s=>s[2]==='home'?(s[9]==='none'?'':s[9]):'collect';
const a=samples.findIndex(name),b=samples.findLastIndex(name);
assert(trace.result.centered&&trace.result.noWalking&&trace.result.frontOnly&&trace.result.continuous);
assert(samples.every(s=>s[3]===1920&&s[7]==='front'&&s[8]===0&&s[11]===false));
assert.equal(samples.filter(name).length,trace.result.activeFrames);
let best={error:Infinity};
for(let offset=0;offset+t.length<=samples.length;offset++){
  if(offset>a||offset+t.length<=b)continue;
  const residual=t.map((pt,i)=>pt-samples[i+offset][0]);
  const mean=residual.reduce((x,y)=>x+y,0)/t.length;
  const error=Math.sqrt(residual.reduce((s,r)=>s+(r-mean)**2,0)/t.length);
  if(error<best.error)best={offset,error};
}
assert(best.error<8,'Could not match the unbroken frame trace to the exported movie');
function measure(key) {
  const gaps=[],active=[];
  let last=false;
  for(let i=0;i<t.length;i++){
    const code=name(samples[i+best.offset]);
    const include=key==='all'?Boolean(code):key===code;
    if(include){
      active.push(t[i]);
      if(last)gaps.push(t[i]-t[i-1]);
    }
    last=include;
  }
  assert(gaps.length>30,'Missing gesture '+key);
  gaps.sort((m,n)=>m-n);
  return {firstMs:active[0],lastMs:active.at(-1),frameCount:active.length,
    encodedFps:round(1000*gaps.length/gaps.reduce((sum,x)=>sum+x,0)),
    p95Ms:gaps[Math.ceil(.95*gaps.length)-1],maxMs:gaps.at(-1),over50ms:gaps.filter(x=>x>50).length};
}
const report={full,detail,samePresentationIntervals:true,traceLeadingFrames:best.offset,
  alignmentRmsMs:round(best.error),centered:true,active:measure('all'),
  raise:measure('raise_hand'),palm:measure('collect'),wave:measure('wave')};
assert.equal(report.active.frameCount,trace.result.activeFrames);
if(both){
  report.screenHands={};
  for(const action of ['raise_hand','collect','wave']){
    const sides=new Set(samples.filter(s=>name(s)===action).map(s=>s[13]));
    assert.equal(sides.size,1,'Hand changed during '+action);
    const [side]=sides;
    assert(['left','right'].includes(side),'Missing hand for '+action);
    report.screenHands[action]=side;
  }
}
console.log(JSON.stringify(report,null,2));
assert(report.active.encodedFps>=29&&report.active.maxMs<=50);
