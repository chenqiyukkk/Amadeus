'use strict';
// A lab coat closed to the hem may not reveal a stocking in mid-panel.
// Examine the printed pixels in the space between the pockets and hem.
const sharp=require(process.env.SHARP_PATH||'sharp'),fs=require('fs'),path=require('path');
sharp.concurrency(1);sharp.cache(false);
const source=process.argv[2],out=process.argv[3],items=[];
for(const which of ['lab']){
 for(const id of fs.readdirSync(path.join(source,which))){
  if(!/^(spin|idle|stride_|stretch|dance|balance|raise_hand|wave)/.test(id))continue;
  const folder=path.join(source,which,id),file=path.join(folder,'take.json');
  if(!fs.existsSync(file))continue;
  const {cam,frames}=JSON.parse(fs.readFileSync(file));
  const r={id,n:0,bad:[],peak:0};items.push(r);
  for(const j of Object.keys(frames))items.push({folder,cam,j,r});
 }
}
const rows=items.filter(e=>e.bad),queue=items.filter(e=>e.cam);
(async()=>{
await Promise.all([0,1,2].map(async()=>{
 for(let o;o=queue.shift();){
   let {folder,cam,j,r}=o;
   const h=cam.meter,w=cam.width,y=Math.round((cam.top-.773)*h),height=Math.round(.199*h);
   const strip=await sharp(path.join(folder,j+'.png')).ensureAlpha().extract({left:0,top:y,width:w,height}).raw().toBuffer();
   let count=0,run=0,block=0;
   for(let i=0;i<strip.length;i+=4){
     const red=strip[i],green=strip[i+1],blue=strip[i+2];
     if(strip[i+3]>220&&red<78&&red>24&&red>=green+3&&green<64&&Math.abs(green-blue)<16&&Math.abs(red-blue)<26){
       ++count;run++;if(run>block)block=run;
     }else run=0;
     if(!((i/4+1)%w))run=0;
   }
   if(block>=h*.008&&count>55)r.bad.push([+j,count,block]);
   r.peak=Math.max(r.peak,block);r.n++;
 }
}));
fs.writeFileSync(out,JSON.stringify(rows,null,1));
for(const a of rows)console.log(a.id,a.n,'bad',a.bad.length,'longest',a.peak,'px',a.bad.sort((a,b)=>b[1]-a[1])[0]||'');
if(rows.some(e=>e.bad.length))process.exitCode=1;
})();
