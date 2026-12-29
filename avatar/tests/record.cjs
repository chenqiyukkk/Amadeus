'use strict';

// Capture only the test tab, never the Windows screen. No audio input.
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { mkdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
const run = require('./chromium.cjs');
const root = join(__dirname, '..');
const out = join(root, 'preview');

run(async browser => {
  const page = await browser.newPage({
    viewport: { width: 1024, height: 640 }, offline: true, reducedMotion: 'no-preference',
  });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.setDefaultTimeout(5000);
  await page.clock.install({ time: new Date('2026-12-26T02:00:00Z') });
  await page.clock.pauseAt(new Date('2026-12-26T02:00:04Z'));
  await page.goto(pathToFileURL(join(root, 'demo.html')).href);
  await page.waitForURL('**/index.html?demo=1');
  // Decode runs outside the virtual clock. Step it until the first visible frame.
  for (let n = 0; n < 100; n++) {
    await page.clock.runFor(17);
    if (await page.evaluate(() => document.body.dataset.ready === 'true')) break;
    await page.waitForTimeout(15);
  }
  assert.equal(await page.getAttribute('body', 'data-ready'), 'true');
  mkdirSync(out, { recursive: true });
  const proc = spawn('ffmpeg', [
    '-nostdin', '-y', '-hide_banner', '-loglevel', 'error',
    '-framerate', '20', '-f', 'image2pipe', '-vcodec', 'png', '-i', 'pipe:0',
    '-an', '-c:v', 'libx264', '-threads', '3', '-pix_fmt', 'yuv420p',
    '-crf', '16', '-movflags', '+faststart', join(out, 'actions.mp4'),
  ], { stdio: ['pipe', 'ignore', 'inherit'], windowsHide: true });
  const finished = once(proc, 'close');
  const seen = new Set();
  const stills = new Map([[9, 'idle'], [33, 'wave'], [82, 'listening'],
    [112, 'thinking'], [150, 'raise-hand'], [188, 'nod']]);
  try {
    for (let i = 0; i < 210; i++) {
      await page.clock.runFor(50);
      const png = await page.screenshot({ type: 'png' });
      if (stills.has(i)) {
        const pose = await page.evaluate(() => [document.body.dataset.state, document.body.dataset.action]);
        seen.add(pose.join('/'));
        writeFileSync(join(out, stills.get(i) + '.png'), png);
      }
      if (!proc.stdin.write(png)) await once(proc.stdin, 'drain');
    }
  } finally {
    proc.stdin.end();
    const [code] = await finished;
    assert.equal(code, 0, 'ffmpeg capture');
  }
  assert.deepEqual(seen, new Set(['idle/none', 'speaking/wave', 'listening/none',
    'thinking/none', 'speaking/raise_hand', 'idle/nod']));
  assert.deepEqual(errors, []);
  await page.goto(pathToFileURL(join(root, 'index.html')).href + '?bg=transparent&view=full&captions=0');
  await page.clock.resume();
  await page.waitForSelector('body[data-ready="true"]');
  await page.screenshot({ path: join(out, 'transparent.png'), omitBackground: true });
  console.log('PASS demo.html, six poses, 210 frames, transparent full body', [...seen]);
}).catch(error => {
  console.error(error);
  process.exitCode = 1;
});
