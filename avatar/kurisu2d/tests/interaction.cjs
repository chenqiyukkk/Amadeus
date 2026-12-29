'use strict';

// Only the native WebView transport is simulated. The real bridge translates
// shelf and rate messages, with no OS input, desktop icon access or network.
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const root = join(__dirname,'..'), stage = process.argv.includes('--stage');
const dir = stage ? join(root,'preview','_stage') : root;
const bridge = readFileSync(join(root,'../../desktop/bridge.js'),'utf8');
const origin = 'https://amadeus.invalid';
const url = origin+'/wallpaper.html?view=front';
const files = new Map([[url,'index.html'],[origin+'/style.css','style.css'],[origin+'/bundle.js','bundle.js']]);

run(async browser => {
  const page = await browser.newPage({ offline:true, serviceWorkers:'block', reducedMotion:'no-preference',
    viewport:{ width:1280,height:720 }, deviceScaleFactor:1 });
  const issues = [];
  page.on('pageerror',e => issues.push(e.message));
  page.on('requestfailed',r => issues.push(r.url()));
  page.on('websocket',ws => issues.push(ws.url()));
  page.on('popup',() => issues.push('unexpected popup'));
  await page.route('**/*',route => {
    const req = route.request(), file = files.get(req.url());
    if (file && req.method() === 'GET') return route.fulfill({ path:join(dir,file) });
    issues.push('unexpected request '+req.url());
    return route.abort();
  });
  await page.clock.install({ time:new Date('2026-12-26T04:00:00Z') });
  await page.clock.pauseAt(new Date('2026-12-26T04:00:04Z'));
  await page.addInitScript({ content:[
    'window.chrome ??= {}; window.chrome.webview = new EventTarget();',
    'window.outbox = []; window.chrome.webview.postMessage = message => window.outbox.push(message);',
    bridge,
    'window.cues = []; for (const event of ["hover","leave"]) addEventListener("amadeus:"+event, e => window.cues.push([event,e.detail]));',
  ].join('\n') });
  await page.goto(url);
  for (let i=0; i<200 && !(await page.evaluate(() => document.body.dataset.ready)); ++i)
    await page.waitForTimeout(50);
  assert.deepEqual(issues,[]);
  assert.equal(await page.evaluate(() => document.body.dataset.ready),'true');
  await page.evaluate(() => {
    window.events = [];
    window.localOnly = true;
    new MutationObserver(() => {
      const d = document.body.dataset;
      if (d.motion !== 'home' || d.pickup !== 'clear' || d.itemVisible !== 'false' ||
          d.art !== 'front' || d.centerX !== '640' || d.walk !== 'false' || d.facing !== 'front' ||
          (window.localOnly && (d.state !== 'idle' || d.action !== 'none' || !document.getElementById('caption').hidden)))
        window.sideEffect ??= { ...d };
      if (window.events.at(-1) !== d.reaction) window.events.push(d.reaction);
    }).observe(document.body,{ attributeFilter:['data-frames'] });
  });

  const host = data => page.evaluate(data => {
    window.chrome.webview.dispatchEvent(new MessageEvent('message',{ data }));
  },data);
  const emit = (name,detail) => page.evaluate(([name,detail]) => {
    dispatchEvent(new CustomEvent('amadeus:'+name,{ detail }));
  },[name,detail]);
  const state = (state,action='none',text='') => host({type:'state',detail:{state,action,text}});
  const sample = async (ms,expected) => {
    await page.clock.runFor(ms);
    const result = await page.evaluate(() => {
      const d = document.body.dataset;
      return { frames:+d.frames, reaction:d.reaction, hover:d.hover, taps:Number(d.taps),
        state:d.state, action:d.action, mood:d.mood, eyes:window.amadeusAvatar.getAnchors().eyes.x,
        messages:window.outbox.length, fault:!!window.__amadeusStageFault, effect:window.sideEffect };
    });
    for (const [key,value] of Object.entries({messages:0,fault:false,effect:undefined,...expected}))
      assert.equal(result[key],value,key+' after '+ms+' ms, got '+JSON.stringify(result));
    return result;
  };
  const rest = { reaction:'none',hover:'false' };
  const icon = { reaction:'icon',hover:'true' };
  const near = { reaction:'near',hover:'true' };
  const point = { normalizedX:.36,normalizedY:.58 };
  const tap = () => emit('tap',point);
  await host({type:'rate',fps:30});
  await sample(250,{...rest,taps:0,mood:'neutral'});

  await host({type:'shelf-hover',x:.10,y:.35});
  const left = await sample(620,icon);
  await host({type:'shelf-leave'});
  await sample(2200,rest);
  assert.deepEqual(await page.evaluate(() => window.cues),[
    ['hover',{targetId:'native-orbit',normalizedX:.10,normalizedY:.35}],
    ['leave',{targetId:'native-orbit'}],
  ]);

  const target = { targetId:'test-orbit-1',normalizedX:.90,normalizedY:.35 };
  await emit('orbit',{...target,phase:'enter'});
  const right = await sample(620,icon);
  assert.ok(right.eyes > left.eyes,'gaze did not follow the target');
  // Stay on the same icon past the gesture cooldown. Repeated coordinates
  // must not reset the hover delay, even for a single rendered frame.
  const offset = await page.evaluate(() => window.events.length);
  for (let i=0; i<6; ++i) {
    await emit('hover',{...target,normalizedX:.90-i*.002});
    await sample(480,icon);
  }
  assert.deepEqual(await page.evaluate(n => window.events.slice(n),offset),[]);
  await emit('orbit',{...target,phase:'leave'});
  await sample(400,rest);

  await emit('hover',{targetId:'actor',...point});
  await sample(480,near);
  await tap();
  await sample(800,{reaction:'tap',taps:1});
  await tap(); // same location, still inside the 850 ms debounce window
  await sample(120,{reaction:'tap',taps:1});
  await sample(480,{...near,taps:1});
  await tap();
  await sample(240,{reaction:'tap',taps:2});

  // A real action preempts the local reaction. There must be no deferred
  // second tap or hover when the arm has returned to rest.
  await page.evaluate(() => { window.localOnly = false; });
  await state('idle','wave');
  await sample(300,{...rest,action:'wave',taps:2});
  await sample(2500,{...rest,action:'none',taps:2});
  await page.evaluate(() => { window.localOnly = true; });
  await emit('hover',{targetId:'actor',...point});
  const before = await sample(420,near);
  await host({type:'rate',fps:0});
  await host({type:'shelf-hover',x:.15,y:.42});
  await tap();
  await sample(1300,{frames:before.frames,taps:2});
  await host({type:'rate',fps:30});
  const resumed = await sample(400,{...rest,taps:2});
  assert.ok(resumed.frames > before.frames,'no frames after resume');
  await tap();
  await sample(240,{reaction:'tap',taps:3});
  await sample(1150,{...rest,taps:3});

  await page.evaluate(() => { window.localOnly = false; });
  const lines = {
    neutral:'嗯，先把条件列出来吧。', caring:'累了就休息一下，别硬撑。',
    proud:'果然被我猜中了。', refusal:'不行，我不同意。', tsundere:'才不是特意在等你呢。',
  };
  for (const [mood,text] of Object.entries(lines)) {
    await state('speaking','none',text);
    await sample(340,{...rest,mood,state:'speaking',action:'none',taps:3});
  }
  await state('idle');
  const end = await sample(500,{...rest,mood:'neutral',state:'idle',taps:3});
  assert.equal(page.url(),url);
  assert.deepEqual(issues,[]);
  const reactions = await page.evaluate(() => window.events);
  console.log(JSON.stringify({ pass:true,stage,frames:end.frames,reactions,taps:end.taps,
    interrupted:true,resumed:true,moods:Object.keys(lines),messages:end.messages }));
}).catch(error => {
  console.log(JSON.stringify({pass:false,error:error.message}));
  process.exitCode = 1;
});
