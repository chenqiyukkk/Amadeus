'use strict';

// Optional integration check: actual desktop bridge in an offline Chromium page.
const assert = require('node:assert/strict');
const { existsSync, readFileSync } = require('node:fs');
const { join } = require('node:path');
const run = require('./chromium.cjs');

const root = join(__dirname, '..');
const bridge = readFileSync(join(root, '..', 'desktop', 'bridge.js'), 'utf8');
const origin = 'https://amadeus.invalid';

async function verify(browser) {
  const context = await browser.newContext({
    offline: true, serviceWorkers: 'block', reducedMotion: 'no-preference',
    viewport: { width: 800, height: 500 },
  });
  const errors = [];
  await context.route('**/*', route => {
    const url = new URL(route.request().url());
    if (url.origin === origin && /^\/(?:[\w-]+\/)*[\w.-]+\.(?:html|js|css|png|webp|svg)$/.test(url.pathname)) {
      const file = join(root, url.pathname.slice(1));
      if (existsSync(file)) return route.fulfill({ path: file });
    }
    errors.push(url.href);
    return route.abort();
  });
  const page = await context.newPage();
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(8000);
  // One preload script guarantees the WebView stub exists before bridge.js.
  await page.addInitScript({ content: `(() => {
    window.chrome ??= {};
    window.chrome.webview = new EventTarget();
    window.actorFrames = 0;
    const clear = CanvasRenderingContext2D.prototype.clearRect;
    CanvasRenderingContext2D.prototype.clearRect = function (...args) {
      if (this.canvas.id === 'actor') window.actorFrames++;
      return clear.apply(this, args);
    };
    ${bridge}
  })();` });
  const send = data => page.evaluate(message => {
    window.chrome.webview.dispatchEvent(new MessageEvent('message', { data: message }));
  }, data);
  const frames = () => page.evaluate(() => window.actorFrames);
  const running = initial => page.waitForFunction(
    start => window.actorFrames >= start + 3, initial, { polling: 40, timeout: 3000 },
  );
  async function update(fps, state, action, text) {
    await send({ type: 'rate', fps });
    await send({ type: 'state', detail: { state, action, text } });
    await page.waitForFunction(([s, a, t]) =>
      document.body.dataset.state === s && document.body.dataset.action === a &&
      document.getElementById('caption').textContent === t,
    [state, action, text], { polling: 25, timeout: 2000 });
  }

  await page.goto(origin + '/index.html');
  await page.waitForSelector('body[data-ready="true"]', { state: 'attached' });
  await update(15, 'idle', 'none', '');
  await running(0);
  await update(30, 'speaking', 'wave', '欢迎回来。');
  await running(await frames());
  await send({ type: 'rate', fps: 0 });
  const paused = await frames();
  await page.waitForTimeout(450); // Several frame intervals even at the idle rate.
  assert.equal(await frames(), paused, 'actor kept rendering while paused');
  await update(15, 'idle', 'none', '');
  await running(paused);
  const resumed = await frames();
  await page.goto(origin + '/index.html?captions=0');
  await page.waitForSelector('body[data-ready="true"]', { state: 'attached' });
  await send({ type: 'state', detail: { state: 'listening', action: 'none', text: '原生字幕' } });
  await page.waitForSelector('body[data-state="listening"]', { state: 'attached' });
  assert.ok(await page.locator('#caption').isHidden());
  assert.equal(await page.evaluate(() => Boolean(window.__amadeusStageFault)), false);
  assert.deepEqual(errors, []);
  console.log('PASS offline desktop bridge, state, caption, pause and resume', {
    browser: browser.version(), paused, resumed,
  });
}

run(verify).catch(error => {
  console.error(error);
  process.exitCode = 1;
});
