'use strict'
const fs=require('fs'),path=require('path'),assert=require('assert/strict')
const {once}=require('events'),{spawn,spawnSync}=require('child_process')
const {createCanvas,loadImage}=require('@napi-rs/canvas')
const out=path.resolve(__dirname,'../..'),ff=process.env.FFMPEG||'ffmpeg',probe=ff.replace(/ffmpeg/i,'ffprobe')
const jobs=require('./schedule10.json').slice(0,3)
const file={Scene:'Amadeus-15s',Full:'Full-15s',Turn:'Turntable-360',Fitting:'Base-360',Shirt:'Shirt-360',Laboratory:'Labcoat-360',Winter:'Winter-360'}
const png=i=>String(i).padStart(3,'0')+'.png'
async function plate(job){
 const {dir,w,h}=job
 const board=createCanvas(w,h),ctx=board.getContext('2d')
 ctx.imageSmoothingQuality='high'
 const lab=await loadImage(path.join(__dirname,'lab.png'))
 const base=createCanvas(w,h),c=base.getContext('2d')
 const linear=c.createLinearGradient(0,0,w*.16,h)
 if(dir!=='Scene'){
  linear.addColorStop(0,'#cedce1');linear.addColorStop(.49,'#f4f5f3')
  linear.addColorStop(.82,'#f8f5ee');linear.addColorStop(.95,'#eae9e5');linear.addColorStop(1,'#d4dcdd')
 }else{
  linear.addColorStop(0,'#cfdee4');linear.addColorStop(.58,'#edf1f1');linear.addColorStop(1,'#e7e4e0')
 }
 c.fillStyle=linear;c.fillRect(0,0,w,h)
 const edge=ctx.createRadialGradient(w*.49,h*.39,h*.13,w*.5,h*.44,w*.75)
 edge.addColorStop(0,'#fffef900');edge.addColorStop(.54,'#e5eced04');edge.addColorStop(1,'#3445563b')
 const shadow=(x,y,rx,ry,opacity)=>{
  ctx.save();ctx.translate(x,y);ctx.scale(rx,ry)
  let g=ctx.createRadialGradient(0,0,0,0,0,1)
  g.addColorStop(0,'rgba(41,46,53,'+opacity+')');g.addColorStop(.5,'rgba(61,64,68,'+opacity*.52+')')
  g.addColorStop(1,'rgba(71,65,68,0)');ctx.fillStyle=g;ctx.fillRect(-1,-1,2,2);ctx.restore()
 }
 return (m)=>{
  if(dir==='Scene'){
   const {meter,x}=m.options
   const zoom=1.072+.000076*(meter-1940),dw=w*zoom*1.027,dh=h*zoom
   ctx.drawImage(lab,.5*(w-dw)+x*meter*.21,.42*(h-dh),dw,dh)
   ctx.fillStyle=edge;ctx.fillRect(0,0,w,h)
  }else{
   ctx.drawImage(base,0,0)
   if(dir!=='Scene'){
     // The unshod fitting mesh stops at the boot footbed. Use that plane for its own contact shadow.
     const meter=job.meter,ground=(m.options.top-(dir==='Fitting'?.01570041:0))*meter,scale=meter/1064
     const cx=(m.L[0]+m.R[0])/2
     shadow(cx+17*scale,ground+3.1*scale,meter*.256,21*scale,.175)
     shadow(cx+39*scale,ground+8.5*scale,meter*.352,26*scale,.052)
     for(let side of ['L','R']){
        const [x,y]=m[side],lift=Math.max(0,(ground-y)/meter-.074)
        const angle=(m.options.orbit!=null)?m.options.orbit*Math.PI/180+(side==='R'?-.110:.078):m.options.targets?.[side].heading||0
        const sn=Math.sin(angle),foreshort=Math.abs(sn)
        const W=scale*(53+64*foreshort+lift*450)
        const centre=x+sn*.04*meter
        shadow(centre,ground+.6*scale,W,scale*(9.9+lift*182),.34/(1+lift*46))
        for(let z of [-.039,.078]){
          shadow(x+z*sn*meter,ground,scale*(45+17*foreshort),scale*(4.8+140*lift),.26/(1+lift*95))
        }
     }
   }
  }
  return {board,ctx}
 }
}
function inspect(name,n,w,h){
  const a=spawnSync(probe,['-v','error','-count_frames','-show_entries','stream=width,height,duration,avg_frame_rate,nb_read_frames,codec_name','-of','json',name],{encoding:'utf8',windowsHide:true})
  if(a.status)throw Error(a.stderr)
  const spec=JSON.parse(a.stdout).streams[0]
  assert.equal(+spec.nb_read_frames,n);assert.equal(spec.width,w);assert.equal(spec.height,h)
  assert.equal(spec.avg_frame_rate,'30/1');assert(Math.abs(+spec.duration-n/30)<.0001)
  return spec
}
async function encode(job,source,review=false){
 const {dir,w,h}=job
 const label=job.title||file[dir],slug=job.tag||dir
 if(!label)throw Error('Unknown render '+dir)
 const frames=path.join(out,source,dir),meta=require(path.join(frames,'meta0.json')),n=Object.keys(meta).length
 const paint=await plate(job),video=path.join(out,label+'.mp4')
 let child
 if(!review){
   assert.equal(n,job.poses?job.poses.length:360)
   child=spawn(ff,['-v','error','-nostdin','-y','-f','rawvideo','-s',w+'x'+h,'-pix_fmt','rgba','-framerate','30','-i','pipe:0',
     '-vf','scale=out_color_matrix=bt709,format=yuv420p','-an','-c:v','libx264','-threads','6','-crf','13','-preset','fast','-g','30',
     '-color_primaries','bt709','-color_trc','bt709','-colorspace','bt709','-movflags','+faststart',video],{stdio:['pipe','inherit','inherit'],windowsHide:true})
 }
 const done=child&&once(child,'close')
 let id=0
 for(const key of Object.keys(meta)){
   if(review&&![0,53,60,77,93,154,228,301,413,449].includes(+key))continue
   const {board,ctx}=paint(meta[key])
   const frame=await loadImage(path.join(frames,png(key)))
   assert.equal(frame.width,w);assert.equal(frame.height,h)
   ctx.drawImage(frame,0,0)
   if(review)fs.writeFileSync(path.join(out,source,dir+'-'+png(key)),board.toBuffer('image/png'))
   else{
     const raw=board.data()
     await new Promise((yes,no)=>child.stdin.write(raw,err=>err?no(err):yes()))
     if(id++%90===0)console.log(dir,key)
   }
 }
 if(review)return
 child.stdin.end()
 const [rc]=await done
 if(rc)throw Error('encoder '+rc)
 const result=inspect(video,n,w,h)
 console.log(label,result.nb_read_frames,result.duration)
 fs.writeFileSync(path.join(out,'audit','decode-'+slug+'.json'),JSON.stringify(result,null,2))
}
async function run(){
 if(process.argv[2]==='--draft'){
   for(const j of jobs.slice(0,2))await encode({...j,w:j.w/2,h:j.h/2,meter:j.meter/2},'dev/'+process.argv[3],true)
 }else for(const j of jobs){
   if(process.argv.length>2&&!process.argv.includes(j.dir))continue
   await encode(j,'Frames')
 }
}
if(require.main===module)run().catch(e=>{console.error(e);process.exit(1)})
module.exports={encode,plate,inspect,file}
