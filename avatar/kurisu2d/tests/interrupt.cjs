'use strict';
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run=require('../../tests/chromium.cjs');
const assert=require('node:assert/strict');
const entry=pathToFileURL(join(__dirname,'..',process.argv.includes('--stage')?'preview/_stage':'','index.html')).href;
async function checkSide(browser,side){
  const page=await browser.newPage({offline:true,viewport:{width:1920,height:1080},reducedMotion:'no-preference'});
  await page.addInitScript(value=>{
    window.handRolls=0;
    Math.random=()=>{++window.handRolls;return value};
  },side==='left' ? .1 : .9);
  const errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.clock.install({time:new Date('2026-12-26T04:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T04:00:03Z'));
  await page.goto(entry);
  for(let i=0;i<140&&!await page.evaluate(()=>document.body?.dataset.ready==='true');i++)await page.waitForTimeout(30);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
  // Read both outer strips to catch a raised hand switching to the
  // opposite side even if the published side were to remain unchanged.
  await page.evaluate(side=>{
    const actor=document.getElementById('actor'),g=actor.getContext('2d',{willReadFrequently:true});
    const width=Math.round(actor.width*.225);
    function count(x){
      const img=g.getImageData(x,0,width,actor.height).data;
      let pixels=0;
      for(let i=3;i<img.length;i+=4)if(img[i]>=172)pixels++;
      return pixels;
    }
    window.trace=[];
    const sample=()=>{
      const d=document.body.dataset,q=actor.__wrist;
      if(d.walk!=='false'||d.centerX!=='960'||d.facing!=='front')throw Error('Unexpected movement');
      if(!q||!Number.isFinite(q.x)||!Number.isFinite(q.flex))throw Error('Missing wrist');
      const left=count(0),right=count(actor.width-width);
      window.trace.push({tick:+d.frames,hand:d.hand,flex:q.flex,action:d.action,rolls:window.handRolls,
        wrist:q.x<actor.width/2?'left':'right',pixels:side==='left'?left:right,other:side==='left'?right:left});
    };
    new MutationObserver(sample).observe(document.body,{attributeFilter:['data-frames']});
  },side);
  const samples={};
  for(const action of ['raise_hand','wave']){
    const send=a=>page.evaluate(action=>dispatchEvent(new CustomEvent('amadeus:state',{detail:{action,state:'idle',text:''}})),a);
    const count=()=>page.evaluate(()=>window.trace.at(-1).pixels);
    await page.evaluate(()=>{window.trace.length=0});
    await page.clock.runFor(560);
    const rest=await count();
    await send(action);await page.clock.runFor(480);
    // A host state refresh must not choose another hand or restart the lift.
    await send(action);await page.clock.runFor(480);
    const hold=await count();
    await send('none');await page.clock.runFor(85);
    const inFlight=await count();
    await page.clock.runFor(510);
    const end=await count();
    const trace=await page.evaluate(()=>window.trace);
    const first=trace.findIndex(f=>f.flex>.001),last=trace.findLastIndex(f=>f.flex>.001);
    assert.ok(first>=0&&last>first,side+' '+action+' never raised');
    const active=trace.slice(first,last+1);
    const lowering=active.filter(f=>f.action==='none'&&f.flex>.001);
    samples[action]={rest,hold,inFlight,end,trackedDraws:active.length,interruptedDraws:lowering.length,
      observedHands:[...new Set(active.map(f=>f.hand))],maxOppositePixels:Math.max(...trace.map(f=>f.other))};
    const note=side+' '+action+' '+JSON.stringify(samples[action]);
    assert(hold>rest+400&&inFlight>rest+400&&rest===0&&end===0,note);
    assert.ok(lowering.length>=2&&trace.at(-1).flex<=.001,note);
    assert.equal(trace.at(-1).rolls-trace[0].rolls,1,'expected one choice including refresh and interruption '+note);
    assert.ok(trace.every((f,i)=>f.other===0&&f.tick===trace[0].tick+i),note);
    for(const f of active){
      assert.ok(f.hand===side&&f.wrist===side, 'hand switched '+JSON.stringify(f));
      assert.equal(f.rolls,active[0].rolls,'hand redrawn on interruption '+note);
    }
  }
  assert.deepEqual(errors,[]);
  await page.context().close();
  return samples;
}
run(async browser=>{
  const samples={};
  for(const side of ['left','right'])samples[side]=await checkSide(browser,side);
  console.log(JSON.stringify({pass:true,samples}));
}).catch(e=>{console.error(e);process.exitCode=1});

