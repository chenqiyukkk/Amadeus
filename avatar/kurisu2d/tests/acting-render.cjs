'use strict';
// Exercise the exact shipped bundle in an isolated Chromium page and inspect
// composited pixels, not the desktop or the renderer's intended expressions.
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { createHash } = require('node:crypto');
const { readFileSync, writeFileSync } = require('node:fs');
const { pathToFileURL } = require('node:url');
const run = require('../../tests/chromium.cjs');
const root = join(__dirname,'..');
const staged = process.argv.includes('--stage');
const baked = process.argv.includes('--baked');
const dir = staged ? join(root,'preview/_stage') : root;
const script = baked ? join(root,'../../desktop/actor-baked.js') : join(dir,'bundle.js');
const digest = () => createHash('sha256').update(readFileSync(script)).digest('hex');
const output = name => join(root,'preview',(staged?'_':'')+'Acting-'+name);
const host = 'https://amadeus.invalid';
const files = new Map([['/wallpaper.html',join(dir,'index.html')],['/style.css',join(dir,'style.css')],['/bundle.js',script]]);

function inspect() {
  const actor = document.getElementById('actor'), g=actor.getContext('2d');
  const d = document.body.dataset, sheet = document.createElement('canvas'), c=sheet.getContext('2d');
  let cellWidth,cellHeight,count,close;
  const palette = [['#d3d8fc','#9dcadf'],['#c3e7eb','#a8bcec'],['#d0cfec','#edcfd6'],['#b5ddf1','#cdc5f0']];
  window.startSheet = (cols,zoom) => {
    close=zoom;
    cellWidth=zoom?344:508;
    cellHeight=zoom?376:516;
    count=cols;
    sheet.width=cols*cellWidth;sheet.height=cellHeight*2;
    c.fillStyle='#17263d';c.fillRect(0,0,sheet.width,sheet.height);
  };
  window.take = (title,i) => {
    const x=i%count*cellWidth,y=Math.floor(i/count)*cellHeight;
    c.save();
    c.translate(x,y);
    const gradient=c.createLinearGradient(0,cellHeight,cellWidth,0);
    const [start,end]=palette[(i+Math.floor(i/count))%palette.length];
    gradient.addColorStop(0,start);gradient.addColorStop(1,end);
    const body=cellHeight-55;
    c.fillStyle=gradient;c.fillRect(1,1,cellWidth-2,body-1);
    c.save();c.beginPath();c.rect(1,1,cellWidth-2,body-1);c.clip();
    c.imageSmoothingQuality='high';
    const height=close?680:464, width=height*actor.width/actor.height;
    c.drawImage(actor,(cellWidth-width)/2,close?-22:-2,width,height);
    c.restore();
    c.fillStyle='#f1f8ff';c.font='500 23px "Microsoft YaHei UI",sans-serif';c.textAlign='center';
    c.fillText(title,cellWidth/2,body+35);c.restore();
    const anchors=window.amadeusAvatar.getAnchors();
    const s=.946*actor.height/1514;
    const xEye=actor.width/2+(anchors.eyes.x-.5)*anchors.width,yEye=anchors.eyes.y*anchors.height;
    function iris(offset) {
      const crop = g.getImageData(xEye+(offset-52)*s,yEye-40*s,104*s,80*s).data;
      let n=0;
      // The darker portion revealed by raised eyelids is #171526.
      for(let i=0;i<crop.length;i+=4)
        if (crop[i+3]>185 && crop[i+2]-crop[i]>11 && crop[i+1]>15 && crop[i+2]>33) ++n;
      return n;
    }
    return {state:d.state,action:d.action,mood:d.mood,eyes:[iris(-91),iris(91)],y:yEye,
      wrists:actor.__wrists,hand:d.hand,frames:+d.frames};
  };
  window.bytes=()=>sheet.toDataURL('image/png').split(',')[1];
  window.trace=[];
  function observe(){
    if (d.art!=='full') return;
    const row={tick:+d.frames,action:d.action,hand:d.hand,wrists:actor.__wrists,clipped:0};
    for(const x of [0,actor.width-4]) {
      const edge=g.getImageData(x,0,4,actor.height).data;
      for(let i=3;i<edge.length;i+=4) if(edge[i]>140) ++row.clipped;
    }
    window.trace.push(row);
  }
  new MutationObserver(observe).observe(document.body,{attributeFilter:['data-frames']});
}

run(async browser=>{
  const original=digest();
  const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',
    viewport:{width:1536,height:1152}});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===host&&files.has(url.pathname))return route.fulfill({path:files.get(url.pathname)});
    errors.push('Unexpected request '+url);return route.abort();
  });
  await page.clock.install({time:new Date('2026-12-26T07:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T07:00:02Z'));
  await page.addInitScript(()=>{
    // Make left/right poses comparable across both builds.
    Math.random=()=>.15;
    Date.now=()=>1787047595012;
  });
  await page.goto(host+'/wallpaper.html?view=front&captions=0');
  for(let i=0;i<160&&!await page.evaluate(()=>document.body.dataset.ready);i++)await page.waitForTimeout(40);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true',JSON.stringify(errors));
  await page.evaluate(inspect);
  const fire=(name,detail)=>page.evaluate(([name,detail])=>dispatchEvent(new CustomEvent('amadeus:'+name,{detail})),[name,detail]);
  const state=(action,text='')=>fire('state',{action,text,state:text?'speaking':'idle'});
  const wait=ms=>page.clock.runFor(ms);
  const results={sha256:original,browser:browser.version(),baked,gestures:{},expressions:{}};
  const save=async name=>writeFileSync(output(name),Buffer.from(await page.evaluate(()=>bytes()),'base64'));
  const gestures=[
    ['none','待机',250],['wave','挥手',1190],['explain','讲解',1260],['ponder','思索',1350],['hands_on_hips','叉腰',1490],
    ['shrug','耸肩',1140],['cheer','欢呼',1170],['wink','眨眼',490],['shake_head','摇头',335],['bow','致意',890]
  ];
  await page.evaluate(()=>startSheet(5,false));
  for(const [i,[action,title,ms]] of gestures.entries()){
    await state(action);await wait(ms);
    const frame=await page.evaluate(([title,i])=>take(title,i),[title,i]);
    assert.equal(frame.action,action);
    results.gestures[action]=frame;
    await state('none');await wait(980);
  }
  if(baked || staged || !process.argv.includes('--check'))await save('gestures.png');
  const samples=[
    ['neutral','平静','',380],['caring','关心','没关系。',790],
    ['proud','得意','果然被我猜中了。',1620],['refusal','拒绝','不行，我不同意。',540],
    ['tsundere','害羞','才不是在等你呢。',1610],['joyful','开心','哈哈，太好了！',570],
    ['curious','好奇','然后呢？',630],['surprised','惊讶','诶？居然是你！',720],
    ['sleepy','困倦','晚安。',830],['skeptical','怀疑','这不太对吧。',1090]
  ];
  await page.evaluate(()=>startSheet(5,true));
  for(const [i,[mood,title,text,ms]] of samples.entries()){
    await state('none',text);await wait(ms);
    const frame=await page.evaluate(([title,i])=>take(title,i),[title,i]);
    assert.equal(frame.mood,mood);
    results.expressions[mood]=frame;
    await state('none');await wait(720);
  }
  if(baked || staged || !process.argv.includes('--check'))await save('expressions.png');
  const {none,wink,shrug,cheer,ponder,explain,bow}=results.gestures;
  const {neutral,joyful,sleepy,surprised}=results.expressions;
  assert(Math.min(...none.eyes)>40,JSON.stringify(none));
  assert(wink.eyes[0]<none.eyes[0]*.12 && wink.eyes[1]>none.eyes[1]*.6,'expected one closed eye '+JSON.stringify(wink.eyes));
  assert(bow.y>none.y+25,'bow did not lower the shoulders and head');
  assert(Math.max(...joyful.eyes,...sleepy.eyes,...bow.eyes)<Math.min(...neutral.eyes)*.15,'eyelid left iris visible '+JSON.stringify([neutral.eyes,joyful.eyes,sleepy.eyes,bow.eyes]));
  assert(Math.max(...surprised.eyes)>Math.max(...neutral.eyes)*1.1,'surprise did not widen the eyes '+JSON.stringify([surprised.eyes,neutral.eyes]));
  for(const f of [shrug,cheer,ponder,explain]){
    assert(f.wrists?.left?.flex>.99 && f.wrists.right,'expected distinct left and right wrists '+f.action);
    assert.equal(f.wrists.right.flex,[shrug,cheer].includes(f)?1:0);
    assert(f.wrists.left.x<f.wrists.right.x);
    assert(f.wrists.left.y<none.wrists.left.y-280);
    if([shrug,cheer].includes(f))assert(f.wrists.right.y<none.wrists.right.y-280);
  }
  assert(ponder.wrists.left.x>explain.wrists.left.x+170,'finger did not approach the chin');
  assert(cheer.wrists.left.y<shrug.wrists.left.y-75);
  await fire('motion','full');await wait(180);
  const scenarios=[];
  for(const name of ['cheer','shrug','ponder','explain','hands_on_hips']){
    for(const interrupt of [false,true]){
      await page.evaluate(()=>{trace.length=0});
      await state(name);
      if(interrupt){
        await wait(1110);
        await state('none');
        await wait(650);
      }else await wait(name==='hands_on_hips'?3900:3280);
      const rows=await page.evaluate(()=>trace);
      assert(rows.length>36);
      const last=rows.at(-1);
      assert.equal(last.action,'none');
      assert(last.wrists.left.flex===0&&last.wrists.right.flex===0,'wrists did not settle');
      assert(rows.every(row=>row.clipped===0),'fingertips clipped '+name);
      const deltas=[];
      for(const [i,row] of rows.entries()){
        if(!i)continue;
        assert.equal(row.tick,rows[i-1].tick+1);
        for(const hand of ['left','right']){
          const a=row.wrists[hand],b=rows[i-1].wrists[hand];
          deltas.push(Math.hypot(a.x-b.x,a.y-b.y));
        }
      }
      const maxStep=Math.max(...deltas);
      assert(maxStep<55,'discontinuous wrist '+name+' '+maxStep);
      scenarios.push({name,interrupt,draws:rows.length,maxStep:+maxStep.toFixed(1)});
    }
  }
  results.scenarios=scenarios;
  assert.equal(digest(),original,'bundle changed during test');
  assert.deepEqual(errors,[]);
  if(baked || staged || !process.argv.includes('--check'))writeFileSync(output('render.json'),JSON.stringify(results,null,2)+'\n');
  console.log(JSON.stringify({pass:true,sha256:original,baked,gestures:gestures.length,expressions:samples.length,scenarios}));
}).catch(e=>{console.error(e);process.exitCode=1});
