'use strict';
// node quality.cjs [--only=external,adaptive]  (production is always the reference)
const assert = require('node:assert/strict');
const { existsSync, mkdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const root = join(__dirname,'..'), dist = join(__dirname,'dist'), out = join(__dirname,'quality');
const variants = ['external','atlas','compact','adaptive','inline','baked','lean'];
const only = process.argv.find(v => v.startsWith('--only='))?.slice(7).split(',');
const names = [...new Set(['production',...(only || variants)])];
for (const n of names) assert.ok(n === 'production' || variants.includes(n),'Unknown variant '+n);
const viewport = { width:3840, height:2160 };
const origin = 'https://amadeus.invalid';
const entry = origin+'/index.html?view=full&preview=1&captions=0';
const epoch = Date.parse('2026-12-26T04:00:00Z'), start = 4096;
const write = (file,data) => writeFileSync(join(out,file),data);

// This independent offline page decodes the browser's composited PNGs. No
// canvas readback or extra drawImage resampling touches the renderer under test.
function installMeter(names) {
  const refs = new Map(), offset = 1344, W = 1152, H = 2160;
  const crop = document.createElement('canvas');
  crop.width = W; crop.height = H;
  const ctx = crop.getContext('2d',{willReadFrequently:true});
  const board = document.createElement('canvas'), cell = 604, row = 702;
  board.width = 28+cell*names.length; board.height = 118+row*4;
  const g = board.getContext('2d');
  g.fillStyle = '#101d2a'; g.fillRect(0,0,board.width,board.height);
  g.imageSmoothingEnabled = false;
  g.fillStyle = '#accbde'; g.font = '22px "Microsoft YaHei",sans-serif';
  g.fillText('4K 画面局部   /   2 倍像素放大',24,34);
  g.font = '600 31px "Segoe UI",sans-serif'; g.fillStyle = '#f5f8fc';
  names.forEach((name,i) => g.fillText(name,24+cell*i,84));
  const face = [1774,76,292,320], eyes = [1828,234,184,84];
  const rnd = v => +v.toFixed(5);
  // Foreground mask is the union of both silhouettes, including lost edges.
  // Evaluate face, eyes and hand at the same absolute coordinates in every run.
  function compare(a,b,[x0,y0,w,h],mask=false) {
    let n=0, err=0, sq=0, changed=0, lapA=0, lapB=0, peak=0;
    const lap = (p,i) => p[i-1]+p[i+1]+p[i-W]+p[i+W]-4*p[i];
    for (let y=y0; y<y0+h; y++) {
      for (let i=y*W+x0-offset,end=i+w; i<end; i++) {
        if (mask && !a.fg[i] && !b.fg[i]) continue;
        const k=i*4;
        let delta=0;
        for (let c=k; c<k+3; ++c) {
          const d=Math.abs(a.rgba[c]-b.rgba[c]);
          err+=d; sq+=d*d; delta=Math.max(delta,d);
        }
        ++n; changed+=+(delta>8); peak=Math.max(peak,delta);
        lapA+=lap(a.luma,i)**2; lapB+=lap(b.luma,i)**2;
      }
    }
    if (!n) throw Error('Empty comparison region');
    return { pixels:n, mae:rnd(err/(3*n)), rmse:rnd(Math.sqrt(sq/(3*n))), maxChannel:peak,
      changedOver8Pct:rnd(100*changed/n), sharpness:rnd(Math.sqrt(lapB/n)),
      sharpnessRatio:lapA ? rnd(Math.sqrt(lapB/lapA)) : null };
  }
  function geometry(image) {
    const {rgba,fg} = image;
    // Measure the center of the coat below the resting hands. Use the
    // median scanline so a waving arm cannot drag the center sideways.
    const centers=[];
    for (let y=1220; y<1390; y+=3) {
      let lo=W,hi=-1;
      for (let x=0;x<W;x++) if (fg[y*W+x]) { lo=Math.min(lo,x); hi=x; }
      if (hi-lo>120) centers.push(offset+(lo+hi+1)/2);
    }
    if (centers.length<45) throw Error('Missing lower coat');
    centers.sort((a,b)=>a-b);
    function sole(x0) {
      const points=[];
      for (let y=1890; y<2130; ++y) for (let x=x0; x<x0+220; ++x) {
        const i=4*(y*W+x-offset), green=rgba[i+1];
        if (green>rgba[i]+7 && green>rgba[i+2]+12 && green>35) points.push([x,y]);
      }
      if (points.length<100) throw Error('Missing green slipper at x='+x0);
      const y=points.at(-1)[1]+1, band=points.filter(p=>p[1]>=y-16);
      return {x:rnd(band.reduce((s,p)=>s+p[0]+.5,0)/band.length),y};
    }
    return { centerX:centers[centers.length>>1], left:sole(1700), right:sole(1920) };
  }
  const draw = (col,r,label,[x,y,w,h]) => {
    const dx=24+cell*col,dy=104+row*r;
    g.font='22px "Microsoft YaHei",sans-serif'; g.fillStyle='#b7cfdf';
    g.fillText(label,dx,dy+25);
    g.drawImage(crop,x-offset,y,w,h,dx,dy+40,w*2,h*2);
  };
  window.inspectPNG = async ({name,pose,bytes,wrist}) => {
    const img=new Image(); img.src='data:image/png;base64,'+bytes;
    await img.decode();
    if (img.width!==3840 || img.height!==2160) throw Error('Screenshot is not native 4K');
    ctx.drawImage(img,-offset,0);
    const rgba=ctx.getImageData(0,0,W,H).data, luma=new Float32Array(W*H), fg=new Uint8Array(W*H);
    let handPixels=0;
    for (let i=0; i<fg.length; ++i) {
      const k=i*4,r=rgba[k],green=rgba[k+1],b=rgba[k+2];
      luma[i]=.2126*r+.7152*green+.0722*b;
      fg[i]=+(Math.max(Math.abs(r-60),Math.abs(green-85),Math.abs(b-105))>16);
      if (i>W*170 && i<W*1160 && i%W+offset<1740 && r>135 && r-green>9 && r-b>16 && green>b-4)
        ++handPixels;
    }
    const pos=geometry({rgba,fg}), image={rgba,luma,fg,pos,wrist};
    if (name==='production') refs.set(pose,image);
    const ref=refs.get(pose), col=names.indexOf(name);
    if (!ref) throw Error('Missing production reference '+pose);
    const regions={ actor:compare(ref,image,[offset+1,1,W-2,H-2],true),
      face:compare(ref,image,face), eyes:compare(ref,image,eyes) };
    if (pose==='idle') draw(col,0,'待机',face);
    if (pose==='raised') draw(col,1,'说话并抬手',face);
    if (pose==='tap') draw(col,2,'点击回应',face);
    if (pose==='raising' || pose==='raised') {
      const hand=[Math.round(ref.wrist.x)-146,Math.round(ref.wrist.y)-160,292,320];
      regions.hand=compare(ref,image,hand);
      if (pose==='raised') draw(col,3,'抬手细节',hand);
    }
    const displacement = side => rnd(Math.hypot(pos[side].x-ref.pos[side].x,pos[side].y-ref.pos[side].y));
    return { regions, pos, handPixels, deltaPx:{ centerX:pos.centerX-ref.pos.centerX,
      leftFoot:displacement('left'), rightFoot:displacement('right') } };
  };
  window.contactSheet = () => board.toDataURL('image/png').split(',')[1];
}

async function measure(browser,meter,name,reference) {
  const bundle = name==='production' ? join(root,'bundle.js') : join(dist,name,'bundle.js');
  assert.ok(existsSync(bundle),'Missing '+bundle);
  const page = await browser.newPage({ viewport,deviceScaleFactor:1,offline:true,
    serviceWorkers:'block',reducedMotion:'no-preference' });
  const issues=[], assets=new Set(), samples={};
  page.on('pageerror',e=>issues.push(e.message));
  page.on('requestfailed',r=>issues.push(r.url()));
  page.on('websocket',ws=>issues.push(ws.url()));
  let release;
  const gate=new Promise(resolve=>{ release=resolve; });
  try {
    await page.route('**/*',async route=>{
      const req=route.request(), u=new URL(req.url());
      if (u.origin===origin && req.method()==='GET') {
        if (u.pathname==='/index.html') return route.fulfill({path:join(root,'index.html')});
        if (u.pathname==='/style.css') return route.fulfill({path:join(root,'style.css')});
        if (u.pathname==='/bundle.js') { await gate; return route.fulfill({path:bundle}); }
        const file=u.pathname.match(/\/assets\/([a-zA-Z0-9_.-]+\.png)$/)?.[1];
        if (file && name!=='production' && existsSync(join(dist,'assets',file))) {
          assets.add(file);
          return route.fulfill({path:join(dist,'assets',file),contentType:'image/png'});
        }
      }
      issues.push('Blocked '+u.pathname);
      return route.abort();
    });
    await page.clock.install({time:new Date(epoch-start)});
    await page.clock.pauseAt(new Date(epoch));
    await page.clock.setFixedTime(new Date(epoch));
    await page.addInitScript(()=>{ Math.random=()=>.1; });
    // Navigation replays clock installation with a small variable offset.
    // Hold the actual script until an exact multiple of the 16 ms rAF tick.
    await page.goto(entry,{waitUntil:'commit'});
    const initial=await page.evaluate(()=>performance.now());
    assert.ok(initial<=start,'Clock setup exceeded calibration interval');
    await page.clock.runFor(start-initial);
    release();
    await page.waitForLoadState('load');
    for(let i=0; i<400 && !issues.length; i++) {
      if(await page.evaluate(()=>document.body?.dataset.ready)) break;
      await page.waitForTimeout(50);
    }
    assert.deepEqual(issues,[]);
    assert.equal(page.url(),entry);
    assert.deepEqual(await page.evaluate(()=>[Date.now(),performance.now(),document.body.dataset.ready,
      document.body.dataset.frames]),[epoch,start,'true','1'],'first frame calibration');
    const emit=(type,detail)=>page.evaluate(([type,detail])=>{
      dispatchEvent(new CustomEvent('amadeus:'+type,{detail}));
    },[type,detail]);
    const snapshot=()=>page.evaluate(()=>{
      const d=document.body.dataset, c=document.getElementById('actor'), a=c.getBoundingClientRect();
      const p=c.__wrist;
      return { now:performance.now(),frames:+d.frames, art:d.art, state:d.state, action:d.action, hand:d.hand,
        blink:d.blink, mood:d.mood, reaction:d.reaction, taps:+d.taps, canvas:[c.width,c.height],
        cssBox:[a.x,a.y,a.width,a.height], wrist:p && { kind:p.kind,index:p.frame,flex:p.flex,
          x:a.x+p.x*a.width/c.width, y:a.y+p.y*a.height/c.height } };
    });
    let elapsed=0;
    async function capture(pose,ms) {
      await page.clock.runFor(ms);
      elapsed+=ms;
      const d=await snapshot();
      assert.equal(d.now,start+elapsed,pose+' virtual time');
      assert.equal(d.art,'full');
      if (pose==='raising'||pose==='raised') {
        assert.deepEqual([d.state,d.action,d.hand,d.wrist?.kind],['speaking','raise_hand','left','raise']);
        assert.ok(pose==='raised' ? d.wrist.flex>.95 : d.wrist.flex>0 && d.wrist.flex<.95);
      } else assert.deepEqual([d.state,d.action],['idle','none']);
      assert.equal(d.reaction,pose==='tap'?'tap':'none');
      if (reference) {
        const baseline=reference.samples[pose];
        for (const key of ['now','frames','blink','mood','hand'])
          assert.equal(d[key],baseline[key],pose+' differs in timing or state: '+key);
        assert.equal(d.wrist?.index,baseline.wrist?.index,pose+' hand sprite');
      }
      const png=await page.screenshot({type:'png',scale:'css',animations:'allow'});
      assert.equal((await snapshot()).frames,d.frames,'clock advanced during screenshot');
      write(name+'-'+pose+'.png',png);
      const visual=await meter.evaluate(args=>window.inspectPNG(args),
        { name,pose,bytes:png.toString('base64'),wrist:d.wrist });
      assert.ok(Math.abs(visual.pos.centerX-1920)<40,pose+' off-center coat');
      if (pose==='raised') assert.ok(visual.handPixels>samples.idle.handPixels+100,'no visible raised hand');
      samples[pose]={...d,...visual};
    }
    await capture('idle',640);
    await emit('state',{state:'speaking',action:'raise_hand',text:'嗯，先把条件列出来吧。'});
    await capture('raising',448);
    await capture('raised',672);
    await emit('state',{state:'idle',action:'none',text:''});
    await page.clock.runFor(800); elapsed+=800;
    // A trusted click in this isolated headless tab exercises preview hit
    // testing after CSS scaling. No WebView transport or desktop is attached.
    await page.mouse.click(1920,294);
    await capture('tap',288);
    assert.equal(samples.tap.taps,1);
    await emit('fps',{fps:0,paused:true});
    const frozen=await snapshot();
    await page.mouse.click(1920,294);
    await page.clock.runFor(1200);
    const paused=await snapshot();
    assert.deepEqual([paused.frames,paused.taps],[frozen.frames,1],'pause leaked a draw or tap');
    await emit('fps',{fps:30,paused:false});
    await page.clock.runFor(192);
    const resumed=await snapshot();
    assert.ok(resumed.frames>frozen.frames && resumed.reaction==='none','failed to resume');
    assert.deepEqual(issues,[]);
    return { pass:true,assets:assets.size, interaction:{raise:true,tap:true,pause:true,resume:true},samples };
  } finally { release(); await page.context().close(); }
}

run(async browser=>{
  mkdirSync(out,{recursive:true});
  const meter=await browser.newPage({offline:true,serviceWorkers:'block'});
  await meter.evaluate(installMeter,names);
  const report={ pass:true,viewport,dpr:1,clock:{epoch,start,random:.1},variants:{},
    method:'Headless Chromium CSS-composited 4K screenshots. RGB errors in 0-255 units. Actor uses both foreground masks, face/eyes/hand use fixed production crops. Sharpness is RMS luminance Laplacian, ratio relative to production. A higher ratio may reflect aliasing. Compatibility checks only, no automatic quality ranking.' };
  for (const name of names) {
    try {
      const result=await measure(browser,meter,name,report.variants.production);
      report.variants[name]=result;
      const {actor,face,hand}=result.samples.raised.regions;
      console.log(JSON.stringify({name,pass:true,raisedMAE:actor.mae,faceMAE:face.mae,handMAE:hand.mae,
        faceSharpnessRatio:face.sharpnessRatio,deltaPx:result.samples.raised.deltaPx}));
    } catch (error) {
      report.pass=false;
      report.variants[name]={pass:false,error:error.message};
      console.error(name,error.message);
      if (name==='production') break;
    } finally { write('report.json',JSON.stringify(report,null,2)+'\n'); }
  }
  if (report.variants.production.pass)
    write('comparison.png',Buffer.from(await meter.evaluate(()=>window.contactSheet()),'base64'));
  if (!report.pass) process.exitCode=1;
}).catch(error=>{console.error(error);process.exitCode=1;});
