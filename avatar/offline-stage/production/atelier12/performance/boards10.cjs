'use strict'
const {type,segment,rect,plate,shadow,caption,character,colour,cast,mono,cn,cnBold,serif}=require('./review10.cjs')
const {createCanvas,loadImage}=require('@napi-rs/canvas'),path=require('path'),fs=require('fs')
const root=path.resolve(__dirname,'../..')
const out=k=>path.join(root,k),from=(d,j)=>path.join(d,String(j).padStart(3,'0')+'.png')
const jpg=(cv,n,quality=96)=>fs.writeFileSync(out(n+'.jpg'),cv.toBuffer('image/jpeg',quality))
const prior=process.env.BASE10
async function details(){
 const w=2240,h=1330,cv=createCanvas(w,h),c=cv.getContext('2d')
 rect(c,0,0,w,h,'#fcfbf8')
 type(c,'10',57,147,48,colour.slate,serif,'center')
 type(c,'11',57,750,48,colour.wine,serif,'center')
 segment(c,34,169,80,169,colour.slate,3)
 segment(c,34,773,80,773,colour.wine,3)
 const cuts=[[0,540,289,572,'肩线和衬衫'],[156,307,178,464,'抬手和袖口'],[301,538,239,575,'交叠的双臂'],[60,521,935,778,'膝盖和短靴']]
 for(const [col,[i,x,top,sw,title]] of cuts.entries()){
   const sx=114+col*522,sy=98,dw=503,dh=579,sh=sw*dh/dw
   type(c,title,sx,62,28,colour.slate,cnBold,'left',600)
   type(c,(i/30).toFixed(2)+' s',sx+dw,62,21,colour.soft,mono,'right')
   for(let j=0;j<2;j++){
     const img=await loadImage(from(j?out('Frames/Full'):path.join(prior,'Frames/Full'),i)),y=sy+603*j
     const bg=plate(dw,dh)
     c.drawImage(bg,sx,y)
     c.save()
     c.beginPath();c.rect(sx,y,dw,dh);c.clip()
     c.drawImage(img,sx-(x-sw/2)*dw/sw,y-top*dh/sh,img.width*dw/sw,img.height*dh/sh)
     c.restore()
   }
 }
 jpg(cv,'Details')
}
async function thumbnails(){
 const dir=out('audit/tiles');fs.mkdirSync(dir,{recursive:true})
 for(let [i,name] of ['base','shirt','coat','white','winter'].entries()){
    let folder=cast[i][0],a=plate(212,212),c=a.getContext('2d')
    const src=folder==='Turn'?'Frames/Turn':'Frames/Outfits/'+folder
    const img=await loadImage(out(src+'/000.png'))
    let scale=img.width===1440?1260:1050
    let p=212/(scale*.453)
    c.drawImage(img,106-img.width*p/2,-(.28*scale)*p,p*img.width,p*img.height)
    jpg(a,'audit/tiles/'+name,94)
 }
}
async function study(){
 const ref=path.join(process.env.AMADEUS_ROOT,'art-review/Kurisu-2D/art/jacket.png')
 const a=createCanvas(1752,2192),c=a.getContext('2d')
 rect(c,0,0,1752,2192,'#fcfbf9')
 const old=await loadImage(ref)
 c.drawImage(old,174,29,1536,1024)
 type(c,'二维参考',79,103,22,colour.slate,cnBold,'center',600)
 type(c,'JACKET',79,141,19,colour.soft,mono,'center')
 segment(c,45,172,113,172,colour.slate,2.4)
 segment(c,39,1080,1714,1080,'#cad0d0',2)
 type(c,'第十一版',79,1172,22,colour.wine,cnBold,'center',600)
 type(c,'ATELIER',79,1210,19,colour.soft,mono,'center')
 segment(c,45,1241,113,1241,colour.wine,2.4)
 for(let [x,i] of [[460,0],[944,270],[1423,180]]){
   await character(c,out('Frames/Turn'),i,x,2110,606)
   type(c,i+'°',x,2165,23,colour.soft,mono,'center')
 }
 jpg(a,'Reference')
}
async function fitting(){
 const w=2410,h=1740,a=createCanvas(w,h),c=a.getContext('2d')
 c.imageSmoothingQuality='high'
 rect(c,0,0,w,h,colour.white)
 const cuts=[[156,481,22,861,'抬手'],[229,540,266,712,'领结'],[301,540,254,681,'抱臂']]
 const dx=544,dy=510
 for(const [j,[i,cx,top,sw,title]] of cuts.entries()){
   let y=117+j*532
   type(c,title,85,y+58,29,colour.slate,cnBold,'center',600)
   segment(c,59,y+80,111,y+80,colour.rule,2)
   type(c,(i/30).toFixed(2)+' s',85,y+117,21,colour.soft,mono,'center')
   for(const [n,k] of [2,1,3,4].entries()){
     let x=152+n*563
     if(!j){
       type(c,cast[k][1],x+dx/2,68,36,n?colour.slate:colour.wine,cnBold,'center',600)
       segment(c,x+dx/2-19,92,x+dx/2+19,92,n?colour.rule:colour.wine,3)
     }
     c.drawImage(plate(dx,dy),x,y)
     const path=k===2?'Frames/Full':'Frames/Outfits/'+cast[k][0]+'/Motion'
     const img=await loadImage(from(out(path),i))
     c.save();c.beginPath();c.rect(x,y,dx,dy);c.clip()
     c.drawImage(img,x+(sw*.5-cx)*dx/sw,y-top*dx/sw,img.width*dx/sw,img.height*dx/sw)
     c.restore()
   }
 }
 jpg(a,'Fitting')
}
async function silhouette(){
 const w=1632,h=1512,floor=1366,mpp=777,bg=plate(w,h),c=bg.getContext('2d')
 c.imageSmoothingQuality='high'
 const xs=[272,816,1360],ink=colour.slate
 const ref=await loadImage(path.join(process.env.AMADEUS_ROOT,'avatar/kurisu2d/settings-classic.png'))
 if(ref.width!==182||ref.height!==770)throw Error('Project front view changed. Update the reference scale.')
 const k=mpp*1.608/764
 type(c,'AMADEUS    /    FITTING    11',64,55,23,ink,mono)
 type(c,'等高正面 · 肩线、腰线与膝踝',1568,55,23,ink,cn,'right',500)
 segment(c,63,78,1569,78,colour.rule,1.4)
 for(const d of [1.239,.963,.546,.181]){
    const y=floor-d*mpp
    c.save();c.globalAlpha=.57;c.setLineDash([6,9])
    segment(c,65,y,w-65,y,colour.rule,1.3);c.restore()
 }
 for(let x of [544,1088])segment(c,x,103,x,floor+29,'#cbd3d6',1)
 shadow(c,xs[0]+6,floor+5,192,14,.18)
 c.drawImage(ref,xs[0]-91*k,floor-766*k,ref.width*k,ref.height*k)
 await character(c,path.join(prior,'Frames/Full'),0,xs[1],floor,mpp)
 await character(c,out('Frames/Full'),0,xs[2],floor,mpp)
 for(const [i,[title,small]] of [['项目二维立绘','SETTINGS  /  CLASSIC'],['第十版','ATELIER   10'],['第十一版','ATELIER   11']].entries()){
   const x=xs[i]
   segment(c,x-153,1402,x+153,1402,colour.rule,1.5)
   segment(c,x-13,1402,x+13,1402,i===2?colour.wine:ink,3)
   caption(c,x,1448,title,small,i===2)
 }
 jpg(bg,'Silhouette',98)
}
async function run(){
 const args=process.argv.slice(2)
 for(const [key,f] of Object.entries({details,study,silhouette,thumbnails,fitting}))if(!args.length||args.includes(key))await f()
}
run().catch(e=>{console.error(e);process.exitCode=1})
