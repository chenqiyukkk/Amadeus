'use strict';
// Exercise the real camera and outfit event contract in the shipped scripts,
// without calling the wallpaper host, its bridge, or any provider.
const {readFileSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),origin='https://amadeus.invalid';
const digest=content=>createHash('sha256').update(content).digest('hex');
const reports={};
async function scenario(browser,label,script) {
  const bytes=readFileSync(script);
  assert(bytes.includes(readFileSync(join(root,'wardrobe.js'))),label+' does not include the current wardrobe');
  const page=await browser.newPage({viewport:{width:1600,height:1200},offline:true,
    serviceWorkers:'block',reducedMotion:'no-preference'});
  const failures=[];
  page.on('pageerror',e=>failures.push(e.message));
  page.on('requestfailed',r=>failures.push(r.url()));
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===origin){
      if(url.pathname==='/bundle.js')return route.fulfill({body:bytes,contentType:'text/javascript; charset=utf-8'});
      if(url.pathname==='/wallpaper.html')return route.fulfill({path:join(root,'index.html')});
      if(url.pathname==='/style.css')return route.fulfill({path:join(root,'style.css')});
    }
    failures.push('Unexpected request '+url);return route.abort();
  });
  await page.clock.install({time:new Date('2026-12-27T01:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-27T01:00:02Z'));
  await page.addInitScript(()=>{Math.random=()=>.14;Date.now=()=>1798333202000});
  const wait=n=>page.clock.runFor(n);
  const fire=(event,detail)=>page.evaluate(([k,d])=>{
    dispatchEvent(new CustomEvent('amadeus:'+k,{detail:d}));
  },[event,detail]);
  async function open(query) {
    await page.goto(origin+'/wallpaper.html?captions=0&'+query);
    for(let i=0;i<200&&!await page.evaluate(()=>document.body.dataset.ready);i++)
      await page.waitForTimeout(40);
    assert.deepEqual(failures,[]);
    assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
    await wait(220);
  }
  const frames=[];
  async function sample(name,outfit,art,action='none') {
    const data=await page.evaluate(()=>{
      const d=document.body.dataset,actor=document.getElementById('actor');
      const g=actor.getContext('2d'),{width:w,height:h}=actor;
      const pixels=g.getImageData(0,0,w,h).data;
      let warm=0,olive=0,opaque=0;
      const top=Math.floor(h*(d.art==='full'?.225:.59));
      for(let y=top;y<h;y++)for(let x=0;x<w;x++) {
        const k=(y*w+x)*4;
        if(pixels[k+3]<200)continue;
        const r=pixels[k],g=pixels[k+1],b=pixels[k+2];
        if(r>119&&r<216&&g>84&&r-g>13&&r-g<48&&g-b>16&&g-b<54)warm++;
        if(y>.87*h&&g>r+7&&g>b+11)olive++;
        opaque++;
      }
      const hands=actor.__wrists;
      return {outfit:d.outfit,art:d.art,action:d.action,ready:d.ready,center:+d.centerX,
        warm:Math.round(1e4*warm/opaque),olive,left:hands?.left.flex,right:hands?.right.flex,
        eyes:window.amadeusAvatar.getAnchors().eyes};
    });
    assert.equal(data.ready,'true');
    assert.equal(data.center,800);
    assert.deepEqual([data.outfit,data.art,data.action],[outfit,art,action]);
    if(art!=='close')assert(outfit==='classic'?data.warm>360:data.warm<280,
      name+' wrong jacket pixels '+JSON.stringify(data));
    if(art==='full')assert(outfit==='classic'?data.olive===0:data.olive>80,
      name+' wrong shoes '+JSON.stringify(data));
    if(action==='hands_on_hips')assert(data.left>.985&&data.right>.985,name+' reset wrists');
    frames.push({name,...data});
  }
  await open('view=full');
  await sample('default','lab','full');
  await fire('outfit',{outfit:'classic'});await wait(170);
  await sample('wrong event shape','lab','full');
  await fire('outfit','classic');await wait(150);
  await sample('switched','classic','full');
  const state=(action,text='')=>fire('state',{action,text,state:text?'speaking':'idle'});
  await state('hands_on_hips');await wait(1330);
  await sample('hips','classic','full','hands_on_hips');
  await fire('outfit','lab');await wait(160);
  await sample('switch during action','lab','full','hands_on_hips');
  await fire('outfit','classic');await wait(160);
  await sample('switch back','classic','full','hands_on_hips');
  await state('none');await wait(680);
  for(const art of ['front','close','folded']){
    await fire('motion',art);await wait(240);
    await sample('camera '+art,'classic',art);
  }
  await state('wave','你好。');await wait(1040);
  await sample('speaking from folded','classic','front','wave');
  await state('none');await wait(720);
  await sample('back to folded','classic','folded');
  await fire('outfit','lab');await wait(160);
  await sample('lab folded','lab','folded');
  await open('view=full&outfit=classic');
  await sample('cold launch','classic','full');
  await fire('outfit','invalid');await wait(160);
  await sample('ignored malformed name','classic','full');
  await page.close();
  assert.deepEqual(failures,[]);
  assert.equal(digest(bytes),digest(readFileSync(script)),'Build changed while rendering');
  reports[label]={sha256:digest(bytes),frames};
  console.log('PASS',label,frames.length,'camera and live outfit checks');
}
run(async browser=>{
  reports.chromium=browser.version();
  await scenario(browser,'bundle',join(root,'bundle.js'));
  await scenario(browser,'baked',join(root,'../../desktop/actor-baked.js'));
  writeFileSync(join(root,'preview/Wardrobe-stage.json'),JSON.stringify(reports,null,2)+'\n');
}).catch(error=>{console.error(error);process.exitCode=1;});
