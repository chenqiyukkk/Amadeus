'use strict';
// node trend.cjs [--live] reads only this harness's synthetic counters.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {segment,median}=require('./read.cjs');
const live=process.argv.includes('--live');
const base=path.join(__dirname,live?'../runs':'logs');
const names=fs.readdirSync(base).filter(f=>live ?
  /^[a-f0-9]{32}$/.test(f)&&fs.existsSync(path.join(base,f,'case.txt'))&&
    fs.readFileSync(path.join(base,f,'case.txt'),'utf8')==='soak'&&fs.existsSync(path.join(base,f,'samples.jsonl')):
  f.endsWith('.jsonl')&&f.includes('-soak-')).sort();
assert(names.length,'No soak records yet');
for(const name of names){
  const file=live?path.join(base,name,'samples.jsonl'):path.join(base,name);
  const rows=fs.readFileSync(file,'utf8').split('\n').slice(0,-1).map(x=>JSON.parse(x));
  const info=rows[0],end=rows.at(-1);
  assert(info.name==='soak'&&info.geometry.layout.safe);
  const seg=Object.fromEntries(rows.filter(x=>x.phase==='segment').map(x=>[x.label,x.data]));
  const checks=rows.filter(x=>x.gpu);
  const windows=checks.map(x=>{
    const reg=x.phase.match(/^([a-z]+\d*)_(\d)(?:_(\d))?$/);
    assert(reg&&x.gpu.ok&&x.stablePids&&x.processes>0,x.phase);
    const [,phase,cycle]=reg;
    if(phase==='paused')assert(x.frames===0&&!x.suspended&&seg[x.phase]?.total===0,x.phase);
    else if(phase==='suspend')assert(x.frames===null&&x.suspended,x.phase);
    else assert(x.frames>0&&!x.suspended,x.phase);
    const d=seg[x.phase];
    return {label:x.phase,phase,cycle:+cycle,start:x.startSecond,duration:x.seconds,webMiB:x.webMiB,
      groupMiB:x.privateMiB,rendererMiB:x.roleMiB.Renderer,gpuProcessMiB:x.roleMiB.Gpu,
      dedicatedMiB:x.gpu.dedicatedMiB,sharedMiB:x.gpu.sharedMiB,webCpu:x.webCpuPct,groupCpu:x.cpuPct,
      fps:x.fps,maxGap:x.maxFrameMs,gap95:d?.gap95,slow125:d?.slow,frames:x.frames};
  });
  const wakes=rows.filter(x=>x.phase==='wake').map(x=>x.wakeMs);
  const gestures=Object.fromEntries(Object.entries(seg).filter(([k])=>k==='first'||k.startsWith('after_')).map(([k,d])=>[k,segment(d)]));
  const idleGroups={};
  for(const phase of new Set(windows.map(x=>x.phase))){
    const set=windows.filter(x=>x.phase===phase);
    const median3=metric=>[1,2,3].map(c=>median(set.filter(x=>x.cycle===c).map(x=>x[metric])));
    const med=field=>median(set.map(x=>x[field]));
    const meanCpu=set.reduce((s,x)=>s+x.duration*x.webCpu,0)/set.reduce((s,x)=>s+x.duration,0);
    idleGroups[phase]={n:set.length,medians:median3('webMiB'),renderer:median3('rendererMiB'),
      dedicated:median3('dedicatedMiB'),shared:median3('sharedMiB'),cpuWeighted:+meanCpu.toFixed(3),fps:med('fps'),
      maxGap:phase==='suspend'?null:Math.max(...set.map(x=>x.maxGap)),slow:set.reduce((n,x)=>n+(x.slow125||0),0)};
  }
  if(live){
    console.log(name,end.phase,end.label||'',end.at||end.startSecond||end.completedSeconds);
    console.log(windows.slice(-4).map(x=>[x.label,x.webMiB,x.dedicatedMiB,x.webCpu,x.fps,x.maxGap].join('/')).join(' '));
    console.log('wake',wakes,'gesture gaps',Object.values(gestures).map(x=>x.worstMs));
    continue;
  }
  assert(end.phase==='end'&&end.completedSeconds>=600&&end.completedSeconds<900);
  assert.equal(windows.length,21);
  assert.equal(wakes.length,3);
  assert.equal(Object.keys(gestures).length,7);
  for(const g of Object.values(gestures))assert(g.wristMs!==null&&g.fps>10);
  for(let k=1;k<=3;k++){
    assert(!seg['resume_'+k].hidden&&seg['resume_'+k].total>0);
    // Count changes before/after sleep are read after Resume, not in the hidden period.
    assert(seg['resume_'+k].dataFrames>seg['paused_'+k].dataFrames);
    assert.equal(seg['paused_'+k].dataFrames,seg['stop_'+k].dataFrames);
  }
  const summary={name,utc:info.utc,seconds:end.completedSeconds,windows,wakes,gestures,idleGroups};
  fs.writeFileSync(path.join(__dirname,'trend.json'),JSON.stringify(summary,null,2)+'\n');
  const csv=[Object.keys(windows[0]),...windows.map(x=>Object.values(x))].map(x=>x.join(',')).join('\r\n');
  fs.writeFileSync(path.join(__dirname,'trend.csv'),csv+'\r\n');
  console.log(JSON.stringify({seconds:summary.seconds,idleGroups,wakes}));
}
