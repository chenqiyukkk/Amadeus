'use strict';
// Record wrist details at fixed time offsets from real gestures in the file
// entry. This is a visual proof sheet only, not a performance measurement.
const {writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),stage=process.argv.includes('--stage');
const path=pathToFileURL(join(root,stage?'preview/_stage':'','index.html')).href;
run(async browser=>{
  const page=await browser.newPage({viewport:{width:3840,height:2160},offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  const issues=[];
  page.on('pageerror',e=>issues.push(e.message));
  await page.clock.install({time:new Date('2026-12-26T09:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T09:00:03Z'));
  await page.goto(path);
  for(let i=0;i<160;i++){
    if(await page.evaluate(()=>document.body?.dataset.ready==='true'))break;
    await page.waitForTimeout(40);
  }
  assert.deepEqual(issues,[]);
  await page.evaluate(()=>{
    const sheet=window.sheet=document.createElement('canvas');sheet.width=1680;sheet.height=1180;
    const g=sheet.getContext('2d');
    g.fillStyle='#192e40';g.fillRect(0,0,sheet.width,sheet.height);
    g.fillStyle='#f4f1ec';g.font='600 25px "Microsoft YaHei",sans-serif';
    g.fillText('抬手与放下',28,44);
    g.fillStyle='#a8bccb';g.font='17px "Microsoft YaHei",sans-serif';
    g.fillText('上两行是抬手，下两行是收手。取自本机 4K 画布，手腕居中。',212,43);
    window.sample=(i,ms)=>{
      const actor=document.querySelector('#actor'),a=actor.__wrist;
      const col=i%6,row=Math.floor(i/6);
      const cx=20+col*275,cy=74+row*272;
      g.fillStyle='#3c5569';g.fillRect(cx,cy,263,260);
      g.save();g.beginPath();g.rect(cx,cy,263,260);g.clip();
      const vx=Math.sin(a.angle),vy=-Math.cos(a.angle);
      g.drawImage(actor,Math.round(cx+131-a.x-vx*37),Math.round(cy+130-a.y-vy*37));
      g.restore();
      g.fillStyle='#c6d5df';g.font='15px Consolas,monospace';
      g.fillText((ms/1000).toFixed(2)+' s',cx+12,cy+23);
      return a;
    };
  });
  const emit=a=>page.evaluate(action=>dispatchEvent(new CustomEvent('amadeus:state',{detail:{action,state:'idle',text:''}})),a);
  await page.clock.runFor(380);await emit('raise_hand');
  const times=[80,130,200,280,365,436,516,595,680,760,845,964,1510,1630,1710,1780,1850,1920,2000,2075,2160,2240,2330,2480];
  let last=0;const wrist=[];
  for(let i=0;i<times.length;i++){
    const ms=times[i];await page.clock.runFor(ms-last);last=ms;
    wrist.push(await page.evaluate(({i,ms})=>window.sample(i,ms),{i,ms}));
  }
  assert.deepEqual(issues,[]);
  const data=await page.evaluate(()=>sheet.toDataURL().split(',')[1]);
  writeFileSync(join(root,'preview',stage?'_wrist-sheet.png':'Kurisu-wrist-sheet.png'),Buffer.from(data,'base64'));
  console.log('Sampled hand sprites',wrist.map(a=>a.frame).join(','));
}).catch(e=>{console.error(e);process.exitCode=1});
