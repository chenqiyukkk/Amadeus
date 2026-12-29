'use strict';
// Local-only fixture for the actual character, frame clock and host bridge.
const assert = require('node:assert/strict');
const {join} = require('node:path');
const {readFileSync} = require('node:fs');
const art=join(__dirname,'../avatar/kurisu2d'), desktop=join(__dirname,'../desktop');
const host='https://amadeus.invalid';
module.exports=async (browser,{view='full',width=1600,height=1000,dpr=1,script=join(desktop,'actor-baked.js'),
  native=true,reduced=false}={})=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',deviceScaleFactor:dpr,
    reducedMotion:reduced?'reduce':'no-preference',viewport:{width,height}});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  const files=new Map([['/wallpaper.html',join(art,'index.html')],['/style.css',join(art,'style.css')],['/bundle.js',script]]);
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===host&&files.has(url.pathname))return route.fulfill({path:files.get(url.pathname)});
    errors.push('Unexpected request '+url);return route.abort();
  });
  await page.clock.install({time:new Date('2026-12-26T07:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T07:00:02Z'));
  const init=[
    'Math.random=()=>.15;Date.now=()=>1787047595012;',
    'window.received=[];window.chrome??={};window.chrome.webview=new EventTarget();',
    'window.chrome.webview.postMessage=m=>received.push(m);',
    'window.postTest=data=>window.chrome.webview.dispatchEvent(new MessageEvent("message",{data}));'
  ];
  if(native)for(const path of ['bridge.js','NativeLayout.js'])init.push(readFileSync(join(desktop,path),'utf8'));
  await page.addInitScript({content:init.join('\n')});
  await page.goto(host+'/wallpaper.html?view='+view+'&fps=60');
  for(let i=0;i<160&&!await page.evaluate(()=>document.body.dataset.ready);i++)await page.waitForTimeout(40);
  assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true',JSON.stringify(errors));
  const hostMessage=msg=>page.evaluate(m=>postTest(m),msg);
  const tick=ms=>page.clock.runFor(ms);
  const cue=(action,text='')=>{
    const detail={action,state:text?'speaking':'idle',text};
    return native?hostMessage({type:'state',detail}):page.evaluate(detail=>dispatchEvent(new CustomEvent('amadeus:state',{detail})),detail);
  };
  if(native)await hostMessage({type:'rate',fps:12});
  await tick(110);
  return {page,hostMessage,tick,cue,close:async()=>{
    assert.deepEqual(errors,[]);assert.equal(await page.evaluate(()=>document.body.dataset.ready),'true');
    await page.close();
  }};
};
