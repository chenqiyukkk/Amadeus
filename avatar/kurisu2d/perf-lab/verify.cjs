'use strict';
const fs = require('node:fs'), path = require('node:path');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
require('./summarize.cjs');
const {builds,groups} = require('./summary.json');
const quality = require('./quality/report.json'), smoke = require('./smoke.json');
const hash = file=>crypto.createHash('sha256').update(fs.readFileSync(path.join(__dirname,file))).digest('hex');
assert(quality.pass&&smoke.pass);
assert.equal(hash('../bundle.js'),builds.baseline);
assert.equal(hash('../../../desktop/bridge.js'),builds.bridge);
assert.equal(hash('../../../desktop/NativeLayout.js'),builds.layout);
for (const file of ['index.html','style.css']) assert.equal(hash('dist/baked/'+file),hash('../'+file));
for (const name of ['external','atlas','compact','adaptive','inline','baked','lean']) {
  const q=quality.variants[name];
  assert.equal(builds[name],hash('dist/'+name+'/bundle.js'),name);
  assert(q.pass&&Object.values(q.interaction).every(Boolean),name);
  assert.equal(Object.keys(q.samples).length,4,name);
  for (const [pose,x] of Object.entries(q.samples)) {
    assert.equal(x.frames,quality.variants.production.samples[pose].frames);
    if(name==='adaptive')continue; // reduced resolution was measured, not recommended
    assert.deepEqual(x.canvas,[887,2160]);
    assert(Math.abs(x.regions.face.sharpnessRatio-1)<.01,name);
    assert(x.regions.actor.mae<.05&&x.regions.face.mae<.02,name);
    if (x.regions.hand) assert(x.regions.hand.mae<.2,name);
    assert.deepEqual(x.deltaPx,{centerX:0,leftFoot:0,rightFoot:0});
  }
}
const manifest=require('./dist/lean/assets.json');
assert.equal(Object.keys(manifest).length,7);
for(const [file,entry] of Object.entries(manifest)){
  assert(/^assets\/(?:front|folded|uniform|mouth|wristAtlas[012])\.png$/.test(file));
  assert.equal(hash('dist/'+file),entry.sha256);
}
for (const n of ['baked','lean','baseline']){
  const row=groups['layout/'+n];
  assert(row.n>=2,n+' needs both layout passes');
  assert(row.requests.every(x=>x===(n==='lean'?10:3)),n);
  assert(row.phases.warm12.n===2*row.n);
  assert(row.phases.warm12.fps>10&&row.phases.warm30.fps>24);
  assert(row.phases.paused.fps===0&&row.phases.resume12.fps>10);
}
for (const n of ['blank','baseline','atlas','external','compact','adaptive','surface','viewport']) {
  assert(groups['screen/'+n].n>=2,n+' needs both screening passes');
}
console.log('Verified current files, hand atlas references, both-arm smoke, quality and counter records.');
