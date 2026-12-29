// Build short immutable WebP pages. The desktop loads just the current pages,
// never a WebGL scene, the master PNGs or a directory supplied by a web page.
'use strict';
const fs=require('fs'),path=require('path'),crypto=require('crypto'),{fork}=require('child_process');
const {min,max,ceil,floor,round,abs}=Math;
const opts=key=>process.argv.slice(2).find(s=>s.startsWith('--'+key+'='))?.split('=').slice(1).join('=');
const required=key=>{const v=opts(key);if(!v)throw Error('Provide --'+key+'=');return v};
const read=f=>JSON.parse(fs.readFileSync(f,'utf8'));
const arg=opts('job'),sha=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const src=path.resolve(required('source')),out=path.resolve(required('out'));
const pixelBudget=+(opts('pixels')||3600000),quality=opts('quality')||'exact';
const {schedule,DESIGN,HEIGHT,quantum}=require('./performances.cjs');
const patchKeys=['shut','small','mid','wide','lid','half','left','right','up','down'];
const engine=sha(fs.readFileSync(__filename))+'-'+quality+'-'+pixelBudget;
const short=n=>Math.round(100*n)/100;
const even=n=>ceil(n*.5)*2,align=n=>ceil(n*.25)*4;
const visit=(fh)=>{const q=read(fh);if(q.version!==2||!q.cam.capture)throw Error('Not a production take: '+fh);return q};
function cell(alpha,w,h,n,channel=4){
 let l=w,r=-1,t=h,b=-1;
 const pix=new Uint32Array(alpha.buffer,alpha.byteOffset,w*h);
 for(let y=0,i=0;y<h;y++){
   const end=i+w;
   for(;i<end;i++){
     if((pix[i]>>>24)!==0){
       if(y<t)t=y;
       b=y;
       const x=i-(end-w);if(x<l)l=x;if(x>r)r=x;
     }
   }
 }
 if(l<=1||r>=w-2||t<=2||b>=h-2||r<l||b<t)throw Error('Clipped pose '+n+' ('+[l,t,r,b]+') on '+[w,h]);
 return [l-2,t-2,r-l+5,b-t+5];
}
function inks(data,stride,rectangle){
 const [name,x,y,w,h,u,v]=rectangle;
 let left=w,right=-1,top=h,bottom=-1;
 for(let j=0;j<h;j++){
   let a=(stride*(y+j)+x)*4,b=(stride*(v+j)+u)*4;
   for(let i=0;i<w;i++,a+=4,b+=4){
     // Exclude the very outer sampling ring. Different scissor edges can be
     // rounded one colour level differently on different D3D drivers.
     if(i<2||j<2||i>=w-2||j>=h-2)continue;
     if(Math.max(abs(data[a]-data[b]),abs(data[a+1]-data[b+1]),abs(data[a+2]-data[b+2]))>7&&
         data[a+3]>230&&data[b+3]>230){
       if(i<left)left=i;if(i>right)right=i;if(j<top)top=j;if(j>bottom)bottom=j;
     }
   }
 }
 if(right<left||bottom<top)return null;
 if(!patchKeys.includes(name))throw Error('Unknown expression');
 const p=3,a=max(0,left-p),b=max(0,top-p),c=min(w,right+p+1),d=min(h,bottom+p+1);
 return [patchKeys.indexOf(name),x+a,y+b,c-a,d-b,u+a,v+b];
}
function blit(dst,stride,x,y,source,sstride,u,v,w,h){
 for(let j=0;j<h;j++){
    const i=((v+j)*sstride+u)*4;
    source.copy(dst,((y+j)*stride+x)*4,i,i+4*w);
 }
}
async function makeTile(sharp,dir,take,i){
 const {cam,clip,frames}=take,meta=frames[i],pose=clip.poses[i];
 const {data,info}=await sharp(path.join(dir,i+'.png')).ensureAlpha().raw().toBuffer({resolveWithObject:true});
 const [W,H,ppu]=meta.stage;
 if(info.width!==W||info.height<H||cam.meter!==ppu||info.channels!==4)throw Error('Invalid frame layout');
 const rect=cell(data,W,H,dir+'/'+i);
 const layers=meta.patches.map(entry=>inks(data,W,entry)).filter(Boolean);
 const [u,v,w,h]=rect;
 const width=align(w+6);
 let row=0,tx=3,ty=h+5;
 const regions=[];
 for(const [key,x,y,r,s,sx,sy] of layers){
   if(tx+r>width-3){ty+=row+4;tx=3;row=0}
   regions.push({key,x,y,r,s,sx,sy,tx,ty});
   if(r+tx>width)throw Error('Expression outside tile');
   row=max(s,row);tx+=r+4;
 }
 const height=even(ty+row+3);
 const frame={rect:[0,0,w,h,short(u-W/2),short(v-cam.top*ppu)],patches:[]};
 if(meta.hand&&['reach','store','offer','return_file'].includes(clip.id))
    frame.hand=[short(meta.hand[0]-W/2),short(meta.hand[1]-cam.top*ppu)];
 if(meta.mPhoneme>.015)frame.open=short(meta.mPhoneme);
 if(meta.blink>.01)frame.blink=short(meta.blink);
 if(clip.steps)frame.walk=[short(pose.distance),short(pose.look),short(pose.yaw),pose.support];
 const eyeX=(meta.eyeA[0]+meta.eyeB[0])*.5-W*.5;
 frame.eyes=[round(eyeX),round((meta.eyeA[1]+meta.eyeB[1])*.5-cam.top*ppu)];
 return {data,frame,W,width,height,rect,regions};
}
async function savePage(sharp,folder,index,frames,items){
 const width=items.reduce((n,t)=>n+t.width,0),height=max(...items.map(t=>t.height));
 if(width*height>8800000||width>4096||height>4096)throw Error('Page is too large '+width+'x'+height);
 const pixels=Buffer.alloc(width*height*4);
 let offset=0;
 for(const {data,W,width:w,rect,frame,regions} of items){
   const [x,y,r,s]=rect;
   frame.page=index;frame.rect[0]=offset+3;frame.rect[1]=2;
   blit(pixels,width,offset+3,2,data,W,x,y,r,s);
   for(const box of regions){
      const {key,x,y,r,s,sx,sy,tx,ty}=box;
      blit(pixels,width,tx+offset,ty,data,W,sx,sy,r,s);
      frame.patches.push([key,tx+offset,ty,r,s,x-rect[0],y-rect[1]]);
   }
   frames.push(frame);offset+=w;
 }
 const webp=await sharp(pixels,{raw:{width,height,channels:4}})
   .webp(quality==='exact'?{lossless:true,effort:2}:{quality:+quality,smartSubsample:true,alphaQuality:100,effort:3})
   .toBuffer();
 const buf=await sharp(webp).ensureAlpha().raw().toBuffer();
 if(buf.length!==pixels.length)throw Error('Failed to read back WebP');
 if(quality==='exact'&&!buf.equals(pixels)){
    for(let i=0;i<buf.length;i+=4){
      if(buf[i+3]!==pixels[i+3]||buf[i+3]&&(buf[i]!==pixels[i]||buf[i+1]!==pixels[i+1]||buf[i+2]!==pixels[i+2]))
        throw Error('WebP changed a visible pixel');
    }
 }
 fs.writeFileSync(path.join(folder,index+'.webp'),webp);
 return [width,height,webp.length,sha(webp)];
}
async function packClip(sharp,key){
 const dir=path.join(src,key),take=visit(path.join(dir,'take.json'));
 const clip=take.clip;
 const dest=path.join(out,key),receipt=path.join(dest,'clip.json');
 const nums=Object.keys(take.frames).map(Number).sort((a,b)=>a-b);
 if(take.preview&&!opts('test'))throw Error('Refusing a sparse take in production');
 if(!take.preview&&(nums.length!==clip.poses.length||nums.some((n,i)=>n!==i)))throw Error('Incomplete take '+key);
 if(fs.existsSync(receipt)){
   const saved=read(receipt);
   if(saved.engine!==engine||saved.idHash!==take.idHash||saved.ppu!==take.cam.meter)throw Error('Changed source '+key);
   return {name:key,count:saved.frames.length,bytes:saved.bytes,cached:true};
 }
 fs.mkdirSync(dest,{recursive:true});
 let queue=[],w=0,h=0;const pages=[],frames=[];
 const flush=async()=>{
   pages.push(await savePage(sharp,dest,pages.length,frames,queue));w=h=0;queue=[];
 };
 for(const n of nums){
    const t=await makeTile(sharp,dir,take,n);
    if(w&&((w+t.width)*max(h,t.height)>pixelBudget||w+t.width>4016||queue.length>=9))await flush();
    queue.push(t);w+=t.width;h=max(h,t.height);
 }
 if(queue.length)await flush();
 const bytes=pages.reduce((sum,p)=>sum+p[2],0);
 const ready={id:clip.id,wear:take.wear,engine,idHash:take.idHash,ppu:take.cam.meter,bytes,
    seconds:clip.seconds,fps:clip.fps,steps:clip.steps,preview:take.preview,pages,frames};
 fs.writeFileSync(receipt,JSON.stringify(ready));
 return {name:key,count:frames.length,bytes,peak:max(...pages.map(p=>p[0]*p[1]))};
}
if(arg==='worker'){
 const sharp=require(process.env.SHARP_PATH||'sharp');
 sharp.cache(false);sharp.concurrency(1);
 process.on('message',async key=>{
   if(!key){process.disconnect();return;}
   try{process.send(await packClip(sharp,key))}
   catch(e){process.send({error:e.stack});process.disconnect()}
 });
}else{
 const match=opts('clips')?.split(',')||schedule.map(a=>a[0]);
 const runs=(opts('wear')||'classic,lab').split(',').flatMap(c=>match.map(id=>c+'/'+id));
 const now=Date.now();
 let done=0,total=0,frames=0,bad=false;
 fs.mkdirSync(out,{recursive:true});
 const work=runs.slice();
 function runner(){
   const w=fork(__filename,[...process.argv.slice(2),'--job=worker'],{windowsHide:true});
   const next=()=>w.send((!bad&&work.shift())||'');
   w.on('message',m=>{
     if(m.error){bad=true;console.error(m.error);process.exitCode=1;return;}
     done++;total+=m.bytes;frames+=m.count;
     if(done%4===0||runs.length<9||done===runs.length)
      console.log(done+'/'+runs.length,m.name,frames,'frames',round(total/1048576)+'MiB',round((Date.now()-now)/1000)+'s');
     next();
   });
   w.on('exit',code=>{if(code){process.exitCode=1;bad=true}});
   next();
 }
 for(let i=0;i<min(+(opts('jobs')||4),runs.length);i++)runner();
}
