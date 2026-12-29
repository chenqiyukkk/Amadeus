'use strict';
// Native gallery. One stationary camera per clip, including the cover frame.
// Both variants are made entirely from verified, final performance pages.
const fs=require('fs'),path=require('path'),crypto=require('crypto'),assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp');
const val=(k,d)=>process.argv.slice(2).find(s=>s.startsWith('--'+k+'='))?.slice(k.length+3)??d;
const out=path.resolve(val('root',process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..')));
const folder=path.join(out,'avatar/offline-stage/ensemble');
if(!val('pack'))process.argv.push('--pack='+folder);
if(!val('out'))process.argv.push('--out='+folder);
assert(!val('raw'),'Use bound pages');
const {take,frame,close,dir,canvas,actions:keys}=require('../qa/review.cjs');
const base=JSON.parse(fs.readFileSync(path.join(dir,'manifest.json')));
const digest=data=>crypto.createHash('sha256').update(data).digest('hex').toUpperCase();
const publish=(dest,data)=>{fs.mkdirSync(path.dirname(dest),{recursive:true});const tmp=dest+'.next-'+process.pid;fs.writeFileSync(tmp,data,{flag:'wx'});fs.renameSync(tmp,dest)};
const {floor,round,min,max,ceil}=Math;
const w=360,h=224,cols=7,rows=Math.ceil(keys.length/cols);
const tileW=270,tileH=168,across=6,gap=2;
const targets=[],previews=[],buffers=[Buffer.from('AMDbooks','ascii')];
let bytes=buffers[0].length;
sharp.cache(false);sharp.concurrency(1);
const pick=[
  .48,.45,.515,.56,.49,.50,.39,.48,.54,.42,
  .54,.50,.51,.52,.52,.45,.50,.45,.51,.54,
  .53,.47,.43,.47,.50,.49,.54,.54,.48,.51,
  .52,.52,.56,.55,.47,.56,.52,.46,.51,.40,
  .43,.53,.56,.51,.43,.38,.725,.55,.57
];
assert.equal(pick.length,keys.length);
function camera(id,clip,ppu){
 const edge=clip.frames.map(f=>f.rect);
 // At tile size a profile should remain legible through the turn.
 // Match the framing of the other travelling arm/torso gestures.
 const foot=(id==='point_down'?.666:['hands_on_hips','dance','spin','adjust_tie','check_time','balance'].includes(id)?.812:
     ['nod','wink','shake_head','look_left','look_right','tilt_head','sigh','shush'].includes(id)?1.125:.954)*ppu;
 const x0=min(...edge.map(r=>r[4])),x1=max(...edge.map(r=>r[4]+r[2])),y0=min(...edge.map(r=>r[5]));
 const scale=min((w-30)/(x1-x0),(h-10)/(-y0-foot));
 const x=w/2-(x1+x0)/2*scale;
 const y=scale*(-y0)+10;
 assert(scale>0&&x0*scale+x>=13&&x1*scale+x<=w-13);
 return {x,y,scale};
}
function render(c,f,cam){
 const [a,b,u,v,dx,dy]=f.area;
 c.drawImage(f.img,a,b,u,v,cam.x+dx*cam.scale,cam.y+dy*cam.scale,u*cam.scale,v*cam.scale);
}
async function album(wear){
 const coverSheet=canvas(w*cols,h*rows),index=[];
 for(const [pos,key] of keys.entries()){
    const {clip,n:last,ppu}=take(wear,key.id);
    assert.equal(clip.seconds,key.seconds);
    const n=round(key.seconds*15),cover=round(pick[pos]*n);
    assert(n>0&&cover<n);
    const cam=camera(key.id,clip,ppu);
    const {layer,c}=canvas((tileW+gap*2)*across,(tileH+gap*2)*ceil(n/across));
    const frames=Array.from({length:n},(_,i)=>round(i*last/n));
    for(const [i,at] of frames.entries()){
       const f=await frame(wear,key.id,at);
       if(i===cover){
         const ctx=coverSheet.c,x=(pos%cols)*w,y=floor(pos/cols)*h;
         ctx.save();ctx.translate(x,y);ctx.beginPath();ctx.rect(0,0,w,h);ctx.clip();
         render(ctx,f,cam);ctx.restore();
       }
       const x=(i%across)*(tileW+gap*2)+gap,y=floor(i/across)*(tileH+gap*2)+gap;
       c.save();c.translate(x,y);c.scale(tileW/w,tileH/h);
       c.beginPath();c.rect(0,0,w,h);c.clip();
       render(c,f,cam);c.restore();
       // Extend two pixels below the crop to eliminate fringes at high DPI.
       c.drawImage(layer,x,y+tileH-1,tileW,1,x,y+tileH,tileW,gap);
    }
    const png=await sharp(Buffer.from(c.getImageData(0,0,layer.width,layer.height).data),{raw:{width:layer.width,height:layer.height,channels:4}})
       .png({compressionLevel:6,palette:true,colours:240,effort:2,dither:0}).toBuffer();
    assert(png.length<5000000);
    previews.push({id:key.id,wear,n,ms:round(1000*key.seconds),start:bytes,bytes:png.length,digest:digest(png),cover,frames});
    index.push({id:key.id,frame:frames[cover]});
    bytes+=png.length;buffers.push(png);
    if(pos%8===7)console.log(wear,pos+1,Math.round(bytes/1048576*10)/10,'MiB');
 }
 const img=await sharp(Buffer.from(coverSheet.c.getImageData(0,0,w*cols,h*rows).data),{raw:{width:w*cols,height:h*rows,channels:4}}).png({compressionLevel:8}).toBuffer();
 publish(path.join(folder,'gestures-'+wear+'.png'),img);
 targets.push({wear,hash:digest(img),bytes:img.length});
 if(val('proof'))await sharp(img).flatten({background:'#edf0f2'}).resize(1248).png().toFile(path.resolve(val('proof')+'-'+wear+'.png'));
 const walk=take(wear,'stride_r3');
 const imgWalk=canvas(w,h),f=await frame(wear,'stride_r3',Math.round(walk.n*.49));
 render(imgWalk.c,f,camera('spin',walk.clip,walk.ppu));
 const thumb=await sharp(Buffer.from(imgWalk.c.getImageData(0,0,w,h).data),{raw:{width:w,height:h,channels:4}}).png().toBuffer();
 publish(path.join(out,'avatar/offline-stage/studio/stroll-'+wear+'.png'),thumb);
 return index;
}
(async()=>{
 const classic=await album('classic'),lab=await album('lab');close();assert.deepEqual(classic,lab);
 assert.equal(bytes,buffers.reduce((sum,b)=>sum+b.length,0));
 const pins=(field,fn,string=false)=>'        internal static readonly '+(string?'string':'int')+'[] '+field+' = new '+(string?'string':'int')+'[] { '+previews.map(fn).join(', ')+' };';
 const cs=['// Generated by posters.cjs from a verified motion pack.','namespace Amadeus {','    internal static class GesturePosters {',
 '        internal const int Width = '+w+', Height = '+h+', Columns = '+cols+', Rows = '+rows+';',
 '        internal const string Classic = "'+targets[0].hash+'", Lab = "'+targets[1].hash+'";',
 '        internal static readonly string[] Keys = new string[] { '+keys.map(k=>'"'+k.id+'"').join(', ')+' };',
 '        internal const int TileW = '+tileW+', TileH = '+tileH+', Across = '+across+', Bleed = '+gap+', MotionBytes = '+bytes+';',
 pins('Starts',p=>p.start),pins('Counts',p=>p.n),pins('Covers',p=>p.cover),pins('Millis',p=>p.ms),
 pins('Hashes',p=>'"'+p.digest+'"',true),'    }','}',''].join('\r\n');
 publish(path.join(folder,'gestures-motion.pak'),Buffer.concat(buffers));
 publish(path.join(folder,'gestures.json'),JSON.stringify({rig:base.rig,player:base.playerSHA256,targets,w,h,cols,rows,images:classic,
    motion:{tileW,tileH,across,gap},previews},null,2)+'\n');
 publish(path.join(out,'desktop/GesturePosters.cs'),cs);
 console.log('motions',previews.length,'frames',previews.reduce((n,p)=>n+p.n,0),'bytes',bytes);
})().catch(e=>{close();console.error(e);process.exitCode=1});
