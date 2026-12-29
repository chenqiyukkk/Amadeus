'use strict';
const path=require('path'),fs=require('fs'),assert=require('assert/strict');
const [src='../assets/finalA',target='../assets/contacts-A.json']=process.argv.slice(2);
const rig=require('../performance/performances.cjs');
const abs=Math.abs;
const all=[];let meter=null;
for(const costume of ['classic','lab'])for(const [id,seconds,fps,count] of rig.schedule.filter(x=>x[3])){
 const take=JSON.parse(fs.readFileSync(path.join(src,costume,id,'take.json')));
 const {preview,frames,cam,clip:{poses}}=take;
 if(meter===null)meter=cam.meter;assert.equal(cam.meter,meter);
 assert(!preview);assert.equal(poses.length,Math.round(seconds*fps)+1);assert.equal(poses.length,Object.keys(frames).length);
 const issues=[],gaps=[],yawStep=[],headStep=[],hips=[],left=[],right=[],vertical=[],pull=[];
 let prev=null,transitions=0;
 for(const [i,p] of poses.entries()){
   const f=frames[i],feet={};
   const unit=cam.meter*rig.HEIGHT/rig.DESIGN;
   for(const k of ['L','R']){
    const m=f[k],goal=p.world[k];
    const point={x:(m[0]-cam.width/2)+p.distance*unit,y:cam.meter*cam.top-m[1],z:m[2]};
    const n=Math.hypot(point.x-cam.meter*goal.x,point.y-cam.meter*(.074+(goal.lift||0)),point.z-cam.meter*goal.z);
    (k==='L'?left:right).push(n);feet[k]=point;
   }
   const k=p.support,planted=feet[k];
   vertical.push(abs(planted.y-cam.meter*.074));
   if(prev){
     if(k===prev.k)gaps.push(Math.hypot(planted.x-prev.planted.x,planted.y-prev.planted.y,planted.z-prev.planted.z));
     else transitions++;
     yawStep.push(abs(p.yaw-prev.p.yaw));headStep.push(abs(p.look-prev.p.look));hips.push(Math.sign(count)*(p.distance-prev.p.distance));
     pull.push(Math.max(...p.swing.map((x,j)=>abs(x-prev.p.swing[j]))));
   }
   prev={k,p,planted};
 }
 const max=d=>+Math.max(...d).toFixed(6);
 const item={costume,id,seconds,frames:poses.length,distance:poses.at(-1).distance,transitions:transitions+1,
             longestAnchorErrorAtRenderScale:max([...left,...right]),largestStanceFootDriftPx:max(gaps),
             maxVerticalErrorPx:max(vertical),maxHeadStepDegrees:max(headStep),maxBodyStepDegrees:max(yawStep),
             maxHairChange:max(pull),minRootPx:+(Math.min(...hips)*cam.meter*rig.HEIGHT/rig.DESIGN).toFixed(4)};
 assert(abs(item.distance-count*rig.quantum)<.01);all.push(item);
}
const max=k=>Math.max(...all.map(a=>a[k]));
const report={clips:all.length,frames:all.reduce((n,a)=>n+a.frames,0),
 maximumFootDriftPx:max('largestStanceFootDriftPx'),maxVerticalErrorPx:max('maxVerticalErrorPx'),
 maximumIKDeviationPx:max('longestAnchorErrorAtRenderScale'),peakBodyStep:max('maxBodyStepDegrees'),peakHeadStep:max('maxHeadStepDegrees'),
 minimumForwardMotion:Math.min(...all.map(a=>a.minRootPx)),maxHairChange:max('maxHairChange')};
console.log(report);
fs.writeFileSync(target,JSON.stringify({unit:'world ankle at '+meter+' px/m; before final raster rounding',report,details:all},null,2));
assert(report.maximumFootDriftPx<.2&&report.maxVerticalErrorPx<.2,'foot contact drift');
assert(report.minimumForwardMotion>-.005,'unexpected reverse');
