'use strict';
// A trip starts and ends in front view. Check the joint solver independently
// of the browser, frame rate, viewport size or host translation.
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {runInNewContext}=require('node:vm');
const assert=require('node:assert/strict');
const rig=['motion','gait','stroll'].map(id=>readFileSync(join(__dirname,'..',id+'.js'),'utf8'));
const {strollPose,strollDuration,scale}=runInNewContext(rig.join(';\n')+
  ';({strollPose,strollDuration,scale:profileScale})');
let frames=0,contacts=0,maxSlip=0,maxReach=0,maxSpeed=0;
for(const distance of [0,15,87,305,617,860,937,1210,1319,1550,1751,1920,2177,2831.5,4500,7124,12400]){
  const duration=strollDuration(distance);
  assert.equal(strollDuration(-distance),duration);
  assert.equal(duration===0,distance===0);
  const from=-103.25, previous={};
  let x=from;
  const facings=new Set();
  for(let i=0;i<=Math.ceil(duration*120);i++){
    const sec=Math.min(duration,i/120);
    const l=strollPose(from,from-distance,sec),r=strollPose(from,from+distance,sec);
    frames++;
    assert.equal(l.done,sec===duration);
    assert.equal(r.done,l.done);
    assert.equal(r.facing,l.facing);
    if(distance){assert.equal(l.direction,-1);assert.equal(r.direction,1)}
    assert.ok(Math.abs(l.x+r.x-2*from)<1e-6);
    assert.ok(l.x<=x+1e-6 && l.x>=from-distance-1e-6);
    if(l.facing!=='profile')assert.ok(l.x===from || l.x===from-distance);
    facings.add(l.facing);
    assert.ok(l.phase>=0&&l.phase<1&&l.turn>=0&&l.turn<=1);
    assert.ok(l.nearUp<1e-6||l.farUp<1e-6);
    for(const name of ['near','far']){
      const foot=l[name+'X'];
      const contact=l[name+'Up']<1e-6;
      const world=l.x+foot*scale;
      if(contact&&previous[name]!==undefined){
        maxSlip=Math.max(maxSlip,Math.abs(previous[name]-world));contacts++;
      }
      previous[name]=contact?world:undefined;
      maxReach=Math.max(maxReach,Math.abs(foot));
    }
    maxSpeed=Math.max(maxSpeed,120*(x-l.x));
    x=l.x;
  }
  const stopped=strollPose(from,from+distance,duration+.25);
  assert.ok(stopped.done&&stopped.facing==='front'&&stopped.x===from+distance);
  assert.equal(x,from-distance);
  if(distance)assert.deepEqual([...facings],['front','quarter','profile']);
}
assert(maxSlip<1e-6,'support foot slips '+maxSlip);
assert(maxSpeed<2000,'root velocity spike '+maxSpeed);
assert(maxReach<245,'toe may leave the 1920-unit actor canvas '+maxReach);
console.log({frames,contacts,maxSlip,maxReach,maxSpeed});
