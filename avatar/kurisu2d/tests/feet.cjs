'use strict';

const assert = require('node:assert/strict');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const entry = pathToFileURL(join(__dirname, '..', process.argv.includes('--stage') ? 'preview/_stage' : '', 'index.html')).href;
const viewport = { width: 1920, height: 1080 };
const actions = ['raise_hand','wave'];
if(process.argv.includes('--acting'))actions.push('explain','ponder','shrug','cheer','wink','shake_head','bow','hands_on_hips');
const round = v => Math.round(v * 1000) / 1000;
const delta = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);

function watch() {
  const canvas = document.querySelector('#actor'), g = canvas.getContext('2d');
  const d = document.body.dataset;
  window.footFrames = [];
  let rest, first, previous;
  function sample() {
    // The bounding rect includes translate3d. Scan the entire bottom band,
    // independent of the logical foot positions and body center.
    const rect = canvas.getBoundingClientRect(), w = canvas.width, h = canvas.height;
    const top = Math.floor(h * .84);
    const pixels = g.getImageData(0, top, w, h - top).data;
    const point = (x,y) => ({ x:rect.left + x*rect.width/w, y:rect.top + y*rect.height/h });
    // Repeated reads can change Chrome's raster path even at idle. Record
    // the initial transient, require a stable idle band, then freeze that
    // reference before any action. No gesture frames are discarded.
    const warmup = !window.scenario;
    first ??= pixels;
    previous ??= pixels;
    if (warmup) rest = first;
    let changed = 0, sincePrevious = 0;
    for (let i = 0; i < pixels.length; i += 4) {
      if (pixels[i] !== rest[i] || pixels[i+1] !== rest[i+1] ||
          pixels[i+2] !== rest[i+2] || pixels[i+3] !== rest[i+3]) ++changed;
      if (warmup && (pixels[i] !== previous[i] || pixels[i+1] !== previous[i+1] ||
          pixels[i+2] !== previous[i+2] || pixels[i+3] !== previous[i+3])) ++sincePrevious;
    }
    const f = { phase:d.motion, pickup:d.pickup, action:d.action, art:d.art,
      facing:d.facing, direction:d.direction, walk:d.walk, cx:+d.centerX, frame:+d.frames,
      scenario:window.scenario || 'warmup', changed, sincePrevious };
    if (warmup) previous = rest = pixels;
    window.footFrames.push(f);
    const olive = (x,y) => {
      const i = ((y-top)*w+x)*4, green = pixels[i+1];
      return pixels[i+3] >= 180 && green > pixels[i]+7 && green > pixels[i+2]+12 ? green : 0;
    };
    // The two front slippers do not overlap. Track the original lower
    // 16-row centroids and the opaque bottom edges throughout the gesture.
    const columns = [];
    for (let x = 0; x < w; ++x) {
      let count = 0, bottom = 0;
      for (let y = top; y < h; ++y) {
        if (pixels[((y-top)*w+x)*4+3] < 180) continue;
        if (olive(x,y)) ++count;
        bottom = y+1;
      }
      if (count < 3) continue;
      if (!columns.length || columns.at(-1).last < x-1) columns.push({ left:x, bottom:0 });
      const part = columns.at(-1);
      part.last = x;
      part.bottom = Math.max(part.bottom,bottom);
    }
    f.shoes = columns.filter(c => c.last-c.left > 12).map(c => {
      let sum = 0, n = 0;
      for (let y = c.bottom-16; y < c.bottom; ++y) for (let x = c.left; x <= c.last; ++x) {
        if (olive(x,y)) { sum += x+.5; ++n; }
      }
      return point(sum/n,c.bottom);
    });
  }
  sample();
  new MutationObserver(sample).observe(document.body, { attributeFilter:['data-frames'] });
}

function measure(all) {
  const warmup = all.filter(f => f.scenario === 'warmup');
  const frames = all.slice(warmup.length);
  const stable = warmup.length-1-Math.max(0,warmup.findLastIndex(f => f.sincePrevious > 0));
  assert.ok(stable >= 15,'idle pixels did not stabilize');
  assert.ok(frames.filter(f => f.scenario === 'idle').length >= 3);
  const baseline = frames[0];
  const warmupWorstPx = Math.max(...warmup.flatMap(f => f.shoes.map((s,i) => delta(baseline.shoes[i],s))));
  const changes = warmup.filter(f => f.sincePrevious > 0).map(f => ({
    frame:f.frame, vsFirst:f.changed, vsPrevious:f.sincePrevious
  }));
  const result = { viewport, frames:frames.length, warmup:{ samples:warmup.length, stable, changes, worstPx:round(warmupWorstPx) },
    cases:{}, worstPx:0, maxChangedPixels:0 };
  assert.ok(warmupWorstPx < 1,'idle movement before the test');
  for (const [i,f] of frames.entries()) {
    assert.equal(f.frame,baseline.frame+i,'missed a rendered frame');
    assert.deepEqual([f.art,f.walk,f.facing,f.direction,f.cx],['full','false','front','0',viewport.width/2]);
    assert.ok(f.shoes.length === 2 && f.shoes.every(p => Number.isFinite(p.x) && Number.isFinite(p.y)),
      'expected two visible green slippers '+JSON.stringify(f));
    const stats = result.cases[f.scenario] ??= { samples:0, screenLeftPx:0, screenRightPx:0 };
    ++stats.samples;
    for (const [index,key] of ['screenLeftPx','screenRightPx'].entries()) {
      const distance = delta(baseline.shoes[index],f.shoes[index]);
      stats[key] = Math.max(stats[key],round(distance));
      result.worstPx = Math.max(result.worstPx,distance);
    }
    result.maxChangedPixels = Math.max(result.maxChangedPixels,f.changed);
  }
  for (const action of actions) {
    const samples = frames.filter(f => f.scenario === action);
    assert.ok(samples.filter(f => f.action === action).length >= 15, action+' was not rendered');
    assert.equal(samples.at(-1).action,'none');
  }
  for (const [scenario,second] of [['collect','store'],['miss','miss']]) {
    const samples = frames.filter(f => f.scenario === scenario);
    assert.deepEqual([...new Set(samples.map(f => f.phase))],['reach',second,'home']);
    assert.equal(samples.at(-1).phase,'home');
    for (const phase of ['reach',second]) assert.ok(samples.filter(f => f.phase === phase).length >= 15);
  }
  for (const phase of ['preview','reach','store','stored','restore','return','clear']) {
    const samples = frames.filter(f => f.scenario === 'pickup.'+phase);
    assert.ok(samples.length >= 2 && samples.every(f => f.pickup === phase),'missing pickup '+phase);
  }
  result.scope = 'Headless Chrome, file://, 1920x1080 DPR 1. After idle readback warmup, compare bottom 16% of #actor byte for byte plus green sole centroids and lower edges in CSS pixels. No OS compositor.';
  return result;
}

async function exercise(browser, preferCPU) {
  const page = await browser.newPage({ offline:true, serviceWorkers:'block', viewport,
    deviceScaleFactor:1, reducedMotion:'no-preference' });
  // Repeat against the same file with Chrome's CPU readback hint from
  // first context creation. Do not substitute any drawing or pixel data.
  if (preferCPU) await page.addInitScript(() => {
    const get = HTMLCanvasElement.prototype.getContext;
    HTMLCanvasElement.prototype.getContext = function(type,options) {
      if (this.id === 'actor' && type === '2d') options = { ...options, willReadFrequently:true };
      return get.call(this,type,options);
    };
  });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.clock.install({ time:new Date('2026-12-26T00:00:00Z') });
  await page.clock.pauseAt(new Date('2026-12-26T00:00:04Z'));
  await page.goto(entry);
  const limit = Date.now()+20000;
  while (!(await page.evaluate(() => document.body.dataset.ready)) && Date.now() < limit) {
    await page.clock.runFor(50);
    await page.waitForTimeout(20);
  }
  assert.equal(page.url(),entry);
  assert.equal(await page.evaluate(() => document.body.dataset.ready),'true');
  if (preferCPU) assert.equal(await page.evaluate(() =>
    document.getElementById('actor').getContext('2d').getContextAttributes().willReadFrequently),true);
  await page.evaluate(watch);
  for (let n = 0; n < 6; n++) {
    await page.clock.runFor(n === 0 ? 1500 : 500);
    if (await page.evaluate(() => window.footFrames.length >= 16 &&
      window.footFrames.slice(-15).every(f => f.sincePrevious === 0))) break;
    assert.ok(n < 5,'idle band failed to settle within 4 seconds');
  }
  await page.evaluate(() => { window.scenario = 'idle'; });
  await page.clock.runFor(350);
  async function play(scenario,type,detail,ms) {
    await page.evaluate(({scenario,type,detail}) => {
      window.scenario = scenario;
      window.dispatchEvent(new CustomEvent('amadeus:'+type,{ detail }));
    },{scenario,type,detail});
    await page.clock.runFor(ms);
  }
  for (const action of actions) await play(action,'state',{state:'idle',action,text:''},action==='hands_on_hips'?3930:3050);
  for (const mode of ['collect','miss']) await play(mode,'motion',mode,3000);
  for (const [phase,ms] of [['preview',250],['reach',850],['store',1550],['stored',250],
    ['restore',1550],['reach',850],['return',1500],['clear',450]]) {
    await play('pickup.'+phase,'pickup',{ phase, shortcut:true },ms);
  }
  assert.deepEqual(errors,[]);
  const report = measure(await page.evaluate(() => window.footFrames));
  await page.context().close();
  return report;
}

run(async browser => {
  const report = await exercise(browser,false);
  const cpuReadback = await exercise(browser,true);
  const pass = [report,cpuReadback].every(r => r.worstPx < 1 && r.maxChangedPixels === 0);
  console.log(JSON.stringify({ pass, ...report, cpuReadback }));
  if (!pass) process.exitCode = 1;
}).catch(error => {
  console.log(JSON.stringify({ pass:false, error:error.message }));
  process.exitCode = 1;
});
