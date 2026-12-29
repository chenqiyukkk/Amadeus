'use strict';

// Capture the actual offline page with a virtual playback clock, independent
// of how long it takes the machine to encode a screenshot. Never capture the
// user's monitor, microphone or system audio. Benchmarking is a separate run.
const { mkdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
const { once } = require('node:events');
const { spawn } = require('node:child_process');
const assert = require('node:assert/strict');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const folder = join(__dirname, '..', 'preview');
const entry = name => pathToFileURL(join(__dirname, '..', name + '.html')).href;
const movie = join(folder,'Kurisu-motion.mp4');
mkdirSync(folder,{recursive:true});

run(async browser => {
  const page = await browser.newPage({ viewport:{ width:1440,height:810 }, offline:true,
    reducedMotion:'no-preference', serviceWorkers:'block' });
  const errors=[];
  page.on('pageerror', e=>errors.push(e.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  page.on('console',m=>{ if(m.type()==='error')errors.push(m.text()); });
  page.setDefaultTimeout(15000);
  await page.clock.install({time:new Date('2026-12-26T03:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T03:00:03Z'));
  async function open(path) {
    await page.goto(path);
    if(path===entry('demo'))await page.waitForURL('**/index.html?demo=1');
    await page.waitForFunction(()=>!!document.body.dataset.ready,null,{polling:50});
    const d=await page.evaluate(()=>({...document.body.dataset}));
    assert.equal(d.ready,'true');
    assert.equal(d.bones,'33');
    assert.equal(d.morphs,'31');
  }
  async function still(file) {
    await page.screenshot({path:join(folder,file+'.png'),omitBackground:true});
  }
  if(!process.argv.includes('--stills')) {
    await open(entry('demo'));
    const stages=new Map([[10,'idle'],[30,'wave'],[77,'listening'],[104,'thinking'],[138,'raised'],
      [170,'nod'],[192,'preview'],[213,'grasp'],[225,'carry'],[240,'stored'],[258,'restore']]);
    const proc=spawn('ffmpeg',['-nostdin','-y','-hide_banner','-loglevel','error',
      '-framerate','20','-f','image2pipe','-vcodec','mjpeg','-i','pipe:0','-an',
      '-c:v','libx264','-preset','fast','-threads','3','-pix_fmt','yuv420p','-crf','16',
      '-movflags','+faststart',movie],{windowsHide:true,stdio:['pipe','ignore','inherit']});
    const done=once(proc,'close');
    const seen={};
    try {
      for(let frame=0;frame<290;frame++){
        await page.clock.runFor(50);
        const bytes=await page.screenshot({type:'jpeg',quality:96});
        if(!proc.stdin.write(bytes))await once(proc.stdin,'drain');
        if(stages.has(frame)) {
          const name=stages.get(frame);
          seen[name]=await page.evaluate(()=>({...document.body.dataset}));
          writeFileSync(join(folder,name+'.jpg'),bytes);
        }
      }
    } finally {
      proc.stdin.end();
      assert.equal((await done)[0],0);
    }
    assert.equal(seen.wave.action,'wave');
    assert.equal(seen.raised.action,'raise_hand');
    assert.equal(seen.nod.action,'nod');
    assert.equal(seen.grasp.grasp,'true');
    assert.equal(seen.stored.itemVisible,'false');
    assert.equal(seen.restore.pickup,'restore');
    writeFileSync(join(folder,'sequence.json'),JSON.stringify(seen,null,2)+'\n');
    console.log('PASS demo, 290 frames, held object, store and restore');
  }
  for (const [name,query,state,action,delay] of [
    ['Kurisu-Lite-4K','','idle','none',400],
    ['Kurisu-close-4K','?quality=lab&view=close&angle=-9&captions=0','listening','none',620],
    ['Kurisu-full-4K','?quality=lab&view=full&angle=-6','idle','wave',840],
    ['Kurisu-full-alpha','?view=full&bg=transparent','idle','none',500],
  ]) {
    const alpha=query.includes('transparent');
    await page.setViewportSize(alpha?{width:950,height:1600}:{width:3840,height:2160});
    await open(entry('index')+query);
    await page.evaluate(detail=>window.dispatchEvent(new CustomEvent('amadeus:state',{detail})),{state,action,text:''});
    await page.clock.runFor(delay);
    await still(name);
    console.log(name,await page.evaluate(()=>[document.body.dataset.viewport,document.body.dataset.surface]));
  }
  assert.deepEqual(errors,[]);
}).catch(error=>{ console.error(error); process.exitCode=1; });
