'use strict';
// One true projection per degree. The expression rig, pigment and collar
// contact are recomputed using exactly the same surfaces as the full figure.
const fs=require('fs'),path=require('path'),{spawnSync}=require('child_process');
const folder=path.resolve(process.argv[2]||'views');
if(fs.existsSync(folder)&&fs.readdirSync(folder).length)throw Error('Use an empty folder for a new model sheet');
fs.mkdirSync(folder,{recursive:true});
const recipe=path.join(folder,'shots.json');
const jobs=Array.from({length:181},(_,i)=>{
 const angle=i-90;
 return ['spot'+i,{frame:'head',width:520,height:545,top:1.606,meter:1500,sample:2,yaw:+(.82*angle).toFixed(2),look:angle}];
});
fs.writeFileSync(recipe,JSON.stringify(jobs));
const result=spawnSync(process.execPath,[path.resolve(__dirname,'render.cjs'),recipe,folder],{cwd:__dirname,stdio:'inherit',windowsHide:true,env:{...process.env,CLASSIC:'',DEBUG_PAINT:''}});
if(result.status!==0)throw Error('Angle export failed');
for(const [name] of jobs)if(fs.statSync(path.join(folder,name+'.png')).size<5120)throw Error('Empty pose '+name);
console.log(jobs.length,'angle studies');
