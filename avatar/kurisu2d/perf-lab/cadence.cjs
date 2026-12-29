'use strict';
const fs=require('node:fs'), path=require('node:path');
const assert=require('node:assert/strict');
const {builds}=require('./summary.json');
const folder=path.join(__dirname,'cadence');
const rounded=x=>Math.round(x*100)/100;
const files=fs.readdirSync(folder).filter(x=>x.endsWith('.jsonl')).sort();
const records=[];
for (const file of files) {
  const [info,frames,end]=fs.readFileSync(path.join(folder,file),'utf8').trim().split(/\r?\n/).map(x=>JSON.parse(x));
  assert.equal(end.phase,'end');assert.equal(info.bundleSha256,builds[info.name]);
  assert.equal(info.bridgeSha256,builds.bridge);assert.equal(info.layoutSha256,builds.layout);
  assert.equal(info.geometry.layout.safe,true);assert.equal(info.geometry.layout.heightPercent,72);
  const runs=[];
  let prev;
  for(const [t,action,hand,index] of frames.rows) {
    if (prev) assert.equal(index,prev.index+1);
    if (action!=='none') {
      if (action!==prev?.action) runs.push({action,hand,deltas:[]});
      const r=runs.at(-1);
      if(prev)r.deltas.push(t-prev.t);
    }
    prev={t,action,index};
  }
  assert.deepEqual(runs.map(x=>x.action),['wave','wave','raise_hand','raise_hand']);
  const stats=deltas=>{
    const sorted=deltas.slice().sort((a,b)=>a-b);
    const n=deltas.length;
    assert(n>30);
    return {intervals:n,fps:rounded(1000*n/deltas.reduce((x,y)=>x+y,0)),
      p95ms:rounded(sorted[Math.ceil(.95*n)-1]),worstMs:rounded(sorted.at(-1)),
      over50:deltas.filter(x=>x>50).length,over100:deltas.filter(x=>x>100).length};
  };
  const r={file,name:info.name, ...stats(runs.flatMap(x=>x.deltas)),
    gestures:runs.map(({action,hand,deltas})=>({action,hand,...stats(deltas)}))};
  records.push(r);
  console.log(r.name,r.intervals,r.fps,r.p95ms,r.worstMs,r.over100,r.gestures.map(x=>x.hand).join(','));
}
assert(records.length>0);
fs.writeFileSync(path.join(__dirname,'cadence.json'),JSON.stringify(records,null,2)+'\n');
