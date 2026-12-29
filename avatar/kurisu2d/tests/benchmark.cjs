'use strict';

const assert = require('node:assert/strict');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');

const entry = pathToFileURL(join(__dirname, '..', 'index.html')).href;
const warmupMs = 1200;
const sampleMs = 3000;
const round = value => Math.round(value * 100) / 100;

// Observe the counter written after each completed Canvas 2D draw. No virtual
// clock, screenshots, readPixels, forced GPU synchronization or polling during a run.
async function measure(page, active) {
  const { samples, endLagMs, warmupFrames, waves } = await page.evaluate(async options => {
    const d = document.body.dataset;
    const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
    const state = options.active ? 'speaking' : 'idle';
    const text = options.active ? '你好，今天的实验准备好了吗？' : '';
    let waves = 0;
    const cue = action => {
      window.dispatchEvent(new CustomEvent('amadeus:state', { detail: { state, action, text } }));
      if (d.state !== state || d.action !== action) throw Error('Scene cue rejected');
      if (action === 'wave') waves++;
    };
    const before = Number(d.frames);
    cue('none');
    await wait(options.warmupMs);
    const warmupFrames = Number(d.frames) - before;
    const samples = [];
    let last = Number(d.frames);
    const observer = new MutationObserver(() => {
      const now = performance.now();
      const frame = Number(d.frames);
      if (frame <= last || now >= deadline) return;
      samples.push({ at: now, count: frame - last });
      last = frame;
      // Wave ends before 3 s. Trigger another only after the first completes.
      if (options.active && d.action === 'none') cue('wave');
    });
    if (options.active) cue('wave');
    const deadline = performance.now() + options.sampleMs;
    observer.observe(document.body, { attributeFilter: ['data-frames'] });
    // Clip to a fixed 3 s even if the renderer delays the final timer callback.
    while (performance.now() < deadline) await wait(deadline - performance.now());
    observer.disconnect();
    if (d.ready !== 'true' || d.state !== state || document.hidden ||
        window.__amadeusStageFault) throw Error('Scene lost during sampling');
    return { samples, warmupFrames, waves, endLagMs: performance.now() - deadline };
  }, { active, warmupMs, sampleMs });
  const frames = samples.reduce((n, s) => n + s.count, 0);
  const intervals = samples.slice(1).map((s, i) => s.at - samples[i].at).sort((a, b) => a - b);
  const percentile = p => intervals.length ? round(intervals[Math.ceil(intervals.length * p) - 1]) : null;
  return {
    scene: active ? 'speaking+wave' : 'idle', warmupFrames, waves,
    frames, effectiveFps: round(frames * 1000 / sampleMs),
    intervalMs: { count: intervals.length, p50: percentile(.5), p95: percentile(.95) },
    coalescedFrames: frames - samples.length, endLagMs: round(endLagMs),
  };
}

async function benchmark(browser, width, height, view) {
  const context = await browser.newContext({
    offline: true, serviceWorkers: 'block', reducedMotion: 'no-preference',
    viewport: { width, height }, deviceScaleFactor: 1,
  });
  try {
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('requestfailed', req => errors.push(req.url()));
    page.on('request', req => { if (/^https?:/.test(req.url())) errors.push(req.url()); });
    page.on('websocket', socket => errors.push(socket.url()));
    await page.addInitScript(() => {
      const first = new MutationObserver(() => {
        if (Number(document.body?.dataset.frames) > 0) {
          performance.mark('benchmark:first-render');
          first.disconnect();
        }
      });
      first.observe(document, { subtree: true, attributeFilter: ['data-frames'] });
    });
    const query = view === 'full' ? '' : '?view=' + view;
    await page.goto(entry + query);
    await page.waitForFunction(() => document.body?.dataset.ready === 'false' ||
      (document.body?.dataset.ready === 'true' && Number(document.body.dataset.frames) > 0),
    null, { polling: 100, timeout: 20000 });
    assert.equal(page.url(), entry + query, 'unexpected navigation to fallback');
    const info = await page.evaluate(() => {
      const d = document.body.dataset;
      if (d.ready !== 'true') throw Error('Renderer did not start');
      const actor = document.querySelector('#actor');
      const field = document.querySelector('#field');
      const ctx = actor.getContext('2d');
      if (!ctx || ctx.isContextLost?.()) throw Error('Canvas 2D unavailable');
      const attr = ctx.getContextAttributes?.() || {};
      return {
        viewport: d.viewport, art: d.art, dpr: devicePixelRatio, userAgent: navigator.userAgent,
        firstFrameMs: performance.getEntriesByName('benchmark:first-render')[0].startTime,
        actorPixels: [actor.width, actor.height], fieldPixels: [field.width, field.height],
        context: '2d', alpha: attr.alpha, colorSpace: attr.colorSpace, desynchronized: attr.desynchronized,
        imageSmoothing: ctx.imageSmoothingEnabled, smoothingQuality: ctx.imageSmoothingQuality,
      };
    });
    assert.equal(info.viewport, width + 'x' + height);
    assert.equal(info.art, view);
    assert.deepEqual(info.fieldPixels, [width, height], 'incorrect backing store dimensions');
    assert.ok(info.actorPixels.every(n => n > 0), 'empty actor canvas');
    info.firstFrameMs = round(info.firstFrameMs);
    const diagnostics=await context.newCDPSession(page);
    await diagnostics.send('Performance.enable');
    const snapshot=async()=>Object.fromEntries((await diagnostics.send('Performance.getMetrics')).metrics.map(m=>[m.name,m.value]));
    const meter=async fn=>{
      const a=await snapshot(),result=await fn(),b=await snapshot();
      const dt=b.Timestamp-a.Timestamp;
      return {...result,resourceSeconds:round(dt),rendererMainTaskPct:round(100*(b.TaskDuration-a.TaskDuration)/dt),
        scriptMs:round(1000*(b.ScriptDuration-a.ScriptDuration)),usedJSHeapMiB:round(b.JSHeapUsedSize/1048576)};
    };
    const idle = await meter(()=>measure(page, false));
    const active = await meter(()=>measure(page, true));
    const paused=await meter(()=>page.evaluate(async()=>{
      const send=(fps)=>dispatchEvent(new CustomEvent('amadeus:fps',{detail:{fps,paused:!fps}}));
      send(0);
      const d=document.body.dataset,before=+d.frames;
      const accepted=window.amadeusAvatar.tap(.36,.58);
      await new Promise(resolve=>setTimeout(resolve,1250));
      const frames=+d.frames-before;
      send(15);
      return {scene:'paused',frames,accepted};
    }));
    assert.equal(paused.frames,0);
    assert.equal(paused.accepted,false);
    await page.waitForFunction(n=>+document.body.dataset.frames>n,await page.evaluate(()=>+document.body.dataset.frames));
    await diagnostics.detach();
    assert.deepEqual(errors, [], 'unexpected network, resource or page error');
    return { entry: 'index.html' + query, view, ...info, scenes: [idle, active,paused] };
  } finally {
    await context.close();
  }
}

run(async browser => {
  const report = {
    browser: browser.version(), headless: true, offline: true, warmupMs, sampleMs,
    timing: 'Navigation to first data-frames update, then per-scene Canvas 2D frame-counter updates. Nearest-rank intervals between observed updates. No screen presentation timing.',
    resources:'Isolated Chromium renderer main-thread task time over the complete measurement including warmup, JS heap after sampling. Excludes GPU, native backing storage and whole-system CPU. Pause via fps=0 for 1.25s.',
    runs: [],
  };
  for (const [width, height, view] of [
    [3840, 2160, 'full'], [3840, 2160, 'front'], [3840, 2160, 'close'], [1280, 720, 'full'],
  ]) {
    report.runs.push(await benchmark(browser, width, height, view));
  }
  process.stdout.write(JSON.stringify(report, null, 2) + '\n');
}).catch(error => {
  process.stderr.write(JSON.stringify({ error: error.message }) + '\n');
  process.exitCode = 1;
});
