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
const batch=path.join(folder,'profile.json')
fs.writeFileSync(batch,JSON.stringify([{cam:'modules',dir:'source',w:520,h:545,top:1.606,meter:1500,sample:2,poses:jobs.map(j=>j[1])}]))
const result=spawnSync(process.execPath,[path.resolve(__dirname,'film10.cjs'),'--batch='+batch,'--out='+folder,'--wear=classic'],{cwd:__dirname,stdio:'inherit',windowsHide:true})
if(result.status!==0)throw Error('Angle export failed')
for(let i=0;i<jobs.length;i++)fs.copyFileSync(path.join(folder,'source',String(i).padStart(3,'0')+'.png'),path.join(folder,'spot'+i+'.png'));
for(const [name] of jobs)if(fs.statSync(path.join(folder,name+'.png')).size<5120)throw Error('Empty pose '+name);
console.log(jobs.length,'angle studies');

