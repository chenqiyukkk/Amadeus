'use strict'
// Partition by source pass. The actual packer and its lossless validation
// remain identical for every clip and density.
const fs=require("fs"),path=require('path'),cp=require('child_process')
const flags=process.argv.slice(2)
const val=(k,d='')=>flags.find(s=>s.startsWith('--'+k+'='))?.slice(k.length+3)??d
const clip=val('clips'),wear=val('wear')
const main=val('source'),level=path.basename(main)
const secondary=main+'-transitions'
const wants=k=>k.startsWith('stride_')||k==='return_file'||k==='store'
const ids=clip?clip.split(','):require('./performances.cjs').ids
function batch(root,list){
 if(!list.length)return
 let args=flags.filter(s=>!s.startsWith('--source=')&&!s.startsWith('--clips='))
 const result=cp.spawnSync(process.execPath,[path.join(__dirname,'atlas-core.cjs'),...args,'--source='+root,'--clips='+list.join(',')],{windowsHide:true,stdio:'inherit'})
 if(result.status!==0)throw Error('Packing '+list.join(',')+' failed')
}
async function run(){
 batch(main,ids.filter(k=>!wants(k)))
 const second=ids.filter(wants)
 if(!second.length)return
 console.log('Waiting for corrected transition frames',level,wear,second.join(','))
 let start=Date.now()
 for (const costume of (wear||'classic,lab').split(','))for(const id of second){
    const file=path.join(secondary,costume,id,'take.json')
    for(;;){
      let rec
      try{rec=JSON.parse(fs.readFileSync(file))}catch(e){if(e.code&&e.code!=='ENOENT')throw e}
      if(rec&&Object.keys(rec.frames).length===rec.clip.poses.length){
        const orig=JSON.parse(fs.readFileSync(path.join(main,costume,id,'take.json')))
        if(rec.preview||rec.idHash===orig.idHash||JSON.stringify(rec.cam)!==JSON.stringify(orig.cam)||JSON.stringify(rec.clip)!==JSON.stringify(orig.clip))throw Error('Camera, pose or source mismatch '+id)
        break
      }
      if(Date.now()-start>3600*1000)throw Error('Corrected pass not ready '+id)
      await new Promise(r=>setTimeout(r,4000))
    }
 }
 batch(secondary,second)
}
if(val('job')==='worker'||!['low','high'].includes(level))require('./atlas-core.cjs')
else run().catch(e=>{console.error(e);process.exitCode=1})

