'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const base=path.join(__dirname,'logs');
const round=n=>Number.isFinite(n)?Math.round(n*10)/10:null;
const median=a=>{a=a.filter(Number.isFinite).sort((x,y)=>x-y);return a.length?round((a[(a.length-1)>>1]+a[a.length>>1])/2):null};
function segment(sample){
  const {events,frames}=sample;
  const message=events.find(e=>e.action!=='none'||e.state!=='idle');
  assert(message&&frames.length>8,'empty gesture');
  const active=frames.filter(f=>f[0]>=message.t);
  const first=active[0],last=active.at(-1);
  const wrist=active.find(f=>f[6]>30);
  let worst=-1,index=-1;
  const gaps=active.map((f,i)=>{
    const gap=f[0]-(active[i-1]?.[0]??message.t);
    if (gap>worst){worst=gap;index=i}
    return gap;
  });
  const x=active[index],elapsed=x[0]-message.t;
  return {state:message.state,text:message.text,action:message.action,hand:wrist?.[7],
    messageMs:message.handlerMs,firstMs:round(first[0]-message.t),
    wristMs:wrist?round(wrist[0]-message.t):null,worstMs:round(worst),
    worstIndex:index,worstAtMs:round(elapsed),worstPaintMs:x[1],worstLateMs:x[2],
    worstHandFrame:x[5],worstFlex:x[6],fps:round((active.length-1)*1000/(last[0]-first[0])),
    gap95ms:round(gaps.slice().sort((a,b)=>a-b)[Math.ceil(.95*gaps.length)-1]),
    slow:gaps.filter(x=>x>100).length,drawMaxMs:sample.drawMax,
    longTasks:sample.longTasks.map(([t,len])=>[round(t-message.t),len])};
}
const files=fs.readdirSync(base).filter(f=>f.endsWith('.jsonl')).sort(),results=[];
const hashes={};
for(const file of files){
  const rows=fs.readFileSync(path.join(base,file),'utf8').trim().split(/\r?\n/).map(x=>JSON.parse(x));
  const info=rows[0],{name}=info;
  assert.equal(rows.at(-1).phase,'end');
  assert.deepEqual(info.webView,[3840,2160]); assert.deepEqual(info.geometry.actor,[887,2160]);
  assert(info.geometry.layout.safe&&info.geometry.layout.heightPercent===72);
  const ver=['atlas','pose'].includes(name)?name:'base';
  for(const [key,val] of Object.entries({[ver]:info.bundleSha256,bridge:info.bridgeSha256,layout:info.layoutSha256,runtime:info.runtime})){
    if(hashes[key])assert.equal(val,hashes[key],key+' changed');
    hashes[key]=val;
  }
  const segments=Object.fromEntries(rows.filter(r=>r.phase==='segment').map(r=>[r.label,r.data]));
  if (name==='soak')continue;
  const settled=rows.find(r=>r.phase==='settled');
  assert(settled.gpu.ok&&settled.stablePids);
  const warm=segments.startup.warmed;
  const row={file,name,reused:!!info.reused,warm,ready:info.readySeconds,webMiB:settled.webMiB,dedicatedMiB:settled.gpu.dedicatedMiB,
    idleMax:segments.startup.gapMax,first:segment(segments.first),repeat:segment(segments.repeat)};
  if(segments.same){
    row.same=segment(segments.same);
    assert.equal(row.first.hand,row.same.hand,'same-side comparison');
    assert.notEqual(row.first.hand,row.repeat.hand,'alternate-side comparison');
  }
  if(['atlas','pose'].includes(name))assert.equal(warm.length,3,'prepaint incomplete');
  if(!['caption'].includes(name)) assert(row.first.wristMs!==null,'no hand '+file);
  assert(row.repeat.wristMs!==null,'missing repeat '+file);
  results.push(row);
  const a=row.first;
  if(require.main===module)console.log(name,info.reused?'R':warm.length,a.firstMs,a.wristMs,a.worstMs,a.worstIndex,a.worstPaintMs,a.worstLateMs,a.messageMs,row.repeat.worstMs,Math.round(row.webMiB),row.same?.worstMs||'');
}
const grouped={};
const key=r=>r.name+(r.reused?'-reused':'');
for(const name of new Set(results.map(key))){
  const set=results.filter(r=>key(r)===name);
  const med=fn=>median(set.map(fn));
  grouped[name]={n:set.length,first:med(x=>x.first.firstMs),wrist:med(x=>x.first.wristMs),
    worst:med(x=>x.first.worstMs),fps:med(x=>x.first.fps),slowRuns:set.filter(x=>x.first.slow).length,
    max:Math.max(...set.map(x=>x.first.worstMs)),repeat:med(x=>x.repeat.worstMs),
    webMiB:med(x=>x.webMiB),dedicatedMiB:med(x=>x.dedicatedMiB)};
}
fs.writeFileSync(path.join(__dirname,'cold.json'),JSON.stringify({hashes,results,grouped},null,2)+'\n');
module.exports={segment,median};
