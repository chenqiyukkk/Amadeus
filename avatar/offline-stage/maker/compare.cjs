const assert=require('node:assert/strict'), path=require('node:path'), fs=require('node:fs');
const {pathToFileURL}=require('node:url');
const home=process.env.USERPROFILE;
const dep=process.env.PLAYWRIGHT_CORE||path.join(home,'.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright-core');
const {chromium}=require(dep);
const chrome=process.env.CHROME_PATH||['C:/Program Files/Google/Chrome/Application/chrome.exe','C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(p=>fs.existsSync(p));

const root=path.resolve(process.argv[2]||path.join(__dirname,'../../..'));
const candidate=path.resolve(process.argv[3]||path.join(__dirname,'trial.js'));
const out=path.resolve(process.argv[4]||'hostproof');
const art=path.join(root,'avatar/kurisu2d'), desktop=path.join(root,'desktop');
const host='https://amadeus.invalid/';
fs.mkdirSync(out,{recursive:true});
async function sample(pack){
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

    await p.goto(host+'wallpaper.html?view=full&fps=60');
    await match('ready','true');await send({type:'rate',fps:15});
    await send({type:'viewport',w:3840,h:2160});await match('viewport','3840x2160');
    const system=await browser.newBrowserCDPSession();
    const stats=async()=>{
      const {processInfo:processes}=await system.send('SystemInfo.getProcessInfo');
      const cpu=processes.reduce((sum,r)=>sum+r.cpuTime,0);
      const view=await p.evaluate(()=>({now:performance.now(),frames:+document.body.dataset.frames}));
      return {...view,processes:processes.map(obj=>obj.id),cpu};
    };
    function memory(ids){
      assert(ids.length&&ids.every(i=>Number.isSafeInteger(i)&&i>0));
      const result=require('node:child_process').execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-Command',
        'Get-Process -ErrorAction SilentlyContinue -Id '+ids.join(',')+' | Measure-Object -Property PrivateMemorySize64 -Sum | Select-Object -ExpandProperty Sum'],{encoding:'utf-8',windowsHide:true});
      return Math.round(Number(result.trim())/1048576);
    }
    function delta(a,b){
      return {elapsed_s:+((b.now-a.now)/1000).toFixed(3),frames:b.frames-a.frames,fps:+(1000*(b.frames-a.frames)/(b.now-a.now)).toFixed(1),
        cpu_seconds:+(b.cpu-a.cpu).toFixed(2),private_MiB:memory(b.processes)};
    }
    await p.waitForTimeout(2200);
    const idle=await stats();await p.waitForTimeout(6100);
    const stationary=delta(idle,await stats());
    await send({type:'rate',fps:30});
    const moving=await stats();
    assert.equal(await p.evaluate(()=>window.amadeusStroll.start(-1)),'started');
    await match('stroll','rest');
    const walked=delta(moving,await stats());
    assert.equal(await p.evaluate(()=>window.amadeusStroll.advance(1)),'started');
    await match('stroll','rest');
    await match('stroll','home');await send({type:'rate',fps:15});await p.waitForTimeout(1800);
    const after=memory((await stats()).processes);
    assert.deepEqual(errors,[]);
    return {file:path.basename(pack),stationary,walked,after_MiB:after};
  }finally{await browser.close()}
}
(async()=>{
  const report={description:'Isolated Chrome, 1600x900 CSS with 3840x2160 backing, whole private bytes of new browser process tree, one run per variant, no desktop instance. Renderer and OS caches may differ.',measurements:[]};
  for(const file of [path.join(desktop,'actor-baked.js'),candidate]){
    const row=await sample(file);
    console.log(row);
    report.measurements.push(row);
  }
  fs.writeFileSync(path.join(out,'profile.json'),JSON.stringify(report,null,2));
})().catch(e=>{console.error(e);process.exitCode=1});
