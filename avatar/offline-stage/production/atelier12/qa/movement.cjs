'use strict';
const assert=require('assert/strict');
const {schedule,create,unit,quantum}=require('../performance/performances.cjs');
const {abs,min,max,hypot,sin,cos,PI}=Math;
const rad=PI/180;
const diff=(a,b)=>hypot(a.x-b.x,a.z-b.z);
(async()=>{
 const spin=await create(null,'spin');
 assert.equal(spin.poses.length,121);
 const original=require('../performance/schedule10.json')[1].poses.filter(v=>v.targets?.mode==='stance');
 const take=spin.poses.filter(v=>v.targets?.mode==='stance');
 assert.equal(take.length,108);
 assert.equal(take.at(-1).yaw-take[0].yaw,-360);
 for(let i=0;i<take.length;i++){
   const p=take[i];
   for(const k of ['yaw','look','swing','flow','targets'])assert.deepEqual(p[k],original[i][k]);
   assert(!p.id);
   assert(!p.distance&&!p.travel);
 }
 for(const [,seconds,fps,n] of schedule.filter(x=>x[3])){
   const d=Math.sign(n),m=abs(n);
   const {poses}=await create(null,'stride_'+(n<0?'l':'r')+m);
   assert.equal(poses.length,Math.round(seconds*fps)+1);
   assert(abs(poses.at(-1).distance-quantum*n)<1e-8);
   assert(abs(poses.at(-1).travel-unit*n)<1e-8);
   let prev,swaps=0,peak=0,clear=1,arc=0,raised=0,step=0,span=0;
   for(const p of poses){
     for(const s of ['L','R']){
       assert(abs(p.targets[s].z-p.world[s].z)<1e-9,'Pelvis applied twice on depth');
       assert(abs(p.targets[s].x+p.travel-p.world[s].x)<1e-9,'Wrong foot offset along gait');
     }
     const k=p.support,f=p.world[k],w=p.world[k==='R'?'L':'R'];
     assert(abs(f.lift||0)<1e-9);
     assert(abs(f.pitch||0)<1e-9);
     const air=(w.lift||0)+.074*(1-cos(w.pitch||0))-abs(sin(w.pitch||0))*((w.pitch||0)>0?.151:.057);
     assert(air>=-1e-5,'Toe below floor at '+p.distance+' '+air);
     raised=max(raised,air);
     clear=min(clear,diff(f,w));
     span=max(span,abs(f.x-w.x));
     if(prev){
       assert((p.distance-prev.distance)*d>=-1e-4);
       if(prev.support!==p.support)++swaps;
       else assert(diff(f,prev.world[k])<1e-8);
       peak=max(peak,abs(p.yaw-prev.yaw));
       arc=max(arc,abs(p.look-prev.look));
     }
     prev=p;
   }
   console.log(n,'footfalls',swaps+1,'gap',clear.toFixed(3),'span',span.toFixed(3),'air',raised.toFixed(3),'peak yaw',peak.toFixed(1),arc.toFixed(1));
   assert(clear>.073 && raised>.017);
   assert(peak<9 && arc<10);
   assert(swaps+1<=[0,2,4,4,4,6,6][m]);
   if(m>=3)assert(span>.235,'No leg extension');
 }
})().catch(e=>{console.error(e);process.exitCode=1});
