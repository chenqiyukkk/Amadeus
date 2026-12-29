'use strict'
const path=require('path'),fs=require('fs'),{spawnSync}=require('child_process')
const {encode,file}=require('./cut10.cjs')
const out=path.resolve(__dirname,'../..')
const cfg=require('./schedule10.json')
const formats={form:'Fitting',shirt:'Shirt',labcoat:'Laboratory',winter:'Winter'}
const mode=process.argv.includes('--encode')?'encode':process.argv.includes('--render')?'render':'all'
const where=process.env.ATELIER_OUTPUT||'Frames/Outfits'
async function make(wear){
 const dir=formats[wear]; if(!dir)throw Error(wear)
 const orbit={...cfg[0],dir,w:1080,h:1800,meter:1050},label=file[dir]
 const jobs=[orbit]
 if(wear!=='form')jobs.push({...cfg[1],dir:dir+'/Motion',tag:dir+'-Motion',title:label.replace('360','15s')})
 const script='../rig/'+dir+'-shots.json'
 if(mode!=='encode'){
   fs.writeFileSync(script,JSON.stringify(jobs))
   const r=spawnSync(process.execPath,['film10.cjs','--wear='+wear,'--out='+path.join(out,where),'--batch='+script],{stdio:'inherit',windowsHide:true})
   if(r.status)throw Error('Wardrobe '+wear)
 }
 if(mode!=='render'){
   for(const j of jobs)await encode(j,where)
 }
}
async function run(){
 const looks=process.argv.slice(2).filter(k=>k[0]!=='-')
 for(const wear of looks.length?looks:['form','shirt','labcoat','winter'])await make(wear)
}
run().catch(e=>{console.error(e);process.exitCode=1})
