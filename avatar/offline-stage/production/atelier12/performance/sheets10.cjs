'use strict'
const path=require("path"),fs=require('fs'),{spawnSync}=require("child_process")
const root=path.resolve(__dirname,'../..'),ff=process.env.FFMPEG||"ffmpeg"
const jobs=[['Turntable-360','turn',8,5,'crop=820:2160:310:0,scale=146:384'],['Full-15s','full',10,5,'crop=892:1800:34:0,scale=168:338'],['Amadeus-15s','scene',10,5,'scale=210:158'],['Wardrobe-360','looks',5,4,'select=not(mod(n\\,3)),scale=568:316'],['Wardrobe-15s','match',3,5,'scale=520:260'],['Compare-10-11','compare',2,2,"select='eq(n,0)+eq(n,60)+eq(n,156)+eq(n,301)',scale=734:612"]]
for(let [file,key,n,m,filter] of jobs){
 if(process.argv.length>2&&!process.argv.includes(key))continue
 const src=path.join(root,file+".mp4"),dest=path.join(root,'audit',key+'-%02d.jpg')
 const r=spawnSync(ff,['-hide_banner','-v','error','-threads','3','-y','-i',src,'-fps_mode','vfr','-filter_threads','2','-vf',filter+',tile='+n+'x'+m+':padding=2:color=white','-frames:v',String(key==='compare'?1:key==='looks'?6:key==='match'?30:9),'-q:v','2',dest],{windowsHide:true,stdio:'inherit'})
 if(r.status)throw Error(key)
 console.log(key)
}
