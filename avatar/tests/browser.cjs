'use strict';

// node avatar/tests/browser.cjs — uses an existing Playwright Core and browser.
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
const run = require('./chromium.cjs');

const entry = pathToFileURL(join(__dirname, '..', 'index.html')).href;

// Read a screenshot in a clean document. A file:// canvas with local images
// can be origin-tainted, so the test never reads pixels from the live actor.
async function coverage(page, decoder) {
  const png = await page.screenshot({ type: 'png', omitBackground: true });
  return decoder.evaluate(async data => {
    const image = new Image();
    image.src = 'data:image/png;base64,' + data;
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = image.width;
    canvas.height = image.height;
    const ctx = canvas.getContext('2d');
    ctx.drawImage(image, 0, 0);
    const pixels = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
    let clear = 0, solid = 0;
    for (let i = 3; i < pixels.length; i += 4) {
      if (pixels[i] === 0) clear++;
      if (pixels[i] >= 250) solid++;
    }
    return { clear: clear * 4 / pixels.length, solid: solid * 4 / pixels.length };
  }, png.toString('base64'));
}

async function verify(browser) {
  const context = await browser.newContext({
    offline: true, serviceWorkers: 'block', reducedMotion: 'no-preference',
    viewport: { width: 960, height: 600 },
  });
  const decoder = await context.newPage();
  const page = await context.newPage();
  // Count submitted frames and the mouth fill, using public canvas calls.
  // The browser prohibits reading pixels back from the live file:// canvas.
  await page.addInitScript(() => {
    const c = CanvasRenderingContext2D.prototype;
    const clear = c.clearRect, fill = c.fill;
    window.framesDrawn = window.mouthFrames = 0;
    c.clearRect = function (...args) {
      if (this.canvas.id === 'actor' && args[0] === 0) window.framesDrawn++;
      return clear.apply(this, args);
    };
    c.fill = function (...args) {
      if (this.canvas.id === 'actor' && this.fillStyle === '#692f36') window.mouthFrames++;
      return fill.apply(this, args);
    };
  });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('requestfailed', req => errors.push(req.url()));
  page.on('request', req => {
    if (/^https?:/.test(req.url())) errors.push(req.url());
  });
  page.on('websocket', socket => errors.push(socket.url()));
  page.setDefaultTimeout(8000);

  const actor = page.locator('canvas#actor');
  const caption = page.locator('#caption');
  const dispatch = detail => page.evaluate(payload => {
    window.dispatchEvent(new CustomEvent('amadeus:state', { detail: payload }));
  }, detail);
  const expectPose = (state, action, timeout = 1200) => page.waitForFunction(([s, a]) => {
    const data = document.body.dataset;
    return data.state === s && data.action === a;
  }, [state, action], { timeout });
  async function open(options) {
    await page.goto(entry + options);
    await page.waitForSelector('body[data-ready="true"]', { state: 'attached' });
    await actor.waitFor({ state: 'visible' });
    await expectPose('idle', 'none');
  }

  await open('');
  const classic = await coverage(page, decoder);
  assert.ok(classic.solid > 0.98, 'classic background must fill the window');
  const literal = '<img src=x onerror="window.injected=1"> 你好 & <b>实验</b>';
  await dispatch({ state: 'listening', action: 'none', text: literal });
  await expectPose('listening', 'none');
  await caption.waitFor({ state: 'visible' });
  assert.equal(await caption.textContent(), literal);
  assert.equal(await caption.locator('*').count(), 0);
  assert.equal(await page.evaluate(() => window.injected), undefined);

  for (const detail of [null, 'idle', {}, { state: 'idle', action: 'wave' },
    { state: 'unknown', action: 'none', text: '' }, { state: 'idle', action: 'other', text: '' },
    { state: 'idle', action: 'none', text: 42 },
    { state: 'idle', action: 'nod', text: 'extra', url: 'forbidden' }]) {
    await dispatch(detail);
    await expectPose('listening', 'none');
    assert.equal(await caption.textContent(), literal);
  }

  for (const [state, action] of [['thinking', 'raise_hand'], ['speaking', 'wave'], ['idle', 'nod']]) {
    await dispatch({ state, action, text: '准备好了吗？' });
    await expectPose(state, action);
    await expectPose(state, 'none', 3200);
  }

  await page.setViewportSize({ width: 360, height: 640 });
  await open('?bg=transparent&captions=0&fps=12');
  await dispatch({ state: 'speaking', action: 'none', text: '隐藏字幕' });
  await expectPose('speaking', 'none');
  await page.waitForFunction(() => window.mouthFrames > 0);
  const transparent = await coverage(page, decoder);
  assert.ok(transparent.clear > 0.1 && transparent.solid > 0.05, 'expected clear margins and a visible actor');
  assert.ok(await caption.isHidden(), 'captions=0 should hide text');
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'horizontal overflow');
  await dispatch({ state: 'idle', action: 'none', text: '' });
  await expectPose('idle', 'none');
  const sample = () => page.evaluate(() => [framesDrawn, mouthFrames, performance.now()]);
  const before = await sample();
  await page.waitForTimeout(1100);
  const after = await sample();
  assert.equal(after[1], before[1], 'mouth must close immediately on interruption');
  const rate = (after[0] - before[0]) * 1000 / (after[2] - before[2]);
  assert.ok(rate > 0 && rate < 14, 'fps=12 did not throttle rendering');
  assert.deepEqual(errors, [], 'unexpected network request, missing file or uncaught exception');
  console.log('PASS file://, states, actions, text, validation, offline, narrow viewport and alpha', {
    browser: browser.version(), classic, transparent, measuredFps: rate.toFixed(2),
  });
}

run(verify).catch(error => {
  console.error(error);
  process.exitCode = 1;
});
