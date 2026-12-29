'use strict';
const path=require('path'),assert=require('assert/strict'),{pathToFileURL}=require('url');
const {chromium}=require(path.join(process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),'playwright-core'));
const [root='stage']=process.argv.slice(2);
const url=pathToFileURL(path.resolve(root,'avatar/offline-stage/index.html')).href;
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--mute-audio','--disable-gpu','--disable-background-networking']});
 const page=await browser.newPage({offline:true,viewport:{width:1260,height:820}});
 const errors=[];
 page.on('pageerror',e=>errors.push(e.message));
 page.on('request',r=>{if(!r.url().startsWith('file:')&&!r.url().startsWith('data:'))errors.push(r.url())});
 const click=async a=>page.locator(a).click({timeout:6000});
 const wait=async (f,t=6500)=>page.waitForFunction(f,null,{timeout:t});
 const stopped=async (t=6500)=>wait(()=>document.querySelector('#toggle').dataset.playing==='false',t);
 const seek=async frac=>page.locator('#time').evaluate((el,q)=>{el.value=Math.round(el.max*q);el.dispatchEvent(new Event('input',{bubbles:true}))},frac);
 const state=()=>page.evaluate(()=>{const q=s=>document.querySelector('#'+s),a=q('audio');return {time:a.currentTime,recorded:!!a.getAttribute('src'),playing:!a.paused,ended:a.ended,moving:q('toggle').dataset.playing==='true',count:+q('time').max,frame:+q('time').value,menu:!q('menu').hidden,confirm:!q('confirm').hidden,label:q('scene').textContent}});
 let bad=0;
 async function test(label,fn){
   try{
      await page.goto(url);await wait(()=>document.querySelector('#time').hasAttribute('aria-valuetext'));
      await fn();console.log('PASS',label);
   }catch(e){bad++;console.log('FAIL',label,e.message.split('\n')[0],JSON.stringify(await state()))}
 }
 try{
  await test('scrub later than line',async()=>{
     await click('[data-lang="1"]');await click('[data-cut=bow]');
     await wait(()=>document.querySelector('#audio').currentTime>.04);
     await seek(.82);await click('#toggle');await stopped(3000);
     const s=await state();assert(s.frame===s.count&&!s.playing);
  });
  await test('pause while audio outlasts action',async()=>{
     await click('[data-lang="1"]');await click('[data-cut=wink]');
     await wait(()=>document.querySelector('#audio').currentTime>1.34);
     await click('#toggle');const a=await state();assert(a.frame===a.count&&!a.playing);
     await click('#toggle');await page.waitForTimeout(125);const b=await state();
     assert(b.frame===a.count&&b.time>=a.time-.04,'resumed from beginning');await stopped();
  });
  await test('scrub before and after receiving',async()=>{
     await click('[data-lang="-1"]');await click('nav [data-view=drop]');await click('[data-item=app]');
     await wait(()=>!document.querySelector('#menu').hidden);
     await click('[data-act=recycle]');assert((await state()).confirm);
     await seek(.4);const a=await state();
     assert(!a.menu&&!a.confirm,'stale confirmation still available');
     await seek(1);await wait(()=>!document.querySelector('#menu').hidden,1200);
     await click('#menu [data-act=return]');await stopped();
     assert((await state()).label==='原样退还');
     await click('[data-item=note]');await wait(()=>!document.querySelector('#menu').hidden);
     await click('[data-act=locate]');await stopped();assert((await state()).label.includes('定位'));
  });
  await test('open, admin and locate have individual reply gestures',async()=>{
     await click('[data-lang="-1"]');await click('nav [data-view=drop]');
     for(const [choice,expected] of [['open','nod'],['admin','raise_hand'],['locate','explain']]){
        await click('[data-item=app]');await wait(()=>!document.querySelector('#menu').hidden);
        await click('[data-act='+choice+']');
        const end=await page.evaluate(w=>{
          const a=window.AMADEUS_STUDY.cuts.classic;
          return a.offer.frames.length+a[w].frames.length-2;
        },expected);
        const s=await state();assert.equal(s.count,end,'missing '+expected);
        await seek(.81);await page.waitForFunction(w=>document.querySelector('#paper').dataset.shot===w,expected,{timeout:5000});
        assert.equal(await page.locator('#paper').getAttribute('data-shot'),expected);
        await seek(.095);await wait(()=>document.querySelector('#paper').dataset.shot==='offer');
        await seek(.97);await click('#toggle');await stopped();
     }
  });
  await test('unavailable clip or voice device must not hang',async()=>{
     await click('[data-lang="1"]');
     await page.evaluate(()=>{document.querySelector('audio').play=()=>new Promise(()=>{})});
     await click('[data-cut=wink]');await stopped(7000);
  });
  await test('switch voice, wear, step and restart',async()=>{
     await click('[data-lang="0"]');await click('[data-cut=fix_hair]');
     await wait(()=>document.querySelector('audio').currentTime>.16);
     await click('[data-wear=lab]');await click('[data-lang="-1"]');
     let s=await state();assert(!s.playing&&!s.recorded);
     await click('[data-lang="1"]');
     await wait(()=>document.querySelector('audio').currentSrc.endsWith('ja-JP.wav')&&document.querySelector('audio').currentTime>.06);
     await click('#prev');s=await state();assert(!s.playing&&!s.moving);
     await click('#toggle');await stopped();
     await click('nav [data-view=face]');await click('[data-angle="-90"]');await click('#toggle');
     await wait(()=>+document.querySelector('#time').value>5);
     await click('nav [data-view=pose]');s=await state();assert(!s.moving&&!s.playing);
  });
  assert.deepEqual(errors,[]);assert.equal(bad,0,'Failed tests');
 }finally{await browser.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
