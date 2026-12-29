'use strict';
// Replay the actual WebView bridge under a deterministic refresh clock.
// Input is a reviewed script passed by the test runner, with no WebView or DOM.
const assert = require('node:assert/strict');
const vm = require('node:vm');
const script = require('node:fs').readFileSync(0,'utf8');
for (const hz of [60,90,120,144,165,240]) {
  let t=0, id=0, frames=0, deliver;
  const timers = new Map(), raf = new Map();
  const world = {
    location:{origin:'https://amadeus.invalid'},document:{body:{dataset:{}}},
    chrome:{webview:{addEventListener(name,f){if(name==='message') deliver=f;}}},
    addEventListener(){}, dispatchEvent(){},CustomEvent:class {},
    performance:{now:()=>t},reportError:e=>{throw e;},
    requestAnimationFrame(f){raf.set(++id,f);return id;},
    cancelAnimationFrame(n){raf.delete(n);},
    setTimeout(f,d){timers.set(++id,[f,t+d]);return id;},
    clearTimeout(n){timers.delete(n);}
  };
  world.window=world.top=world;
  vm.runInNewContext(script,world,{timeout:1000});
  function rate(fps){deliver({data:{type:'rate',fps}});}
  function animation(){frames++;world.requestAnimationFrame(animation);}
  function step(){
    t+=1000/hz;
    for(const [n,[f,due]] of [...timers]) if(due<=t){timers.delete(n);f();}
    for(const [n,f] of [...raf]){raf.delete(n);f(t);}
  }
  world.requestAnimationFrame(animation);
  for(let i=0;i<100;i++){
    rate(i%2 ? 12 : 30);
    const before=frames;
    step();
    assert.equal(frames,before+1,'resume must deliver on next simulated display tick');
    if(i%3===0)step();
    rate(0);
    const held=frames;
    for(let j=0;j<(i%23)+1;j++)step();
    assert.equal(frames,held);
    assert.equal(raf.size+timers.size,0);
  }
  rate(12);
  const before=frames;
  for(let i=0;i<hz*10;i++)step();
  assert.ok(Math.abs(frames-before-120)<=2,'idle cadence');
}
console.log('PASS bridge: 600 synthetic resumes at 60-240 Hz, no held callback, idle cadence. No compositor measurement.');
