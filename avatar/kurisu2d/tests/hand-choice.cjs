'use strict';
// Exercise consecutive gestures in ONE offline page. Deliberately repeat one
// side, then switch it. The WebView2 recording uses the native RNG instead.
const {join}=require('node:path');
const {writeFileSync}=require('node:fs');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'), stage=process.argv.includes('--stage');
const entry=pathToFileURL(join(root,stage?'preview/_stage':'','index.html')).href;
run(async browser=>{
  const page=await browser.newPage({viewport:{width:1920,height:2160},offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  await page.clock.install({time:new Date('2026-12-26T07:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T07:00:02Z'));
  await page.goto(entry);
  for(let i=0;i<160&&!await page.evaluate(()=>document.body?.dataset.ready==='true');++i)await page.waitForTimeout(50);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
  await page.evaluate(()=>{
    window.rolls=0;
    Math.random=()=>[.1,.1,.9,.9,.1,.9,.9,.1,.9][window.rolls++]??.3;
    window.sheet=document.createElement('canvas');
    sheet.width=2*850;sheet.height=2*1160;
    const g=sheet.getContext('2d');
    g.fillStyle='#3c5569';g.fillRect(0,0,sheet.width,sheet.height);
    window.snapshot=slot=>{
      const actor=document.getElementById('actor');
      const d=document.body.dataset;
      if(slot>=0){
        const x=slot%2*850,y=Math.floor(slot/2)*1160;
        g.save();g.beginPath();g.rect(x,y,850,1160);g.clip();
        g.drawImage(actor,x+Math.round((850-actor.width)/2),y-46);g.restore();
      }
      const q=actor.__wrist;
      return {rolls,hand:d.hand,phase:d.pickup,side:q.x<actor.width/2?'left':'right',flex:q.flex,cx:d.centerX};
    };
  });
  const fire=(name,d)=>page.evaluate(([n,detail])=>dispatchEvent(new CustomEvent('amadeus:'+n,{detail})),[name,d]);
  const state=action=>fire('state',{action,state:'idle',text:''});
  const sample=(ms,slot=-1)=>page.clock.runFor(ms).then(()=>page.evaluate(s=>window.snapshot(s),slot));
  const pickup=phase=>fire('pickup',{phase,shortcut:true});
  const check=(d,side,rolls)=>{
    assert.equal(d.rolls,rolls);assert.equal(d.hand,side);assert.equal(d.side,side);assert.equal(d.cx,'960');
  };
  await sample(225);
  await state('nod');await sample(30);await state('none');
  await fire('state',{action:'wave',state:'idle',text:'',hand:'right'});
  assert.equal((await sample(90)).rolls,0);
  const chosen=[];
  for(const [action,side,slot] of [['raise_hand','left',0],['wave','left',2],['raise_hand','right',1],['wave','right',3]]){
    await state(action);
    const d=await sample(1040,slot);
    chosen.push(d.hand);check(d,side,chosen.length);assert(d.flex>.95);
    await state(action);check(await sample(180),side,chosen.length);
    check(await sample(1370),side,chosen.length);
  }
  for(const side of ['left','right']){
    chosen.push(side);
    for(const [phase,ms] of [['preview',100],['reach',750],['store',860],['stored',650],['restore',980],['return',1420],['clear',600]]){
      await pickup(phase);check(await sample(ms),side,chosen.length);
    }
  }
  await state('raise_hand');check(await sample(1130),'right',7);
  await state('wave');
  const retiring=await sample(96);
  assert(retiring.flex>.1&&retiring.side==='right','Old wrist jumped shoulders');
  check(await sample(1040),'left',8);
  await state('none');assert.equal((await sample(640)).flex,0);
  await fire('motion','miss');check(await sample(1030),'right',9);
  check(await sample(1520),'right',9);
  assert.deepEqual(errors,[]);
  if(!process.argv.includes('--check')){
    const bytes=await page.evaluate(()=>sheet.toDataURL().split(',')[1]);
    writeFileSync(join(root,'preview',stage?'_both-sheet.png':'Both-sheet.png'),Buffer.from(bytes,'base64'));
  }
  console.log(JSON.stringify({pass:true,chosen,transferPhases:7,interruption:true,miss:true}));
}).catch(e=>{console.error(e);process.exitCode=1});
