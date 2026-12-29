'use strict';
// Read only completed isolated runs. Report, don't silently pool differing builds.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const folder = path.join(__dirname,'logs');
const by = new Map(), builds = new Map(), skipped = [], runNames = [];
const median = values => {
  const a = values.filter(Number.isFinite).sort((a,b)=>a-b);
  const i = Math.floor(a.length/2);
  return !a.length ? null : rounded(a.length%2 ? a[i] : (a[i]+a[i-1])/2);
};
const rounded = value => Math.round(value*1000)/1000;
function check(key,id) {
  if (builds.has(key)) assert.equal(id,builds.get(key),'Mismatched '+key+' across runs, separate cohorts first');
  builds.set(key,id);
}
for (const file of fs.readdirSync(folder).filter(x=>x.endsWith('.jsonl')).sort()) {
  const records = fs.readFileSync(path.join(folder,file),'utf8').trim().split(/\r?\n/).map(x=>JSON.parse(x));
  const info=records[0], end=records.at(-1), name=info.name, blank=name==='blank';
  assert.equal(info.phase,'info',file);
  assert.equal(end.phase,'end',file);
  if (records[1].webCpuPct==null) { skipped.push({file,why:'pilot without split CPU counter'}); continue; }
  const cohort=info.layoutSha256?'layout':'screen';
  assert(records.every(r=>r.name===name),file);
  check('runtime',info.runtime);check('threads',info.threads);
  check('bridge',info.bridgeSha256);
  if (!blank) check(['viewport','surface'].includes(name)?'baseline':name,info.bundleSha256);
  if (cohort==='layout') {
    check('layout',info.layoutSha256);
    assert.equal(info.geometry.layout.safe,true,file);
    assert.equal(info.geometry.layout.heightPercent,72,file);
    assert(Math.abs(info.geometry.layout.centerX-1920)<1,file);
  }
  const s=Object.fromEntries(records.slice(1,-1).map(x=>[x.phase,x]));
  assert.equal(end.requestedSuspend,true,file);
  assert.equal(s.suspend.suspended,true,file);
  assert.equal(s.suspend.frames,null,file);
  assert.equal(s.paused.frames,0,file);
  assert.equal(s.resume12.suspended,false,file);
  if (!blank) {
    assert(s.resume12.frames>0&&s.gesture.gestureDraws>=2&&s.rest12.frames>0,file);
    assert(end.wakeMs>=0,file);
    const size=info.geometry.actor;
    assert.deepEqual(size,['adaptive','surface','viewport'].includes(name)?[665,1620]:[887,2160],file);
    if (cohort==='layout') assert(s.warm12a&&s.warm12b&&s.warm30a&&s.warm30b,file);
  }
  for (const row of Object.values(s)) {
    assert.equal(row.stablePids,true,file+' '+row.phase+' process churn');
    assert.equal(row.gpu.ok,true,file+' '+row.phase+' '+row.gpu.reason);
    assert(Number.isFinite(row.gpu.dedicatedMiB)&&Number.isFinite(row.gpu.sharedMiB),file);
  }
  const key = cohort+'/'+name;
  if (!by.has(key)) by.set(key,[]);
  by.get(key).push({info,end,s,file});
  runNames.push(file);
}
const output={ builds:Object.fromEntries(builds),files:runNames,skipped,groups:{} };
const csv=[];
for (const [key,runs] of by) {
  const first=runs[0].info;
  const group = output.groups[key] = {
    files:runs.map(x=>x.file), n:runs.length, readySeconds:median(runs.map(x=>x.info.readySeconds)),
    wakeMs:median(runs.map(x=>x.end.wakeMs)),requests:runs.map(x=>x.end.requests),
    webView:first.webView, viewport:first.viewport, actor:first.geometry.actor, phases:{}
  };
  const phases=Object.keys(runs[0].s);
  const series=Object.fromEntries(phases.map(k=>[k,runs.map(r=>r.s[k])]));
  if (series.warm12a) for (const k of ['warm12','warm30']) {
    series[k]=[...series[k+'a'],...series[k+'b']];
  }
  for (const [phase,rows] of Object.entries(series)) {
    const md = fn => median(rows.map(fn));
    const web = rows.map(x=>x.webMiB);
    const result = group.phases[phase] = {
      n:rows.length, webMiB:median(web), webMin:Math.min(...web), webMax:Math.max(...web),
      privateMiB:md(x=>x.privateMiB), rendererMiB:md(x=>x.roleMiB.Renderer), gpuProcessMiB:md(x=>x.roleMiB.Gpu),
      dedicatedMiB:md(x=>x.gpu.dedicatedMiB), sharedMiB:md(x=>x.gpu.sharedMiB),
      cpuWebPct:md(x=>x.webCpuPct), cpuGroupPct:md(x=>x.cpuPct), fps:md(x=>x.fps),
      worstGapMs:rows.some(x=>x.maxFrameMs!=null)?Math.max(...rows.map(x=>x.maxFrameMs)):null
    };
    csv.push({group:key,phase,...result});
  }
}
for (const [key,group] of Object.entries(output.groups)) {
  const ref=output.groups[key.split('/')[0]+'/baseline'];
  if (!ref || key.endsWith('/blank')) continue;
  for (const [phase,values] of Object.entries(group.phases)) {
    for (const metric of ['webMiB','dedicatedMiB','sharedMiB']) {
      values[metric+'Saved']=rounded(ref.phases[phase][metric]-values[metric]);
    }
  }
}
assert(csv.length,'No runs to report');
fs.writeFileSync(path.join(__dirname,'summary.json'),JSON.stringify(output,null,2)+'\n');
fs.writeFileSync(path.join(__dirname,'summary.csv'),[Object.keys(csv[0]),...csv.map(x=>Object.values(x))].map(x=>x.join(',')).join('\r\n')+'\r\n');
console.log('Compared '+runNames.length+' native runs, skipped '+skipped.length+' pilots.');
for(const [key,g] of Object.entries(output.groups)){
  console.log(key,g.n,...['idle12','rest12','warm12','warm30','paused','suspend','resume12'].map(k=>k+'='+ (g.phases[k]?.webMiB??'–')));
}
