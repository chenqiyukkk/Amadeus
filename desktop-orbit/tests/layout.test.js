'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const { plan, neighbor } = require('../layout.js');

const hd = { width: 1920, height: 1080, insets: { bottom: 48 }, count: 80 };
const px = 1e-6;
const near = (a, b) => assert.ok(Math.abs(a - b) < px, a + ' != ' + b);
const rect = s => ({ x: s.x - s.w / 2, y: s.y - s.h / 2, w: s.w, h: s.h });
function clear(a, b) {
  return a.x + a.w <= b.x + px || b.x + b.w <= a.x + px ||
    a.y + a.h <= b.y + px || b.y + b.h <= a.y + px;
}

function check(config) {
  const { width, height, count, insets = {}, scale = 1, avoid } = config;
  const x0 = insets.left || 0, x1 = width - (insets.right || 0);
  const y0 = insets.top || 0, y1 = height - (insets.bottom || 0);
  const half = Math.min(180 * scale, (x1 - x0) * .3);
  const pager = { x: (x0 + x1) / 2 - half, y: y1 - 84 * scale, w: half * 2, h: 84 * scale };
  const result = plan(config);
  const { slots, page, pages, capacity, iconSize } = result;
  assert.ok(Number.isInteger(page) && page >= 0 && page < pages);
  assert.ok(Number.isInteger(capacity) && capacity >= 0 && capacity <= 18);
  assert.equal(slots.length, Math.min(capacity, count - page * capacity));
  slots.forEach((s, i) => {
    assert.equal(s.index, i + page * capacity);
    assert.ok(['left', 'right', 'top', 'bottom'].includes(s.side));
    const box = rect(s);
    assert.ok(box.w >= iconSize && box.h >= iconSize + 43 * scale);
    assert.ok(box.x >= x0 - px && box.x + box.w <= x1 + px);
    assert.ok(box.y >= y0 - px && box.y + box.h <= y1 + px);
    if (avoid) assert.ok(clear(box, avoid));
    assert.ok(clear(box, pager));
    for (let j = 0; j < i; j++) assert.ok(clear(box, rect(slots[j])));
  });
  return result;
}

test('browser entry is deterministic and needs no DOM, pixel ratio or screen data', () => {
  const window = { devicePixelRatio: 2 };
  vm.runInNewContext(fs.readFileSync(require.resolve('../layout.js'), 'utf8'), { window });
  assert.equal(JSON.stringify(window.OrbitLayout.plan(hd)), JSON.stringify(plan(hd)));
  assert.equal(window.OrbitLayout.neighbor(plan(hd).slots, 0, 'ArrowRight'), 1);
});

test('HD arcs mirror, bow away from the portrait and leave room for two-line captions', () => {
  const { slots, iconSize, capacity } = check(hd);
  assert.ok(capacity >= 12 && capacity <= 18);
  assert.ok(iconSize >= 52 && iconSize <= 62);
  const left = slots.filter(s => s.side === 'left');
  for (let i = 0; i < slots.length; i += 2) {
    const a = slots[i], b = slots[i + 1];
    assert.equal(a.side, 'left');
    assert.equal(b.side, 'right');
    near(a.x + b.x, hd.width);
    near(a.y, b.y);
    assert.ok(a.w >= 112 && a.h >= 96 && a.x + a.w / 2 <= .34 * hd.width);
  }
  near(left[0].x, left.at(-1).x);
  assert.ok(left[0].x - left[Math.floor(left.length / 2)].x > 100);
  assert.ok(left.every((s, i) => i === 0 || s.y > left[i - 1].y));
});

test('zero, one, odd and last-page groups rebalance without phantom targets', () => {
  for (const mode of ['arcs', 'ring']) {
    for (const count of [0, 1, 2, 3, 5, 9, 18, 19, 61, 105]) {
      const cfg = { ...hd, mode, count };
      const first = check({ ...cfg, page: -2 });
      const last = check({ ...cfg, page: 9999 });
      assert.equal(first.page, 0);
      assert.equal(last.page, last.pages - 1);
      assert.equal(first.capacity, last.capacity);
      const indices = [];
      for (let page = 0; page < first.pages; page++)
        indices.push(...check({ ...cfg, page }).slots.map(s => s.index));
      assert.deepEqual(indices, Array.from({ length: count }, (_, i) => i));
    }
  }
  const [only] = plan({ ...hd, count: 1 }).slots;
  assert.ok(only.y > hd.height * .34 && only.y < hd.height * .5);
});

test('full ring wraps the compact portrait, full-height exclusion falls back to arcs', () => {
  const mode = 'ring';
  for (const [width, height] of [[1920, 1080], [1280, 720], [1080, 1920]]) {
    const cfg = { ...hd, mode, width, height };
    const { slots } = check(cfg);
    assert.deepEqual(new Set(slots.map(s => s.side)), new Set(['top', 'bottom', 'left', 'right']));
    const avoid = { x: width * .34, y: 0, w: width * .32, h: height };
    assert.deepEqual(check({ ...cfg, avoid }), plan({ ...cfg, avoid, mode: 'arcs' }));
  }
  const avoid = { x: 700, y: 300, w: 500, h: 350 };
  const items = check({ ...hd, count: 9, mode, avoid }).slots;
  near(items.at(-1).x, avoid.x + avoid.w / 2);
  assert.equal(items.at(-1).side, 'top');
});

test('CSS scaling, offset work areas, side taskbars and portrait orientations', () => {
  const screens = [
    [1920, 1080, { left: 78, bottom: 30 }], [2560, 1440, { top: 42 }],
    [3840, 1080, { left: 1920, bottom: 48 }], [3840, 1080, { right: 1920 }],
    [1080, 1920, { right: 64 }], [1024, 768, { bottom: 50 }], [1366, 768, { top: 40 }]
  ];
  for (const [width, height, insets] of screens) {
    for (const scale of [.75, 1, 1.25, 1.5, 2]) {
      const cfg = { width, height, insets, scale, count: 80 };
      assert.ok(check(cfg).capacity >= 2);
      assert.ok(check({ ...cfg, mode: 'ring' }).capacity >= 2);
    }
  }
  assert.ok(check({ width: 360, height: 740, count: 30 }).capacity > 0);
  const larger = plan({ ...hd, scale: 1.5 });
  assert.ok(larger.iconSize > plan(hd).iconSize && larger.capacity < plan(hd).capacity);
});

test('direction keys stay on the current page and use global indices', () => {
  const { slots, capacity: i } = plan({ ...hd, page: 1 });
  assert.equal(neighbor(slots, i, 'ArrowRight'), i + 1);
  assert.equal(neighbor(slots, i + 1, 'ArrowLeft'), i);
  assert.equal(neighbor(slots, i, 'ArrowDown'), i + 2);
  assert.equal(neighbor(slots, i + 2, 'ArrowUp'), i);
  for (const key of ['ArrowUp', 'ArrowLeft', 'Enter']) assert.equal(neighbor(slots, i, key), i);
  assert.equal(neighbor([], 31, 'ArrowLeft'), 31);
  assert.equal(neighbor(slots, 0, 'ArrowRight'), 0);
  for (const mode of ['ring', 'arcs']) {
    const group = plan({ ...hd, count: 11, mode }).slots;
    for (const from of group) {
      for (const [key, axis, sign] of [['ArrowDown', 'y', 1], ['ArrowUp', 'y', -1],
        ['ArrowRight', 'x', 1], ['ArrowLeft', 'x', -1]]) {
        const to = group.find(s => s.index === neighbor(group, from.index, key));
        assert.ok(to === from || (to[axis] - from[axis]) * sign > 0);
      }
    }
  }
});

test('arrow navigation reaches every visible icon from every starting point', () => {
  for (const [width, height] of [[1920, 1080], [1080, 1920], [3840, 1080]]) {
    for (const mode of ['ring', 'arcs']) {
      for (let count = 1; count <= 18; count++) {
        const { slots } = plan({ ...hd, width, height, mode, count });
        const edges = slots.map(s => ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight']
          .map(key => neighbor(slots, s.index, key)));
        for (const s of slots) {
          const reached = new Set([s.index]);
          for (const index of reached) for (const next of edges[index]) reached.add(next);
          assert.equal(reached.size, slots.length);
        }
      }
    }
  }
});

test('unusable area returns an empty layout; no infinite coordinates or excessive pages', () => {
  for (const config of [{ width: 0 }, { width: Infinity }, { height: 20 }, { insets: { top: 1200 } },
    { avoid: { x: 0, y: 0, w: 1920, h: 1080 } }, { avoid: { x: NaN } }]) {
    const result = plan({ ...hd, ...config });
    assert.deepEqual(result.slots, []);
    assert.equal(result.capacity, 0);
    assert.equal(result.page, 0);
    assert.equal(result.pages, 1);
  }
});

test('2,000 reproducible off-centre, clipped, fractional or asymmetric cases', () => {
  let seed = 35;
  function random() {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    return seed / 4294967296;
  }
  for (let i = 0; i < 2000; i++) {
    const width = 180 + random() * 3400, height = 120 + random() * 2000;
    const avoid = { x: width * (random() * 1.4 - .2), y: height * (random() * .7 - .1),
      w: width * random() * .72, h: height * random() };
    const insets = { top: 60 * random(), bottom: 100 * random(), left: 80 * random(), right: 80 * random() };
    const cfg = { width, height, insets, avoid, count: i % 37, page: i % 5, mode: i % 2 ? 'ring' : 'arcs',
      scale: .75 + 1.5 * random() };
    try { check(cfg); }
    catch (error) { error.message += '\n' + JSON.stringify(cfg); throw error; }
  }
});
