'use strict';
// Verify the actual rendered soles after applying the same world-space
// translation used by the host. No prediction from the ankle alone.
const sharp=require(process.env.SHARP_PATH||'sharp');
const {schedule,DESIGN,HEIGHT}=require('../performance/performances.cjs');
const assert=require('assert/strict'),fs=require('fs'),path=require('path');
const [source,out,scope='full']=process.argv.slice(2);
const {min,max,round,abs,ceil,floor}=Math;
const span=v=>v.length?max(...v)-min(...v):0;
const peak=(v,key)=>v.reduce((a,b)=>a[key]>=b[key]?a:b);
const digits=a=>round(a*1000)/1000;
async function soles(folder,id,wear){
 const here=path.join(folder,wear,id),file=path.join(here,'take.json');
 if(!fs.existsSync(file)&&scope==='partial')return;
 const {clip:{poses},cam,frames,preview}=JSON.parse(fs.readFileSync(file));
 if(preview||Object.keys(frames).length!==poses.length){if(scope==='partial')return;throw Error('Incomplete take '+file)}
 const g=cam.top*cam.meter,h=cam.meter,w=cam.width,y0=floor(g-.017*h),bottom=ceil(g+.018*h);
 let miss=[],air=[],below=[],current='',gait=[];
 for(const [i,p] of poses.entries()){
   const f=frames[i];
   const low=await sharp(path.join(here,i+'.png')).ensureAlpha().extract({left:0,top:y0,width:w,height:bottom-y0}).raw().toBuffer();
   const support=p.support,other=support==='L'?'R':'L';
   const world=p.world[support],phase=[support,world.x.toFixed(5),world.yaw.toFixed(3)].join(':');
   const base=p.distance*HEIGHT/DESIGN*h-w/2;
   if(phase!==current){gait.push({id,wear,phase,first:i,source:[],screen:[],ys:[],left:[],right:[]});current=phase}
   const group=gait.at(-1);
   let weight=0,moment=0,x1=w,x2=0,bottomMost=0;
   for(let y=bottom-1;y>=y0;y--){
      for(let x=0;x<w;x++){
         const a=low[4*(x+(y-y0)*w)+3]/255;
         if(a<.03)continue;
         if(a>=.5){bottomMost=max(bottomMost,y+1)}
         if(y+.5<g-.006*h)continue;
         weight+=a;moment+=(x+.5)*a;
         if(a>.52){x1=min(x1,x);x2=max(x2,x+1)}
      }
   }
   if(!bottomMost||!weight){miss.push(i);continue}
   if(bottomMost-g>2.6)below.push([i,digits(bottomMost-g)]);
   if(g-bottomMost>2.6)air.push([i,digits(g-bottomMost)]);
   // The ankle can be 12 mm up while a pitched toe is still much closer
   // to the floor. Require the *whole* free sole (including the toe box)
   // to clear the six millimetre sampling band. Do not count double support.
   const {pitch=0,lift=0}=p.world[other];
   const furthest=pitch>=0?(wear==='classic'?.136:.151):.057;
   const clearance=lift+.074*(1-Math.cos(pitch))-furthest*Math.abs(Math.sin(pitch));
   if(clearance<.009)continue;
   const draw=base+moment/weight;
   group.left.push(base+x1);group.right.push(base+x2);
   group.source.push(draw);group.ys.push(bottomMost);
   const fit=1080*.72/HEIGHT;
   group.screen.push(round((moment/weight-.5*w)*fit/h)+round(p.distance*1080*.72/DESIGN));
 }
 const steps=gait.filter(t=>t.source.length>1).map(g=>({phase:g.phase,start:g.first,n:g.source.length,
   horizontal:digits(span(g.source)),vertical:digits(span(g.ys)),bounds:digits(max(span(g.left),span(g.right))),roundedScreen:span(g.screen)}));
 assert(steps.length>0,'No single support interval '+id);
 return {id,wear,n:poses.length,miss,air,below,nSupport:steps.reduce((s,x)=>s+x.n,0),
   x:max(...steps.map(x=>x.horizontal)),y:max(...steps.map(x=>x.vertical)),bounds:max(...steps.map(x=>x.bounds)),px:max(...steps.map(x=>x.roundedScreen)),steps};
}
(async()=>{
 const todo=['classic','lab'].flatMap(wear=>schedule.filter(x=>x[3]).map(([id])=>[id,wear]));
 const rows=[];
 await Promise.all([1,2,3].map(async()=>{for(let item;item=todo.shift();){const r=await soles(source,...item);if(r)rows.push(r)}}));
 assert(scope==='partial'||rows.length===24);
 const total=k=>rows.reduce((s,t)=>s+(Array.isArray(t[k])?t[k].length:t[k]),0);
 const peaks=Object.fromEntries(['x','y','bounds','px'].map(k=>{const p=peak(rows,k);return [k,[p[k],p.wear,p.id]]}));
 const report={method:'Rendered alpha of the lowest 6 mm translated to world space. Excludes dual contact using a conservative 9 mm clearance of the rotating free sole. RoundedScreen models independent pixel rounding at 1080p / 72%.',clips:rows.length,n:total('n'),samples:total('nSupport'),miss:total('miss'),below:total('below'),air:total('air'),peaks};
 fs.writeFileSync(out,JSON.stringify({...report,rows:rows.sort((a,b)=>(a.wear+a.id).localeCompare(b.wear+b.id))},null,1));
 console.log(JSON.stringify({...report,method:undefined}));
 if(report.miss||report.air||report.below||peaks.x[0]>2||peaks.y[0]>2)process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1})
