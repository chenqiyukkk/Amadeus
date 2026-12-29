'use strict';
// Read unmodified source frames or the exact deployed image pages. No
// interpolation, secondary pose solver or postprocessing is used here.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const {spawn}=require('child_process'),{once}=require('events');
const lib=process.env.CANVAS_MODULES||path.resolve(__dirname,'../node_modules');
const {createCanvas,loadImage,GlobalFonts}=require(path.join(lib,'@napi-rs/canvas'));
const project=path.resolve(process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..'));
const reference=path.join(project,'avatar/offline-stage/atelier/reference');
for(const [file,face] of [['msyh.ttc','YaHei'],['msyhbd.ttc','YaHeiB'],['consola.ttf','Consolas']])
  GlobalFonts.registerFromPath('C:/Windows/Fonts/'+file,face);
const read=x=>JSON.parse(fs.readFileSync(x,'utf8')),sha=buf=>crypto.createHash('sha256').update(buf).digest('hex');
const val=(k,d)=>process.argv.slice(2).find(v=>v.startsWith('--'+k+'='))?.slice(k.length+3)??d;
const folder=path.resolve(val('out','review'));
const raw=val('raw')&&path.resolve(val('raw'));
const dir=path.resolve(val('pack',path.join(project,'avatar/offline-stage/ensemble')));
const actions=require('../planning/actions.json');
fs.mkdirSync(folder,{recursive:true});
const {DESIGN,HEIGHT}=require('../performance/performances.cjs');
const takes=new Map(),pages=new Map();
let book=null,fd=0,offset=[],idx=null,receipt;
function open(){
   if(raw||book)return;
   receipt=read(path.join(dir,'manifest.json'));
   const data=fs.readFileSync(path.join(dir,'player.js'),'utf8');
   assert.equal(sha(data).toUpperCase(),receipt.playerSHA256);
   const str=data.split('const book=')[1].split(';\n')[0];
   book=JSON.parse(str);
   assert(book.design===DESIGN&&book.height===HEIGHT);
   fd=fs.openSync(path.join(dir,'frames.pak'),'r');
   const buf=Buffer.alloc(receipt.indexBytes);
   assert.equal(fs.readSync(fd,buf,0,buf.length,0),buf.length);
   assert.equal(sha(buf).toUpperCase(),receipt.indexSHA256);idx=buf;
   assert.equal(buf.toString('ascii',0,8),'AMD2WebP');
   let n=buf.length;
   for(let i=0;i<receipt.pages;i++){
      offset.push(n);n+=buf.readUInt32LE(24+i*36);
   }
   assert.equal(n,receipt.archiveBytes);
   offset.push(n);
}
function take(wear,id,lo=false){
   if(!raw){open();const score=lo&&book.compact?book.compact:book;const clip=score.wardrobe[wear][id];return {clip,n:clip.frames.length-1,ppu:score.ppu}}
   const name=path.join(raw,wear,id);
   if(!takes.has(name)){
     const a=read(path.join(name,'take.json'));assert(!a.preview);
     takes.set(name,{...a,n:a.clip.poses.length-1,ppu:a.cam.meter});
   }
   return takes.get(name);
}
async function page(n){
   if(!pages.has(n)){
     const size=offset[n+1]-offset[n],buf=Buffer.alloc(size);
     assert.equal(fs.readSync(fd,buf,0,size,offset[n]),size);
     assert.equal(sha(buf),idx.toString('hex',28+36*n,60+36*n));
     const image=await loadImage(buf);
     pages.set(n,image);
     while(pages.size>7)pages.delete(pages.keys().next().value);
   }
   return pages.get(n);
}
async function frame(wear,id,index,lo=false){
   const {cam,clip,n,ppu}=take(wear,id,lo),i=Math.max(0,Math.min(n,index));
   if(raw){
     const img=await loadImage(path.join(raw,wear,id,i+'.png')),p=clip.poses[i];
     return {img,area:[0,0,cam.width,cam.height,-cam.width*.5,-cam.top*ppu],distance:p.distance||0,look:p.look,ppu,i};
   }
   const cell=clip.frames[i],img=await page(cell.page);
   return {img,area:cell.rect,distance:cell.walk?.[0]||0,look:cell.walk?.[1]||0,ppu,i};
}
function actor(c,f,x,ground,size,shade=true){
   const [a,b,w,h,u,v]=f.area;
   const s=size/(f.ppu*HEIGHT);
   c.save();
   c.imageSmoothingEnabled=true;c.imageSmoothingQuality='high';
   c.translate(x,ground);
   if(shade){
      c.save();c.scale(size/4301,size/4301*.093);
      const brush=c.createRadialGradient(0,0,0,0,0,511);
      brush.addColorStop(0,'#21141449');brush.addColorStop(.58,'#21141420');brush.addColorStop(1,'#21141400');
      c.fillStyle=brush;c.fillRect(-511,-511,1022,1022);c.restore();
   }
   c.drawImage(f.img,a,b,w,h,u*s,v*s,w*s,h*s);c.restore();
}
function encoder(name,w,h,fps=30){
  const file=path.join(folder,name);
  const ff=spawn('ffmpeg',['-hide_banner','-loglevel','error','-y','-f','rawvideo','-pixel_format','rgba','-video_size',w+'x'+h,'-framerate',String(fps),'-i','pipe:0','-an','-vf','scale=out_color_matrix=bt709:out_range=tv,format=yuv420p','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-c:v','libx264','-crf','15','-preset','veryfast','-threads','4','-movflags','+faststart',file],{stdio:['pipe','inherit','inherit'],windowsHide:true});
  const exit=once(ff,'close');
  return {
    async write(c){if(!ff.stdin.write(c.data()))await once(ff.stdin,'drain')},
    async end(){ff.stdin.end();const [r]=await exit;if(r)throw Error('Encoder exit '+r)}
  };
}
function canvas(width,height){
  const layer=createCanvas(width,height),c=layer.getContext('2d');
  c.imageSmoothingEnabled=true;c.imageSmoothingQuality='high';
  const text=(msg,x,y,size=24,color='#2e2c32',face='YaHei',align='left')=>{
    c.fillStyle=color;c.font=size+'px '+face;c.textAlign=align;c.textBaseline='middle';c.fillText(msg,x,y);
  };
  const fill=(x,y,w,h,color)=>{c.fillStyle=color;c.fillRect(x,y,w,h)};
  const still=name=>fs.writeFileSync(path.join(folder,name+'.png'),layer.toBuffer('image/png'));
  return {layer,c,text,fill,still};
}
function close(){if(fd)fs.closeSync(fd);fd=0;pages.clear()}
module.exports={open,close,encoder,canvas,read,sha,take,frame,actor,project,reference,dir,raw,folder,val,actions,DESIGN,HEIGHT,loadImage};
