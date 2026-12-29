'use strict';
const path=require('path'),fs=require('fs');
const {schedule}=require('../performance/performances.cjs');
const get=(x,k)=>x[Math.min(x.length-1,Math.floor(x.length*k))]||0;
for(const folder of process.argv.slice(2)){
  const rows=JSON.parse(fs.readFileSync(path.join(folder,'trace.json'),'utf8'));
  const intervals=rows.slice(1).map((x,i)=>x[0]-rows[i][0]);
  let prev,title,group=[];
  for(const row of rows){
    if(!prev||prev[1]!==row[1]||row[2]+5<prev[2])group.push([]);
    group.at(-1).push(row);prev=row;
  }
  const reports=group.map(g=>{
    const [start,id,i,at,wait]=g[0],end=g.at(-1),dt=g.slice(1).map((v,j)=>v[0]-g[j][0]).sort((a,b)=>a-b);
    const seconds=schedule.find(a=>a[0]===id)?.[1],planned=Math.round(seconds*1000);
    const actual=end[0]-start,unique=new Set(g.map(x=>x[2])).size;
    const jumps=g.slice(1).map((v,j)=>v[2]-g[j][2]);
    const x=g.map(r=>r[3]);
    const skips=jumps.reduce((count,n)=>count+Math.max(0,n-1),0);
    return {id,planned,actual,overrun:actual-planned,frames:unique,skips,waits:end[4]-wait,
      p95:get(dt,.95),max:get(dt,1),delta:[at,end[3]],from:i,to:end[2],backtracks:x.some((a,j)=>j&&(a-x[j-1])*Math.sign(end[3]-at)<-1)};
  });
  const main=reports.filter(x=>!x.id.startsWith('idle'));
  const all=main.map(r=>r.overrun).sort((a,b)=>a-b);
  const summary={run:path.basename(folder),n:main.length,total:rows.length,waits:rows.at(-1)[4],memoryMiB:Math.max(...rows.map(x=>x[5]))*4/1048576,
     medianOverrun:get(all,.5),p95Overrun:get(all,.95),worstOverrun:get(all,1),peakGap:Math.max(...intervals),peakGapMoving:Math.max(...main.map(x=>x.max)),
     perClip:reports};
  fs.writeFileSync(path.join(folder,'timings.json'),JSON.stringify(summary,null,2));
  const {perClip,...totals}=summary;
  console.log(JSON.stringify(totals));
  for(const {id,actual,planned,frames,skips,waits,p95,max,from,to} of main.filter(x=>main.length<18||x.overrun>250||x.max>100))
     console.log(id,actual+'/'+planned,frames+'f','skip',skips,'wait',waits,'p95',p95,'max',max,from+'-'+to);
}
