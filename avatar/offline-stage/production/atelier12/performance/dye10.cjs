'use strict'
const fs=require('fs'),path=require('path'),sharp=require(process.env.SHARP_PATH||'sharp')
const modules=process.env.BODY_MODULES,root=process.env.AMADEUS_ROOT
const {chromium}=require(path.join(modules,'playwright-core'))
const js=require(path.join(modules,'esbuild')).buildSync({stdin:{contents:require('./install10.cjs').stage()+'import {start} from "./dye10.js";window.bakeWear=(wear)=>start(wear,install10);',resolveDir:__dirname},nodePaths:[modules],alias:{bones:path.join(root,'avatar/kurisu3d/src')},write:false,bundle:true,minify:true}).outputFiles[0].text
const palette=path.resolve(__dirname,'../rig/swatch')
const runtime=path.join(root,'avatar/kurisu3d/runtime/lab.js')
const args=process.argv.slice(2)
;(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--mute-audio']})
 try{
  for(const wear of args.length?args:['classic','shirt','labcoat','winter']){
   const page=await browser.newPage({offline:true}),faults=[]
   page.on('pageerror',e=>faults.push(e.message));page.on('console',m=>{if(m.type()==='error')faults.push(m.text())})
   await page.addScriptTag({path:runtime});await page.addScriptTag({content:js})
   const parts=await page.evaluate(w=>bakeWear(w),wear)
   const selected=wear==='classic'?parts:parts.filter(p=>p.startsWith('Sleeve10_')||p.startsWith(wear+' | ')||p==='Silk blade')
   fs.mkdirSync(palette,{recursive:true})
   let charts={}
   for(const [i,name] of selected.entries()){
     const {spec,result}=await page.evaluate(n=>paintPiece(n),name)
     if(faults.length)throw Error(faults.join('\n').slice(0,900))
     const specName=wear+'-'+String(i+1).padStart(3,'0')+'.png'
     let data=Buffer.from(result.split(',')[1],'base64')
     const px=await sharp(data).ensureAlpha().raw().toBuffer()
     let alpha=0,ink=0
     for(let n=0;n<px.length;n+=4){alpha+=px[n+3];ink+=px[n]+px[n+1]+px[n+2]}
     const opaque=4*alpha/(255*px.length)
     if(opaque<.981||ink/px.length<3)throw Error(name+' UV coverage '+opaque)
     charts[name]={...spec,file:specName,opaque}
     fs.writeFileSync(path.join(palette,specName),data)
     if(i%25===0)console.log(wear,selected.length,i,name)
   }
   fs.writeFileSync(path.join(palette,wear+'.json'),JSON.stringify(charts,null,1))
   console.log(wear,'swatches',Object.keys(charts).length)
   await page.close()
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
