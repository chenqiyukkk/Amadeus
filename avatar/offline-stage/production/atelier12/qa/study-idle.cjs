'use strict';
// Run on the offline file URL. Decode the actual speech in a muted browser.
// A rehearsal is never allowed to reach a desktop bridge or a network host.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),{pathToFileURL}=require('url');
const {chromium}=require(path.join(process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),'playwright-core'));
const [dir='stage',label='idle-study',sweep='quick']=process.argv.slice(2);
const output=path.resolve('assets',label);
const pageURL=pathToFileURL(path.resolve(dir,'avatar/offline-stage/index.html')).href;
fs.mkdirSync(output,{recursive:true});
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-gpu','--mute-audio']});
 try{
  const page=await chrome.newPage({offline:true,serviceWorkers:'block',viewport:{width:1400,height:875}});
  const errors=[],requests=new Set();
  page.on('pageerror',x=>errors.push(x.stack?.slice(0,320)));
  page.on('request',r=>{const s=r.url();if(!/^(file:|data:|blob:)/.test(s))errors.push(s);if(s.endsWith('.wav'))requests.add(s)});
  page.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,240))});
  const get=s=>page.locator(s),click=s=>get(s).click({timeout:5000});
  const wait=async(fn,arg)=>page.waitForFunction(fn,arg,{timeout:18000});
  const snap=async(name,w,h)=>{
     if(w)await page.setViewportSize({width:w,height:h});
     await page.waitForTimeout(200);
     const [vw,sw,client,scroll]=await page.evaluate(()=>{
        const list=document.getElementById('sayings');
        return [innerWidth,document.documentElement.scrollWidth,list.clientHeight,list.scrollWidth-list.clientWidth];
     });
     console.log(name,vw,sw,client,scroll);assert(sw<=vw+1&&client>94&&scroll<=1);
     await page.screenshot({path:path.join(output,name+'.png'),fullPage:true});
  };
  await page.goto(pageURL);
  const script=await page.evaluate(()=>window.AMADEUS_STUDY.ambient);
  assert.equal(script?.length,128,'All scheduled desktop lines have a gesture preview');
  const groups=[...new Set(script.map(s=>s.group))];
  assert.equal(groups.length,14);assert.equal(new Set(script.map(s=>s.line)).size,128);
  const chooseView=()=>click('nav [data-view=ambient]');
  await chooseView();
  await wait(()=>document.querySelector('#field').getAttribute('aria-busy')==='false');
  assert.equal(await get('[data-say]').count(),128);
  assert.equal(await get('[data-idle]').count(),4);
  assert.deepEqual(await page.evaluate(()=>[document.getElementById('audio').paused,!!window.chrome?.webview]),[true,false]);
  const start=async(id,lang,pattern)=>{
    await click('[data-say="'+id+'"]');
    await wait(([id,lang])=>{
       const a=document.getElementById('audio'),p=document.getElementById('paper'),d=window.AMADEUS_STUDY;
       return !a.paused&&a.currentSrc.endsWith(id+'.'+lang+'.wav')&&a.currentTime>.08&&p.dataset.shot===d.ambient.find(x=>x.line===id).id;
    },[id,lang]);
    assert.match(await get('#line').textContent(),pattern);
  };
  await start('companion.lines.01','ja-JP',/待って/);
  await snap('ambient');
  await click('#toggle');
  assert(await get('#audio').evaluate(v=>v.paused));
  await click('#crop');await click('[data-lang="0"]');
  await get('#period').selectOption('悬停');
  assert.equal(await get('[data-say]').count(),16);
  await get('#findLine').fill('慢慢说');
  assert.equal(await get('[data-say]').count(),1);
  await start('companion.hoverlines.08','zh-CN',/慢慢说/);
  await snap('hover',1160,703);
  await get('#findLine').fill('xx000');assert(await get('#noSaying').isVisible());
  await click('#resetLine');assert.equal(await get('[data-say]').count(),128);
  await click('[data-lang="-1"]');
  for(const k of ['idle','idle_breathe','idle_shift','idle_study']){
    await click('[data-idle="'+k+'"]');
    await wait(k=>document.getElementById('paper').dataset.shot===k&&+document.getElementById('time').value>=1,k);
    assert(await get('#audio').evaluate(v=>v.paused&&!v.hasAttribute('src')));
  }
  await click('#shuffleLine');
  assert.equal(await get('[data-say][aria-pressed=true]').count(),1);
  await snap('compact',995,649);
  await snap('pocket',360,780);
  await page.setViewportSize({width:1380,height:780});
  await click('[data-lang="1"]');
  await start('raise_hand','ja-JP',/仮説/);
  await wait(()=>document.getElementById('paper').dataset.shot==='idle'&&!document.getElementById('audio').paused);
  await click('nav [data-view=face]');
  assert(await get('#audio').evaluate(v=>v.paused&&!v.hasAttribute('src')));
  await chooseView();
  assert(await get('#audio').evaluate(v=>v.paused));
  if(sweep==='all'){
    await click('[data-lang="-1"]');
    for(const outfit of ['classic','lab']){
      await click('[data-wear="'+outfit+'"]');
      const pairs=await page.evaluate(async(rows)=>{
        let n=0;
        const g=k=>document.getElementById(k);
        for(const {id,line} of rows) {
           const b=document.querySelector('[data-say="'+line+'"]');
           b.click();
           const start=performance.now();
           while(g('field').getAttribute('aria-busy')!=='false'){
             if(performance.now()-start>4000)throw Error('Timed out '+line);
             await new Promise(r=>setTimeout(r,13));
           }
           const source=window.AMADEUS_STUDY,d=source.dialogue[line];
           const action=id==='stride_r3'?{label:'散步'}:source.actions.find(x=>x.id===id);
           if(g('paper').dataset.shot!==id||g('line').textContent!==d.zh||g('subline').textContent!==d.ja||
            !g('scene').textContent.includes(action.label)||b.getAttribute('aria-pressed')!=='true')throw Error('Mismatch '+line);
           if(!g('audio').paused||g('audio').hasAttribute('src'))throw Error('Mute '+line);
           n++;
        }
        return n;
      },script);
      console.log(outfit,pairs,'ambient previews');assert.equal(pairs,128);
    }
  }
  assert.deepEqual(errors,[]);assert(requests.size>=3);
  console.log('PASS idle sections',groups.join(','),'recordings',requests.size,'offline');
 } finally{await chrome.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
