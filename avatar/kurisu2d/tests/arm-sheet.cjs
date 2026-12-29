'use strict';
const {writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),stage=process.argv.includes('--stage');
const entry=pathToFileURL(join(root,stage?'preview/_stage':'','index.html')).href;
run(async browser=>{
  const page=await browser.newPage({viewport:{width:2048,height:2160},offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  const errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.clock.install({time:new Date('2026-12-26T09:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T09:00:02Z'));
  await page.goto(entry);
  for(let i=0;i<100;i++){
    if(await page.evaluate(()=>document.body?.dataset.ready==='true'))break;
    await page.waitForTimeout(30);
  }
  assert.deepEqual(errors,[]);
  await page.evaluate(()=>{window.sheet=document.createElement('canvas');sheet.width=1548;sheet.height=1530;});
  const stamps=[[80,260,350,410,515,850],[230,305,392,810,1335,1800],[235,310,385,550,825,1175]];
  for(const [row,action] of ['raise_hand','collect','wave'].entries()){
    await page.evaluate(s=>dispatchEvent(new CustomEvent('amadeus:'+ (s==='collect'?'motion':'state'),
      {detail:s==='collect'?s:{state:'idle',action:s,text:''}})),action);
    let prev=0;
    for(const [col,ms] of stamps[row].entries()){
      await page.clock.runFor(ms-prev);prev=ms;
      const state=await page.evaluate(({col,row,ms})=>{
        const g=sheet.getContext('2d'),actor=document.querySelector('#actor');
        const x=col*258,y=row*510;
        g.fillStyle='#3c5569';g.fillRect(x,y,258,510);
        const right=document.body.dataset.hand==='right';
        g.drawImage(actor,right?actor.width-577:9,38,568,1124,x,y,258,510);
        g.fillStyle='#b4cad8';g.font='12px monospace';g.fillText(ms+' ms',x+12,y+24);
        return {...document.body.dataset};
      },{row,col,ms});
      assert.equal(state.centerX,'1024');assert.equal(state.facing,'front');
    }
    await page.clock.runFor(2800-prev);
  }
  const data=await page.evaluate(()=>sheet.toDataURL().split(',')[1]);
  writeFileSync(join(root,'preview',stage?'_arm-sheet.png':'Kurisu-arm-sheet.png'),Buffer.from(data,'base64'));
  assert.deepEqual(errors,[]);
  console.log('PASS idle, gesture and palm contact poses remained centered');
}).catch(e=>{console.error(e);process.exitCode=1});
