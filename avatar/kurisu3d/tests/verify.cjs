'use strict';

const assert = require('node:assert/strict');
const { existsSync, readFileSync } = require('node:fs');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
// The shared launcher lives outside this package's node_modules search path.
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');

const root = join(__dirname, '..');
const entry = pathToFileURL(join(root, 'index.html')).href;
const host = 'https://amadeus.invalid/kurisu3d/';
const bridge = readFileSync(join(root, '..', '..', 'desktop', 'bridge.js'), 'utf8');
const data = page => page.evaluate(() => ({ ...document.body.dataset }));
const frames = page => page.evaluate(() => Number(document.body.dataset.frames));

async function open(browser, url, quality, controlled = false) {
  const hosted = url.startsWith(host);
  const issues = [];
  const context = await browser.newContext({
    offline: true, serviceWorkers: 'block', reducedMotion: 'no-preference',
    viewport: { width: 640, height: 400 },
  });
  // Fulfil only the files actually served by the virtual WebView origin.
  await context.route(/^https?:\/\//, route => {
    const request = route.request();
    const path = request.url().slice(host.length);
    if (hosted && request.method() === 'GET' && request.url().startsWith(host) &&
        /^(?:index\.html|scene\.css|fallback\.js|runtime\/(?:kurisu\.js|lite\.js|dusk\.png))$/.test(path)) {
      return route.fulfill({ path: join(root, path) });
    }
    issues.push('Unexpected request: ' + request.url());
    return route.abort();
  });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  page.on('pageerror', error => issues.push(error.message));
  page.on('requestfailed', request => issues.push('Failed request: ' + request.url()));
  page.on('websocket', socket => issues.push('WebSocket: ' + socket.url()));
  page.on('console', message => {
    if (message.type() === 'error') issues.push(message.text());
  });
  if (hosted) {
    // Only the WebView transport is simulated. Scheduling and event conversion
    // come from desktop/bridge.js, injected before the page's own scripts.
    await page.addInitScript({ content: `
      window.chrome ??= {};
      window.chrome.webview = new EventTarget();
      ${bridge}
    ` });
  }
  if (controlled) {
    await page.clock.install({ time: new Date('2026-12-26T00:00:00Z') });
    await page.clock.pauseAt(new Date('2026-12-26T00:00:04Z'));
  }
  await page.goto(url);
  if (controlled) {
    // Image decoding and script loads use real time, while animation uses the test clock.
    const limit = Date.now() + 20000;
    while (!(await data(page)).ready && Date.now() < limit && page.url() === url) {
      await page.clock.runFor(50);
      await page.waitForTimeout(20);
    }
  } else {
    await page.waitForFunction(() => !!document.body.dataset.ready, null, { polling: 50 });
  }
  assert.equal(page.url(), url, 'unexpected navigation to fallback');
  const d = await data(page);
  assert.equal(d.ready, 'true', '3D startup: ' + issues.join(', '));
  assert.deepEqual([d.quality, d.state, d.action], [quality, 'idle', 'none']);
  assert.ok(await page.locator('#actor').isVisible());
  assert.ok(await page.locator('#actor').evaluate(canvas => {
    const gl = canvas.getContext('webgl2');
    return gl && !gl.isContextLost() && gl.drawingBufferWidth > 0 && gl.drawingBufferHeight > 0 &&
      (!location.search.includes('bg=transparent') || gl.getContextAttributes().alpha);
  }), 'expected a live WebGL2 actor');
  assert.ok(await page.locator('#caption').isHidden());
  if (url.includes('bg=transparent')) assert.ok(await page.locator('#room').isHidden());
  const finish = async () => {
    assert.equal(await page.evaluate(() => !!window.__amadeusStageFault), false);
    await context.close();
    assert.deepEqual(issues, [], 'unexpected network, resource or script error');
  };
  return { page, finish };
}

async function verifyFile(browser) {
  const { page, finish } = await open(browser, entry, 'lite', true);
  const caption = page.locator('#caption');
  const emit = (type, detail) => page.evaluate(([type, detail]) => {
    window.dispatchEvent(new CustomEvent(type, { detail }));
  }, [type, detail]);
  const pose = async (state, action, text = '') => {
    await emit('amadeus:state', { state, action, text });
    await page.clock.runFor(100);
    const d = await data(page);
    assert.deepEqual([d.state, d.action], [state, action]);
  };
  const literal = '<b>实验</b> & <img src="invalid"> 你好。';
  await pose('listening', 'none', '聆听中');
  await pose('thinking', 'raise_hand');
  await pose('speaking', 'wave', literal);
  assert.ok(await caption.isVisible());
  assert.equal(await caption.textContent(), literal);
  assert.equal(await caption.locator('*').count(), 0, 'caption must stay literal');
  await page.clock.runFor(3000);
  assert.equal((await data(page)).action, 'none', 'wave should finish');
  for (const payload of [null, 'idle', [], {}, { state: 'idle', action: 'nod' },
    { state: 'unknown', action: 'none', text: '' }, { state: 'idle', action: 'other', text: '' },
    { state: 'idle', action: 'none', text: 42 }, { state: 'idle', action: 'nod', text: '', extra: true }]) {
    await emit('amadeus:state', payload);
    await page.clock.runFor(100);
    const d = await data(page);
    assert.deepEqual([d.state, d.action, await caption.textContent()], ['speaking', 'none', literal],
      'unexpectedly accepted ' + JSON.stringify(payload));
  }
  await pose('idle', 'nod');
  assert.ok(await caption.isHidden(), 'stop speaking must hide the caption');
  await pose('idle', 'none');

  // Sample the same four fields as desktop/ActionChecks.cs. Virtual elapsed
  // time keeps the handoff checks independent of GPU speed on the test machine.
  async function pickup(phase, ms, expected, shortcut = false) {
    await emit('amadeus:pickup', { phase, shortcut });
    await page.clock.runFor(ms);
    const d = await data(page);
    assert.equal([d.pickup, d.itemVisible, d.grasp, d.settled].join('/'), expected,
      phase + ' at ' + ms + ' ms');
  }
  await pickup('preview', 150, 'preview/true/false/true');
  await emit('amadeus:pickup', { phase: 'unknown', shortcut: false });
  await page.clock.runFor(100);
  assert.equal((await data(page)).pickup, 'preview', 'unknown pickup phase should be ignored');
  await pickup('reach', 850, 'reach/true/true/false');
  await pickup('store', 1550, 'store/false/false/true');
  await pickup('restore', 1550, 'restore/true/false/true');
  await pickup('preview', 150, 'preview/true/false/true', true);
  await pickup('reach', 850, 'reach/true/true/false', true);
  // A failed transfer must never hide the icon, even before the arm settles.
  await page.evaluate(() => {
    window.returnHidItem = false;
    new MutationObserver(() => {
      const d = document.body.dataset;
      if (d.pickup === 'return' && d.itemVisible === 'false') window.returnHidItem = true;
    }).observe(document.body, { attributeFilter: ['data-pickup', 'data-item-visible'] });
  });
  await pickup('return', 1500, 'return/true/false/true', true);
  assert.equal(await page.evaluate(() => window.returnHidItem), false);
  await emit('amadeus:pickup', { phase: 'clear', shortcut: false });
  await page.clock.runFor(150);
  assert.equal((await data(page)).pickup, 'clear');
  await finish();
  const lab = await open(browser, entry + '?quality=lab&view=full&bg=transparent', 'lab');
  await lab.finish();
  console.log('PASS offline file entries, WebGL2, states, actions, plain text, validation and pickup');
}

async function verifyBridge(browser) {
  const { page, finish } = await open(browser, host + 'index.html', 'lite');
  const send = data => page.evaluate(message => {
    window.chrome.webview.dispatchEvent(new MessageEvent('message', { data: message }));
  }, data);
  // Poll with a timer, since the bridge deliberately stops requestAnimationFrame at 0 fps.
  const running = start => page.waitForFunction(n => Number(document.body.dataset.frames) >= n + 2,
    start, { polling: 40, timeout: 10000 });
  await send({ type: 'viewport', w: 3840, h: 2160 });
  await page.waitForFunction(() => document.body.dataset.viewport === '3840x2160', null, { polling: 40 });
  await send({ type: 'rate', fps: 15 });
  await send({ type: 'state', detail: { state: 'speaking', action: 'none', text: '宿主字幕' } });
  await running(await frames(page));
  assert.equal((await data(page)).state, 'speaking');
  assert.equal(await page.locator('#caption').textContent(), '宿主字幕');
  await send({ type: 'pickup', phase: 'preview', shortcut: true });
  await running(await frames(page));
  assert.equal((await data(page)).pickup, 'preview');
  await send({ type: 'rate', fps: 0 });
  const paused = await frames(page);
  assert.ok(Number.isSafeInteger(paused) && paused > 0);
  await page.waitForTimeout(500);
  assert.equal(await frames(page), paused, 'renderer kept drawing while paused');
  await send({ type: 'rate', fps: 15 });
  await send({ type: 'pickup', phase: 'clear', shortcut: false });
  await running(paused);
  const resumed = await frames(page);
  assert.equal((await data(page)).pickup, 'clear');
  await finish();
  console.log('PASS offline desktop bridge, 3840x2160 viewport, pause and resume', { paused, resumed });
}

run(async browser => {
  assert.ok(existsSync(join(root, 'runtime', 'kurisu.js')), 'Build the 3D runtime first');
  await verifyFile(browser);
  await verifyBridge(browser);
}).catch(error => {
  console.error(error);
  process.exitCode = 1;
});
