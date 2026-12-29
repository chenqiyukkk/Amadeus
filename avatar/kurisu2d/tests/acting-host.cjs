'use strict';
// Test the reviewed, production atlas through the actual placement and
// input bridges. Only the native WebView transport is substituted.
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
const origin='https://amadeus.invalid';
const files=new Map([['/wallpaper.html','index.html'],['/style.css','style.css'],['/bundle.js','../../desktop/actor-baked.js']]);
const desktop=name=>readFileSync(join(root,'../../desktop',name),'utf8');
const injection=[
  'window.chrome ??= {};window.chrome.webview=new EventTarget();window.outbox=[];',
  'window.chrome.webview.postMessage=m=>outbox.push(m);',
  'window.host=data=>chrome.webview.dispatchEvent(new MessageEvent("message",{data}));',
  desktop('bridge.js'),desktop('NativeLayout.js')
].join(';\n');
async function exercise(browser,width,height,dpr,insets){
  const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',
    viewport:{width,height},deviceScaleFactor:dpr});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===origin&&files.has(url.pathname))return route.fulfill({path:join(root,files.get(url.pathname))});
    errors.push('Unexpected '+url);return route.abort();
  });
  await page.clock.install({time:new Date('2026-12-26T01:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T01:00:04Z'));
  await page.addInitScript({content:injection});
  await page.goto(origin+'/wallpaper.html?view=full');
  for(let i=0;i<200&&!await page.evaluate(()=>document.body.dataset.ready);++i)await page.waitForTimeout(35);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true',JSON.stringify(errors));
  const send=data=>page.evaluate(data=>host(data),data);
  const sample=async ms=>{
    await page.clock.runFor(ms);
    return page.evaluate(()=>({layout:amadeusLayout.measure(),...document.body.dataset}));
  };
  await send({type:'viewport',w:Math.round(width*dpr),h:Math.round(height*dpr)});
  await send({type:'rate',fps:12});
  await sample(280);
  const results=[];
  for(const [percent,side,contact,offset] of [[58,'left','crown',-210],[72,'center','face',0],[80,'right','shoulder',473]]){
    assert(await page.evaluate(args=>amadeusLayout.set(...args),[percent,side,insets]));
    const {layout:layout0,taps}=await sample(190);
    assert(layout0.safe);
    const x=layout0.eyes.x/layout0.width;
    const y=(layout0.eyes.y+offset*layout0.bodyHeight/4318)/layout0.height;
    await send({type:'actor-hover',x,y});await sample(245);
    await send({type:'actor-tap',x,y});
    await send({type:'actor-tap',x,y});
    const first=await sample(475);
    assert.equal(first.reaction,'tap');assert.equal(first.contact,contact);
    assert.equal(+first.taps,+taps+1);
    await send({type:'actor-leave'});
    const second=await sample(825);
    assert.equal(second.reaction,'none');assert.equal(second.contact,'none');
    const action={crown:'ponder',face:'wink',shoulder:'cheer'}[contact];
    const text={crown:'为什么呢？',face:'先听听我的假设。',shoulder:'太好了！'}[contact];
    await send({type:'ambient-caption',text});
    await send({type:'state',detail:{state:'speaking',action,text}});
    await send({type:'actor-tap',x,y});
    const {layout,action:displayed,contact:active}=await sample(630);
    assert.equal(displayed,action);assert.equal(active,'none');
    assert(layout.safe&&layout.caption&&layout.caption.top>layout.feetY);
    assert(Math.abs(layout.caption.left+layout.caption.width/2-layout.width/2)<1);
    await send({type:'state',detail:{state:'idle',action:'none',text:''}});
    await sample(710);
    results.push({percent,side,contact,action,safe:layout.safe});
  }
  if(dpr===1){
    // An audio part or early natural end must not reset, truncate, or
    // resurrect the gesture. Explicit cancellation must still stop it.
    const state=(action,text,continuing)=>send({type:'state',continuing,
      detail:{state:text?'speaking':'idle',text,action}});
    await state('hands_on_hips','我有个假设。');
    await sample(860);
    await state('none','再听一句。','hands_on_hips');
    assert.equal((await sample(480)).action,'hands_on_hips');
    await state('none','','hands_on_hips');
    const held=await sample(910);
    assert.equal(held.action,'hands_on_hips');
    assert.equal(held.state,'idle');
    assert.equal((await sample(1550)).action,'none');
    await state('none','下一句。','hands_on_hips');
    assert.equal((await sample(220)).action,'none');
    await state('shake_head','我持保留意见。');
    assert.equal((await sample(260)).action,'shake_head');
    await state('none','');
    assert.equal((await sample(250)).action,'none');
  }
  await send({type:'rate',fps:0});
  const paused=await sample(50);
  await send({type:'actor-tap'});
  assert.equal((await sample(500)).frames,paused.frames);
  await send({type:'rate',fps:12});
  const resumed=await sample(400);
  assert(+resumed.frames>+paused.frames);
  assert.equal(resumed.taps,paused.taps);
  assert.deepEqual(await page.evaluate(()=>outbox),[]);
  assert.deepEqual(errors,[]);
  await page.context().close();
  return {width,height,dpr,results};
}
run(async browser=>{
  const cases=[];
  for(const args of [[1366,768,1,[0,0,0,48]],[1365,767,1.25,[62,0,0,0]],[1920,1080,2,[0,0,0,96]]])
    cases.push(await exercise(browser,...args));
  console.log(JSON.stringify({pass:true,cases}));
}).catch(error=>{console.error(error);process.exitCode=1});
