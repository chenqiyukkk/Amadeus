'use strict';
const {chromium}=require(process.env.PLAYWRIGHT_CORE||'playwright-core');
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const dir=path.resolve(__dirname,'..');
const out=path.join(dir,'proof');
fs.mkdirSync(out,{recursive:true});
const roots=[process.env.ProgramFiles,process.env['ProgramFiles(x86)'],process.env.LOCALAPPDATA].filter(Boolean);
const executablePath=process.env.CHROME_PATH||roots.flatMap(r=>['Google/Chrome/Application/chrome.exe','Microsoft/Edge/Application/msedge.exe'].map(s=>path.join(r,s))).find(fs.existsSync);
const file=pathToFileURL(path.join(dir,'demo.html')).href;
const problems=[];
const watch=page=>{
  page.setDefaultTimeout(7000);
  page.on('pageerror',e=>problems.push(String(e)));
  page.on('requestfailed',req=>problems.push(req.url().slice(0,90)));
  page.on('console',msg=>{ if(msg.type()==='error') problems.push(msg.text().slice(0,160)); });
};
async function setup(page, url) {
  watch(page);
  await page.addInitScript(()=>{
    window.trace=[];
    addEventListener('amadeus:orbit',e=>trace.push(e.detail));
  });
  await page.goto(url);
  if(problems.length) throw Error(problems.join(','));
  await page.waitForSelector('body[data-ready=true]');
}
async function capture(page, name, target, pointer) {
  // Browser screenshots omit the hardware cursor. Include a copy of the same
  // SVG at the tested hotspot for this single frame only.
  await page.evaluate(({pointer,target})=>{
    const p=OrbitPointers[pointer],i=document.createElement('img');
    i.id='cursor-sample';i.src=p.uri;
    Object.assign(i.style,{position:'fixed',left:(target.x-p.x)+'px',top:(target.y-p.y)+'px',
      width:p.size+'px',height:p.size+'px',pointerEvents:'none',zIndex:88});
    document.body.append(i);
    return i.decode();
  },{pointer,target});
  await page.screenshot({path:path.join(out,name+'.png')});
  await page.screenshot({path:path.join(out,name+'.jpg'),scale:'css',quality:91});
  await page.evaluate(()=>document.querySelector('#cursor-sample').remove());
}
async function main() {
  const browser=await chromium.launch({headless:true,executablePath,args:['--disable-background-networking']});
  try {
    const context=await browser.newContext({offline:true,serviceWorkers:'block',viewport:{width:1920,height:1080},deviceScaleFactor:2});
    const page=await context.newPage();
    await setup(page,file);
    await page.waitForSelector('body[data-art=front]');
    const items=page.locator('#amadeus-orbit .item');
    assert.equal(await items.count(),12);
    await page.waitForFunction(()=>[...document.querySelector('#amadeus-orbit').shadowRoot.querySelectorAll('img')].every(i=>i.naturalWidth>0));
    const test=items.nth(5), box=await test.locator('img').boundingBox();
    const center={x:box.x+box.width/2,y:box.y+box.height/2};
    const hot={x:Math.round(center.x+19),y:Math.round(center.y+12)};
    await page.mouse.move(hot.x,hot.y);
    await page.waitForFunction(()=>document.body.dataset.hover==='true');
    await page.waitForTimeout(430);
    const id=await test.getAttribute('data-target');
    const trace=await page.evaluate(()=>window.trace);
    assert.equal(trace.length,1);
    assert.equal(trace[0].targetId,id);
    assert.ok(Math.abs(trace[0].normalizedX-center.x/1920)<.002 && Math.abs(trace[0].normalizedY-center.y/1080)<.002);
    assert.equal(await page.evaluate(()=>document.body.dataset.viewport),'3840x2160');
    await capture(page,'orbit-4k',hot,'hover');
    await page.mouse.move(260,160);
    await page.waitForFunction(()=>document.body.dataset.hover==='false');
    await page.waitForTimeout(520);
    await capture(page,'orbit-idle-4k',{x:260,y:160},'normal');
    console.log('PASS offline 4K host avatar hover and leave, correct opaque item ID and CSS to physical pixel mapping');
    await more(page,items,context,browser);
    assert.deepEqual(problems,[]);
  } finally { await browser.close(); }
}
async function more(page,items,context,browser) {
  const item=items.first();
  const cs=await page.evaluate(()=>{
    const root=document.querySelector('#amadeus-orbit').shadowRoot;
    return [getComputedStyle(document.body).cursor,
            getComputedStyle(root.querySelector('.item')).cursor,
            ...Object.values(OrbitPointers).map(p=>p.css)];
  });
  assert.ok(cs[0].includes('image/svg+xml') && cs[0].endsWith('2 2, auto') && cs[1].endsWith('2 2, pointer'));
  assert.notEqual(cs[0],cs[1]);
  await item.click();
  assert.match(await page.locator('#cue').textContent(),/此电脑.*不会打开程序/);
  await page.keyboard.press('ArrowRight');
  await page.waitForFunction(()=>document.body.dataset.hover==='true');
  assert.equal(await page.evaluate(()=>document.querySelector('#amadeus-orbit').shadowRoot.activeElement.getAttribute('aria-label')),'回收站');
  await page.waitForTimeout(600);
  await page.keyboard.press('Enter');
  assert.match(await page.locator('#cue').textContent(),/回收站/);
  await page.keyboard.press('Escape');
  assert.equal(await items.count(),0);
  assert.equal(await page.evaluate(()=>getComputedStyle(document.body).cursor),'auto');
  assert.equal(await page.evaluate(()=>document.body.dataset.hover),'false');
  console.log('PASS mouse, keyboard, exact selection, two cursor states, Escape cleanup');
  await page.evaluate(()=>{
    window.requests=[];
    window.stressList=Array.from({length:47},(_,i)=>({...OrbitFixture[i%12],id:(i+1).toString(16).padStart(32,'0'),
      name:i===0?'<button onclick=test>长名称.png':'合成图标 '+(i+1)}));
    window.layer=AmadeusOrbit.mount(stressList,{onRequest:id=>requests.push(id),insets:{bottom:48}});
    layer.focus();
  });
  const first=await item.getAttribute('data-target');
  assert.equal(await item.locator('button').count(),0);
  assert.equal(await item.locator('.label').textContent(),'<button onclick=test>长名称.png');
  const n=await page.evaluate(()=>AmadeusOrbit.status().capacity);
  assert.equal(n,16);
  await page.keyboard.press('PageDown');
  const nextId=await item.getAttribute('data-target');
  assert.notEqual(first,nextId);
  await page.keyboard.press('Space');
  await page.keyboard.press('Space');
  assert.deepEqual(await page.evaluate(()=>requests),[nextId]);
  await page.waitForTimeout(600);
  await item.evaluate(b=>{b.click();b.dispatchEvent(new MouseEvent('click',{bubbles:true}));});
  assert.deepEqual(await page.evaluate(()=>requests),[nextId]);
  await page.getByRole('button',{name:'下一页'}).click();
  assert.equal(await items.count(),15);
  await page.getByRole('button',{name:'上一页'}).click();
  assert.equal(await item.getAttribute('data-target'),nextId);
  await page.evaluate(()=>{ window.trace=[]; });
  await page.mouse.move(50,500);
  const target=await item.boundingBox();
  const a={x:target.x+30,y:target.y+30};
  await page.mouse.move(a.x,a.y);
  await page.mouse.move(30,40);
  await page.waitForTimeout(160);
  assert.equal(await page.evaluate(()=>trace.filter(x=>x.phase==='enter').length),0);
  await page.mouse.move(a.x,a.y);
  await page.mouse.move(a.x+18,a.y+17,{steps:15});
  await page.waitForTimeout(180);
  assert.equal(await page.evaluate(()=>trace.filter(x=>x.phase==='enter').length),1);
  await page.evaluate(()=>dispatchEvent(new CustomEvent('amadeus:fps',{detail:{fps:0,paused:true}})));
  assert.equal(await item.isVisible(),false);
  assert.equal(await page.evaluate(()=>getComputedStyle(document.body).cursor),'auto');
  await page.evaluate(()=>dispatchEvent(new CustomEvent('amadeus:fps',{detail:{fps:15,paused:false}})));
  await page.setViewportSize({width:940,height:660});
  await page.waitForFunction(()=>AmadeusOrbit.status().capacity<16);
  assert.ok(await page.evaluate(()=>[...document.querySelector('#amadeus-orbit').shadowRoot.querySelectorAll('.item')]
    .map(b=>b.getBoundingClientRect()).every(r=>r.left>=0&&r.right<=innerWidth&&r.top>=0&&r.bottom<=innerHeight-48)));
  await page.evaluate(()=>{
    layer.update({mode:'ring',avoid:{x:390,y:200,w:160,h:115},insets:{left:80,bottom:48}});
  });
  assert.ok(await page.locator('#amadeus-orbit .item[data-side=top]').count()>0);
  assert.ok(await page.evaluate(()=>[...document.querySelector('#amadeus-orbit').shadowRoot.querySelectorAll('.item')]
    .every(b=>b.getBoundingClientRect().left>=80)));
  assert.equal(await page.evaluate(()=>{
    let caught=0;
    for(const list of [[OrbitFixture[0],OrbitFixture[0]], [{...OrbitFixture[0],icon:'https://bad.invalid/'}],
      [{...OrbitFixture[0],id:'..'}], [{...OrbitFixture[0],name:'\u202eexe'}]]) {
      try { AmadeusOrbit.mount(list); } catch { caught++; }
    }
    return caught;
  }),4);
  assert.equal(await items.count(),0);
  console.log('PASS rapid pass, dwell, deduplication, paging, resize, ring, taskbar, pause, hostile metadata');
  await context.close();
  await bridge(browser);
}
async function bridge(browser) {
  const ctx=await browser.newContext({viewport:{width:1280,height:800},offline:true,reducedMotion:'reduce',serviceWorkers:'block'});
  const win=await ctx.newPage();
  watch(win);
  const url='https://amadeus.invalid/wallpaper.html?view=front&preview=1';
  const stage=fs.readFileSync(path.join(dir,'../desktop/Stage.cs'),'utf8');
  const found=stage.match(/const string policy\s*=\s*("[^"]*"(?:\s*\+\s*"[^"]*")*)\s*;/);
  assert.ok(found);
  const policy=found[1].match(/"[^"]*"/g).map(s=>JSON.parse(s)).join('');
  await ctx.route('**/*',route=>route.request().url()===url?
    route.fulfill({contentType:'text/html',headers:{'Content-Security-Policy':policy},body:
      '<!doctype html><html><head><link rel="icon" href="data:,"><style>body{cursor:crosshair}</style></head><body><button id="origin">Host</button></body></html>'}):route.abort());
  const fake="window.sent=[];window.chrome ||= {};window.chrome.webview=Object.assign(new EventTarget(),{postMessage:s=>sent.push(s)});";
  await win.addInitScript({content:fake+'\n'+fs.readFileSync(path.join(dir,'out/orbit.inject.js'),'utf8')});
  await win.goto(url);
  const fixtures=JSON.parse(fs.readFileSync(path.join(dir,'native/out/icons.json'),'utf8'));
  const cfg={type:'orbit',enabled:true,session:'ab'.repeat(16),items:fixtures.slice(0,4),insets:{bottom:62}};
  const deliver=payload=>win.evaluate(d=>window.chrome.webview.dispatchEvent(new MessageEvent('message',{data:d})),payload);
  await win.locator('#origin').focus();
  await deliver(cfg);
  const b=win.locator('#amadeus-orbit .item').nth(2);
  assert.equal(await b.evaluate(el=>getComputedStyle(el.querySelector('.orb')).transitionDuration),'0s');
  await b.hover();
  await win.waitForTimeout(110);
  assert.deepEqual(await win.evaluate(()=>sent),[]);
  await b.click();
  await win.keyboard.press('Escape');
  assert.deepEqual(await win.evaluate(()=>sent),['orbit.'+cfg.session+'.'+cfg.items[2].id,'orbit.'+cfg.session+'.exit']);
  assert.equal(await win.evaluate(()=>getComputedStyle(document.body).cursor),'crosshair');
  assert.equal(await win.evaluate(()=>document.activeElement.id),'origin');
  await deliver(cfg);
  await deliver({type:'orbit',enabled:false});
  assert.equal(await win.locator('#amadeus-orbit').count(),0);
  console.log('PASS offline WebView mock, host CSP, single opaque request, reduced motion, previous focus/cursor restored');
  await ctx.close();
}
main().catch(e=>{console.error(e,problems);process.exitCode=1;});
