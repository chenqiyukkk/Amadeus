'use strict';
// Capture only the private, offline test tab. A virtual clock drives animation.
// Real-time performance is reported by tests/benchmark.cjs, not this export.
const {mkdirSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {pathToFileURL}=require('node:url');
const {once}=require('node:events');
const {spawn}=require('node:child_process');
const assert=require('node:assert/strict');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run=require('../../tests/chromium.cjs');
const dir=join(__dirname,'..','preview');
const entry=name=>pathToFileURL(join(__dirname,'..',name+'.html')).href;
mkdirSync(dir,{recursive:true});
run(async browser=>{
  const page=await browser.newPage({viewport:{width:1600,height:900},offline:true,reducedMotion:'no-preference',serviceWorkers:'block'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  page.on('console',m=>{if(m.type()==='error')errors.push(m.text())});
  await page.clock.install({time:new Date('2026-12-26T03:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:00:03Z'));
  async function open(path) {
    await page.goto(entry(path));
    if(path!=='index')await page.waitForURL(/index\.html\?/);
    for(let i=0;i<120;i++){
      if(await page.evaluate(()=>document.body?.dataset.ready==='true'))return;
      await page.waitForTimeout(40);
    }
    throw Error('Scene did not start '+errors.join(' '));
  }
  const state=()=>page.evaluate(()=>({...document.body.dataset,anchors:window.amadeusAvatar.getAnchors()}));
  const emit=(type,detail)=>page.evaluate(([type,detail])=>dispatchEvent(new CustomEvent('amadeus:'+type,{detail})),[type,detail]);
  async function film(name,count,moments){
    await open(name);
    const keys=new Map(moments),seen={},motion=new Set();
    const proc=spawn('ffmpeg',['-nostdin','-y','-hide_banner','-loglevel','error',
      '-framerate','20','-f','image2pipe','-vcodec','mjpeg','-i','pipe:0','-an',
      '-c:v','libx264','-preset','fast','-threads','3','-pix_fmt','yuv420p','-crf','15',
      '-movflags','+faststart',join(dir,'Kurisu-'+name+'.mp4')],{windowsHide:true,stdio:['pipe','ignore','inherit']});
    const done=once(proc,'close');
    let last=null,maxLock=0,contacts=0;
    try{
      for(let i=0;i<count;i++){
        await page.clock.runFor(50);
        const bytes=await page.screenshot({type:'jpeg',quality:96});
        if(!proc.stdin.write(bytes))await once(proc.stdin,'drain');
        const d=await state();motion.add(d.motion);
        if(keys.has(i)){
          const part=keys.get(i);seen[part]=d;
          writeFileSync(join(dir,part+'.jpg'),bytes);
        }
        if(name==='hands'){
          assert.equal(d.walk,'false');assert.equal(d.centerX,'800');
          assert.equal(d.facing,'front');assert.equal(d.direction,'0');
          if(last){
            for(const key of ['leftFoot','rightFoot']){
              const a=d.anchors[key],b=last.anchors[key];
              maxLock=Math.max(maxLock,Math.abs(a.x-b.x)*d.anchors.width,Math.abs(a.y-b.y)*d.anchors.height);
              contacts++;
            }
          }
        }
        last=d;
      }
    }finally{
      proc.stdin.end();assert.equal((await done)[0],0);
    }
    const info={frames:count,fps:20,seconds:count/20,phases:[...motion],contacts,maxLock,seen};
    writeFileSync(join(dir,name+'.json'),JSON.stringify(info,null,2)+'\n');
    if(name==='demo'){
      assert.equal(seen.wave.action,'wave');
      assert.equal(seen.point.action,'raise_hand');
      assert.equal(seen.folded.art,'folded');
    }else{
      for(const key of ['home','reach','store','miss'])assert.ok(motion.has(key),key);
      assert.equal(last.motion,'home');assert.equal(last.centerX,'800');assert.equal(contacts,2*(count-1));assert.equal(maxLock,0);
    }
    console.log('PASS',name,count,'frames,',contacts,'still contacts, max anchor delta',maxLock);
  }
  async function still(name,delay=450){
    await page.clock.runFor(delay);
    await page.screenshot({path:join(dir,'Kurisu-'+name+'-4K.png'),omitBackground:true});
    const d=await state();assert.equal(d.viewport,'3840x2160');
    console.log(name,d.art,d.action,d.motion,d.hover);
  }
  if(!process.argv.includes('--movies')){
    await page.setViewportSize({width:3840,height:2160});
    await open('front');await still('front');
    await emit('hover',{targetId:'sample',normalizedX:.91,normalizedY:.12});await still('hover',690);
    await emit('leave');await page.clock.runFor(900);
    await emit('state',{state:'speaking',action:'wave',text:'你好，我是牧濑红莉栖。'});await still('wave',967);
    await open('folded');await still('folded',750);
    await open('close');await emit('state',{state:'listening',action:'none',text:''});await still('close',800);
    await open('index');await still('full');
    await emit('state',{state:'idle',action:'raise_hand',text:''});await still('explain',850);
    await page.clock.runFor(1900);
    await emit('motion','collect');await still('offer',836);await still('stow',545);
    await page.clock.runFor(1500);
    await emit('motion','front');await emit('state',{state:'idle',action:'raise_hand',text:''});await still('raise',876);
    await page.setViewportSize({width:1600,height:900});
  }
  if(!process.argv.includes('--stills')){
    await film('demo',250,[[8,'idle'],[39,'wave'],[77,'listen'],[105,'think'],[137,'point'],[175,'blink'],[201,'folded']]);
    await film('hands',250,[[7,'resting'],[31,'raised'],[88,'offered'],[105,'collecting'],[154,'greeting'],[220,'putback'],[246,'centered']]);
  }
  assert.deepEqual(errors,[]);
}).catch(e=>{console.error(e);process.exitCode=1});
