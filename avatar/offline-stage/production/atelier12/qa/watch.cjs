'use strict';
const {pathToFileURL}=require('url'),path=require('path'),fs=require('fs'),assert=require('assert/strict');
const {chromium}=require(path.join(process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),'playwright-core'));
const [root='review-test',arg='watch']=process.argv.slice(2),out=path.resolve('assets',arg);
const url=pathToFileURL(path.resolve(root,'avatar/offline-stage/review/20261228/index.html')).href;
fs.mkdirSync(out,{recursive:true});
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--mute-audio','--disable-background-networking','--disable-gpu']});
 try{
   const page=await browser.newPage({offline:true,serviceWorkers:'block',viewport:{width:1440,height:900}});
   const errs=[];
   page.on('pageerror',e=>errs.push(e.stack));page.on('console',m=>{if(m.type()==='error')errs.push(m.text().slice(0,300))});
   page.on('request',r=>{if(!/^(file|data|blob):/.test(r.url()))errs.push(r.url())});
   page.setDefaultTimeout(10000);
   const wait=async(f,v)=>{await page.waitForFunction(f,v,{timeout:14000})};
   const click=s=>page.locator(s).click();
   const ready=async k=>wait(k=>{const v=document.getElementById('movie');return v.currentSrc.endsWith(k+'.mp4')&&v.readyState>=2&&!v.seeking&&v.videoWidth===1920},k);
   const play=async()=>{await click('#play');await wait(()=>!document.querySelector('video').paused)};
   const get=()=>page.evaluate(()=>{const v=document.querySelector('video');return {time:v.currentTime,paused:v.paused,rate:v.playbackRate,loop:v.loop,cues:document.querySelectorAll('.cue').length}});
   const snap=async(n,w,h)=>{
      if(w)await page.setViewportSize({width:w,height:h});
      await page.waitForTimeout(195);
      const box=await page.evaluate(()=>[innerWidth,document.documentElement.scrollWidth,innerHeight,document.documentElement.scrollHeight,document.getElementById('movie').clientWidth]);
      console.log(n,...box);assert(box[1]<=box[0]+1,'Oversize '+n);
      await page.screenshot({path:path.join(out,n+'.png'),fullPage:true});
   };
   const cue=async(n,hz)=>{
     const b=page.locator('.cue').nth(n),t=+(await b.getAttribute('data-frame'))/hz;
     await b.click();await wait(t=>{const m=document.getElementById('movie');return !m.seeking&&Math.abs(m.currentTime-t)<.004},t);
     assert.equal(await b.getAttribute('aria-current'),'true');
   };
   await page.goto(url);await ready('Profile');assert((await get()).paused);
   await cue(2,60);
   const stamp=await page.evaluate(()=>new Promise((resolve,reject)=>{
     const v=document.getElementById('movie'),h=setTimeout(()=>reject(Error('No exact video frame')),4300);
     v.requestVideoFrameCallback((now,meta)=>{clearTimeout(h);resolve(meta.mediaTime)});
     v.currentTime=98/60+.0008;
   }));
   assert.equal(Math.round(stamp*60),98);
   await cue(2,60);await snap('profile');
   const t=(await get()).time;
   await click('#next');await wait(t=>Math.abs(document.getElementById('movie').currentTime-t-1/60)<.001,t);
   await click('#prev');await wait(t=>Math.abs(document.getElementById('movie').currentTime-t)<.001,t);
   await click('[data-rate=".5"]');await click('#loop');
   await click('[data-scene=walk]');await ready('Walk');
   const b=await get();assert(b.loop&&b.paused&&b.rate===.5&&Math.abs(b.time-t)<.002,'Paired time/speed '+JSON.stringify(b));
   await snap('walk',1050,695);await play();
   await wait(t=>document.querySelector('video').currentTime>t+.1,t);
   await click('[data-scene=profile]');await ready('Profile');await wait(()=>!document.querySelector('video').paused);
   await click('[data-scene=voice]');await ready('Voice');assert((await get()).paused);
   await click('[data-rate="1"]');await click('#loop');
   await click('#mute');assert(await page.locator('#movie').evaluate(x=>x.muted));await click('#mute');
   await page.locator('#seek').evaluate(el=>{el.value='150';el.dispatchEvent(new Event('input'))});
   await wait(()=>Math.abs(document.getElementById('movie').currentTime-5)<.001);
   for(let i=0;i<9;i++)await cue(i,30);
   await play();await wait(()=>document.querySelector('video').currentTime>19.4);
   await page.evaluate(()=>document.querySelector('video').pause());
   await snap('voice',1370,822);
   await click('[data-scene=actions]');await ready('Actions');
   for(let i=0;i<16;i++)await cue(i,30);
   await snap('actions',1150,768);await snap('mobile',360,782);
   await click('[data-scene=art]');
   await wait(()=>document.querySelector('#photo img').naturalWidth>1200);
   await snap('guide',1234,854);await snap('tiny',320,700);
   assert.deepEqual(errs,[]);console.log('Verified A/B switch, keyboard steps, all action and voice chapters, static plate, no audio output or network');
 }finally{await browser.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1})
