'use strict';
// node tests/dialogue.cjs [--stage]   (use PLAYWRIGHT_CORE if installed elsewhere)
// Record only the isolated page's canvas. No screen/audio APIs or clock overrides.
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const { createHash } = require('node:crypto');
const { existsSync, mkdirSync, readFileSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
const preview = join(__dirname, '..', 'preview');
const staged = process.argv.includes('--stage');
const root = staged ? join(preview, '_stage') : join(__dirname, '..');
const entry = 'index.html?view=front&captions=1&fps=30';
const viewport = { width: 1280, height: 1024 };
const plan = [
  [2600, 'idle'],
  [2000, 'listening'],
  [2600, 'thinking'],
  [3100, 'speaking', 'raise_hand', '嗯，先把条件列出来吧。'],
  [2900, 'speaking', 'none', '累了就休息一下，别硬撑。'],
  [3100, 'speaking', 'none', '才不是特意在等你呢。'],
  [3000, 'speaking', 'wave', '那就明天见。'],
  [2600, 'idle'],
].map(([durationMs, state, action = 'none', text = '']) => ({ durationMs, state, action, text }));

// Runs in the real file:// entry. Observe completed draws rather than asking
// the character to render at a particular timestamp.
async function record({ plan, viewport, overlay }) {
  const d = document.body.dataset, actor = document.querySelector('#actor');
  const caption = document.querySelector('#caption');
  const { width, height } = viewport;
  const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
  const rounded = ms => Math.round(ms * 1000) / 1000;
  await document.fonts.ready;
  const bounds = actor.getBoundingClientRect();
  if (d.art !== 'front' || innerWidth !== width || innerHeight !== height || devicePixelRatio !== 1 ||
      actor.height !== height || bounds.left < -.1 || bounds.right > width + .1)
    throw Error('Expected the full front canvas at native resolution');
  const target = document.createElement('canvas');
  target.width = width;
  target.height = height;
  const ctx = target.getContext('2d', { alpha: false });
  const background = getComputedStyle(document.body).backgroundColor;
  const style = getComputedStyle(caption);
  ctx.font = [style.fontWeight, style.fontSize, style.fontFamily].join(' ');
  ctx.letterSpacing = style.letterSpacing;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  function drawCaption() {
    if (d.state !== 'speaking' || caption.hidden || !caption.classList.contains('shown') ||
        style.visibility !== 'visible' || style.display === 'none' || +style.opacity <= 0) return false;
    const text = caption.textContent;
    if (!text || text !== plan[current].text) throw Error('Unexpected dialogue caption');
    const {x,y,width:w,height:h}=caption.getBoundingClientRect();
    if (w > width || h > height || x<0 || y<0) throw Error('Caption overflow');
    ctx.save();
    ctx.globalAlpha = +style.opacity;
    ctx.fillStyle = style.backgroundColor;
    ctx.beginPath();
    ctx.roundRect(x,y,w,h,h/2);
    ctx.fill();
    ctx.fillStyle = style.color;
    ctx.fillText(text,x+w/2,y+h/2);
    ctx.restore();
    return true;
  }
  const stream = target.captureStream(0);
  const [track] = stream.getVideoTracks();
  const mimeType = ['video/webm;codecs=vp8', 'video/webm;codecs=vp9'].find(t => MediaRecorder.isTypeSupported(t));
  if (!mimeType || !track.requestFrame) throw Error('Manual canvas capture unavailable');
  const recorder = new MediaRecorder(stream, { mimeType, videoBitsPerSecond: 12000000 });
  const chunks = [], frames = [], cues = [];
  let start, wall, elapsedMs, wallMs, failure, current = -1;
  const stopped = new Promise(resolve => {
    recorder.ondataavailable = e => { if (e.data.size) chunks.push(e.data); };
    recorder.onstop = resolve;
    recorder.onerror = e => { failure = e.error || Error('Recorder failed'); };
  });
  function capture() {
    const now = performance.now();
    if (d.ready !== 'true' || d.art !== 'front' || +d.centerX !== width / 2 ||
        document.hidden || window.__amadeusStageFault) throw Error('Scene interrupted');
    ctx.fillStyle = background;
    ctx.fillRect(0, 0, width, target.height);
    ctx.drawImage(actor, Math.round(bounds.left), Math.round(bounds.top));
    const shown = drawCaption();
    const extra = overlay && current >= 0
      ? overlay.paint(ctx, cues[current], now - start - cues[current].startMs) : [];
    track.requestFrame();
    const {eyes}=window.amadeusAvatar.getAnchors();
    if (current >= 0) frames.push([rounded(now - start), +d.frames, current, d.state, d.action,
      d.mood || null, d.action === 'none' ? null : d.hand || null, +shown,
      +d.blink,rounded(eyes.x*width),rounded(eyes.y*height),...extra]);
  }
  const observer = new MutationObserver(() => {
    try { capture(); } catch (error) { failure = error; observer.disconnect(); }
  });
  const recorderStart = performance.now();
  recorder.start();
  try {
    capture();
    observer.observe(document.body, { attributeFilter: ['data-frames'] });
    await sleep(4600); // Keep cold encoder setup out of the first cue. Trim only this idle lead-in.
    start = performance.now();
    wall = Date.now();
    for (const [i, cue] of plan.entries()) {
      if (failure) throw failure;
      const { durationMs, state, action, text, input } = cue;
      current = i;
      cues.push({ startMs: rounded(performance.now() - start), ...cue });
      const { type, detail } = input || { type: 'state', detail: { state, action, text } };
      dispatchEvent(new CustomEvent('amadeus:' + type, { detail }));
      if (d.state !== state || d.action !== action) throw Error('Cue rejected: ' + i);
      await sleep(durationMs);
    }
    elapsedMs = rounded(performance.now() - start);
    wallMs = Date.now() - wall;
  } finally {
    observer.disconnect();
    if (recorder.state !== 'inactive') recorder.stop();
    await stopped;
    track.stop();
  }
  if (failure) throw failure;
  const base64 = await new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(reader.error);
    reader.onload = () => resolve(reader.result.split(',')[1]);
    reader.readAsDataURL(new Blob(chunks, { type: mimeType }));
  });
  return { base64, trace: {
    utc: new Date(wall).toISOString(), elapsedMs, wallMs, warmupMs: rounded(start - recorderStart),
    viewport, actor: [actor.width, actor.height], background, captionFont: ctx.font,
    drawing: 'performance.now on data-frames, native actor over CSS background, visible captions at measured DOM bounds',
    cues, columns: ['ms', 'frame', 'cue', 'state', 'action', 'mood', 'screenHand', 'caption','blink','eyeAnchorX','eyeAnchorY',
      ...(overlay?.columns || [])], frames,
  } };
}

function summarize(trace) {
  const { cues, frames, elapsedMs, wallMs } = trace;
  assert.ok(Math.abs(elapsedMs - wallMs) < 150, 'Browser clock and wall time disagree');
  assert.ok(frames.every((f, i) => !i || f[0] > frames[i-1][0] && f[1] > frames[i-1][1]), 'Draw order');
  for (const [i, cue] of cues.entries()) {
    const rows = frames.filter(f => f[2] === i);
    const end = cues[i+1]?.startMs ?? elapsedMs;
    assert.ok(rows.length > 1 && Math.abs(end - cue.startMs - cue.durationMs) < 350, 'Cue timing ' + i);
    assert.ok(rows.every(f => f[3] === cue.state && [cue.action, 'none'].includes(f[4])), 'Wrong state ' + i);
    assert.ok(rows.some(f => f[4] === cue.action) && rows.at(-1)[4] === 'none', 'Incomplete action ' + i);
    cue.draws = rows.length;
    cue.moods = [...new Set(rows.map(f => f[5]).filter(Boolean))];
    cue.captionDraws = rows.filter(f => f[7]).length;
    assert.equal(cue.captionDraws > 0, cue.state === 'speaking', 'Caption visibility ' + i);
  }
  trace.unobservedDraws = frames.at(-1)[1] - frames[0][1] + 1 - frames.length;
  assert.ok(frames.every(f=>f.slice(8,11).every(Number.isFinite)&&f[8]>=0&&f[8]<=1),'Face samples');
}

const options = { windowsHide: true, timeout: 150000, maxBuffer: 64000000 };
function probe(input) {
  const { frames, streams } = JSON.parse(execFileSync('ffprobe', ['-v', 'error', '-show_entries',
    'stream=codec_type,codec_name,width,height:frame=best_effort_timestamp_time', '-of', 'json', 'pipe:0'],
  { ...options, input }));
  assert.equal(streams.length, 1, 'Expected a single silent video stream');
  const s = streams[0];
  assert.deepEqual([s.codec_type, s.width, s.height], ['video', viewport.width, viewport.height]);
  const times = frames.map(f => +f.best_effort_timestamp_time * 1000);
  assert.ok(times.length > 1 && times.every((t, i) => Number.isFinite(t) && (!i || t >= times[i-1])), 'Video PTS');
  return { codec: s.codec_name, pts: times.map(t => +(t - times[0]).toFixed(3)) };
}

function encode(input, trace, path) {
  const raw = probe(input);
  const cut = raw.pts.reduce((best, t, i) =>
    Math.abs(t - trace.warmupMs) < Math.abs(raw.pts[best] - trace.warmupMs) ? i : best, 0);
  const from = raw.pts[cut];
  assert.ok(Math.abs(from - trace.warmupMs) < 180,
    'No frame near the end of warmup '+JSON.stringify({from,warmup:trace.warmupMs,times:raw.pts.slice(0,38)}));
  execFileSync('ffmpeg', ['-nostdin', '-n', '-v', 'error', '-xerror', '-copyts', '-start_at_zero',
    '-i', 'pipe:0', '-map', '0:v:0', '-an', '-vf', 'trim=start_frame=' + cut + ',setpts=PTS-STARTPTS',
    '-c:v', 'libx264', '-threads', '3', '-preset', 'fast', '-pix_fmt', 'yuv420p', '-crf', '15',
    '-fps_mode', 'passthrough', '-enc_time_base', 'demux', '-video_track_timescale', '90000',
    '-movflags', '+faststart', path], { ...options, input });
  const video = probe(readFileSync(path));
  assert.equal(video.codec, 'h264');
  assert.equal(video.pts.length, raw.pts.length - cut, 'Transcode changed the captured frame count');
  const drift = Math.max(...video.pts.map((t, i) => Math.abs(t - (raw.pts[cut+i] - from))));
  assert.ok(drift <= 1 && Math.abs(trace.elapsedMs - video.pts.at(-1)) < 350, 'Video timing mismatch');
  return { pixels: [viewport.width, viewport.height], codec: video.codec, audio: false,
    captureCodec: raw.codec, trimFrames: cut, trimMs: from, frames: video.pts.length,
    maxPtsChangeMs: +drift.toFixed(3), ptsMs: video.pts };
}

async function runClip({ plan, name, overlay, check }) {
  process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
  const run = require('../../tests/chromium.cjs');
  const url = pathToFileURL(join(root, 'index.html')).href + entry.slice(entry.indexOf('?'));
  const hash = () => createHash('sha256').update(readFileSync(join(root, 'bundle.js'))).digest('hex');
  const bundleSha256 = hash();
  let result;
  await run(async browser => {
    const context = await browser.newContext({ viewport, deviceScaleFactor: 1, offline: true,
      serviceWorkers: 'block', reducedMotion: 'no-preference' });
    const errors = [];
    const allowed = new Set([url, new URL('bundle.js', url).href, new URL('style.css', url).href]);
    await context.route('**/*', route => {
      if (allowed.has(route.request().url())) return route.continue();
      errors.push('Unexpected request');
      return route.abort();
    });
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(e.message));
    page.on('requestfailed', () => errors.push('Resource failed'));
    page.on('websocket', () => errors.push('Unexpected WebSocket'));
    await page.goto(url);
    assert.equal(page.url(), url);
    await page.waitForFunction(() => document.body.dataset.ready === 'true', null, { timeout: 12000 });
    // Keep optional drawing helpers local to this browser context. Nothing is
    // installed on the page, the character canvas or the host event handlers.
    const helpers = overlay ? await page.evaluateHandle(overlay) : null;
    let timer;
    try {
      result = await Promise.race([page.evaluate(record, { plan, viewport, overlay: helpers }),
        new Promise((_, reject) => { timer = setTimeout(() => reject(Error('Capture timed out')), 50000); })]);
      result.trace.browser = browser.version();
    } finally { clearTimeout(timer); await context.close(); }
    assert.deepEqual(errors, []);
  });
  assert.equal(hash(), bundleSha256, 'Bundle changed while recording');
  const { trace, base64 } = result;
  summarize(trace);
  check(trace);
  mkdirSync(preview, { recursive: true });
  let stem = join(preview, staged ? name + '-stage' : name);
  if (existsSync(stem + '.mp4') || existsSync(stem + '.json')) stem += '-' + Date.now();
  const video = encode(Buffer.from(base64, 'base64'), trace, stem + '.mp4');
  const report = { entry: (staged ? 'preview/_stage/' : '') + entry, bundleSha256, ...trace, video };
  writeFileSync(stem + '.json', JSON.stringify(report) + '\n', { flag: 'wx' });
  console.log(JSON.stringify({ mp4: stem + '.mp4', json: stem + '.json', elapsedMs: trace.elapsedMs,
    draws: trace.frames.length, encoded: video.frames, maxPtsChangeMs: video.maxPtsChangeMs, cues: trace.cues }, null, 2));
}

module.exports = { runClip };
if (require.main === module) runClip({
  plan, name: 'Dialogue',
  check({ cues }) {
    assert.deepEqual(cues.map(c=>c.moods.join(',')),['neutral','neutral','neutral','neutral','caring','tsundere','neutral','neutral']);
  },
}).catch(error => { console.error(error); process.exitCode = 1; });
