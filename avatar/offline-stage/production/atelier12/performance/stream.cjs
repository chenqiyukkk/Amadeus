'use strict';
// Optional staging helper. Only hand over complete takes to the lossless packer.
const fs=require('fs'),path=require('path'),{spawnSync}=require('child_process');
const {schedule}=require('./performances.cjs');
const param=(key,def)=>process.argv.slice(2).find(s=>s.startsWith('--'+key+'='))?.slice(key.length+3)??def;
const src=path.resolve(param('source','../assets/finalA')),output=path.resolve(param('out','../assets/pagesFinal'));
const jobs=Math.max(1,Math.min(8,+param('jobs',5)));
function ready(p,count){
 try{
   const f=JSON.parse(fs.readFileSync(path.join(p,'take.json'),'utf8'));
   return f.frames[count]&&Object.keys(f.frames).length===count+1&&fs.existsSync(path.join(p,count+'.png'));
 }catch{return false}
}
async function main(){
 const start=Date.now();
 let lastWork=start;
 for(const wear of param('wear','classic,lab').split(',')){
   let work=schedule.slice();
   while(work.length){
      const batch=work.filter(([id,d,f])=>ready(path.join(src,wear,id),Math.round(d*f))).map(a=>a[0]);
      if(batch.length>=Math.min(jobs,work.length)){
        console.log(Math.round((Date.now()-start)*.001),'s',wear,batch.join(','));
        const result=spawnSync(process.execPath,[path.join(__dirname,'atlas.cjs'),'--source='+src,'--out='+output,'--wear='+wear,'--clips='+batch.join(','),'--jobs='+jobs,'--pixels='+param('pixels',3600000)],
           {windowsHide:true,stdio:'inherit'});
        if(result.status!==0)throw Error('Atlas conversion interrupted in '+wear);
        for(const id of batch)if(!fs.existsSync(path.join(output,wear,id,'clip.json')))throw Error('Missing result '+id);
        work=work.filter(a=>!batch.includes(a[0]));lastWork=Date.now();
      }else{
        if(Date.now()-lastWork>1200000)throw Error('No complete takes in 20 minutes');
        await new Promise(r=>setTimeout(r,7500));
      }
   }
 }
 console.log('Both queues clear');
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});
