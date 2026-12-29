'use strict';
const assert=require('node:assert/strict');
const {join}=require('node:path');
const {readFileSync,writeFileSync}=require('node:fs');
const {createHash}=require('node:crypto');
const run=require('../../tests/chromium.cjs');
const dir=join(__dirname,'..');
const stage=process.argv.includes('--stage'),baked=process.argv.includes('--baked');
const script=join(dir,baked?'../../desktop/actor-baked.js':stage?'preview/_stage/bundle.js':'bundle.js');
const hash=()=>createHash('sha256').update(readFileSync(script)).digest('hex');
const output=name=>join(dir,'preview',(stage?'_':'')+'Hips-'+name);
function setup(){
  const actor=document.querySelector('#actor'),data=document.body.dataset;
  const make=(w,h)=>{const canvas=document.createElement('canvas');canvas.width=w;canvas.height=h;return canvas.getContext('2d')};
  const close=make(1728,944),film=make(2064,732),cloth=make(1700,510);
  const sky=['#c4d5eb','#d5d1e9'];
  const cue=(type,detail)=>dispatchEvent(new CustomEvent('amadeus:'+type,{detail}));
  window.outfit=fit=>cue('outfit',fit);
  window.go=action=>cue('state',{state:'idle',action,text:''});
  window.snap=(fit,i)=>{
    const s=.946*actor.height/1514;
    const x=actor.width/2-509*s,y=Math.round(actor.height-1514*s);
    const draw=(g,col,row,w,h,w0,h0,top)=>{
      g.fillStyle=sky[fit];g.fillRect(col*w+1,row*h+1,w-2,h-2);
      g.drawImage(actor,x+(516-w0/2)*s,y+top*s,w0*s,h0*s,col*w+1,row*h+1,w-2,h-2);
    };
    draw(film,i,fit,344,366,1475,1569,-55);
    if(i===3){
      draw(close,fit,0,864,944,1498,1637,-123);
      draw(cloth,fit,0,850,510,1570,942,610);
    }
    return {fit:data.outfit,action:data.action,left:actor.__wrists.left,right:actor.__wrists.right};
  };
  window.images=()=>[close,film,cloth].map(g=>g.canvas.toDataURL().split(',')[1]);
  window.track=[];
  new MutationObserver(()=>{
    const {left,right}=actor.__wrists;
    track.push({left,right,t:performance.now(),fit:data.outfit,w:actor.width});
  }).observe(document.body,{attributeFilter:['data-frames']});
}
run(async browser=>{
  const before=hash();
  const page=await browser.newPage({offline:true,serviceWorkers:'block',viewport:{width:1800,height:1344},reducedMotion:'no-preference'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  const files=new Map([['/wallpaper.html',join(dir,'index.html')],['/style.css',join(dir,'style.css')],['/bundle.js',script]]);
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin==='https://amadeus.invalid'&&files.has(url.pathname))return route.fulfill({path:files.get(url.pathname)});
    errors.push(url.href);return route.abort();
  });
  await page.clock.install({time:new Date('2026-12-27T03:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-27T03:00:03Z'));
  await page.addInitScript(()=>{Date.now=()=>1787047595012;Math.random=()=>.1});
  await page.goto('https://amadeus.invalid/wallpaper.html?view=front&captions=0');
  for(let i=0;i<200&&!await page.evaluate(()=>document.body.dataset.ready);i++)await page.waitForTimeout(40);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true',JSON.stringify(errors));
  await page.evaluate(setup);
  const stats=[];
  for(const [i,name] of ['lab','classic'].entries()){
    await page.evaluate(name=>outfit(name),name);
    await page.clock.runFor(570);
    await page.evaluate(()=>{track.length=0;go('hands_on_hips')});
    const shots=[];
    for(const [k,delay] of [240,220,250,690,1520,510].entries()){
      await page.clock.runFor(delay);
      shots.push(await page.evaluate(([i,k])=>snap(i,k),[i,k]));
    }
    await page.clock.runFor(515);
    const frames=await page.evaluate(()=>track);
    const hold=frames.filter(p=>p.left.flex===1&&p.right.flex===1);
    assert(hold.length>34,name+' waist pose not sustained');
    assert.equal(shots[3].fit,name);
    const range=(side,k)=>Math.max(...hold.map(p=>p[side][k]))-Math.min(...hold.map(p=>p[side][k]));
    const speed=side=>Math.max(...frames.slice(1).map((p,i)=>Math.hypot(p[side].x-frames[i][side].x,p[side].y-frames[i][side].y)*1000/30/(p.t-frames[i].t)));
    // The two wrist contacts straddle the unchanged centre of the waist.
    const s=.946*1344/1514*.865;
    for(const p of hold){
      const centre=p.w/2+(516-509)*s;
      assert(Math.abs((p.left.x+p.right.x)/2-centre)<13,name+' hands not centred on waist '+JSON.stringify(p));
      assert(p.right.x-p.left.x>525*s&&p.right.x-p.left.x<625*s,'unexpected wrist spread');
      assert(p.left.y>1110&&p.left.y<1160&&p.right.y-p.left.y>13&&p.right.y-p.left.y<29,'wrist height');
    }
    for(const side of ['left','right']){
      assert.equal(frames.at(-1)[side].flex,0);
      assert(range(side,'x')<7&&range(side,'y')<9,'hands drift on the waist');
      assert(speed(side)<46,'wrist discontinuity '+side+' '+speed(side));
    }
    stats.push({name,draws:frames.length,hold:hold.length,maxStepAt30Hz:Math.max(speed('left'),speed('right')),pose:shots[3]});
  }
  assert.deepEqual(errors,[]);assert.equal(before,hash());
  if(!process.argv.includes('--check')){
    const images=await page.evaluate(()=>window.images());
    for(const [i,key] of ['pose','trajectory','detail'].entries())
      writeFileSync(output(key+'.png'),Buffer.from(images[i],'base64'));
    writeFileSync(output('check.json'),JSON.stringify({sha256:before,baked,stats},null,2)+'\n');
  }
  console.log(JSON.stringify({pass:true,baked,stats}));
}).catch(e=>{console.error(e);process.exitCode=1});
