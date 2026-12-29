'use strict';

const assert = require('node:assert/strict');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const baked=process.argv.includes('--baked');
const entry = baked?'https://amadeus.invalid/wallpaper.html?view=full':
  pathToFileURL(join(__dirname,'..',process.argv.includes('--stage') ? 'preview/_stage' : '','index.html')).href;
const viewport = { width:1920, height:1080 };
const round = n => Math.round(n*100)/100;

// Inspect every actual draw. Only the centre of the crop comes from the rig.
// Everything else in this function is measured on the composited actor pixels.
function observeWrist() {
  const actor = document.querySelector('#actor'), g = actor.getContext('2d');
  const n = 145, mid = n >> 1, size = n*n;
  const mask = new Uint8Array(size), queue = new Uint16Array(size);
  const dist = new Uint16Array(size), neighbours = [-1,1,-n,n];
  for (let i=0; i<size; ++i) dist[i] = (i%n-mid)**2 + (Math.floor(i/n)-mid)**2;
  function pixels(x,y) {
    const data = g.getImageData(Math.floor(x)-mid,Math.floor(y)-mid,n,n).data;
    mask.fill(0);
    let root = -1, nearest = 9*9+1;
    for (let i=0; i<size; ++i) {
      if (dist[i] >= mid*mid || data[4*i+3] < 132) continue;
      const r = data[4*i], green = data[4*i+1], b = data[4*i+2];
      const skin = r >= 128 && r-green >= 8 && r-green < 75 && r-b >= 15 && green >= b-3;
      const cloth = Math.min(r,green,b) >= 122 && Math.abs(r-b) <= 16 && Math.abs(r-green) <= 13;
      mask[i] = skin ? 2 : cloth ? 3 : 1;
      if (skin && dist[i] < nearest) { root = i; nearest = dist[i]; }
    }
    // Require a local path from skin to cuff. A detached palm elsewhere in
    // the crop, or a long path via the coat, must not make this check pass.
    function component(radius) {
      let skin = 0, cloth = 0, tip = 0, head = 0, tail = 0;
      if (root >= 0) { queue[tail++] = root; mask[root] |= 4; }
      while (head < tail) {
        const i = queue[head++], color = mask[i] & 3;
        if (color === 2) { ++skin; tip = Math.max(tip,dist[i]); }
        if (color === 3) ++cloth;
        for (const step of neighbours) {
          const j = i+step;
          if (!mask[j] || mask[j] & 4 || dist[j] > radius*radius) continue;
          mask[j] |= 4;
          queue[tail++] = j;
        }
      }
      for (let i=0; i<tail; ++i) mask[queue[i]] &= 3;
      return { skin, cloth, tip:Math.sqrt(tip) };
    }
    const wrist = component(18), hand = component(mid);
    return { wrist:wrist.skin, cuff:wrist.cloth, skin:hand.skin, tip:hand.tip };
  }
  // Scan both complete edges, independent of the reported wrist. A clipped
  // fingertip can be disconnected from the component in the wrist crop.
  function edge(x,right) {
    const width = 32, data = g.getImageData(x,0,width,actor.height).data;
    let margin = width, count = 0;
    for (let i=3; i<data.length; i+=4) {
      if (!data[i]) continue;
      const column = (i>>2)%width;
      const distance = right ? width-1-column : column;
      if (!distance) ++count;
      margin = Math.min(margin,distance);
    }
    return { margin, count };
  }
  function sample() {
    const d = document.body.dataset, q = actor.__wrist;
    const tick = +d.frames, ms = performance.now();
    if (!q || ![q.x,q.y,q.angle,q.frame,q.flex].every(Number.isFinite))
      throw Error('Missing wrist sample on draw '+tick);
    window.wristTrace.push({ tick, ms, ...q, ...pixels(q.x,q.y), hand:d.hand,
      screenSide:q.x < actor.width/2 ? 'left' : 'right', rolls:window.handRolls,
      left:edge(0,false), right:edge(actor.width-32,true) });
  }
  window.gesture = action => {
    window.wristTrace = [];
    sample();
    const collect = action === 'collect';
    const detail = collect ? action : { state:'idle', action, text:'' };
    dispatchEvent(new CustomEvent(collect ? 'amadeus:motion' : 'amadeus:state',{detail}));
  };
  new MutationObserver(sample).observe(document.body,{ attributeFilter:['data-frames'] });
}

function measure(samples,kind,side) {
  const faults = [];
  const active = samples.filter(p => p.flex > .001);
  assert.ok(active.length >= 30,kind+' never reached a sustained gesture');
  const first = active[0], last = active.at(-1);
  const moving = samples.filter(p => p.tick >= first.tick && p.tick <= last.tick);
  // A constant test value would otherwise conceal repeated random picks.
  const selections = first.rolls-samples[0].rolls;
  const expectedSelections=kind==='hands_on_hips'?0:1;
  if (selections !== expectedSelections) faults.push({reason:'unexpected number of hand selections',selections});
  let maxAngle = 0, maxTravel = 0, maxDt = 0, maxChange = 0;
  for (const [i,p] of samples.entries()) {
    const prev = samples[i-1];
    const error = reason => faults.push({ tick:p.tick, sprite:p.frame, reason });
    if (p.left.count || p.right.count) error('actor touches canvas edge');
    if (p.wrist < 20 || p.cuff < 20) error('no local skin-to-cuff path');
    if (p.skin < 100 || p.tip < 20) error('missing palm or distal skin');
    if (p.flex < 0 || p.flex > 1 || !Number.isInteger(p.frame) || p.frame < 0) error('invalid pose');
    if (p.flex > .1 && p.kind !== kind) error('unexpected hand kind');
    if (p.tick >= first.tick && p.tick <= last.tick) {
      if (p.hand !== side || p.screenSide !== side) error('wrong or switched screen hand');
      if (p.rolls !== first.rolls) error('random selection repeated during gesture');
    }
    if (!prev) continue;
    assert.equal(p.tick,prev.tick+1,'missed a rendered frame');
    // The neutral marker can start on the other arm. Only compare a
    // wrist to itself, while still checking the pixels on every draw.
    if (prev.screenSide !== p.screenSide && (!prev.flex || !p.flex)) continue;
    const da = p.angle-prev.angle;
    maxAngle = Math.max(maxAngle,Math.abs(Math.atan2(Math.sin(da),Math.cos(da)))*180/Math.PI);
    maxTravel = Math.max(maxTravel,Math.hypot(p.x-prev.x,p.y-prev.y));
    const change = Math.abs(p.skin-prev.skin)/Math.max(1,p.skin,prev.skin);
    maxChange = Math.max(maxChange,change);
    if (change > .65) error('abrupt change in visible hand area');
    if (p.tick > first.tick && p.tick <= last.tick) maxDt = Math.max(maxDt,p.ms-prev.ms);
  }
  const peak = Math.max(...samples.map(p => p.flex));
  const poseStats = (name,frames,sign) => {
    // Collapse repeats only. Keep skipped numbers and reversals visible.
    const sequence = frames.map(p => p.frame).filter((id,i,a) => id !== a[i-1]);
    const max = Math.max(...sequence);
    const intermediateSprites = new Set(sequence.filter(id => id > 0 && id < max)).size;
    if(kind==='hands_on_hips'){
        // The palm rotates edge-on before meeting the side seam. These
        // are visible states of the hand, not individual atlas cells.
      if(max!==2||intermediateSprites!==1)faults.push({reason:name+' skipped the visible hand turn'});
    }else if(intermediateSprites < 9) faults.push({reason:name+' has fewer than 9 intermediate sprites'});
    if (sequence.some((id,i) => i && (id-sequence[i-1])*sign < 0))
      faults.push({reason:name+' sprite order reversed'});
    return { draws:frames.length, intermediateSprites, sequence };
  };
  const up = poseStats('up',samples.slice(0,samples.findIndex(p => p.flex === peak)+1),1);
  const down = poseStats('down',samples.slice(samples.findLastIndex(p => p.flex === peak)),-1);
  const start = samples[0], end = samples.at(-1);
  if (start.frame !== 0 || end.frame !== 0 || end.flex > .001) faults.push({reason:'did not return to rest'});
  if (peak < .95 || Math.min(up.draws,down.draws) < 5)
    faults.push({reason:'incomplete gesture'});
  const minimum = field => round(Math.min(...samples.map(p => p[field])));
  const edgeStats = side => ({ touchedFrames:samples.filter(p => p[side].count).length,
    minClearColumnsOf32:Math.min(...samples.map(p => p[side].margin)) });
  return { kind, hand:side, selections, trackedDraws:moving.length, observedHands:[...new Set(moving.map(p => p.hand))],
    draws:samples.length, activeHz:round(1000*(last.tick-first.tick)/(last.ms-first.ms)),
    left:edgeStats('left'), right:edgeStats('right'),
    maxIntervalMs:round(maxDt), up, down, maxAngleDeg:round(maxAngle), maxTravelPx:round(maxTravel),
    minWristPixels:minimum('wrist'), minCuffPixels:minimum('cuff'), minSkinPixels:minimum('skin'),
    minTipRadiusPx:minimum('tip'), maxAreaChangePct:round(maxChange*100),
    errors:faults.length, examples:faults.slice(0,6) };
}

async function checkSide(browser,side) {
  const page = await browser.newPage({ viewport,offline:true,serviceWorkers:'block',
    reducedMotion:'no-preference',deviceScaleFactor:1 });
  if(baked){
    const files=new Map([[entry,'index.html'],[new URL('style.css',entry).href,'style.css'],
      [new URL('bundle.js',entry).href,'../../desktop/actor-baked.js']]);
    await page.route('**/*',route=>{
      const path=files.get(route.request().url());
      return path?route.fulfill({path:join(__dirname,'..',path)}):route.abort();
    });
  }
  await page.addInitScript(value => {
    window.handRolls = 0;
    Math.random = () => { ++window.handRolls; return value; };
  },side === 'left' ? .1 : .9);
  const errors = [];
  page.on('pageerror',e => errors.push(e.message));
  await page.clock.install({time:new Date('2026-12-26T00:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T00:00:04Z'));
  await page.goto(entry);
  for (let n=0; n<200 && !(await page.evaluate(() => document.body.dataset.ready)); ++n)
    await page.waitForTimeout(50);
  assert.equal(page.url(),entry);
  assert.equal(await page.evaluate(() => document.body.dataset.ready),'true');
  await page.evaluate(observeWrist);
  const results = {};
  const actions=[['raise_hand','raise'],['wave','wave'],['collect','palm']];
  if(process.argv.includes('--acting'))
    actions.push(['explain','palm'],['ponder','raise'],['shrug','palm'],['cheer','wave'],['hands_on_hips','hands_on_hips']);
  for (const [action,kind] of actions) {
    await page.evaluate(action => window.gesture(action),action);
    await page.clock.runFor(action==='hands_on_hips'?3950:action==='ponder'?3300:3000);
    assert.deepEqual(errors,[]);
      results[action] = measure(await page.evaluate(() => window.wristTrace),kind,kind==='hands_on_hips'?'left':side);
  }
  await page.context().close();
  return results;
}

run(async browser => {
  const results = {};
  for (const side of ['left','right']) results[side] = await checkSide(browser,side);
  const pass = Object.values(results).every(actions => Object.values(actions).every(r => !r.errors));
  console.log(JSON.stringify({ pass,viewport,results,baked,
    scope:'Offline Chromium, fixed random 0.1 left and 0.9 right, virtual clock, 30 fps active cap. Tests wrist continuity, skin coverage and side selection. Does not score anatomy or randomness.' }));
  if (!pass) process.exitCode = 1;
}).catch(error => {
  console.log(JSON.stringify({ pass:false,error:error.message }));
  process.exitCode = 1;
});
