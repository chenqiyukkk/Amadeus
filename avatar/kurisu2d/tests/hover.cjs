'use strict';
// Test the orbit and preview scripts against the local browser entry. No
// Explorer enumeration, icon lookup or global cursor hooks. Fake icons only.
const assert=require('node:assert/strict');
const {join}=require('node:path');
const {readFileSync,writeFileSync}=require('node:fs');
const {spawn}=require('node:child_process');
const {once}=require('node:events');
process.env.PLAYWRIGHT_CORE ||=require.resolve('playwright-core');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
const file=(...parts)=>readFileSync(join(root,...parts),'utf8');
const desktop=name=>file('../../desktop',name);
const orbit=name=>file('../../desktop-orbit',name);
const output=name=>join(root,'preview',name);
const html='https://amadeus.invalid/wallpaper.html?view=full&preview=1';
run(async browser=>{
  const page=await browser.newPage({viewport:{width:1600,height:900},offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  const issues=[];
  page.on('pageerror',e=>issues.push(e.message));
  page.on('requestfailed',r=>issues.push(r.url()));
  await page.route(/^https?:/,r=>{
    const path=r.request().url()===html?'index.html':new URL(r.request().url()).pathname.slice(1);
    if(!['index.html','style.css','bundle.js'].includes(path))return r.abort();
    return r.fulfill({path:join(root,path)});
  });
  await page.addInitScript({content:[
    'window.chrome??={};window.chrome.webview=new EventTarget();window.sent=[];window.chrome.webview.postMessage=m=>sent.push(m)',
    desktop('bridge.js'),orbit('pointers.js'),desktop('wallpaper/hover.js'),
    'window.OrbitStyles='+JSON.stringify(orbit('orbit.css')),orbit('layout.js'),orbit('orbit.js'),
    "window.cues=[];addEventListener('amadeus:hover',({detail:d})=>cues.push([d.normalizedX,d.normalizedY]));"
  ].join(';\n')});
  await page.clock.install({time:new Date('2026-12-26T04:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T04:00:03Z'));
  await page.goto(html);
  for(let i=0;i<120;i++){
    if(await page.evaluate(()=>document.body.dataset.ready==='true'))break;
    await page.waitForTimeout(40);
  }
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
  const install=async scale=>page.evaluate(scale=>{
    const defs=[
      ['笔记','#eab968','M17 13H45V51H17ZM23 24H39M23 32H39M23 40H34'],
      ['日历','#d6838b','M12 18H52V52H12ZM12 28H52M22 13V22M42 13V22M25 39L30 44L40 34'],
      ['相册','#8a9dea','M12 16H52V48H12ZM12 44L25 31L35 41L42 33L52 43M40 25H41'],
      ['时钟','#69b5c8','M32 12A20 20 0 1 0 32 52A20 20 0 1 0 32 12M32 21V32L40 37'],
      ['实验记录','#6599d9','M12 14H52V50H12ZM21 40V33M32 40V22M43 40V28'],
      ['资料夹','#749ab7','M10 49V16H26L33 23H54V49ZM10 26H54'],
      ['邮件','#6ab7a1','M11 17H53V47H11ZM11 18L32 34L53 18'],
      ['终端','#6a7596','M10 15H54V49H10ZM19 25L27 32L19 39M34 39H44']
    ];
    const items=defs.map(([name,color,path],i)=>{
      const c=document.createElement('canvas');c.width=c.height=128;
      const g=c.getContext('2d');g.scale(2,2);g.beginPath();g.roundRect(2,2,60,60,15);
      g.fillStyle=color;g.fill();g.strokeStyle='#fff';g.lineWidth=3.6;g.lineJoin=g.lineCap='round';g.stroke(new Path2D(path));
      return {id:(i+1).toString(16).padStart(32,'0'),kind:'system',name,icon:c.toDataURL()};
    });
    AmadeusOrbit.mount(items,{scale,onRequest:()=>{throw Error('Icon opened')}});
    return Array.from(document.getElementById('amadeus-orbit').shadowRoot.querySelectorAll('button.item img'),img=>{
      const r=img.getBoundingClientRect();return [r.left+r.width/2,r.top+r.height/2]
    }).sort((a,b)=>a[0]-b[0]);
  },scale);
  await progressFull();
  async function progressFull(){
    await page.clock.runFor(300);
    assert.equal(await page.evaluate(()=>document.body.dataset.art),'full');
    await page.mouse.move(800,315);await page.clock.runFor(650);
    assert.equal(await page.evaluate(()=>document.body.dataset.pointerTarget),'actor');
    assert.equal(await page.evaluate(()=>document.body.dataset.hover),'true');
    await page.mouse.move(8,8);await page.clock.runFor(250);
    assert.equal(await page.evaluate(()=>document.body.dataset.hover),'false');
    const controls=await install(1);
    await page.mouse.move(...controls.at(-1));await page.clock.runFor(870);
    assert.equal(await page.evaluate(()=>document.body.dataset.hover),'true');
    assert.ok(await page.evaluate(()=>amadeusAvatar.getAnchors().feet?.y>.85));
    await page.screenshot({path:output('orbit-full.jpg'),quality:96});
    await page.mouse.move(8,8);
    await page.evaluate(()=>{
      AmadeusOrbit.unmount();
      dispatchEvent(new CustomEvent('amadeus:motion',{detail:'front'}));
      window.cues.length=0;
    });
    await page.clock.runFor(850);
  }
  const positions=await install(1);
  assert.ok(positions.length>=6);
  const left=positions[0],right=positions.at(-1);
  const progress=async ms=>{await page.clock.runFor(ms);return page.evaluate(()=>({
    anchors:amadeusAvatar.getAnchors(),hover:document.body.dataset.hover,
    targets:cues.length,art:document.body.dataset.art,action:document.body.dataset.action,
    pose:document.body.dataset.motion,items:document.body.dataset.pickup
  }))};
  const before=await progress(400);
  assert.equal(before.anchors.feet,null);
  assert.equal(before.hover,'false');
  await page.mouse.move(...left);await progress(45);await page.mouse.move(8,8);
  const pass=await progress(300);assert.equal(pass.targets,0);
  const show=process.argv.includes('--video');
  const proc=show?spawn('ffmpeg',['-nostdin','-y','-hide_banner','-loglevel','error','-framerate','20','-f','image2pipe','-vcodec','mjpeg','-i','pipe:0','-an',
    '-c:v','libx264','-threads','3','-pix_fmt','yuv420p','-crf','15','-movflags','+faststart',output('Kurisu-hover.mp4')],{windowsHide:true,stdio:['pipe','ignore','inherit']}):null;
  const done=show?once(proc,'close'):null;
  const samples={before};
  try{
    for(let n=0;n<134;n++){
      if(n===5)await page.mouse.move(...left);
      if(n===32)await page.mouse.move(left[0]+2,left[1]+2);
      if(n===53||n===109)await page.mouse.move(8,8);
      if(n===64)await page.mouse.move(...right);
      const d=await progress(50);
      if(n===23||n===46||n===82||n===133)samples[({23:'left',46:'held',82:'right',133:'rest'})[n]]=d;
      if(show){
        const b=await page.screenshot({type:'jpeg',quality:96});
        if(n===23)writeFileSync(output('orbit.jpg'),b);
        if(!proc.stdin.write(b))await once(proc.stdin,'drain');
      }
    }
  }finally{if(proc){proc.stdin.end();assert.equal((await done)[0],0)}}
  assert.ok(samples.left.anchors.eyes.x<.497&&samples.right.anchors.eyes.x>.503);
  assert.equal(samples.held.targets,1,'trigger repeated on the same target');
  assert.equal(samples.right.targets,2);assert.equal(samples.rest.hover,'false');
  assert.ok(Math.abs(samples.rest.anchors.eyes.x-.5)<.004);
  for(const sample of Object.values(samples))assert.equal([sample.art,sample.action,sample.pose,sample.items].join('/'),'front/none/home/clear');
  const direct=await page.evaluate(()=>[
    amadeusAvatar.hover('bad',1.01,0),amadeusAvatar.hover('',.2,.3),
    amadeusAvatar.hover('bad',-.1,.2),amadeusAvatar.hover('bad',.1,NaN),
    amadeusAvatar.hover('example',.08,.6)]);
  assert.deepEqual(direct,[false,false,false,false,true]);
  await progress(400);await page.evaluate(()=>amadeusAvatar.leave());await progress(600);
  await page.setViewportSize({width:3840,height:2160});
  await progress(250);const hi=await install(2);await progress(200);
  await page.mouse.move(...hi.at(-1));await progress(920);
  await page.screenshot({path:output('Kurisu-orbit-4K.png')});
  await page.mouse.move(8,8);
  await page.evaluate(()=>dispatchEvent(new CustomEvent('amadeus:motion',{detail:'full'})));
  await progress(450);
  await page.mouse.move(...hi[0]);const figure=await progress(870);
  assert.equal(figure.hover,'true');
  await page.screenshot({path:output('Kurisu-orbit-full-4K.png')});
  assert.deepEqual(await page.evaluate(()=>sent),[]);
  assert.deepEqual(issues,[]);
  writeFileSync(output('hover.json'),JSON.stringify(samples,null,2)+'\n');
  console.log('PASS real orbit and hover scripts, synthetic targets, repeated and short hover, two directions, leave, no web messages');
}).catch(e=>{console.error(e);process.exitCode=1});
