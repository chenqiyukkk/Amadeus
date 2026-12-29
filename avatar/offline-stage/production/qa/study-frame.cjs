'use strict';
// Exercise every camera position using the released drawing function. Canvas
// geometry only. No browser, driver or real files have to be shown.
const vm=require('vm'),fs=require('fs'),path=require('path'),assert=require('assert/strict');
const root=path.resolve(process.argv[2]||'stage','avatar/offline-stage/studio');
const read=name=>fs.readFileSync(path.join(root,name),'utf8');
const cache=new Map();
const noop=()=>{};
let w=1,h=1,base=null,rows=0,errors=[],minimum=1e9,peak=null,xScale,yScale;
const ctx=new Proxy({
 setTransform(dx,b,c,dy,x,y){this.bounds=null;xScale=1;yScale=1;base=[0,0]},
 save(){this.stack??=[];this.stack.push([base.slice(),xScale,yScale])},
 restore(){[base,xScale,yScale]=this.stack.pop()},
 translate(x,y){base[0]+=x*xScale;base[1]+=y*yScale},
 scale(x,y){xScale*=x;yScale*=y},
 createRadialGradient(){return {addColorStop:noop}},
 drawImage(b,sx,sy,sw,sh,x,y,dx,dy){
    const left=base[0]+x*xScale,right=left+dx*xScale,top=base[1]+y*yScale,bottom=top+dy*yScale;
    if(!this.bounds)this.bounds=[left,top,w-right,h-bottom];
 }
},{get:(o,k)=>k==='stack'||k==='bounds'?o[k]:(o[k]??noop)});
const element={getContext:()=>ctx,getBoundingClientRect:()=>({width:w,height:h}),get clientWidth(){return w},get clientHeight(){return h}};
class Image{
 removeAttribute(){}
 set src(url){
   const title=url.split('/').pop()?.split('.')[0];
   if(!url||!cache.has(title))return;
   const [,x,y]=cache.get(title);this.naturalWidth=x;this.naturalHeight=y;
   this.onload?.();
 }
}
const sandbox={window:{},Image,devicePixelRatio:1};
vm.runInNewContext(read('catalog.js'),sandbox);
vm.runInNewContext(read('paper.js'),sandbox);
const d=sandbox.window.AMADEUS_STUDY;
for(const t of d.images)cache.set(t[0],t);
const reader=sandbox.window.studyPaper(d,element,element,x=>{throw Error(x)},noop);
(async()=>{
for([w,h] of [[360,435],[390,498],[460,708],[637,554],[789,650],[924,708],[1130,892],[1480,1080]])for(const wear of ['classic','lab']){
 for(const {id} of d.actions)for(const zoom of [false,true]){
  const a=d.cuts[wear][id];
  for(let i=0;i<a.frames.length;i++){
      const args={wear,id,i,voice:-1,blink:0,zoom,shortcut:false,walking:false,offset:0};
      let ok=reader.draw(args);
      if(!ok){await Promise.resolve();await Promise.resolve();ok=reader.draw(args)}
      assert(ok&&ctx.bounds);
      const padding=Math.min(...ctx.bounds.slice(0,zoom?3:4));
      if(padding<minimum){
        minimum=padding;
        peak={id,i,w,h,wear,zoom,bounds:ctx.bounds.map(t=>+t.toFixed(2))};
      }
      if(padding<0)errors.push({id,i,w,h,wear,zoom,padding});
      rows++;
  }
 }
}
console.log(rows,'framing checks. Outside',errors.length,'Minimum clearance',minimum.toFixed(2),JSON.stringify(peak));
if(errors.length)console.log(errors.slice(0,3));
assert.equal(errors.length,0);
})().catch(e=>{console.error(e.stack);process.exitCode=1});
