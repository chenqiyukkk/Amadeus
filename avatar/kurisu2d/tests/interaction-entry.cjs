'use strict';
// Only a private, headless tab receives synthetic in-page input.
const {join}=require('node:path');
const {writeFileSync}=require('node:fs');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
run(async browser=>{
  const page=await browser.newPage({offline:true,viewport:{width:1280,height:860},serviceWorkers:'block',reducedMotion:'no-preference'});
  const issues=[];
  page.on('pageerror',e=>issues.push(e.message));
  page.on('requestfailed',r=>issues.push(r.url()));
  await page.clock.install({time:new Date('2026-12-26T03:02:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:02:05Z'));
  await page.goto(pathToFileURL(join(root,'interaction.html')).href);
  await page.waitForURL(/index\.html\?demo=interaction&view=front/);
  for(let i=0;i<160&&!await page.evaluate(()=>document.body.dataset.ready==='true');i++)await page.waitForTimeout(40);
  assert.equal(await page.locator('#lab button').count(),11);
  const measurements=[];
  async function see(ms,reaction,mood='neutral'){
    await page.clock.runFor(ms);
    const r=await page.evaluate(()=>{
      const d=document.body.dataset;
      return {reaction:d.reaction,taps:+d.taps,hand:d.hand,mood:d.mood,walk:d.walk,center:+d.centerX,
        eyeX:+amadeusAvatar.getAnchors().eyes.x.toFixed(5)};
    });
    measurements.push(r);
    assert.deepEqual([r.reaction,r.mood,r.walk,r.center],[reaction,mood,'false',640]);
    return r;
  }
  const point=async index=>{
    const box=await page.locator('#lab .labIcon').nth(index).boundingBox();
    return [box.x+box.width/2,box.y+box.height/2];
  };
  await page.mouse.move(...await point(0));const left=await see(550,'icon');
  await page.mouse.move(...await point(1));const right=await see(650,'icon');
  assert(right.eyeX>left.eyeX);
  await page.mouse.move(461,499);await see(500,'near');
  await page.mouse.click(461,499);assert.equal((await see(310,'tap')).taps,1);
  await page.mouse.click(461,499);assert.equal((await see(220,'tap')).taps,1);
  await page.screenshot({path:join(root,'preview/Interaction-demo.png')});
  await see(880,'near');
  await page.mouse.move(35,30);await page.mouse.click(35,30);
  assert.equal((await see(400,'none')).taps,1);
  const press=label=>page.getByRole('button',{name:label,exact:true}).click();
  for(const [label,mood] of [['关心','caring'],['得意','proud'],['拒绝','refusal'],['傲娇','tsundere']]){
    await press(label);await see(510,'none',mood);
  }
  await press('待机');
  for(const name of ['抬手','挥手']){
    await press(name);const first=await see(1100,'none');
    await see(1650,'none');await press(name);const second=await see(1100,'none');
    assert.notEqual(first.hand,second.hand,name+' should change sides on immediate repeat');
    await see(1650,'none');
  }
  assert.deepEqual(issues,[]);
  console.log(JSON.stringify({pass:true,controlledClock:true,measurements},null,2));
}).catch(e=>{console.error(e);process.exitCode=1});
