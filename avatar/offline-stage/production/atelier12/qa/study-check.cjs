'use strict';
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),{pathToFileURL}=require('url');
const {chromium}=require(path.join(process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),'playwright-core'));
const [dir='studio-test',label='test',kind='full']=process.argv.slice(2);
const output=path.resolve('assets',label);
const pageURL=pathToFileURL(path.resolve(dir,'avatar/offline-stage/index.html')).href;
fs.mkdirSync(output,{recursive:true});
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-gpu','--mute-audio']});
 try{
  const page=await chrome.newPage({offline:true,viewport:{width:1400,height:875}});
  let errors=[],urls=[],blocked=[];
  page.on('console',x=>{if(x.type()==='error')errors.push(x.text().slice(0,360))});
  page.on('pageerror',x=>errors.push(x.stack?.slice(0,400)));
  page.on('request',request=>{const url=request.url();urls.push(url);if(!/^(file:|data:|blob:)/.test(url))blocked.push(url)});
  const ready=async()=>{
     await page.waitForFunction(()=>document.querySelector('#time').hasAttribute('aria-valuetext'),null,{timeout:12000});
     await page.waitForTimeout(85);
  };
  const snap=async(name,w,h)=>{
     if(w)await page.setViewportSize({width:w,height:h});
     await page.waitForTimeout(130);
     const sizes=await page.evaluate(()=>{
        const d=document.getElementById('grid'),c=document.getElementById('paper');
        return [innerWidth,innerHeight,document.documentElement.scrollWidth,document.documentElement.scrollHeight,c.clientWidth,c.clientHeight,d.clientHeight];
     });
     console.log(name,sizes.join(' '));
     assert(sizes[2]<=sizes[0]+1,'Horizontal scroll '+name);
     await page.screenshot({path:path.join(output,name+'.png'),fullPage:true});
  };
  const choose=what=>page.locator(what).click({timeout:8000});
  const attr=(s,a)=>page.locator(s).getAttribute(a);
  const wait=async fn=>page.waitForFunction(fn,null,{timeout:14000});
  try{
   await page.goto(pageURL);await ready();
   assert.equal(await page.locator('#audio').evaluate(a=>a.paused),true);
   await snap('library');
   if(kind==='start')return;
   await choose('[data-wear=lab]');
   await choose('[data-lang="-1"]');
   assert.equal(await page.locator('.cut[data-cut]').count(),49);
  await choose('.cut[data-cut=spin]');
  await wait(()=>document.getElementById('scene').textContent==='转一圈' &&
    document.getElementById('clock').textContent.endsWith('4.00 s')&&document.getElementById('paper').dataset.shot==='spin'&&
    +document.getElementById('time').value>=50);
  await snap('spin');
  await wait(()=>document.getElementById('toggle').dataset.playing==='false');
  await choose('.cut[data-cut=heart]');
   await wait(()=>document.getElementById('scene').textContent==='双手比心' && document.getElementById('clock').textContent.endsWith('2.25 s') && +document.querySelector('#time').value>=30);
   await choose('#toggle');await choose('#crop');
   await snap('zoom',1280,752);
   const i=await page.locator('#time').inputValue();
   await choose('#next');await page.waitForTimeout(90);
   assert(+i>=30&&+i<64,'Displayed heart pose');
   assert.equal(+(await page.locator('#time').inputValue()),+i+1,'frame by frame');
   await page.reload();await ready();
   assert.equal(await attr('[data-wear=lab]','aria-pressed'),'true');
   assert.equal(await attr('[data-lang="-1"]','aria-pressed'),'true');
   for(const [lang,suffix] of [[1,'ja-JP.wav'],[0,'zh-CN.wav']]){
      await choose('[data-lang="'+lang+'"]');
      await choose('.cut[data-cut=wink]');
      await wait(()=>document.getElementById('audio').currentTime>.12);
      const audio=await page.locator('audio').evaluate(a=>({src:a.currentSrc,duration:a.duration}));
      assert(audio.src.endsWith(suffix)&&audio.duration>.25);
      console.log('local recording',suffix,audio.duration);
      await wait(()=>document.getElementById('toggle').dataset.playing==='false');
   }
   await choose('[data-lang="-1"]');await choose('[data-view=face]');
   await choose('[data-angle="-90"]');
   await wait(()=>document.getElementById('degree').textContent==='-90°');
   await snap('profile',1440,900);
   await choose('[data-angle="43"]');await page.waitForTimeout(145);await snap('turn',1040,710);
   await choose('[data-view=walk]');await choose('#both');
   await wait(()=>document.getElementById('clock').textContent.endsWith('2.27 s')&&document.getElementById('paper').dataset.shot==='stride_l2'&&+document.getElementById('time').value>29);
   await snap('walk');await choose('[data-view=drop]');
   const file=page.locator('[data-item=app]'),hero=page.locator('#paper');
   const a=await file.boundingBox(),b=await hero.boundingBox();
   await page.mouse.move(a.x+a.width*.5,a.y+a.height*.5);
   await page.mouse.down();await page.mouse.move(b.x+b.width*.5,b.y+b.height*.5,{steps:10});await page.mouse.up();
   await wait(()=>!document.getElementById('menu').hidden);
   await snap('held',1280,780);
   await choose('[data-act=admin]');
   await wait(()=>document.getElementById('toggle').dataset.playing==='false');
   await choose('[data-item=note]');
   await wait(()=>!document.getElementById('menu').hidden);
   assert(await page.locator('[data-act=admin]').isHidden());
   await choose('[data-act=recycle]');
   await wait(()=>!document.getElementById('confirm').hidden);
   await choose('[data-act=store]');
   await wait(()=>document.getElementById('toggle').dataset.playing==='false');
   await choose('nav [data-view=pose]');
   await page.locator('#query').fill('心');
   assert(await page.locator('.cut[data-cut=heart]').isVisible());
   await page.locator('#query').fill('zzzz');assert(await page.locator('#empty').isVisible());
   await choose('#clear');
   await snap('narrow',390,844);
   await snap('short',1060,695);
   console.log('PASS 49 entries, spin, desktop, phone, scrub, selections, walk, two local audio timelines, simulated drop and recycle',urls.length);
  }finally{
    if(errors.length)console.error(JSON.stringify(errors.slice(0,6)));
    assert.equal(errors.length,0,'page error');
    assert.equal(blocked.length,0,'external request');
  }
 } finally{await chrome.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
