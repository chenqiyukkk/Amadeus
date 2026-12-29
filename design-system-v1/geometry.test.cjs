// node --test design-system-v1/geometry.test.cjs
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const { plan } = require('./geometry.js');
const sizes = {
  folded:[320,58,260,58], chat:[386,438,302,302],
  settings:[634,480,318,315], guide:[386,330,300,270]
};
const rect = (x,y,width,height) => ({ x,y,width,height });
const move = (a,x,y) => rect(a.x+x,a.y+y,a.width,a.height);
const clear = (a,b,d=0) => a.x+a.width+d <= b.x || b.x+b.width+d <= a.x ||
  a.y+a.height+d <= b.y || b.y+b.height+d <= a.y;
const contains = (a,b,d=0) => a.x+d <= b.x && a.y+d <= b.y &&
  b.x+b.width+d <= a.x+a.width && b.y+b.height+d <= a.y+a.height;

function scene(width=1920,height=1080,scale=1,mode='chat',center=.5) {
  const h=(height-112*scale)*.8, w=h*.445;
  return { work:rect(0,0,width,height), actor:rect(width*center-w/2,height*.44-h/2,w,h),
    blocked:[], scale, mode };
}
function check(input) {
  const result = plan(input);
  const { panel, dock, side } = result;
  const { work, actor, blocked, scale, mode } = input;
  const px = v => Math.ceil(v*scale);
  for (const box of [panel,dock]) if (box) assert.ok(Object.values(box).every(Number.isInteger));
  if (dock) {
    assert.equal(dock.width, px(342));
    assert.equal(dock.height, px(76));
    assert.equal(dock.y+dock.height, Math.floor(work.y+work.height)-px(16));
    const hover = rect(dock.x-px(22),dock.y-px(80),dock.width+2*px(22),dock.height+px(80));
    assert.ok(contains(work,hover));
    assert.ok(clear(dock,actor,px(6)));
    for (const b of blocked) assert.ok(clear(hover,b));
    if (panel) assert.ok(clear(hover,panel,px(12)));
  }
  if (panel) {
    assert.ok(contains(work,panel,px(12)));
    for (const b of blocked) assert.ok(clear(panel,b,px(12)));
    assert.ok(side === 'left' || side === 'right');
    assert.ok(side === 'right' ? panel.x >= actor.x+actor.width+px(12) :
      panel.x+panel.width+px(12) <= actor.x);
    const [w,h,minW,minH] = sizes[mode].map(px);
    assert.ok(panel.width >= minW && panel.width <= w && panel.height >= minH && panel.height <= h);
  } else assert.equal(side,null);
  return result;
}

test('ordinary script and CommonJS give the same screen coordinates', () => {
  const context = vm.createContext({});
  vm.runInContext(fs.readFileSync(require.resolve('./geometry.js'),'utf8'),context);
  const input = scene();
  assert.deepEqual(structuredClone(context.AmadeusGeometry.plan(input)),plan(input));
  assert.deepEqual(plan(input),{dock:rect(789,988,342,76),panel:rect(1175,267,386,438),side:'right'});
  assert.equal(check({...input,side:'left'}).side,'left');
});

test('75, 100, 125, 150, 200% on three displays, including a left-side icon rail', () => {
  for (const [w,h] of [[1920,1080],[3200,2000],[3840,2160]]) {
    for (const s of [.75,1,1.25,1.5,2]) for (const mode of Object.keys(sizes)) {
      const input=scene(w,h,s,mode);
      input.blocked=[rect(0,0,94*s,h)];
      const {dock,panel,side}=check(input);
      assert.ok(panel && dock);
      assert.equal(side,'right');
      assert.ok(Math.abs(dock.x+dock.width/2-w/2)<=.5);
      if (w/s>=1920) assert.equal(panel.width,Math.ceil(sizes[mode][0]*s));
    }
  }
});

test('200% plus a taskbar leaves an active conversation reachable', () => {
  const input=scene(1920,984,2);
  const {dock,panel}=check(input);
  assert.ok(panel && dock);
  assert.ok(dock.x+dock.width/2 < 960);
  // When only one panel slot exists the active panel takes precedence over the Dock.
  const tight={...scene(700,400),actor:rect(90,10,220,260)};
  assert.ok(check(tight).panel);
  assert.equal(plan(tight).dock,null);
});

test('negative monitor origins, off-monitor items, suspension and exact restoration', () => {
  const input=scene(3200,2000,2,'settings');
  input.blocked=[rect(2860,0,140,1600),rect(1000,1770,210,160)];
  const first=check(input);
  const shift = box => move(box,-3417,-1239);
  const moved={...input,actor:shift(input.actor),work:shift(input.work),
    blocked:[...input.blocked.map(shift),rect(0,0,3840,2160)]};
  assert.deepEqual(check(moved),{...first,panel:shift(first.panel),dock:shift(first.dock)});
  assert.equal(plan({...input,visible:false}).dock,null);
  assert.deepEqual(check(input),first);
});

test('safety when icons are unknown, invalid, stale, or occupy all space', () => {
  const input=scene();
  const empty={dock:null,panel:null,side:null};
  for (const bad of [null,{}, {visible:false}, {visible:'yes'}, {mode:'hidden'}, {mode:'__proto__'},
    {work:null}, {actor:rect(-500,0,20,400)}, {scale:NaN}, {scale:0}, {scale:'1'},
    {blocked:undefined}, {blocked:null}, {blocked:[null]}, {blocked:new Array(2)},
    {blocked:[rect(400,400,0,10)]}, {blocked:[rect(NaN,0,1,1)]}, {blocked:[input.work]}]) {
    assert.deepEqual(plan(bad && Object.keys(bad).length ? {...input,...bad} : bad),empty);
  }
  const dense=scene();
  for (let x=0;x<1920;x+=56) for (let y=0;y<1080;y+=62) dense.blocked.push(rect(x,y,46,44));
  assert.deepEqual(check(dense),empty);
  assert.deepEqual(check({...input,work:rect(0,0,240,250),actor:rect(80,5,80,190)}),empty);
});

test('exact gaps, preferred side, alternate side, edge character, floating tooltip protection', () => {
  const input=scene();
  input.blocked=[rect(1440,0,480,1080)]; // Narrow right zone, full left zone.
  assert.equal(check(input).side,'left');
  assert.equal(check(scene(1920,1080,1,'chat',.96)).side,'left');
  const slot={...input,blocked:[rect(0,0,800,1080),rect(1100,0,820,143),
    rect(1100,469,820,611),rect(1100,143,91,326),rect(1517,143,403,326)]};
  assert.deepEqual(check(slot).panel,rect(1203,155,302,302));
  slot.blocked[4].x--;
  assert.equal(check(slot).panel,null);
  const hovered=check({...input,blocked:[rect(948,938,24,22)]});
  assert.ok(hovered.dock && hovered.dock.x < 789);
  // An obstruction at the bottom need not suppress an unobstructed panel.
  const bar=check({...input,blocked:[rect(0,976,1920,104)]});
  assert.ok(bar.panel && !bar.dock);
});

test('1,000 deterministic irregular layouts, no collision or input mutation', () => {
  let seed=63431;
  const next = n => (seed=Math.imul(seed,1664525)+1013904223>>>0)%n;
  for (let i=0;i<1000;i++) {
    const w=850+next(3100),h=560+next(1710),s=[.75,1,1.25,1.5,2][next(5)];
    const input=scene(w,h,s,Object.keys(sizes)[next(4)],.05+next(91)/100);
    const x=next(4800)-3200, y=next(3000)-2000;
    input.work=move(input.work,x+.25,y+.5);
    input.actor=move(input.actor,x,y);
    for (let j=next(70);j>0;j--)
      input.blocked.push(rect(x+next(w)-20.5,y+next(h)-50.75,1+next(215),1+next(140)));
    const copy=structuredClone(input);
    assert.deepEqual(check(input),plan({...input,blocked:input.blocked.slice().reverse()}));
    assert.deepEqual(input,copy);
  }
});
