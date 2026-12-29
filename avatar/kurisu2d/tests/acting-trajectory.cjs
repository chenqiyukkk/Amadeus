'use strict';
// A full-length surface is narrow enough to catch a fingertip at the canvas
// edge. Read each frame on both sides, including the lift and the release.
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const {writeFileSync}=require('node:fs');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
const staged=process.argv.includes('--stage');
const url=pathToFileURL(join(root,staged?'preview/_stage':'','index.html')).href;
function monitor() {
  const actor=document.getElementById('actor'),g=actor.getContext('2d');
  const sheet=document.createElement('canvas'),ctx=sheet.getContext('2d');
  const width=244,height=310,cols=8;
  sheet.width=width*cols;sheet.height=height*4;
  ctx.fillStyle='#243648';ctx.fillRect(0,0,sheet.width,sheet.height);
  const snapshotTimes=[.22,.38,.55,.72,.89,1.16,2.12,2.38];
  window.output=()=>sheet.toDataURL().split(',')[1];
  window.rows=[];
  let row,start,next=0;
  window.mark=(action,i)=>{
    row=i;start=performance.now();next=0;window.rows=[];
    dispatchEvent(new CustomEvent('amadeus:state',{detail:{action,state:'idle',text:''}}));
  };
  new MutationObserver(()=>{
    if(row===undefined)return;
    const age=(performance.now()-start)/1000,w=actor.width,h=Math.ceil(actor.height*.6);
    const data=g.getImageData(0,0,w,h).data;
    let left=w,right=-1;
    for(let i=3;i<data.length;i+=4){
      if(data[i]<140)continue;
      const x=(i>>2)%w;left=Math.min(left,x);right=Math.max(right,x);
    }
    const wrist=actor.__wrist;
    rows.push({age,margin:Math.min(left,w-1-right),left,right:w-1-right,flex:+wrist.flex.toFixed(3),
      x:Math.round(wrist.x),y:Math.round(wrist.y),frame:wrist.frame});
    if(age>=snapshotTimes[next]){
      const x=next*width,y=row*height;
      ctx.save();ctx.translate(x,y);ctx.beginPath();ctx.rect(1,1,width-2,height-2);ctx.clip();
      ctx.fillStyle='#b7c1df';ctx.fillRect(0,0,width,height);
      ctx.drawImage(actor,0,0,w,h,0,-14,width,h/w*width);ctx.restore();
      ++next;
    }
  }).observe(document.body,{attributeFilter:['data-frames']});
}
run(async browser=>{
  const page=await browser.newPage({viewport:{width:1920,height:1080},offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  await page.clock.install({time:new Date('2026-12-26T03:03:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:03:02Z'));
  await page.addInitScript(()=>{Math.random=()=>.1;Date.now=()=>1787047595012;});
  await page.goto(url);
  for(let i=0;i<200&&!await page.evaluate(()=>document.body.dataset.ready);++i)await page.waitForTimeout(50);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
  await page.evaluate(monitor);
  const stats={};
  for(const [i,action] of ['cheer','shrug','ponder','explain'].entries()){
    await page.evaluate(([action,i])=>mark(action,i),[action,i]);
    await page.clock.runFor(3220);
    const frames=await page.evaluate(()=>rows);
    const critical=frames.filter(f=>f.margin<4);
    stats[action]={frames:frames.length,worst:frames.reduce((a,b)=>a.margin<b.margin?a:b),
      critical:critical.length,examples:critical.slice(0,4)};
  }
  const samples=await page.evaluate(()=>output());
  writeFileSync(join(root,'preview',(staged?'_':'')+'Acting-trajectory.png'),Buffer.from(samples,'base64'));
  console.log(JSON.stringify(stats));
  assert(Object.values(stats).every(item=>item.critical===0));
}).catch(error=>{console.error(error);process.exitCode=1});
