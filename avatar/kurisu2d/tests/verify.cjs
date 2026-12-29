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
const walkEntry = entry+'?demo=walk&view=full';
const host = 'https://amadeus.invalid/';
const wallpaper = host + 'wallpaper.html?view=full';
const desktop = name => readFileSync(join(root, '..', '..', 'desktop', name), 'utf8');
const bridge = desktop('bridge.js');
// Exercise the actual host policy without launching WebView2 or modifying Stage.cs.
const declaration = desktop('Stage.cs').match(/const string policy\s*=\s*("[^"]*"(?:\s*\+\s*"[^"]*")*)\s*;/);
assert.ok(declaration, 'Could not locate the host Content-Security-Policy');
const policy = declaration[1].match(/"[^"]*"/g).map(s => JSON.parse(s)).join('');
assert.ok(policy.includes("script-src 'self'") && policy.includes("frame-src 'none'"));
const data = page => page.evaluate(() => ({ ...document.body.dataset }));
const frames = page => page.evaluate(() => Number(document.body.dataset.frames));

async function open(browser, url, controlled = false, scale = 1, landing = url) {
  const hosted = url.startsWith(host);
  const base = new URL('.', url).href;
  const issues = [];
  const context = await browser.newContext({
    offline: true, serviceWorkers: 'block', reducedMotion: 'no-preference',
    viewport: { width: 960, height: 540 }, deviceScaleFactor: scale,
  });
  // Stage.cs maps /wallpaper.html to kurisu2d/index.html. Also exercise a
  // /portrait.html mapping for the debug window's own captions.
  await context.route(/^https?:\/\//, route => {
    const request = route.request();
    const path = request.url().slice(base.length);
    const html = request.url() === url;
    if (hosted && request.method() === 'GET' && request.url().startsWith(base) &&
        (html || path === 'style.css' || path === 'bundle.js')) {
      const headers = { 'Cache-Control': 'no-store' };
      if (html) headers['Content-Security-Policy'] = policy;
      return route.fulfill({ path: join(root, html ? 'index.html' : path), headers });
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
    // come from desktop/bridge.js. Animated2D skips the legacy pickup.js.
    await page.addInitScript({ content: `
      window.chrome ??= {};
      window.chrome.webview = new EventTarget();
      window.outbox = [];
      window.chrome.webview.postMessage = msg => window.outbox.push(msg);
      window.movingEvents = [];
      addEventListener('amadeus:moving', e => window.movingEvents.push(e.detail));
      ${bridge}
    ` });
  }
  if (controlled) {
    await page.clock.install({ time: new Date('2026-12-26T00:00:00Z') });
    await page.clock.pauseAt(new Date('2026-12-26T00:00:04Z'));
  }
  const response = await page.goto(url);
  if (hosted) assert.equal(response.headers()['content-security-policy'], policy);
  if (landing !== url) await page.waitForURL(landing, { waitUntil: 'load' });
  if (controlled) {
    // Image decoding and script loads use real time, while animation uses the test clock.
    const limit = Date.now() + 20000;
    while (!(await data(page)).ready && Date.now() < limit && page.url() === landing) {
      await page.clock.runFor(50);
      await page.waitForTimeout(20);
    }
  } else {
    await page.waitForFunction(() => !!document.body.dataset.ready, null, { polling: 50 });
  }
  assert.equal(page.url(), landing, 'unexpected navigation to fallback');
  const d = await data(page);
  assert.equal(d.ready, 'true', '2D startup: ' + issues.join(', '));
  assert.deepEqual([d.state, d.action], ['idle', 'none']);
  assert.ok(Number(d.frames) > 0, 'no drawn frames');
  assert.ok(await page.locator('#actor').isVisible());
  assert.ok(await page.locator('#actor').evaluate(canvas => {
    const ctx = canvas.getContext('2d');
    return ctx && !ctx.isContextLost?.() && canvas.width > 0 && canvas.height > 0;
  }), 'expected a live 2D actor');
  assert.equal(await page.locator('canvas#field, canvas#tile').count(), 2);
  assert.ok(await page.locator('#caption').isHidden());
  assert.equal(await page.locator('#error').evaluate(el => el.hidden), true);
  assert.equal(await page.locator('input,.mark,.status,button').count(), 0);
  // Catch transient travel even if the center is restored before the next
  // assertion. The host supplies physical viewport pixels independent of DPR.
  await page.evaluate(walking => {
    window.poseLog = [];
    if (walking) window.walkLog = [];
    const sample = () => {
      const d = document.body.dataset;
      const cx = Math.round(document.getElementById('field').width / 2);
      if (walking) window.walkLog.push({phase:d.stroll, facing:d.facing, x:+d.centerX-cx,
        walk:d.walk, art:d.art, motion:d.motion});
      if (d.walk !== 'false' || d.facing !== 'front' || d.direction !== '0' ||
          +d.centerX !== cx || !['home','reach','store','miss'].includes(d.motion)) {
        window.firstTravel ??= { expected:cx, ...d };
      }
      const item = { motion:d.motion, action:d.action, art:d.art };
      const last = window.poseLog.at(-1);
      if (last?.motion !== item.motion || last.action !== item.action || last.art !== item.art)
        window.poseLog.push(item);
    };
    sample();
    new MutationObserver(sample).observe(document.body, { attributeFilter: ['data-frames'] });
  }, landing === walkEntry);
  const finish = async () => {
    if (landing === walkEntry) {
      const trip = await page.evaluate(() => window.walkLog);
      const stages = trip.map(f => f.phase+'/'+f.facing).filter((name,i,all) => !i || name!==all[i-1]);
      assert.deepEqual(stages,['home/front','out/front','out/quarter','out/profile','out/quarter','out/front',
        'rest/front','return/front','return/quarter','return/profile','return/quarter','return/front','home/front']);
      assert.ok(trip.every(f => f.art==='full' && f.motion==='home' && (f.walk==='true')===['out','return'].includes(f.phase)));
      assert.ok(trip.some(f => f.phase==='rest' && Math.abs(f.x)>100), 'walk never left the centre');
      assert.equal(trip.at(-1).x,0,'walk did not return to origin');
    } else assert.equal(await page.evaluate(() => window.firstTravel), undefined, 'travel in a fixed view');
    assert.equal(await page.evaluate(() => !!window.__amadeusStageFault), false);
    await context.close();
    assert.deepEqual(issues, [], 'unexpected network, resource or script error');
  };
  return { page, finish };
}

async function legacyEntries(browser) {
  const trace = page => page.evaluate(() => window.poseLog);
  const local = name => pathToFileURL(join(root, name)).href;
  for (const [url,landing] of [[entry+'?walk=1',entry+'?walk=1'],[local('roam.html'),entry]]) {
    const { page,finish } = await open(browser,url,true,1,landing);
    const motion = mode => page.evaluate(detail => dispatchEvent(new CustomEvent('amadeus:motion',{ detail })),mode);
    // Exceed the former roaming delay, then exercise both obsolete toggles.
    await page.clock.runFor(5600);
    await motion('on');
    await page.clock.runFor(700);
    await motion('off');
    await page.clock.runFor(300);
    assert.deepEqual(await trace(page),[{ motion:'home', action:'none', art:'full' }]);
    if (url === landing) {
      for (const [view,mode] of [['close','collect'],['front','miss'],['folded','collect']]) {
        await motion(view);
        await page.clock.runFor(250);
        assert.equal((await data(page)).art,view);
        await page.evaluate(() => { window.poseLog.length = 0; });
        await motion(mode);
        await page.clock.runFor(2850);
        const active = view === 'folded' ? 'front' : view;
        assert.deepEqual((await trace(page)).map(p => [p.motion,p.art]),[
          ['reach',active],[mode === 'collect' ? 'store' : 'miss',active],['home',view],
        ]);
      }
    }
    await finish();
  }
  const { page,finish } = await open(browser,local('hands.html'),true,1,entry+'?demo=hands&view=full');
  await page.clock.runFor(12350);
  const log = await trace(page);
  assert.ok(log.every(p => p.art === 'full'));
  assert.deepEqual(log.filter(p => p.action !== 'none').map(p => p.action),['raise_hand','wave']);
  assert.deepEqual(log.map(p => p.motion).filter((m,i,a) => m !== a[i-1]),
    ['home','reach','store','home','reach','miss','home']);
  await finish();
  console.log('PASS fixed legacy walk=1, roam.html, hands.html, on/off, gestures and in-place collection across views');
  const walking = await open(browser,local('walk.html'),true,1,walkEntry);
  await walking.page.clock.runFor(8100);
  await walking.finish();
  console.log('PASS walk.html starts a bounded trip, turns both ways and returns to centre');
}

async function verifyFile(browser) {
  const { page, finish } = await open(browser, entry, true);
  assert.equal((await data(page)).art, 'full');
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
  const literal = '<b>实验</b> & <img> 你好。';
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
  await page.clock.runFor(550);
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
  await pickup('stored', 160, 'stored/false/false/true');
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
  const close = await open(browser, entry + '?view=close&bg=transparent');
  assert.equal((await data(close.page)).art, 'close');
  await composition(close.page, true);
  await close.finish();
  console.log('PASS offline file entries, Canvas 2D, transparent close-up, states, plain text and pickup');
}

// Match WallpaperScaler.cs using a screenshot of this tab only. The detached
// decoder stays in memory, and a file-backed source canvas can remain tainted.
async function composition(page, transparent = false, bust = false) {
  const png = await page.screenshot({ omitBackground: true });
  const result = await page.evaluate(async ({ bytes, transparent, bust }) => {
    const img = new Image();
    img.src = 'data:image/png;base64,' + bytes;
    await img.decode();
    const canvas = document.createElement('canvas');
    const w = canvas.width = img.naturalWidth, h = canvas.height = img.naturalHeight;
    const ctx = canvas.getContext('2d');
    ctx.drawImage(img, 0, 0);
    const px = ctx.getImageData(0, 0, w, h).data;
    let clear = 0, solid = 0, top = h, bottom = -1, left = w, right = -1;
    const rows = [];
    for (let y = 0; y < h; y++) {
      let first = w, last = -1, lo = w, hi = -1;
      for (let x = 0, i = y * w * 4; x < w; x++, i += 4) {
        if (px[i + 3] === 0) clear++;
        if (px[i + 3] === 255) solid++;
        if (transparent) continue;
        const delta = Math.max(Math.abs(px[i] - 60), Math.abs(px[i + 1] - 85), Math.abs(px[i + 2] - 105));
        if (delta <= 3) continue;
        lo = Math.min(lo, x); hi = x;
        if (delta < 24) continue;
        first = Math.min(first, x); last = x;
      }
      if (last >= 0) {
        top = Math.min(top, y); bottom = y;
        left = Math.min(left, first); right = Math.max(right, last);
      }
      rows.push({ first, last, lo, hi });
    }
    const report = { w, h, clear: clear / (w * h), solid: solid / (w * h) };
    if (transparent) return report;
    const height = bottom - top + 1, width = right - left + 1;
    const band = rows.slice(top + Math.floor(height * .04), top + Math.floor(height * .14));
    const centers = band.filter(r => r.last - r.first + 1 >= height * .035)
      .map(r => (r.first + r.last + 1) / 2).sort((a, b) => a - b);
    const head = (centers[(centers.length - 1) >> 1] + centers[centers.length >> 1]) / 2;
    const pad = Math.max(3, Math.floor(height / 40));
    const surround = rows.every(({ lo, hi }, y) => {
      const expand = y > bottom - Math.floor(height / 10) ? Math.max(pad, Math.floor(width / 2)) : pad;
      return hi < 0 || (y >= top - pad && y <= bottom + Math.max(pad, Math.floor(height / 16)) &&
        lo >= left - expand && hi <= right + expand);
    });
    return { ...report, height, width, surround, headOffset: head - w / 2,
      headVisible: centers.length > 0 && centers.length * 2 >= band.length,
      margin: Math.min(left, top, w - right - 1, bust ? top : h - bottom - 1) };
  }, { bytes: png.toString('base64'), transparent, bust });
  const { w, h, height, width } = result;
  const note = JSON.stringify(result);
  if (transparent) {
    assert.ok(result.clear > .1 && result.solid > .02, 'expected transparent margins and actor ' + note);
  } else {
    assert.equal(result.solid, 1, 'wallpaper should be opaque ' + note);
    assert.ok(height >= Math.max(24, h * .7) && width >= height * .06, 'full figure ' + note);
    assert.ok(result.margin >= Math.max(1, Math.floor(Math.min(w, h) / 200)), 'clipped figure ' + note);
    assert.ok(result.surround && result.headVisible, 'solid #3c5569 surround and head ' + note);
    assert.ok(Math.abs(result.headOffset) <= Math.max(2, Math.min(w * .025, height * .035)), 'centering ' + note);
  }
}

const send = (page, message) => page.evaluate(data => {
  window.chrome.webview.dispatchEvent(new MessageEvent('message', { data }));
}, message);
const rate = (page, fps) => send(page, { type: 'rate', fps });
const running = (page, start) => page.waitForFunction(n => Number(document.body.dataset.frames) >= n + 2,
  start, { polling: 40, timeout: 8000 });

async function geometry(page, w, h, dpr = 1) {
  await page.setViewportSize({ width: Math.round(w / dpr), height: Math.round(h / dpr) });
  await send(page, { type: 'viewport', w, h });
  await running(page, await frames(page));
  const result = await page.evaluate(() => {
    const f = document.querySelector('#field'), a = document.querySelector('#actor');
    const b = f.getBoundingClientRect();
    return { viewport: document.body.dataset.viewport, field: [f.width, f.height], dpr: devicePixelRatio,
      actor: [a.width, a.height], box: [b.left, b.top, b.width - innerWidth, b.height - innerHeight] };
  });
  assert.equal(result.viewport, w + 'x' + h);
  assert.deepEqual(result.field, [w, h]);
  assert.equal(result.dpr, dpr);
  assert.ok(result.actor.every(x => x > 0) && result.box.every(x => Math.abs(x) <= 1), JSON.stringify(result));
}

async function motionChecks(page) {
  const motion = mode => send(page, { type: 'motion', mode });
  const wait = async (phase, art = 'full', expected = {}) => {
    try {
      await page.waitForFunction(({ phase, art, expected }) => {
        const d = document.body.dataset;
        return d.motion === phase && d.art === art && d.walk === 'false' &&
          d.facing === 'front' && d.direction === '0' &&
          +d.centerX === Math.round(document.getElementById('field').width / 2) &&
          document.getElementById('tile').hidden &&
          Object.entries(expected).every(([key,value]) => d[key] === String(value));
      }, { phase, art, expected }, { polling:25, timeout:5500 });
    } catch (error) {
      throw Error('Expected '+JSON.stringify({ phase, art, expected })+
        ', got '+JSON.stringify(await data(page))+': '+error.message);
    }
  };
  const home = () => wait('home','full',{ pickup:'clear', itemVisible:false, settled:true });
  await home();
  await motion('folded');
  await wait('home','folded');
  for (const mode of ['on','off']) {
    await motion(mode);
    await running(page,await frames(page));
    await wait('home','folded');
  }
  await motion('full');
  await home();
  await page.evaluate(() => { window.movingEvents.length = 0; window.poseLog = window.poseLog.slice(-1); });
  await motion('collect');
  await wait('reach','full',{ pickup:'reach', itemVisible:true, grasp:true });
  await wait('store','full',{ pickup:'store', itemVisible:false });
  await home();
  await motion('miss');
  await wait('reach','full',{ pickup:'reach', itemVisible:true });
  await wait('miss','full',{ pickup:'return', itemVisible:true });
  await home();
  assert.deepEqual(await page.evaluate(() => window.poseLog.map(p => p.motion)),
    ['home','reach','store','home','reach','miss','home']);
  // amadeus:moving controls frame cadence during hand animation only.
  assert.deepEqual(await page.evaluate(() => window.movingEvents),[true,false,true,false]);

  await motion('collect');
  await wait('reach','full',{ itemVisible:true, settled:false });
  await motion('reset');
  await home();
  await motion('collect');
  await wait('reach','full',{ itemVisible:true, settled:false });
  await rate(page,0);
  const paused = await frames(page);
  await page.waitForTimeout(500);
  assert.equal(await frames(page),paused,'renderer kept drawing while paused');
  await rate(page,12);
  await running(page,paused);
  await home();
}

async function verifyBridge(browser) {
  const { page, finish } = await open(browser, wallpaper + '&preview=1');
  const tell = (state, action = 'none', text = '') =>
    send(page, { type: 'state', detail: { state, action, text } });
  await rate(page, 12);
  await geometry(page, 960, 540);
  // A host pixel message must win over rounded CSS dimensions.
  await send(page, { type: 'viewport', w: 1919, h: 1079 });
  await running(page, await frames(page));
  assert.deepEqual(await page.locator('#field').evaluate(f => [f.width, f.height]), [1919, 1079]);
  await send(page, { type: 'viewport', w: -1, h: 0 });
  await running(page, await frames(page));
  assert.equal((await data(page)).viewport, '1919x1079');
  await geometry(page, 960, 540);
  assert.equal((await data(page)).art, 'full');
  await composition(page);
  // Only the isolated, headless page receives these clicks. No OS cursor is involved.
  await page.mouse.click(96, 189);
  await page.mouse.click(480, 189, { button: 'right' });
  await page.evaluate(() => dispatchEvent(new MouseEvent('click', { clientX: 480, clientY: 189 })));
  assert.deepEqual(await page.evaluate(() => window.outbox), []);
  await page.mouse.click(480, 189);
  assert.deepEqual(await page.evaluate(() => window.outbox), ['summon']);

  await geometry(page, 3840, 2160);
  await composition(page, false, true);
  for (const mode of ['front', 'folded', 'close', 'front']) {
    await send(page, { type: 'motion', mode });
    await page.waitForFunction(art => document.body.dataset.art === art, mode,
      { polling: 35, timeout: 3000 });
    if (mode === 'folded' || mode === 'front') await composition(page, false, true);
  }
  await send(page, { type: 'motion', mode: 'unknown' });
  await running(page, await frames(page));
  assert.equal((await data(page)).motion, 'home');

  // The C# frame-rate check counts bridge callbacks, whereas benchmark.cjs
  // measures completed actor draws via data-frames.
  const count = () => page.evaluate(() => new Promise(resolve => {
    let n = 0;
    const start = performance.now();
    function tick() {
      const elapsed = performance.now() - start;
      n++;
      if (elapsed >= 1250) resolve(n * 1000 / elapsed);
      else requestAnimationFrame(tick);
    }
    requestAnimationFrame(tick);
  }));
  const idle = await count();
  await rate(page, 30);
  await tell('listening');
  await tell('thinking');
  await tell('speaking', 'wave', '宿主字幕');
  await page.waitForTimeout(460);
  const caption = page.locator('#caption');
  assert.equal((await data(page)).action, 'wave');
  assert.equal(await caption.textContent(), '宿主字幕');
  assert.ok(await caption.evaluate(el => !el.hidden && Number(getComputedStyle(el).opacity) > .95));
  const active = await count();
  assert.ok(idle > 0 && idle < 17 && active > idle && active < 33, JSON.stringify({ idle, active }));
  await send(page, {type:'mouth',active:true,open:.735});
  await running(page,await frames(page));
  assert.equal((await data(page)).audioOpening,'0.735');
  await send(page, {type:'mouth',active:true,open:1.1});
  await running(page,await frames(page));
  assert.equal((await data(page)).audioOpening,'0.735');
  await send(page, {type:'mouth',active:false,open:0});
  await running(page,await frames(page));
  assert.equal((await data(page)).audioOpening,undefined);
  assert.ok(await caption.isHidden());
  console.log('PASS host mouth envelope and rejection of out-of-range opening');
  await tell('idle');
  await rate(page, 12);
  await page.waitForTimeout(650);
  assert.ok(await caption.evaluate(el => el.hidden && !el.textContent));
  assert.equal((await data(page)).action, 'none');

  await send(page, { type: 'motion', mode: 'full' });
  await running(page, await frames(page));
  assert.equal((await data(page)).art, 'full');
  await composition(page);
  await motionChecks(page);
  await geometry(page, 1793, 1011);
  await geometry(page, 1080, 1920);
  await composition(page);
  assert.deepEqual(await page.evaluate(() => window.outbox), ['summon']);
  await finish();

  // Ordinary debug windows own their subtitle. The virtual host does not accept
  // summon from this page, and the avatar must not send one.
  const debug = await open(browser, host + 'portrait.html?view=front&captions=0');
  await rate(debug.page, 15);
  await send(debug.page, { type: 'state', detail: { state: 'speaking', action: 'nod', text: '原生字幕' } });
  await running(debug.page, await frames(debug.page));
  assert.equal((await data(debug.page)).state, 'speaking');
  assert.ok(await debug.page.locator('#caption').isHidden());
  await debug.page.mouse.click(480, 189);
  assert.deepEqual(await debug.page.evaluate(() => window.outbox), []);
  await send(debug.page, { type: 'pickup', phase: 'preview', shortcut: true });
  await running(debug.page, await frames(debug.page));
  assert.equal((await data(debug.page)).pickup, 'preview');
  await send(debug.page, { type: 'pickup', phase: 'clear', shortcut: false });
  await running(debug.page, await frames(debug.page));
  assert.equal((await data(debug.page)).pickup, 'clear');
  await debug.finish();
  for (const dpr of [1.5, 2]) {
    const scaled = await open(browser, wallpaper, false, dpr);
    await geometry(scaled.page, 3840, 2160, dpr);
    await scaled.finish();
  }
  console.log('PASS simulated WebView, host CSP, actual bridge, captions, trusted summon, ' +
    'stationary collection, failure, cancellation, pause/resume, 4K, odd and portrait dimensions, DPR', { idle, active });
}

run(async browser => {
  assert.ok(existsSync(join(root, 'bundle.js')), 'Run the 2D build first');
  await verifyFile(browser);
  await legacyEntries(browser);
  await verifyBridge(browser);
}).catch(error => {
  console.error(error);
  process.exitCode = 1;
});


