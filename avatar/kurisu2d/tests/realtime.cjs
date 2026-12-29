'use strict';
// node tests/realtime.cjs [--smoke | --check] [--small] [--steady30]
// Record a single offline page on its own wall clock. --smoke exercises the
// entire pipeline at 1/4 scale in memory. --check verifies existing files.
const assert = require('node:assert/strict');
const { readFileSync, writeFileSync, mkdirSync } = require('node:fs');
const { join } = require('node:path');
const { execFileSync } = require('node:child_process');
const root = join(__dirname, '..');
const small = process.argv.includes('--small');
const output = ext => join(root, 'preview', (small ? 'Centered-live-1080p.' : 'Centered-live.') + ext);
const desktop = name => readFileSync(join(root, '../../desktop', name), 'utf8');
const smoke = process.argv.includes('--smoke');
const round = n => Math.round(n * 1000) / 1000;

// This function runs inside the test document. Only the page's own transparent
// actor and in-scene prop are composited. No desktop, microphone or screen API.
async function record({ w, h, idleRate, scale }) {
  const actor = document.getElementById('actor'), tile = document.getElementById('tile');
  const field = document.getElementById('field'), d = document.body.dataset;
  const send = data => window.chrome.webview.dispatchEvent(new MessageEvent('message', { data }));
  const gesture = action => send({ type: 'state', detail: { state: 'idle', action, text: '' } });
  const rate = fps => send({ type: 'rate', fps });
  send({ type: 'viewport', w, h });
  rate(idleRate);
  gesture('none');
  await new Promise(resolve => setTimeout(resolve, 1000));
  // Start right after an idle tick, away from the next draw. This keeps the
  // opening image and the first animation sample in distinct capture cycles.
  await new Promise(resolve => requestAnimationFrame(resolve));
  if (document.hidden || d.ready !== 'true' || d.art !== 'full' || d.motion !== 'home' ||
      d.state !== 'idle' || d.walk !== 'false' || +d.centerX !== w / 2 ||
      devicePixelRatio !== 1 || innerWidth !== w || innerHeight !== h ||
      field.width !== w || field.height !== h) throw Error('Unexpected starting viewport or state');

  const target = document.createElement('canvas');
  target.width = w * scale;
  target.height = h * scale;
  const ctx = target.getContext('2d', { alpha: false });
  const background = getComputedStyle(document.body).backgroundColor;
  const bounds = actor.getBoundingClientRect();
  ctx.fillStyle = background;
  ctx.fillRect(0, 0, target.width, target.height);
  ctx.scale(scale, scale);
  const stream = target.captureStream(0);
  const [track] = stream.getVideoTracks();
  track.contentHint = 'motion';
  const mimeType = ['video/webm;codecs=vp8', 'video/webm;codecs=vp9'].find(t => MediaRecorder.isTypeSupported(t));
  if (!mimeType || !track.requestFrame) throw Error('Manual canvas video capture unavailable');
  const recorder = new MediaRecorder(stream, { mimeType,
    videoBitsPerSecond: target.width >= 3840 ? 24000000 : 10000000 });
  const chunks = [];
  const stopped = new Promise((resolve, reject) => {
    recorder.ondataavailable = e => { if (e.data.size) chunks.push(e.data); };
    recorder.onerror = e => reject(e.error || Error('MediaRecorder error'));
    recorder.onstop = resolve;
  });
  // The camera never moves. Repaint only the actor's rectangle over the
  // uniform background. The virtual prop is drawn on the actor itself.
  function capture() {
    const b = actor.getBoundingClientRect();
    if (Math.abs(b.left - bounds.left) > .05 || Math.abs(b.top - bounds.top) > .05 ||
        b.width !== bounds.width || b.height !== bounds.height ||
        (tile && !tile.hidden)) throw Error('Actor moved or an external tile appeared');
    ctx.fillRect(b.left - 2, b.top - 2, b.width + 4, b.height + 4);
    ctx.drawImage(actor, b.left, b.top, b.width, b.height);
    track.requestFrame();
    return b.left;
  }

  // Chromium can stall the first few encoded frames as its encoder starts.
  // Keep real idle frames in the original WebM. Only this leading interval is
  // removed from the shareable MP4. No frames are added or retimed.
  const recorderStart = performance.now();
  recorder.start();
  capture();
  let warmupFrames = 0;
  const warmup = new MutationObserver(() => { capture(); warmupFrames++; });
  warmup.observe(document.body, { attributeFilter: ['data-frames'] });
  await new Promise(resolve => setTimeout(resolve, 3000));
  await new Promise(resolve => requestAnimationFrame(resolve));
  warmup.disconnect();
  const frames = [], events = [], changes = [];
  let last = Number(d.frames), motion = d.motion, action = d.action;
  const startFrame = last;
  let cancelTimer, cueTimer, observer;
  const wallStart = Date.now();
  const start = performance.now();
  const preRollMs = start - recorderStart;
  const stamp = () => Math.round((performance.now() - start) * 1000) / 1000;
  const event = (name, ms = stamp()) => events.push({ name, ms });
  const moving = e => changes.push({ ms: stamp(), moving: e.detail });
  addEventListener('amadeus:moving', moving);
  let elapsedMs, wallMs;
  try {
    await new Promise((resolve, reject) => {
      // Launch each cue only after the preceding gesture actually settles.
      // Delays run on the browser clock and include real scheduling jitter.
      function after(ms, callback) {
        cueTimer = setTimeout(() => {
          try { callback(); } catch (error) { reject(error); }
        }, ms);
      }
      function startCue(name) {
        event(name);
        rate(30);
        if (name === 'collect') send({ type: 'motion', mode: name });
        else gesture(name);
      }
      observer = new MutationObserver(() => {
        try {
          const ms = stamp(), number = Number(d.frames);
          if (number === last) return;
          if (number < last || document.hidden || d.ready !== 'true' ||
              window.__amadeusStageFault) throw Error('Stage interrupted');
          last = number;
          if (d.state !== 'idle' || d.art !== 'full' || d.walk !== 'false' ||
              +d.centerX !== w / 2 || !['home', 'reach', 'store'].includes(d.motion))
            throw Error('Expected a stationary full-body idle cue, got ' + JSON.stringify({ ...d }));
          const row = { ms, number, motion: d.motion, action: d.action, centerX: +d.centerX,
            walk: d.walk, state: d.state, left: capture(),
            visible: d.itemVisible === 'true', grasp: d.grasp === 'true' };
          frames.push(row);
          if (motion !== d.motion) {
            motion = d.motion;
            event(motion, ms);
            if (motion === 'home') {
              rate(idleRate);
              after(650, () => startCue('wave'));
            }
          }
          if (action !== d.action) {
            if (d.action === 'none') {
              event(action + '_end', ms);
              rate(idleRate);
              if (action === 'raise_hand') after(650, () => startCue('collect'));
              if (action === 'wave') after(700, resolve);
            }
            action = d.action;
          }
        } catch (error) { reject(error); }
      });
      observer.observe(document.body, { attributeFilter: ['data-frames'] });
      after(Math.max(0, 800 - stamp()), () => startCue('raise_hand'));
      cancelTimer = setTimeout(() => reject(Error('Wall-clock motion timeout: ' + JSON.stringify(events))), 24000);
    });
    elapsedMs = stamp();
    wallMs = Date.now() - wallStart;
  } finally {
    clearTimeout(cancelTimer); clearTimeout(cueTimer);
    observer?.disconnect();
    removeEventListener('amadeus:moving', moving);
    if (recorder.state !== 'inactive') recorder.stop();
    await stopped;
    track.stop();
  }
  const blob = new Blob(chunks, { type: mimeType });
  const base64 = await new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(reader.error);
    reader.onload = () => resolve(reader.result.split(',')[1]);
    reader.readAsDataURL(blob);
  });
  return { base64, measurement: {
    startUTC: new Date(wallStart).toISOString(), elapsedMs, wallMs, startFrame, preRollMs, warmupFrames,
    viewport: [w, h], idleRate, activeRate: 30, scale, dpr: devicePixelRatio, actorPixels: [actor.width, actor.height],
    outputPixels: [target.width, target.height], mimeType, background,
    composition: 'Canvas 2D, solid CSS background and fixed full-body actor with prop at ' +
      (scale * 100) + '% CSS dimensions. Silent idle cues via bridge. No desktop capture.',
    clock: 'performance.now at data-frames changes after page draw. Includes recording overhead. No physical display timing.',
    capture: 'captureStream(0), opening image then one requestFrame per observed draw. Actual video timing comes from decoded PTS.',
    events, changes, frames,
  } };
}

function stats(times, duration) {
  const gaps = times.slice(1).map((t, i) => t - times[i]);
  const sorted = [...gaps].sort((a, b) => a - b);
  const p = n => gaps.length ? round(sorted[Math.ceil(gaps.length * n) - 1]) : null;
  return {
    frames: times.length, elapsedMs: round(duration),
    fps: round(duration ? times.length * 1000 / duration : 0),
    p50Ms: p(.50), p95Ms: p(.95), p99Ms: p(.99), maxMs: p(1),
    over50Ms: gaps.filter(g => g > 50).length, over100Ms: gaps.filter(g => g > 100).length,
    longGaps: gaps.flatMap((g, i) => g > 100 ? [{ fromMs: round(times[i]), gapMs: round(g) }] : []),
  };
}

function validate(m) {
  const { elapsedMs, wallMs, frames, events } = m;
  assert.deepEqual(events.map(e => e.name), [
    'raise_hand', 'raise_hand_end', 'collect', 'reach', 'store', 'home', 'wave', 'wave_end',
  ]);
  assert.ok(events.every((e, i) => !i || e.ms >= events[i - 1].ms), 'cue order');
  assert.deepEqual(m.outputPixels, m.viewport.map(x => x * m.scale));
  const at = name => events.find(e => e.name === name).ms;
  assert.ok(Math.abs(elapsedMs - wallMs) < 150, 'wall clock differs from performance.now');
  assert.ok(Math.abs(at('raise_hand') - 800) < 250, 'opening pause');
  assert.ok(Math.abs(at('collect') - at('raise_hand_end') - 650) < 250, 'post-raise pause');
  assert.ok(Math.abs(at('wave') - at('home') - 650) < 250, 'post-collection pause');
  assert.ok(Math.abs(elapsedMs - at('wave_end') - 700) < 250, 'ending pause');
  assert.ok(frames.every((f, i) => !i || f.ms > frames[i - 1].ms && f.number > frames[i - 1].number));
  assert.ok(frames.every(f => f.centerX === m.viewport[0] / 2 &&
    Math.abs(f.left - frames[0].left) <= .05 && f.walk === 'false' && f.state === 'idle' &&
    ['home', 'reach', 'store'].includes(f.motion)), 'actor must stay centered and idle throughout');
  for (const name of ['raise_hand', 'wave']) {
    assert.ok(at(name + '_end') - at(name) >= 1000, name + ' duration');
    assert.ok(frames.some(f => f.action === name && f.ms >= at(name) && f.motion === 'home'), name);
  }
  assert.ok(frames.some(f => f.motion === 'reach' && f.grasp && f.visible), 'visible grasp');
  assert.ok(frames.some(f => f.motion === 'store' && !f.visible), 'stored prop');
  assert.ok(frames.at(-1).motion === 'home' && frames.at(-1).action === 'none' &&
    !frames.at(-1).visible, 'settled ending');
  const slice = (a, b) => stats(frames.filter(f => a <= f.ms && f.ms < b).map(f => f.ms), b - a);
  return {
    all: slice(0, elapsedMs), raise: slice(at('raise_hand'), at('raise_hand_end')),
    collect: slice(at('reach'), at('home')), wave: slice(at('wave'), at('wave_end')),
    centeredFrames: frames.length, centerX: m.viewport[0] / 2,
    missedObservations: frames.at(-1).number - m.startFrame - frames.length,
  };
}

const options = { windowsHide: true, maxBuffer: 128000000, timeout: 180000 };
function probe(input) {
  const raw = execFileSync('ffprobe', ['-v', 'error', '-show_entries',
    'stream=codec_type,codec_name,width,height:frame=best_effort_timestamp_time', '-of', 'json', 'pipe:0'],
  { ...options, input });
  const { streams, frames } = JSON.parse(raw);
  assert.equal(streams.length, 1);
  assert.equal(streams[0].codec_type, 'video');
  const pts = frames.map(f => Number(f.best_effort_timestamp_time) * 1000);
  // Chromium WebM timestamps have millisecond granularity. A tie is recorded
  // explicitly, never corrected by resampling or discarding either frame.
  const bad = pts.findIndex((t, i) => !Number.isFinite(t) || (i && t < pts[i - 1]));
  assert.ok(pts.length > 1 && bad === -1, 'invalid ' + streams[0].codec_name +
    ' PTS at ' + bad + '/' + pts.length + ': ' + JSON.stringify(pts.slice(Math.max(0, bad - 3), bad + 4)));
  return { codec: streams[0].codec_name, pixels: [streams[0].width, streams[0].height],
    ptsMs: pts.map(t => round(t - pts[0])) };
}

function trimSource(m, webm) {
  const raw = probe(webm);
  const times = raw.ptsMs;
  const cut = times.reduce((best, t, i) =>
    Math.abs(t - m.preRollMs) < Math.abs(times[best] - m.preRollMs) ? i : best, 0);
  assert.ok(Math.abs(times[cut] - m.preRollMs) < 160,
    'no video frame near ' + m.preRollMs + ' ms: ' + times.slice(0, 40).join(', '));
  return { ...raw, cut, firstPtsMs: times[cut], rawFrames: times.length,
    ptsMs: times.slice(cut).map(t => round(t - times[cut])) };
}

function inspect(m, source, mp4) {
  const encoded = probe(mp4);
  assert.equal(encoded.codec, 'h264');
  assert.deepEqual(source.pixels, m.outputPixels);
  assert.deepEqual(encoded.pixels, source.pixels);
  assert.equal(source.ptsMs.length, encoded.ptsMs.length, 'transcode changed frame count');
  const drift = Math.max(...source.ptsMs.map((t, i) => Math.abs(t - encoded.ptsMs[i])));
  assert.ok(drift <= 1, 'transcode changed inter-frame timing');
  assert.ok(Math.abs(source.ptsMs.at(-1) - m.elapsedMs) < 350, 'video duration differs from clock');
  const at = name => m.events.find(e => e.name === name).ms;
  const clip = (a, b) => stats(source.ptsMs.filter(t => t >= a && t < b), b - a);
  const raise = clip(at('raise_hand'), at('raise_hand_end'));
  const collect = clip(at('reach'), at('home'));
  const wave = clip(at('wave'), at('wave_end'));
  assert.ok([raise, collect, wave].every(s => s.frames > 1), 'recording missed a gesture');
  return { ...stats(source.ptsMs, m.elapsedMs), sourceCodec: source.codec, codec: encoded.codec,
    raise, collect, wave,
    rawFrames: source.rawFrames, preRollFrames: source.cut, trimStartPtsMs: source.firstPtsMs,
    coincidentPts: source.ptsMs.length - new Set(source.ptsMs).size,
    maxPtsChangeMs: round(drift), lastPtsMs: source.ptsMs.at(-1), ptsMs: source.ptsMs };
}

async function main() {
  if (process.argv.includes('--check')) {
    const report = JSON.parse(readFileSync(output('json'), 'utf8'));
    assert.deepEqual(report.viewport, [3840, 2160]);
    assert.deepEqual(report.outputPixels, small ? [1920, 1080] : [3840, 2160]);
    assert.deepEqual(validate(report), report.summary);
    assert.deepEqual(inspect(report, trimSource(report, readFileSync(output('webm'))),
      readFileSync(output('mp4'))), report.video);
    console.log('PASS centered idle gestures, saved wall clock, raw capture and MP4 timing');
    return;
  }
  process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
  const run = require('../../tests/chromium.cjs');
  const w = smoke ? 960 : 3840, h = smoke ? 540 : 2160;
  const origin = 'https://amadeus.invalid/';
  const url = origin + 'wallpaper.html?view=full&fps=60';
  const policy = desktop('Stage.cs').match(/const string policy\s*=\s*("[^"]*"(?:\s*\+\s*"[^"]*")*)\s*;/)[1]
    .match(/"[^"]*"/g).map(x => JSON.parse(x)).join('');
  let result;
  await run(async browser => {
    const context = await browser.newContext({ offline: true, serviceWorkers: 'block',
      viewport: { width: w, height: h }, deviceScaleFactor: 1, reducedMotion: 'no-preference' });
    const errors = [];
    const resources = new Map([[url, 'index.html'], [origin + 'bundle.js', 'bundle.js'], [origin + 'style.css', 'style.css']]);
    await context.route('**/*', route => {
      const file = resources.get(route.request().url());
      if (!file || route.request().method() !== 'GET') {
        errors.push('Blocked unexpected resource');
        return route.abort();
      }
      const headers = file === 'index.html' ? { 'Content-Security-Policy': policy } : {};
      return route.fulfill({ path: join(root, file), headers });
    });
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(e.message));
    page.on('websocket', () => errors.push('Unexpected WebSocket'));
    page.on('requestfailed', () => errors.push('Resource failed'));
    await page.addInitScript({ content: 'window.chrome??={};window.chrome.webview=new EventTarget();\n' + desktop('bridge.js') });
    await page.goto(url);
    assert.equal(page.url(), url);
    await page.waitForFunction(() => document.body.dataset.ready === 'true', null, { timeout: 12000 });
    result = await page.evaluate(record, { w, h, scale: small ? .5 : 1,
      idleRate: process.argv.includes('--steady30') ? 30 : 12 });
    result.measurement.browser = browser.version();
    result.measurement.entry = 'index.html mapped to ' + url;
    await context.close();
    assert.deepEqual(errors, []);
  });
  const report = result.measurement;
  report.summary = validate(report);
  const webm = Buffer.from(result.base64, 'base64');
  const source = trimSource(report, webm);
  const args = ['-v', 'error', '-nostdin', '-y', '-copyts', '-start_at_zero', '-i', 'pipe:0', '-an',
    '-vf', 'trim=start_frame=' + source.cut + ',setpts=PTS-STARTPTS',
    '-c:v', 'libx264', '-preset', 'fast', '-threads', '3', '-pix_fmt', 'yuv420p', '-crf', '16',
    '-fps_mode', 'passthrough', '-enc_time_base', 'demux', '-video_track_timescale', '90000'];
  if (!smoke) {
    mkdirSync(join(root, 'preview'), { recursive: true });
    writeFileSync(output('webm'), webm);
  }
  args.push(...(smoke ? ['-movflags', '+frag_keyframe+empty_moov', '-f', 'mp4', 'pipe:1'] :
    ['-movflags', '+faststart', output('mp4')]));
  const stdout = execFileSync('ffmpeg', args, { ...options, input: webm });
  report.video = inspect(report, source, smoke ? stdout : readFileSync(output('mp4')));
  if (!smoke) writeFileSync(output('json'), JSON.stringify(report, null, 2) + '\n');
  const { ptsMs, ...video } = report.video;
  console.log(JSON.stringify({ smoke, viewport: report.viewport, output: report.outputPixels,
    events: report.events, ...report.summary, video }, null, 2));
}

main().catch(error => { console.error(error); process.exitCode = 1; });
