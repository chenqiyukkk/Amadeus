'use strict';
const fs=require('fs'),assert=require('assert/strict'),path=require('path'),{pathToFileURL}=require('url');
const {chromium}=require(path.join(process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),'playwright-core'));
const [root='stage',out='speed-study',profile='standard']=process.argv.slice(2);
const dir=path.resolve('assets',out);
fs.mkdirSync(dir,{recursive:true});
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--mute-audio','--disable-background-networking','--disable-renderer-backgrounding']});
 try{
   const page=await browser.newPage({viewport:{width:1472,height:935},deviceScaleFactor:1,offline:true,serviceWorkers:'block'});
   const errors=[];
   page.on('pageerror',e=>errors.push(String(e)));page.on('request',r=>{if(!/^(file|data|blob):/.test(r.url()))errors.push(r.url())});
   await page.goto(pathToFileURL(path.resolve(root,'avatar/offline-stage/index.html')).href);
   await page.waitForFunction(()=>document.getElementById('field').getAttribute('aria-busy')==='false');
   await page.locator('[data-lang="-1"]').click();await page.locator('#crop').click();
   const trial=profile==='long'?['wave','listen','fix_hair','adjust_tie','cross_arms','look_right','facepalm','dance','lean','heart','balance','surprised','bow','cheer','laugh'].filter(x=>x!=='lean'):['wave','listen','fix_hair','adjust_tie','look_right','heart'];
   const results=[];
   for(const id of trial){
     const item=await page.evaluate(id=>new Promise((resolve,reject)=>{
        const g=k=>document.getElementById(k),start=performance.now(),d=window.AMADEUS_STUDY.cuts.classic[id];
        let n=-1,time=0,first=0,max=0,count=0;
        const spans=[];
        const b=document.querySelector('[data-cut="'+id+'"]');b.click();
        const tick=t=>{
           const now=performance.now(),k=+g('time').value;
           if(now-start>12000)return reject(new Error('Timed out '+id));
           if(g('field').getAttribute('aria-busy')==='false'&&g('paper').dataset.shot===id&&k!==n){
               if(!first)first=now;
               else {spans.push(now-time);max=Math.max(max,now-time)}
               count++;n=k;time=now;
           }
           if(g('toggle').dataset.playing!=='false')return requestAnimationFrame(tick);
           spans.sort((a,b)=>a-b);
           resolve({id,count,expected:d.frames.length,seconds:d.seconds,start:Math.round(first-start),rate:+((now-first)/(d.seconds*1000)).toFixed(3),p95:Math.round(spans[Math.floor(spans.length*.95)]),max:Math.round(max)});
        };
        requestAnimationFrame(tick);
     }),id);
     console.log(JSON.stringify(item));results.push(item);
     assert(item.count===item.expected);
     await page.evaluate(()=>{const e=document.getElementById('time');e.value=Math.round(e.max*.47);e.dispatchEvent(new Event('input'))});
     await page.waitForTimeout(260);
     await page.screenshot({path:path.join(dir,id+'.png'),clip:{x:225,y:114,width:560,height:665}});
   }
   assert.deepEqual(errors,[]);fs.writeFileSync(path.join(dir,'time.json'),JSON.stringify(results,null,2));
 }finally{await browser.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1})
