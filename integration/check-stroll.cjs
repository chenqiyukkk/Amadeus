'use strict';
// Exercise the shipped pack, actual WebView bridge and monitor layout together.
// No live account, network, Explorer, shell windows or wall clock is used.
const assert=require('node:assert/strict');
const {mkdirSync,readFileSync,writeFileSync}=require('node:fs');
const {createHash}=require('node:crypto');
const {join}=require('node:path');
const run=require('../avatar/tests/chromium.cjs');
const fixture=require('./companion-page.cjs');
const fallback=process.argv.includes('--fallback');
const trial=process.argv.includes('--trial');
const script=join(__dirname,trial?'../avatar/kurisu2d/preview/_stage/bundle.js':fallback?'../avatar/kurisu2d/bundle.js':'../desktop/actor-baked.js');
const out=join(__dirname,'test-output/stroll');
mkdirSync(out,{recursive:true});
function install(){
  const d=document.body.dataset;
  window.trace=[];
  const a=document.getElementById('actor');
  const sample=document.createElement('canvas');sample.width=a.width;sample.height=a.height;
  const g=sample.getContext('2d',{willReadFrequently:true});
  const sheet=document.createElement('canvas');sheet.width=1496;sheet.height=938;
  const c=sheet.getContext('2d');
  let base;
  window.stanceBaseline=()=>{
    g.clearRect(0,0,a.width,a.height);g.drawImage(a,0,0);
    base=g.getImageData(0,0,a.width,a.height).data;
  };
  // The centre strip contains the button seam on the coat or the metal
  // buckle on the shirt. The second sample covers both knees and shoes.
  // Leave ample space for the wrists, cast shadows and moving sleeves.
  function posture(px){
    const s=a.height/4680,top=Math.round((a.height-4318*s)/2),mid=Math.round(a.width/2);
    const compare=(x0,x1,y0,y1)=>{
      let changed=0,total=0;
      for(let y=Math.round(top+y0*s);y<Math.round(top+y1*s);y++){
        for(let x=mid+Math.round(x0*s);x<mid+Math.round(x1*s);x++){
          const i=4*(y*a.width+x);
          if(px[i+3]<10&&base[i+3]<10)continue;
          total++;
          const diff=Math.abs(px[i]-base[i])+Math.abs(px[i+1]-base[i+1])+
            Math.abs(px[i+2]-base[i+2])+Math.abs(px[i+3]-base[i+3]);
          if(diff>18)changed++;
        }
      }
      return total>50?changed/total:1;
    };
    return {waist:compare(-51,65,1585,1825),legs:compare(-520,520,2490,4318)};
  }
  window.capture=(index,label)=>{
    const w=374,h=469,x=index%4*w,y=Math.floor(index/4)*h;
    c.save();c.translate(x,y);
    const bg=c.createLinearGradient(0,0,w,h);
    bg.addColorStop(0,index<4?'#d9e9f5':'#c4d7e4');bg.addColorStop(1,index<4?'#a4c4e6':'#b7bfec');
    c.fillStyle=bg;c.fillRect(0,0,w,h);
    const s=438/a.height;
    c.drawImage(a,(w-a.width*s)/2,-5,a.width*s,a.height*s);
    c.fillStyle='#1a3650';c.font='600 16px "Microsoft YaHei UI"';c.textAlign='center';
    c.fillText(label,w/2,452);c.restore();
  };
  window.snapshot=()=>sheet.toDataURL().split(',')[1];
  new MutationObserver(()=>{
    const m=amadeusLayout.measure();
    if(!m)return;
    const row={frame:+d.frames,phase:d.stroll,walk:d.walk,facing:d.facing,side:d.direction,pose:d.art,
      outfit:d.outfit,x:m.centerX,safe:m.safe,top:m.top,bottom:m.feetY,caption:m.caption,action:d.action};
    if(d.walk==='true'||d.stroll==='rest'||d.action==='hands_on_hips'){
      g.clearRect(0,0,a.width,a.height);g.drawImage(a,0,0);
      const px=g.getImageData(0,0,a.width,a.height).data;
      let first=Infinity,last=-1,floor=-1,gold=0;
      for(let y=0;y<a.height;y++)for(let x=0;x<a.width;x++){
        const k=(y*a.width+x)*4;
        if(px[k+3]<170)continue;
        first=Math.min(first,x);last=Math.max(last,x);
        floor=y;
        if(y>a.height*.23&&y<a.height*.65&&px[k]>89&&px[k]-px[k+2]>43&&px[k]-px[k+1]>17&&
            px[k+1]-px[k+2]>13)gold++;
      }
      row.hem=gold;row.left=first;row.right=a.width-1-last;
      if(base&&d.action==='hands_on_hips'&&d.walk==='false')row.posture=posture(px);
      row.sole=m.actor.top+floor*m.actor.height/a.height;
    }
    trace.push(row);
  }).observe(document.body,{attributeFilter:['data-frames']});
}
run(async browser=>{
  const report={hash:createHash('sha256').update(readFileSync(script)).digest('hex'),cases:[]};
  for(const [width,height,dpr,position,percent] of [[1536,864,1,'center',72],[1281,801,1.25,'left',58],[1366,768,1.5,'right',80]]){
    const fixturePage=await fixture(browser,{width,height,dpr,script});
    const {page,cue,tick,hostMessage,close}=fixturePage;
    const towards=position==='right'?-1:1;
    await hostMessage({type:'viewport',w:Math.round(width*dpr),h:Math.round(height*dpr)});
    await tick(240);
    assert(await page.evaluate(args=>amadeusLayout.set(...args),[percent,position,[0,2,0,50]]));
    await page.evaluate(install);
    const home=await page.evaluate(()=>amadeusLayout.measure());
    const start=d=>page.evaluate(dir=>amadeusStroll.start(dir),d);
    const read=()=>page.evaluate(()=>({...document.body.dataset,layout:amadeusLayout.measure(),received:[...received]}));
    const take=(n,name)=>page.evaluate(([i,title])=>capture(i,title),[n,name]);
    async function untilPhase(name,limit){
      for(let t=0;t<=limit;t+=80){
        const state=await read();
        if(state.stroll===name)return state;
        if(t+80<=limit)await tick(80);
      }
      const d=await read();
      assert.fail('Expected '+name+' within '+limit+' ms, got '+d.stroll+' at '+d.facing+' / '+d.action);
    }
    // Put an editor on the opposite side. It narrows the excursion, but
    // the caption always stays on the monitor axis and the card stays put.
    const restrain=towards===1?{left:0,right:Math.floor(home.actor.left-22)}:
      {left:Math.ceil(home.actor.right+22),right:home.width};
    await hostMessage({type:'desktop-card',...restrain,top:20,bottom:home.height-100});
    assert.equal(await start(-towards),'blocked');
    for(const [i,outfit] of ['lab','classic'].entries()){
      await page.evaluate(()=>{window.received.length=0;window.trace.length=0;});
      await hostMessage({type:'outfit',name:outfit});await tick(160);
      assert.equal((await read()).outfit,outfit);
      await take(4*i,i?'经典常服':'白大褂');
      assert.equal(await start(0),'started');
      assert.equal(await start(0),'moving');
      await tick(1000);
      const moving=await read();
      assert.equal(moving.facing,'profile');
      assert.equal(+moving.direction,towards);
      assert.equal(moving.walk,'true');
      await take(4*i+1,'迈步');
      const far=await untilPhase('rest',2600);
      assert((far.layout.centerX-home.centerX)*towards>80);
      const tap={type:'actor-tap',x:far.layout.eyes.x/home.width,y:far.layout.eyes.y/home.height};
      await hostMessage(tap);await tick(250);
      assert.equal((await read()).contact,'face');
      await tick(650);
      assert.equal((await read()).layout.centerX,far.layout.centerX);
      const returned=await untilPhase('home',5900);
      assert.equal(returned.stroll,'home');assert.equal(returned.walk,'false');
      assert.equal(returned.layout.centerX,home.centerX);
      assert.deepEqual(returned.received,['stride','rest:'+Math.round(far.layout.centerX-home.centerX),'stride','home']);
      const rows=await page.evaluate(()=>trace.filter(x=>x.walk==='true'||x.phase==='rest'));
      assert(rows.length>=100 && rows.every(r=>r.safe&&r.outfit===outfit&&r.left>0&&r.right>0));
      assert(rows.every(r=>(r.x-home.centerX)*towards>=0),'initial movement went towards the blocked side');
      const span=Math.max(...rows.map(r=>r.sole))-Math.min(...rows.map(r=>r.sole));
      const floorError=Math.max(...rows.map(r=>Math.abs(r.bottom-r.sole)));
      assert(span<4 && floorError<5,JSON.stringify({span,floorError}));
      const color=Math.min(...rows.map(r=>r.hem));
      if(i)assert(color>150,'Missing jacket on a turn: '+color);
      const cases={width,height,dpr,position,percent,outfit,frames:rows.length,
        travel:far.layout.centerX-home.centerX,soleSpan:span,maxFloorError:floorError,minJacket:color};
      await page.evaluate(()=>stanceBaseline());
      await cue('hands_on_hips','哼，想看我生气的样子？');
      await tick(1390);
      const hips=await read();assert.equal(hips.action,'hands_on_hips');
      const cap=hips.layout.caption;
      assert(cap && cap.top>hips.layout.feetY && Math.abs(cap.left+cap.width/2-home.width/2)<1);
      await take(4*i+2,'叉腰');await tick(2370);
      const poses=await page.evaluate(()=>trace.map(row=>row.posture).filter(Boolean));
      cases.stanceFrames=poses.length;
      cases.waistChanged=Math.max(...poses.map(p=>p.waist));
      cases.legsChanged=Math.max(...poses.map(p=>p.legs));
      console.log(JSON.stringify(cases));report.cases.push(cases);
      assert(poses.length>=87&&cases.legsChanged<.001&&cases.waistChanged<.035,'standing pose drifted or twisted at waist');
      await cue('none');await tick(450);
      await cue('ponder','为什么呢？');await tick(1420);await take(4*i+3,'思索');
      await cue('none');await tick(1250);
    }
    if(!trial&&!fallback&&position==='center')writeFileSync(join(out,'outfits.png'),Buffer.from(await page.evaluate(()=>snapshot()),'base64'));
    await hostMessage({type:'outfit',name:'other'});
    assert.equal((await read()).outfit,'classic');
    assert.equal(await start(towards),'started');await tick(1280);
    await cue('shake_head','不行，结论可没那么好下。');
    const paused=await untilPhase('rest',800);
    assert.equal(paused.stroll,'rest');assert.equal(paused.action,'shake_head');
    await tick(1300);assert.equal((await read()).layout.centerX,paused.layout.centerX);
    await cue('none');assert.equal((await untilPhase('home',5600)).layout.centerX,home.centerX);
    assert.equal(await start(0),'started');await tick(970);
    await hostMessage({type:'rate',fps:0});const held=await read();await tick(1000);
    assert.equal((await read()).frames,held.frames);assert.equal(held.stroll,'home');
    await hostMessage({type:'rate',fps:12});await tick(1050);
    assert.equal((await read()).layout.centerX,home.centerX);
    await close();
  }
  const {page,close}=await fixture(browser,{reduced:true,script});
  assert.equal(await page.evaluate(()=>amadeusStroll.start(0)),'reduced');await close();
  writeFileSync(join(out,trial?'trial.json':fallback?'fallback.json':'desktop.json'),JSON.stringify(report,null,2));
  console.log('PASS both outfits, walk, planted soles, touch, turn, interruption, pause, home, reduced motion');
}).catch(e=>{console.error(e);process.exitCode=1});
