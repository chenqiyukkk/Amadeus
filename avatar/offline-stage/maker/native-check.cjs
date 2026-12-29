const assert=require('node:assert/strict'), path=require('node:path'), fs=require('node:fs');
const {pathToFileURL}=require('node:url');
const home=process.env.USERPROFILE;
const dep=process.env.PLAYWRIGHT_CORE||path.join(home,'.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright-core');
const {chromium}=require(dep);
const chrome=process.env.CHROME_PATH||['C:/Program Files/Google/Chrome/Application/chrome.exe','C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(p=>fs.existsSync(p));

const root=path.resolve(process.argv[2]||path.join(__dirname,'../../..'));
const pack=path.resolve(process.argv[3]||path.join(__dirname,'trial.js'));
const out=path.resolve(process.argv[4]||'hostproof');
const art=path.join(root,'avatar/kurisu2d'), desktop=path.join(root,'desktop');
const host='https://amadeus.invalid/';
fs.mkdirSync(out,{recursive:true});
(async()=>{
  const browser=await chromium.launch({headless:true,executablePath:chrome,args:['--mute-audio','--disable-background-networking']});
  try{
    const p=await browser.newPage({viewport:{width:1600,height:900},serviceWorkers:'block'});
    const errors=[];
    p.on('pageerror',err=>{console.log(err.message);errors.push(err.message);});
    p.on('console',m=>{if(m.type()==='error'){console.log('FAIL',m.text().slice(0,115));errors.push(m.text().slice(0,115))}});
    const paths={'/wallpaper.html':path.join(art,'index.html'),'/bundle.js':pack,'/style.css':path.join(art,'style.css')};
    await p.route('**/*',r=>{
      const url=new URL(r.request().url());
      if(url.origin+'/'!==host||!Object.hasOwn(paths,url.pathname)){errors.push(url.pathname);return r.abort();}
      return r.fulfill({path:paths[url.pathname]});
    });
    const injected=['bridge.js','NativeLayout.js'].map(f=>fs.readFileSync(path.join(desktop,f),'utf8')).join('\n;\n');
    await p.addInitScript({content:'window.events=[];window.chrome.webview=new EventTarget();window.chrome.webview.postMessage=msg=>events.push(msg);\n'+injected});
    const send=msg=>p.evaluate(data=>chrome.webview.dispatchEvent(new MessageEvent('message',{data})),msg);
    const state=(action='none',state='idle',text='')=>send({type:'state',detail:{state,action,text}});
    const match=(k,v)=>p.waitForFunction(([key,val])=>document.body.dataset[key]===val,[k,v]);
    const picture=s=>p.screenshot({path:path.join(out,s+'.png')});
    const current=()=>p.evaluate(()=>{const d=document.body.dataset;return [d.offline,d.offlineFrame,d.frames,d.walk,d.stroll,d.outfit,d.state,d.action,d.audioOpening]});
    p.setDefaultTimeout(12000);
    try{
      await p.goto(host+'wallpaper.html?view=full&fps=60');
      await match('ready','true');await send({type:'rate',fps:30});
      await match('offline','idle');await picture('01-home');
      console.log('home',await current(),await p.evaluate(()=>window.amadeusLayout.floor()));
      await state('wave','speaking','嗨，我在这儿。');await send({type:'mouth',active:true,open:.91});
      await match('offline','wave');await match('audioOpening','0.910');await p.waitForTimeout(710);await picture('02-hand');
      await state();await send({type:'mouth',active:false,open:0});await match('offline','idle');
      const start=await p.evaluate(()=>window.amadeusStroll.start(-1));assert.equal(start,'started');
      await match('offline','turnLeft');await p.waitForTimeout(310);await picture('03-turn');
      await match('offline','walkLeft');await p.waitForTimeout(255);await picture('04-left');
      await match('stroll','rest');await picture('05-rest');assert.equal(await p.evaluate(()=>window.amadeusStroll.advance(1)),'started');
      await match('offline','walkRight');await p.waitForTimeout(840);await picture('06-right');
      await match('stroll','rest');await match('stroll','home');
      console.log('travel events',await p.evaluate(()=>events.filter(x=>typeof x==='string'&&/^(home|rest|stride)/.test(x))));
      await send({type:'pickup',phase:'preview'});await match('offline','reach');await match('offlineFrame','19');
      await state('none','speaking','先看一下提案，确认权在你手上。');await send({type:'mouth',active:true,open:1});await p.waitForTimeout(130);
      await picture('07-drop');
      await send({type:'pickup',phase:'return'});await p.waitForTimeout(1010);await send({type:'pickup',phase:'clear'});
      await state();await send({type:'mouth',active:false,open:0});await match('offline','idle');
      await send({type:'outfit',name:'classic'});await match('offline','original');await picture('08-classic');
      await send({type:'outfit',name:'lab'});await match('offline','idle');
      await send({type:'motion',mode:'front'});await match('offline','original');await match('art','front');
      await send({type:'motion',mode:'full'});await match('offline','idle');await send({type:'rate',fps:0});
      await p.waitForTimeout(120);const before=await current();await p.waitForTimeout(355);assert.deepEqual(await current(),before);
      await send({type:'rate',fps:15});await p.waitForTimeout(350);assert.notEqual((await current())[2],before[2]);
      await p.setViewportSize({width:1280,height:720});await match('viewport','1280x720');
      await send({type:'viewport',w:3840,h:2160});await match('viewport','3840x2160');await p.waitForTimeout(430);await picture('09-scaled');
      assert.equal(await p.evaluate(()=>!!window.__amadeusStageFault),false);
      assert.deepEqual(errors,[]);
      console.log('PASS local intercepted wallpaper, production bridge and layout, speech/mouth, gestures, 2-way walking, prop and return, original outfit and portrait, pause and 4K viewport');
    }catch(e){console.error('last state',await current());throw e;}
  } finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
