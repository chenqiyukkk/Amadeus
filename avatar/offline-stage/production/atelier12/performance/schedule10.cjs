'use strict'
const fs=require('fs');
const prev=require('./schedule9.json');
const write=(key,job)=>fs.writeFileSync(key+'.json',JSON.stringify(job));
const {revise}=require('./pivot11.cjs');
const poses=revise(prev[1].poses);
const full={...prev[1],poses,dir:'Full'},scene={...prev[0],poses:revise(prev[0].poses),dir:'Scene'};
const orbit={cam:'spin',dir:'Turn',n:360,direction:1,w:1440,h:2160,meter:1260,top:1.663,sample:2};
const closure={...orbit,cam:'angles',dir:'Closure',angles:[360,-360,0,90,180,270]};
const wear=[{cam:'angles',dir:'Stand',angles:Array.from({length:24},(_,i)=>15*i),w:960,h:1600,top:1.663,meter:934,sample:2},
 {cam:'modules',dir:'Move',w:960,h:1600,top:1.663,meter:934,sample:2,poses:[37,49,54,61,68,78,85,94,105,120,156,173,182,211,229,249,271,293,300,324,352,378,392,410].map(i=>poses[i])}];
write('schedule10',[orbit,full,scene,closure]);
write('fitting10',wear);
write('dress10',[{...orbit,pick:[0,22,41,60,78,90,109,128,139,156,180,210,240,270,295,319,346,359]}, {...full,pick:[0,43,51,60,78,93,118,156,182,214,222,234,260,278,300,361,384,410,449]},{...scene,pick:[0,54,61,84,151,176,224,235,280,300,383,410]}]);
write('Spin10',[orbit,closure]);write('acting10',[full,scene]);
console.log('12 s |',orbit.w,orbit.h,'15 s |',full.w,full.h,scene.w,scene.h,poses.length);
