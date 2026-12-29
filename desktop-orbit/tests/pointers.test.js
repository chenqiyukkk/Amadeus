'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const pointers = require('../pointers.js');

function artwork(cursor) {
  const prefix = 'data:image/svg+xml,';
  assert.ok(cursor.uri.startsWith(prefix));
  const svg = decodeURIComponent(cursor.uri.slice(prefix.length));
  assert.equal(cursor.uri, prefix + encodeURIComponent(svg));
  return svg;
}

for (const [name, fallback] of [['normal', 'auto'], ['hover', 'pointer']]) {
  test(name + ' uses a self-contained static SVG and an explicit tip', () => {
    const cursor = pointers[name];
    const { uri, x, y, size, css } = cursor;
    assert.ok(Number.isInteger(size) && size >= 32 && size <= 36);
    assert.ok([x, y].every(n => Number.isInteger(n) && n >= 0 && n < size));
    assert.equal(css, `url("${uri}") ${x} ${y}, ${fallback}`);
    const svg = artwork(cursor);
    assert.ok(svg.includes(`width="${size}" height="${size}" viewBox="0 0 ${size} ${size}"`));
    assert.ok(svg.includes(`d="M${x} ${y} `));
    assert.ok(svg.endsWith('</svg>'));
    assert.doesNotMatch(svg, /<(?:script|style|image|text|foreignObject|animate|rect)|href=|\son\w+=|url\((?!#)/i);
    for (const [, id] of svg.matchAll(/url\(#(\w+)\)/g)) assert.ok(svg.includes(`id="${id}"`));
  });
}

test('hover changes the glaze and adds sparkles without moving the tip', () => {
  const { normal, hover } = pointers;
  assert.deepEqual([normal.size, normal.x, normal.y], [hover.size, hover.x, hover.y]);
  const a = artwork(normal), b = artwork(hover);
  assert.notEqual(a.split('</defs>')[0], b.split('</defs>')[0]);
  assert.ok(b.split('</defs>')[1].startsWith(a.split('</defs>')[1].replace('</svg>', '')));
  assert.ok(b.split('<path').length > a.split('<path').length);
});

test('browser and CommonJS publish the same pair without touching the DOM', () => {
  const window = {};
  vm.runInNewContext(fs.readFileSync(require.resolve('../pointers.js'), 'utf8'), { window });
  assert.deepEqual(Object.keys(window), ['OrbitPointers']);
  assert.deepEqual(JSON.parse(JSON.stringify(window.OrbitPointers)), pointers);
});
