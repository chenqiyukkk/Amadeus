'use strict'
// Inspection plates drawn exclusively from lossless 3D renders.
const fs=require('node:fs'),path=require('node:path'),{once}=require('node:events'),{spawn}=require('node:child_process')
const {createCanvas,loadImage}=require('@napi-rs/canvas')
const {inspect}=require('./cut10.cjs')
const studio=path.resolve(__dirname,'../..'),prior=process.env.BASE10
const out=n=>path.join(studio,n),png=n=>String(n).padStart(3,'0')+'.png'
const ff=process.env.FFMPEG||'ffmpeg'
const colour={slate:'#283542',soft:'#647181',wine:'#973943',hair:'#a45a51',rule:'#a6b2b7',white:'#fcfbf8'}
const cn='Microsoft YaHei',cnBold='Noto Sans SC',serif='Georgia',mono='Consolas'
function type(c,msg,x,y,n=21,colour='#30333a',font=cn,align='left',weight=400){
 c.save();c.fillStyle=colour;c.font=weight+' '+n+'px "'+font+'"';c.textAlign=align;c.fillText(msg,x,y);c.restore()
}
function segment(c,x,y,x1,y1,stroke,w=1){
 c.beginPath();c.moveTo(x,y);c.lineTo(x1,y1);c.strokeStyle=stroke;c.lineWidth=w;c.stroke()
}
function rect(c,x,y,w,h,fill){
 c.fillStyle=fill;c.fillRect(x,y,w,h)
}
function plate(w,h){
 const cv=createCanvas(w,h),c=cv.getContext('2d')
 c.imageSmoothingEnabled=true;c.imageSmoothingQuality='high'
 const g=c.createLinearGradient(0,0,0,h)
 for(const [v,tone] of [[0,'#d2dfe4'],[.19,'#e3ecef'],[.52,'#f5f6f3'],[.74,'#faf8f2'],[.94,'#e3e4df'],[1,'#e2e5e5']])g.addColorStop(v,tone)
 rect(c,0,0,w,h,g)
 return cv
}
function shadow(c,x,y,a,b,t){
 c.save()
 c.translate(x,y);c.scale(a,b)
 const g=c.createRadialGradient(0,0,0,0,0,1)
 g.addColorStop(0,'rgba(36,39,50,'+t+')')
 g.addColorStop(.53,'rgba(68,59,54,'+t*.41+')')
 g.addColorStop(1,'rgba(38,40,45,0)')
 rect(c,-1,-1,2,2,g)
 c.restore()
}
const metas=new Map()
async function character(c,folder,i,cx,floor,mpp,role='spin'){
 let log=metas.get(folder)
 if(!log){
   log=JSON.parse(fs.readFileSync(path.join(folder,'meta0.json')))
   metas.set(folder,log)
 }
 const m=log[i],opt=m.options,k=mpp/opt.meter
 const source=await loadImage(path.join(folder,png(i)))
 const x0=cx-source.width*k*.5,y0=floor-opt.top*mpp
 const y=floor-(role==='form'?.01570041*mpp:0)
 const mid=x0+(m.L[0]+m.R[0])*.5*k
 const orbit=opt.orbit
 shadow(c,mid+.017*mpp,y+4,mpp*.253,mpp*.019,.179)
 shadow(c,mid+.04*mpp,y+6,mpp*.33,mpp*.027,.057)
 for(let s of ['R','L']){
   let [x,fy]=m[s]
   x=x0+k*x
   let h=Math.sin(orbit!=null?orbit*Math.PI/180+(s==='R'?-.11:.078):(opt.targets?.[s].heading||0))
   let lift=Math.max(0,((floor-y0)-fy*k)/mpp-.074)
   shadow(c,x+.039*h*mpp,y,mpp*(.057+.06*Math.abs(h)),mpp*(.0093+lift*.21),.38/(1+lift*66))
   for(let d of [-.032,.082])shadow(c,x+d*h*mpp,y,mpp*(.041+.016*Math.abs(h)),mpp*(.005+.11*lift),.26/(1+lift*94))
 }
 c.drawImage(source,x0,y0,k*source.width,k*source.height)
}
async function movie(file,width,height,n,paint,posterName){
 const target=out(file+'.mp4'),p=spawn(ff,['-v','error','-nostdin','-y','-f','rawvideo','-s',width+'x'+height,'-pix_fmt','rgba','-framerate','30','-i','pipe:0',
    '-vf','scale=out_color_matrix=bt709,format=yuv420p','-an','-c:v','libx264','-threads','4','-crf','14','-preset','fast','-g','30',
    '-color_primaries','bt709','-color_trc','bt709','-colorspace','bt709','-movflags','+faststart',target],{stdio:['pipe','inherit','inherit'],windowsHide:true})
 const closed=once(p,'close'),cv=createCanvas(width,height),c=cv.getContext('2d')
 c.imageSmoothingQuality='high'
 try{
   for(let i=0;i<n;++i){
     await paint(c,i)
     if(posterName&&i===0)fs.writeFileSync(out(posterName+'.jpg'),cv.toBuffer('image/jpeg',96))
     const data=cv.data(); await new Promise((yes,no)=>p.stdin.write(data,e=>e?no(e):yes()))
     if(i%90===0)console.log(file,i)
   }
 }finally{p.stdin.end()}
 const [rc]=await closed
 if(rc)throw Error(file+' encoder '+rc)
 const report=inspect(target,n,width,height)
 fs.writeFileSync(out('audit/decode-'+file+'.json'),JSON.stringify(report,null,2))
}
function caption(c,cx,y,label,small,accent=false){
 type(c,label,cx,y,26,accent?colour.wine:colour.slate,cnBold,'center',600)
 type(c,small,cx,y+30,17,accent?colour.wine:colour.soft,mono,'center')
}
const cast=[
 ['Fitting','试衣底模','00   /   FITTING'],
 ['Shirt','单衬衫','01   /   SHIRT'],
 ['Turn','经典外套','02   /   CLASSIC'],
 ['Laboratory','白大褂','03   /   LAB COAT'],
 ['Winter','冬装','04   /   WINTER']
]
async function wardrobe(still=false){
 const w=2160,h=1200
 const bg=plate(w,h),g=bg.getContext('2d')
 segment(g,57,1086,w-57,1086,colour.rule,1.5)
 for(let i=0;i<5;++i) {
    let x=(i+.5)*432
    segment(g,x-9,1086,x+9,1086,i===2?colour.wine:colour.slate,3.5)
    caption(g,x,1135,cast[i][1],cast[i][2],i===2)
 }
 const paint=async(c,frame)=>{
    c.drawImage(bg,0,0)
    for(let i=0;i<5;i++){
      const key=cast[i][0]
      const folder=key==='Turn'?'Frames/Turn':'Frames/Outfits/'+key
      await character(c,out(folder),frame,(i+.5)*432,1040,622,i===0?'form':'spin')
    }
 }
 if(still){
    const a=createCanvas(w,h),c=a.getContext('2d');c.imageSmoothingQuality='high'
    await paint(c,0);fs.writeFileSync(out('Outfits.jpg'),a.toBuffer('image/jpeg',96))
    await paint(c,45);fs.writeFileSync(out('Outfits45.jpg'),a.toBuffer('image/jpeg',96))
    return
 }
 await movie('Wardrobe-360',w,h,360,paint,'Outfits')
}
async function dressFilm(){
 const w=2240,h=1120,bg=plate(w,h),g=bg.getContext('2d')
 const panels=[2,1,3,4]
 segment(g,53,1018,w-53,1018,colour.rule,1.5)
 for(const [i,k] of panels.entries()){
   let cx=(i+.5)*560
   segment(g,cx-9,1018,cx+9,1018,k===2?colour.wine:colour.slate,3.5)
   type(g,cast[k][1],cx,1079,27,k===2?colour.wine:colour.slate,cnBold,'center',600)
 }
 const paint=async(c,f)=>{
   c.drawImage(bg,0,0)
   for(const [i,k] of panels.entries()){
     const src=k===2?'Frames/Full':'Frames/Outfits/'+cast[k][0]+'/Motion'
     await character(c,out(src),f,(i+.5)*560+11,974,578)
   }
 }
 await movie('Wardrobe-15s',w,h,450,paint)
}
async function orbit(){
 const angles=[0,45,90,135,180,225,270,315],w=3232,h=1280
 const a=plate(w,h),c=a.getContext('2d')
 segment(c,54,1162,w-54,1162,colour.rule,1.6)
 for(const [j,angle] of angles.entries()){
   let cx=(j+.5)*w/angles.length
   await character(c,out('Frames/Turn'),angle,cx,1104,657)
   segment(c,cx-10,1162,cx+10,1162,j===0?colour.wine:colour.slate,3.5)
   type(c,angle+'°',cx,1232,33,j===0?colour.wine:colour.slate,mono,'center')
 }
 fs.writeFileSync(out('Turntable.jpg'),a.toBuffer('image/jpeg',96))
 const b=plate(2160,1200),g=b.getContext('2d')
 for(let [j,i] of [315,0,45,90,180].entries()){
    await character(g,out('Frames/Turn'),i,(j+.5)*432,1087,648)
    type(g,i+'°',(j+.5)*432,1167,27,j===1?colour.wine:colour.slate,mono,'center')
 }
 fs.writeFileSync(out('Preview.jpg'),b.toBuffer('image/jpeg',96))
}
async function compare(still=false){
 const w=1728,h=1440,bg=plate(w,h),g=bg.getContext('2d')
 segment(g,w/2,42,w/2,h-42,'#fcfcfa',2)
 for(let i=0;i<2;i++){
    const x=i*w/2+49
    type(g,i?'11':'10',x,85,46,i?colour.wine:colour.slate,serif)
    segment(g,x,105,x+56,105,i?colour.wine:colour.slate,2.5)
 }
 const paint=async(c,f)=>{
    c.drawImage(bg,0,0)
    await character(c,path.join(prior,'Frames/Full'),f,432,1400,840)
    await character(c,out('Frames/Full'),f,1296,1400,840)
 }
 if(still){
   const cv=createCanvas(w,h),c=cv.getContext('2d');c.imageSmoothingQuality='high'
   await paint(c,0)
   fs.writeFileSync(out('Compare-10-11.jpg'),cv.toBuffer('image/jpeg',96))
   return
 }
 await movie('Compare-10-11',w,h,450,paint,'Compare-10-11')
}
async function run(){
 const cmd=process.argv.slice(2),want=key=>!cmd.length||cmd.includes(key)
 if(want('orbit'))await orbit()
 if(want('compare'))await compare()
 if(want('wardrobe'))await wardrobe()
 if(want('dress'))await dressFilm()
 if(want('boards')){await wardrobe(true);await compare(true)}
}
if(require.main===module)run().catch(e=>{console.error(e);process.exitCode=1})
module.exports={type,segment,rect,plate,shadow,caption,character,colour,cast,mono,cn,cnBold,serif}
