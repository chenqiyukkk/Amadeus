'use strict';
// Capture the actual stage in a private browser. A test-only 60 Hz frame
// clock makes both passes sample exactly the same positions on the timeline.
const {createHash}=require('node:crypto');
const {readFileSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {once}=require('node:events');
const {spawn}=require('node:child_process');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),preview=join(root,'preview');
const stage=process.argv.includes('--stage'),baked=process.argv.includes('--baked');
const dir=stage?join(preview,'_stage'):root;
const output=name=>join(preview,(stage?'_':'')+'Turn-'+name);
const script=baked?join(root,'../../desktop/actor-baked.js'):join(dir,'bundle.js');
const digest=()=>createHash('sha256').update(readFileSync(script)).digest('hex');
const host='https://amadeus.invalid';
const files=new Map([['/wallpaper.html',join(dir,'index.html')],['/style.css',join(dir,'style.css')],['/bundle.js',script]]);
function clock(){
  let now=1000,tick=0;
  const timer=performance.now.bind(performance);
  const tasks=new Map();
  Date.now=()=>1787047595012;
  performance.now=()=>now;
  window.requestAnimationFrame=callback=>{tasks.set(++tick,callback);return tick};
  window.cancelAnimationFrame=id=>tasks.delete(id);
  window.stepFrame=ms=>{
    now+=ms;
    const callbacks=Array.from(tasks.values());
    tasks.clear();
    const start=timer();
    for(const task of callbacks)task(now);
    window.drawTime=timer()-start;
  };
}
function prepare(){
  const actor=document.getElementById('actor'),data=document.body.dataset;
  const make=(w,h)=>{
    const c=document.createElement('canvas');c.width=w;c.height=h;
    return c.getContext('2d',{willReadFrequently:true,alpha:false});
  };
  const view=make(1024,940),sheet=make(1860,908);
  const sky=view.createLinearGradient(0,900,1024,0);
  sky.addColorStop(0,'#eddbdf');sky.addColorStop(.55,'#c8d1ed');sky.addColorStop(1,'#9ccbdc');
  const fire=(name,detail)=>dispatchEvent(new CustomEvent('amadeus:'+name,{detail}));
  const s=.946*actor.height/990,x0=actor.width/2-509*s,y0=Math.round(actor.height-990*s);
  window.startShake=(text='')=>fire('state',{state:text?'speaking':'idle',action:'shake_head',text});
  fire('fps',{fps:30,paused:false});
  const copies=new Map([[0,[1,'正面']],[19,[2,'向画面右侧']],[44,[0,'向画面左侧']]]);
  const color='#142037',bg='#ecf7ff';
  function scan(x0,y0,x1,y1,match){
    const x=Math.round(x0),w=Math.round(x1)-x,h=y1-y0;
    const p=view.getImageData(x,y0,w,h).data;
    let total=0,sum=0,lo=x+w,hi=x;
    for(let i=0;i<w*h;i++){
      if(!match(p[4*i],p[4*i+1],p[4*i+2]))continue;
      const u=x+i%w;
      sum+=u;total++;
      if(u<lo)lo=u;
      if(u>hi)hi=u;
    }
    return {x:total?+(sum/total).toFixed(2):null,width:total?hi-lo+1:0,total};
  }
  const skin=(r,g,b)=>r>205&&g>172&&b>145;
  window.drawTurn=(i,video)=>{
    const a=window.amadeusAvatar.getAnchors();
    view.fillStyle=sky;view.fillRect(0,0,1024,940);
    view.drawImage(actor,x0,y0,1024*s,940*s,0,0,1024,940);
    if(copies.has(i)){
      const [j,label]=copies.get(i);
      sheet.fillStyle=color;sheet.fillRect(620*j,0,620,908);
      sheet.drawImage(view.canvas,202,0,620,850,j*620+1,0,618,850);
      sheet.fillStyle=bg;sheet.font='500 25px "Microsoft YaHei UI"';
      sheet.textAlign='center';sheet.fillText(label,j*620+310,888);
    }
    const eyes=[(a.eyes.x*a.width-actor.width/2)/s+509,(a.eyes.y*a.height-y0)/s];
    const row={i,eyes,blink:+data.blink,action:data.action,drawMs:+drawTime.toFixed(2)};
    const cx=eyes[0],iris=x=>scan(x-54,388,x+54,432,(r,g,b)=>b>35&&b-r>14&&b-g>8);
    row.iris=[iris(cx-91),iris(cx+91)];
    row.nose=scan(cx-30,477,cx+30,500,(r,g,b)=>r<217&&g<187);
    row.lips=scan(cx-49,546,cx+49,566,(r,g,b)=>r<159&&g<139);
    row.chin=scan(392,624,630,632,skin);
    row.ear=[scan(288,377,328,465,skin).total,scan(690,377,745,465,skin).total];
    row.tie=scan(430,732,600,760,(r,g,b)=>r>60&&r<131&&g<40&&b<54);
    row.shoulder=scan(60,831,965,835,(r,g,b)=>r>188&&b-r<9&&Math.abs(g-r)<9);
    row.crown=scan(179,200,852,202,(r,g,b)=>r<170&&r>g+15);
    if(video){
      row.frame=view.canvas.toDataURL('image/jpeg',.985).split(',')[1];
    }
    return row;
  };
  window.sheetBytes=()=>sheet.canvas.toDataURL().split(',')[1];
}
async function encode(images,slow){
  const args=['-nostdin','-y','-hide_banner','-loglevel','error','-framerate',slow?'24':'60',
    '-f','image2pipe','-vcodec','mjpeg','-i','pipe:0','-an','-c:v','libx264','-threads','3',
    '-preset','fast','-pix_fmt','yuv420p','-crf','15','-movflags','+faststart',output(slow?'slow.mp4':'normal.mp4')];
  const proc=spawn('ffmpeg',args,{windowsHide:true,stdio:['pipe','ignore','inherit']});
  const done=once(proc,'close');
  for(const bytes of images)if(!proc.stdin.write(bytes))await once(proc.stdin,'drain');
  proc.stdin.end();assert.equal((await done)[0],0);
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',
    viewport:{width:1280,height:1047}});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===host&&files.has(url.pathname))return route.fulfill({path:files.get(url.pathname)});
    errors.push('Unexpected request '+url);return route.abort();
  });
  const hash=digest();
  await page.addInitScript(clock);
  await page.goto(host+'/wallpaper.html?view=close&captions=0&fps=60');
  for(let n=0;n<160&&!await page.evaluate(()=>document.body.dataset.ready);n++)await page.waitForTimeout(40);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true',JSON.stringify(errors));
  await page.evaluate(prepare);
  const video=process.argv.includes('--video'),frames=[],samples=[];
  for(let i=-24;i<132;i++){
    const row=await page.evaluate(([i,video])=>{
      stepFrame(1000/60);
      if(i===0)startShake();
      return drawTurn(i,video);
    },[i,video]);
    if(video){frames.push(Buffer.from(row.frame,'base64'));delete row.frame;}
    samples.push(row);
  }
  const sheet=Buffer.from(await page.evaluate(()=>sheetBytes()),'base64');
  const [centre,right,left,rest]=samples.filter(f=>[0,19,44,98].includes(f.i));
  const core=samples.filter(f=>f.i>=10&&f.i<=78);
  const span=k=>Math.max(...core.map(f=>f[k].x))-Math.min(...core.map(f=>f[k].x));
  const draws=core.map(f=>f.drawMs).sort((a,b)=>a-b);
  const summary={hash,baked,frames:samples.length,
    span:Object.fromEntries(['tie','shoulder','crown','nose','lips','chin'].map(k=>[k,+span(k).toFixed(2)])),
    farIris:[left.iris[0].width,right.iris[1].width],nearIris:[left.iris[1].width,right.iris[0].width],
    ears:[left.ear,right.ear],p95DrawMs:draws[Math.floor(draws.length*.95)]};
  console.log(JSON.stringify(summary));
  // These are independently measured pixel regions, in original portrait units.
  for(const key of ['tie','shoulder','crown'])assert(span(key)<2,'body drift '+key);
  assert(span('nose')>91&&span('nose')>span('lips')+11&&span('lips')>span('chin')+5);
  assert(right.ear[0]>300&&right.ear[1]<250&&left.ear[0]<120&&left.ear[1]>500);
  for(const [far,near] of [[left.iris[0],left.iris[1]],[right.iris[1],right.iris[0]]])
    assert(far.width<near.width*.85&&far.width>near.width*.61,'eye foreshortening');
  for(const key of ['nose','lips','chin'])assert(Math.abs(rest[key].x-centre[key].x)<2,'failed to settle '+key);
  const noSave=process.argv.includes('--check');
  if(!noSave)writeFileSync(output('close.png'),sheet);
  if(video){
    await encode(frames,false);await encode(frames,true);
  }
  assert.equal(digest(),hash);
  assert.deepEqual(errors,[]);
  if(!noSave)writeFileSync(output('check.json'),JSON.stringify({summary,samples},null,2)+'\n');
  console.log('PASS stationary collar and shoulders, rotating face, occlusion, return to centre');
}).catch(e=>{console.error(e);process.exitCode=1});
