'use strict';
// Measure the silhouette on the trailing side of the body in real, cropped
// RGBA frames. The pivot is projected each frame, so a translation or small
// bounce of the head does not masquerade as a change in the hair envelope.
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp');sharp.cache(false);sharp.concurrency(1);
const [folder,out,ids='all',mode='classic,lab']=process.argv.slice(2);
const {abs,ceil,floor,round,min,max,sign}=Math;
const fixed=v=>Math.round(1000*v)/1000;
const wanted=ids==='all'?Array.from({length:6},(_,i)=>['stride_l'+(i+1),'stride_r'+(i+1)]).flat():ids.split(',');
async function trace(dir,id,wear){
 const meta=JSON.parse(fs.readFileSync(path.join(dir,'take.json'))),{cam,clip,frames}=meta;
 const R=cam.meter,T=440/R,D=sign(clip.steps),list=[];
 assert.equal(clip.poses.length,Object.keys(frames).length);
 assert(!meta.preview&&D);
 for(const [i,p] of clip.poses.entries()){
   const f=frames[i],[cx,cy]=f.pivot;
   const x0=max(0,floor(cx-.313*R)),y0=max(0,floor(cy+.079*R));
   const w=min(ceil(.626*R),cam.width-x0),h=ceil(.435*R);
   const data=await sharp(path.join(dir,i+'.png')).extract({left:x0,top:y0,width:w,height:h}).ensureAlpha().raw().toBuffer();
   const strips=[[],[],[],[]],lengths=[],bottom=[];
   const held=abs(p.look)>75&&abs(p.yaw)>77;
   for(let y=0;y<h;y++){
     const v=(y+y0-cy)/R;
     let edge=-1,pixels=0,tip=0;
     for(let c=0;c<w;c++){
        const j=D>0?c:w-1-c,x=(cx-j-x0)*D;
        if(x<.009*R)break;
        const n=(y*w+j)*4,r=data[n],g=data[n+1],b=data[n+2];
        if(data[n+3]<160||r-g<=13||r<36||r>172||g>86||b>81)continue;
        if(edge<0)edge=x*T;
        tip+=x*T;pixels++;
     }
     if(pixels<=2)continue;
     if(v>.114&&v<.161)strips[0].push(edge);
     if(v>.195&&v<.248)strips[1].push(edge);
     if(v>.285&&v<.335)strips[2].push(edge);
     if(v>.357&&v<.394)strips[3].push(edge);
     if(v>.328)lengths.push(v*440);
     if(v>.375&&v<.421)bottom.push(tip/pixels);
   }
   function estimate(x){if(!x.length)return null;x.sort((a,b)=>a-b);const n=floor(x.length*.15);return fixed(x.slice(n,x.length-n).reduce((a,b)=>a+b,0)/(x.length-2*n))}
   const rows=strips.map(estimate);
   const phase=p.phase;
   const flow=(p.flow||[]).map(x=>fixed(x*.36));
   list.push({i,phase:fixed(phase),look:fixed(p.look),turn:fixed(p.yaw),held,flow,
      root:rows[0],back:rows[1],mid:rows[2],low:rows[3],end:estimate(bottom),length:lengths.length?fixed(max(...lengths)):null});
 }
 const jump=[],wraps=[],missing=[];
 for(const [i,p] of list.entries()){
    if(!i)continue;
    const q=list[i-1];
    if(p.phase+1.e-3<q.phase)wraps.push([i,q.phase,p.phase]);
    if(!p.held||!q.held)continue;
    if([p.root,q.root,p.back,q.back,p.mid,q.mid,p.low,q.low].includes(null)){missing.push(i);continue;}
    jump.push({i,mid:fixed(abs(p.mid-q.mid)),low:fixed(abs(p.low-q.low)),
      root:fixed(abs(p.root-q.root)),tip:p.end&&q.end?fixed(abs(p.end-q.end)):0});
 }
 const peak=k=>jump.length?jump.reduce((a,b)=>a[k]>b[k]?a:b):null;
 const samples=list.filter(c=>c.held&&c.mid!==null);
 const span=samples.length?fixed(max(...samples.map(x=>x.mid))-min(...samples.map(x=>x.mid))):null;
 return {wear,id,samples:samples.length,missing,wraps,span,mid:peak('mid'),low:peak('low'),tip:peak('tip'),list};
}
(async()=>{
 const rows=[];
 for(const wear of mode.split(','))for(const id of wanted){
   const data=await trace(path.join(folder,wear,id),id,wear);rows.push(data);
 }
 const peak=key=>{const ok=rows.filter(r=>r[key]);if(!ok.length)return null;const v=ok.reduce((a,b)=>a[key][key]>b[key][key]?a:b);return {id:v.id,wear:v.wear,frame:v[key].i,px:v[key][key]}};
 const stats={clips:rows.length,frames:rows.reduce((a,b)=>a+b.list.length,0),held:rows.reduce((a,b)=>a+b.samples,0),
   missing:rows.reduce((a,b)=>a+b.missing.length,0),wraps:rows.reduce((a,b)=>a+b.wraps.length,0),mid:peak('mid'),low:peak('low'),tip:peak('tip')};
 fs.writeFileSync(out,JSON.stringify({method:'Visible rear red silhouette heights registered to the head joint in pixels at 440 px/m. Held means absolute head yaw >75 and body yaw >77. Flow is in mm. One-step walks never hold a full side pose.',stats,rows}));
 console.log(stats);
 if(stats.wraps||stats.missing)process.exitCode=1;
})().catch(e=>{console.error(e.stack);process.exitCode=1});
