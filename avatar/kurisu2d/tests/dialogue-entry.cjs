'use strict';
const assert=require('node:assert/strict');
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const run=require('../../tests/chromium.cjs');
run(async browser=>{
  const page=await browser.newPage({offline:true,viewport:{width:1280,height:1024},reducedMotion:'no-preference'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  await page.clock.install({time:new Date('2026-12-26T03:02:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:02:05Z'));
  await page.goto(pathToFileURL(join(__dirname,'../dialogue.html')).href);
  await page.waitForURL(/index\.html\?demo=dialogue&view=front/);
  for(let i=0;i<160&&!await page.evaluate(()=>document.body.dataset.ready==='true');i++)await page.waitForTimeout(40);
  const history=[];
  for(const [seconds,state,mood='neutral',action='none'] of [
    [1.2,'idle'],[3.6,'listening'],[5.9,'thinking'],[8.4,'speaking','neutral','raise_hand'],
    [11.5,'speaking','caring'],[14.3,'speaking','tsundere'],[17.5,'speaking','neutral','wave'],
    [20.6,'idle'],[22.7,'idle']]){
    await page.clock.runFor(Math.round(1000*(seconds-(history.at(-1)?.seconds||0))));
    const result=await page.evaluate(()=>{
      const d=document.body.dataset;
      return [d.ready,d.art,d.state,d.mood,d.action,d.centerX,d.walk,!document.querySelector('#caption').hidden];
    });
    assert.deepEqual(result,['true','front',state,mood,action,'640','false',state==='speaking']);
    history.push({seconds,state,mood,action});
  }
  assert.deepEqual(errors,[]);
  console.log(JSON.stringify({pass:true,scope:'Offline loop with virtual time',history},null,2));
}).catch(e=>{console.error(e);process.exitCode=1});
