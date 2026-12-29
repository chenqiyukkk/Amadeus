'use strict';
const assert=require('node:assert/strict');
const {copyFileSync}=require('node:fs');
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
const stage=process.argv.includes('--stage');
const dir=stage?join(root,'preview','_stage'):root;
if(stage)for(const file of ['acting.html','acting-preview.css','acting-preview.js'])
  copyFileSync(join(root,file),join(dir,file));
const url=pathToFileURL(join(dir,'acting.html')).href;
const output=key=>join(root,'preview',(stage?'_':'')+'Acting-'+key+'.png');
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',viewport:{width:1360,height:870}});
  const issues=[];
  page.on('pageerror',e=>issues.push(e.message));
  page.on('requestfailed',r=>issues.push(r.url()));
  page.on('request',r=>{if(!r.url().startsWith('file:'))issues.push(r.url())});
  await page.clock.install({time:new Date('2026-12-26T03:03:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:03:02Z'));
  await page.goto(url);
  for(let i=0;i<200&&!await page.evaluate(()=>document.body.dataset.ready);++i)await page.waitForTimeout(40);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
  const state=async ms=>{
    await page.clock.runFor(ms);
    return page.evaluate(()=>({...document.body.dataset,auto:document.querySelector('#play').getAttribute('aria-pressed')}));
  };
  const click=id=>page.locator(id).click();
  const gestures=['wave','raise_hand','nod','explain','ponder','shrug','cheer','wink','shake_head','hands_on_hips','bow'];
  const moods=['neutral','caring','proud','refusal','tsundere','joyful','curious','sleepy','surprised','skeptical'];
  assert.equal(await page.locator('[data-gesture]').count(),gestures.length);
  assert.equal(await page.locator('[data-tone]').count(),moods.length);
  const start=await state(1100);
  assert.equal(start.auto,'true');assert.equal(start.art,'front');
  const next=await state(3500);
  assert.notEqual(start.action,next.action);
  await click('[data-outfit="classic"]');
  assert.equal((await state(170)).outfit,'classic');
  await click('[data-camera="folded"]');
  assert.equal((await state(300)).art,'folded');
  await click('#walk');
  const walking=await state(1430);
  assert.equal(walking.art,'full');assert.equal(walking.stroll,'out');assert.equal(walking.auto,'false');
  await page.screenshot({path:output('stroll')});
  await click('[data-gesture="hands_on_hips"]');
  const brake=await state(133);
  assert.equal(brake.stroll,'out');assert.equal(brake.action,'hands_on_hips');
  assert(Math.abs(+brake.centerX- +walking.centerX)<32,'walk returned to origin instead of stopping');
  const hips=await state(1750);
  assert.equal(hips.stroll,'rest');assert.equal(hips.action,'hands_on_hips');
  assert.equal(hips.facing,'front');
  assert.equal(await page.locator('#walk').getAttribute('aria-pressed'),'true');
  assert.match(await page.locator('#scene').innerText(),/叉腰/);
  assert(await page.evaluate(()=>Object.values(document.getElementById('actor').__wrists).every(p=>p.flex===1)));
  await page.screenshot({path:output('walk-hips')});
  const returning=await state(3710);
  assert.equal(returning.stroll,'return');
  assert.equal(returning.action,'none');
  assert.equal((await state(5100)).stroll,'home');
  await click('#walk');await state(1400);
  await click('[data-tone="curious"]');await state(890);
  assert.equal((await state(400)).stroll,'rest');
  await page.keyboard.press('Escape');assert.equal((await state(140)).stroll,'home');
  await click('[data-camera="front"]');
  assert.equal((await state(570)).art,'front');
  await click('[data-gesture="hands_on_hips"]');await state(1390);
  await page.screenshot({path:output('hips')});
  await page.evaluate(()=>dispatchEvent(new CustomEvent('amadeus:state',{detail:{
    state:'speaking',action:'hands_on_hips',text:'我就知道，问题出在杯盖上。'}})));
  await state(330);
  const caption=await page.evaluate(()=>{
    const actor=document.getElementById('actor'),rect=actor.getBoundingClientRect();
    const main=document.querySelector('main').getBoundingClientRect();
    const text=document.getElementById('caption').getBoundingClientRect();
    const hands=Math.max(...Object.values(actor.__wrists).map(p=>p.y));
    return {margin:(text.top-rect.top)/rect.height-hands/actor.height,centre:Math.abs(text.left+text.width/2-main.left-main.width/2),
      below:text.top>=main.bottom,visible:text.bottom<=innerHeight};
  });
  assert(caption.margin>.1&&caption.centre<1&&caption.below&&caption.visible,JSON.stringify(caption));
  await click('[data-outfit="lab"]');
  assert.equal((await state(280)).outfit,'lab');
  await click('#walk');await state(710);
  await click('#walk');
  assert.equal((await state(230)).stroll,'home');
  await click('#walk');
  assert.equal((await state(13500)).stroll,'home');
  assert.equal(await page.locator('#walk').getAttribute('aria-pressed'),'false');
  await click('[data-camera="front"]');await state(500);
  for(const name of gestures){
    await click('[data-gesture="'+name+'"]');
    const d=await state(250);
    assert.equal(d.action,name);
    assert.equal(d.auto,'false');
  }
  for(const name of moods){
    await click('[data-tone="'+name+'"]');
    assert.equal((await state(270)).mood,name);
  }
  await click('[data-gesture="ponder"]');await state(1370);
  await page.screenshot({path:output('lab')});
  await page.keyboard.press('Escape');await state(850);
  for(const [width,height] of [[1360,870],[1024,650],[540,800],[390,844]]){
    await page.setViewportSize({width,height});
    await state(300);
    const metrics=await page.evaluate(()=>{
      const actor=document.querySelector('#actor').getBoundingClientRect(),main=document.querySelector('main').getBoundingClientRect();
      const eyes=window.amadeusAvatar.getAnchors().eyes;
      return {fits:actor.left>=main.left-1&&actor.right<=main.right+1&&actor.height<=main.height+1,
        width:document.body.scrollWidth,eyes:[main.x+main.width*eyes.x,main.y+main.height*eyes.y]};
    });
    assert(metrics.fits&&metrics.width<=width,JSON.stringify(metrics));
    await page.mouse.click(...metrics.eyes);
    const d=await state(275);
    assert.equal(d.contact,'face');
    assert.equal(d.action,'none');
    await state(1010);
  }
  await click('#play');assert.equal((await state(370)).auto,'true');
  await click('#play');assert.equal((await state(3900)).action,'none');
  await page.emulateMedia({reducedMotion:'reduce'});
  await click('#walk');
  const reduced=await state(310);
  assert.equal(reduced.stroll,'home');
  assert.equal(await page.locator('#walk').getAttribute('aria-pressed'),'false');
  assert.match(await page.locator('#scene').innerText(),/减少动态效果/);
  assert.deepEqual(issues,[]);
  console.log(JSON.stringify({pass:true,gestures:gestures.length,moods:moods.length,layouts:4,
    outfits:2,views:3,walk:['brake','rest','resume','home','stop','escape','reduced'],caption,offline:true}));
}).catch(error=>{console.error(error);process.exitCode=1});
