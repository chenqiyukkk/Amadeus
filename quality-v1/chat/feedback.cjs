// Receives only pinned bridge + bundle fragments and synthetic signal labels.
const assert = require("node:assert/strict");
const vm = require("node:vm");
const { bridge, math, attention, trace } = JSON.parse(require("node:fs").readFileSync(0, "utf8"));
const listeners = {};
let message, nowMs = 10000;
const data = { state: "idle", action: "none", pickup: "clear", motion: "home" };
const env = {
  chrome: { webview: { addEventListener(name, fn) { if (name === "message") message = fn; } } },
  location: { origin: "https://amadeus.invalid", pathname: "/wallpaper.html" },
  document: { body: { dataset: data }, hidden: false, getElementById() { return null; } },
  performance: { now: () => nowMs },
  addEventListener(name, fn) { (listeners[name] ??= []).push(fn); },
  dispatchEvent(event) { for (const fn of listeners[event.type] || []) fn(event); },
  CustomEvent: class { constructor(type, { detail }) { this.type = type; this.detail = detail; } },
  requestAnimationFrame() { throw new Error("unexpected real frame request"); },
  cancelAnimationFrame() {}
};
env.window = env.top = env;
const context = vm.createContext(env, { codeGeneration: { strings: false, wasm: false } });
const run = code => vm.runInContext(code, context, { timeout: 1000 });
run(bridge);
const cue = run(math + "\n" + attention + "\nmakeAttention(document.body.dataset, {matches:false})");
const view = { w:1600, h:952, height:4318, anchor:509, cx:800, top:60, s:.19 };
function frame(dt) {
  nowMs += dt;
  const p = { art:"full", gazeX:0, gazeY:0, dx:0, dy:0, x:0, drop:0, roll:0, sway:0,
              smile:0, hair:0, listen:0, blink:0, breath:0, feet:[{x:0,up:0},{x:0,up:0}] };
  cue.focus(p, nowMs / 1000, dt / 1000, view);
  cue.publish(p, view);
  assert.ok(Number.isFinite(p.gazeX) && Number.isFinite(p.roll) && Number.isFinite(p.smile));
  return p;
}
function send(type, extra={}) { message({ data:{type,...extra} }); }
function signal(key) {
  assert.ok(["icon", "actor", "leave", "actor-leave", "actor-via-shelf"].includes(key));
  if (key === "leave") send("shelf-leave");
  else if (key === "actor") send("actor-hover", {x:812/1600, y:300/952});
  else if (key === "actor-leave") send("actor-leave");
  else send("shelf-hover", key === "icon" ? {x:150/1600, y:160/952} : {x:812/1600, y:300/952});
}
signal("icon");
frame(100); assert.equal(data.hover, "false");
assert.ok(frame(50).gazeX < 0);
assert.equal(data.hover, "true");
for (let i=0; i<7; i++) frame(50);
assert.ok(frame(50).ack > .1);
signal("leave"); frame(50); assert.equal(data.hover, "false");
signal("actor-via-shelf"); frame(160); assert.equal(data.hover, "true");
send("rate", {fps:0}); signal("actor"); frame(160); assert.equal(data.hover, "false");
send("rate", {fps:12}); frame(160); assert.equal(data.hover, "false");
if (typeof env.amadeusAvatar.tap === "function") {
  assert.equal(env.amadeusAvatar.tap(), true);
  assert.equal(env.amadeusAvatar.tap(), false);
  assert.ok(frame(160).listen > 0);
  for(let i=0; i<10; i++) frame(110);
}
if (bridge.includes('"actor-tap"')) {
  const before = Number(data.taps);
  send("actor-tap");
  send("actor-tap");
  assert.equal(Number(data.taps), before + 1);
  const startle=frame(160);
  assert.equal(data.reaction, "tap");
  assert.ok(startle.listen > .5 && startle.blink > 0);
  const nod=frame(220);
  // The alternating tilt peaks at 0.49, the first nod at 0.84.
  assert.ok(nod.smile > .4 && nod.smile > startle.smile && nod.dy > startle.dy);
  frame(469);
  send("actor-tap");
  assert.equal(Number(data.taps), before + 1);
  frame(2);
  send("actor-tap");
  assert.equal(Number(data.taps), before + 2);
  send("rate", {fps:0});
  frame(1000);
  send("actor-tap");
  assert.equal(Number(data.taps), before + 2);
  assert.equal(data.reaction, "none");
  send("rate", {fps:12});
  send("ring-hover", {x:.2, y:.4});
  frame(200);
  assert.equal(data.hover, "true");
  send("actor-hover", {x:.5, y:.3});
  send("ring-leave");
  send("shelf-leave");
  frame(200);
  assert.equal(data.hover, "true");
  send("actor-leave");
  frame(200);
  assert.equal(data.hover, "false");
  // A stale target cannot reappear on resume without a new host sample.
  send("actor-hover", {x:.5, y:.3});
  frame(129);
  assert.equal(data.hover, "false");
  frame(2);
  assert.equal(data.hover, "true");
  assert.equal(data.reaction, "near");
  send("rate", {fps:0});
  send("actor-hover", {x:.5, y:.3});
  send("rate", {fps:12});
  frame(200);
  assert.equal(data.hover, "false");
  send("actor-hover", {x:.5, y:.3});
  frame(200);
  assert.equal(data.hover, "true");
  send("actor-leave");
}
console.log("PASS avatar: dwell, direction, leave, pause, resume, bundleTap=" +
            (typeof env.amadeusAvatar.tap === "function") + " bridgeTap=" + bridge.includes('"actor-tap"') +
            (bridge.includes('"actor-tap"') ? " dwell=129/131ms debounce=849/851ms" : ""));
assert.equal(trace[0], "icon");
signal("icon");
frame(180);
for(const event of trace.slice(1)) signal(event);
for(let i=0; i<6; i++) frame(100);
console.log((data.hover === "true" ? "PASS" : "ISSUE") +
            " icon-to-actor: events=" + trace.join(">") + " hoverAfter600ms=" + data.hover);
