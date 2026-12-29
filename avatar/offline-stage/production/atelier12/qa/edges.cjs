'use strict';
const assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp'),fs=require('fs'),path=require('path');
const {max,min,abs,round}=Math;
sharp.concurrency(1);sharp.cache(false);
const {schedule}=require('../performance/performances.cjs');
const [source,wardrobe='classic',mode='all']=process.argv.slice(2);
function diff(a,b){
  const l=min(a.l,b.l),r=max(a.l+a.w,b.l+b.w),t=min(a.t,b.t),end=max(a.t+a.h,b.t+b.h);
  const soff=(s,x,y)=>x>=s.l&&x<s.l+s.w&&y>=s.t&&y<s.t+s.h?4*((y-s.t)*s.w+x-s.l):-1;
  let avg=0,peak=0,above=0,visible=0,silhouette=0;
  for(let y=t;y<end;y++)for(let x=l;x<r;x++){
    const i=soff(a,x,y),j=soff(b,x,y),u=i<0?0:a.z[i+3],v=j<0?0:b.z[j+3];
    if(!u&&!v)continue;
    let d=abs(u-v);
    if((u>127)!==(v>127))++silhouette;
    if(i>=0&&j>=0)for(let k=0;k<3;k++)d=max(d,abs(a.z[i+k]*u-b.z[j+k]*v)/255);
    ++visible;avg+=d;peak=max(peak,d);if(d>32)++above;
  }
  const delta=(c,d)=>max(...c.map((v,i)=>abs(v-d[i])));
  assert(visible>20000);
  return {mae:round(1e6*avg/visible)/1e6,above,peak:round(peak),silhouette,
    eyes:delta(a.eyes,b.eyes),hand:a.hand?round(1e3*delta(a.hand,b.hand))/1e3:0};
}


async function load(folder,i){
 const data=JSON.parse(fs.readFileSync(path.join(folder,'take.json')));
 const {width:w,height:h,meter,top}=data.cam;
 const z=await sharp(path.join(folder,i+'.png')).ensureAlpha().extract({left:0,top:0,width:w,height:h}).raw().toBuffer();
 const f=data.frames[i],eyes=[round((f.eyeA[0]+f.eyeB[0]-w)/2),round((f.eyeA[1]+f.eyeB[1])/2)];
 return {l:-w/2,t:0,w,h,z,eyes};
}
(async()=>{
const folder=path.join(source,wardrobe);
const neutral=await load(path.join(folder,'idle'),0);
const release=mode==='release';let tested=0;
for(const [id,time,fps,steps] of schedule){
 if(release&&!steps&&id!=='spin')continue;
 let sub=path.join(release&&steps?source+'-transitions':source,wardrobe,id),n=round(time*fps);
 if(!fs.existsSync(path.join(sub,n+'.png'))||(!steps&&id!=='spin'&&mode==='move'))continue;
 const start=await load(sub,0),end=await load(sub,n);
 const entry=diff(neutral,start),out=diff(neutral,end);
 const tick=diff(start,await load(sub,1)),step=diff(await load(sub,n-1),end);
 console.log(id,JSON.stringify([entry,out].map(d=>[d.mae,d.above,d.silhouette,d.eyes])),tick.silhouette,step.silhouette);
 ++tested;
 if(release && steps)for(const edge of [entry,out])assert.equal(edge.peak,0,id+' shifted neutral stance');
 if(id==='spin'){
   const into=diff(await load(sub,4),await load(sub,5)),back=diff(await load(sub,112),await load(sub,113));
   console.log('pivot in',into,'pivot out',back);
   if(release)for(const edge of [entry,out,into,back]){
     assert(edge.silhouette<50&&edge.above<25&&edge.mae<.08&&edge.eyes<=1,'Turn join '+JSON.stringify(edge));
   }
 }
}
if(release)assert.equal(tested,13,'Incomplete gait and spin check');
})();
