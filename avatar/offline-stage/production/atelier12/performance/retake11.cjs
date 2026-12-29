'use strict';
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const {create,schedule,ids}=require('./performances.cjs');
const arg=(key,def='')=>process.argv.slice(2).find(s=>s.startsWith('--'+key+'='))?.slice(key.length+3)??def;
const dir=path.resolve(arg('out','../assets/rushes')),costume=arg('wear','classic');
const resolution=Number(arg('meter','1024')),sample=+arg('sample','2'),preview=+arg('slices','0'),cut=arg('patches','1')!=='0';
const corrected=ids.filter(id=>id.startsWith("stride_")||id==="return_file"||id==="store");
const all=arg('clips',corrected.join(',')),first=+arg('start','0'),last=+arg('end','9999');
const registry=all==='all'?ids:all==='walk'?ids.filter(n=>n.startsWith('stride_')):all==='gestures'?ids.slice(0,require('../planning/actions.json').length):all.split(',');
const look=arg('view','full');
if(!registry.every(n=>corrected.includes(n)) || !['lab','classic','both'].includes(costume) ||
   !(resolution>128&&resolution<=4096) || ![1,2,3].includes(sample))throw Error('Invalid production option');
process.chdir(__dirname);
const mods=process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),root=process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..');
const {chromium}=require(path.join(mods,'playwright-core'));
const code=require(path.join(mods,'esbuild')).buildSync({stdin:{contents:require('./install10.cjs').stage()+fs.readFileSync('edge11.js','utf8')+"import './lens10.js';window.install10=installTransitions;",resolveDir:__dirname},bundle:true,write:false,nodePaths:[mods],alias:{bones:path.join(root,'avatar/kurisu3d/src')},minify:true}).outputFiles[0].text;
const read=f=>fs.readFileSync(f),txt=f=>read(f).toString('utf8'),bin=f=>read(f).toString('base64');
const runtime=path.join(root,'avatar/kurisu3d/runtime/lab.js');
const data={geometry:bin('volume.bin'),stations:JSON.parse(txt('stations.json')),meta:JSON.parse(txt('volume.json')),vs:txt('vertex.glsl'),fs:txt('paint.glsl'),portrait:'data:image/png;base64,'+bin(path.join(root,'art-review/Kurisu-2D/portrait/front.png')),sideImage:'data:image/png;base64,'+bin(path.join(root,'art-review/Kurisu-2D/art/head.png'))};
const ink=crypto.createHash('sha256');for(const d of data.stations)ink.update(read('controls/'+d+'.bin'));
const idHash=crypto.createHash('sha256').update(ink.digest()).update(read(__filename)).update(read('footwork.cjs')).update(read('turn.cjs')).update(read('study.cjs')).update(code).update(JSON.stringify(data)).update(read(runtime)).update(read('performances.cjs')).update(read('gait12.cjs')).update(read('schedule10.json')).update(read('../planning/actions.json')).update(read('film10.cjs')).digest('hex');
const top=1.84375;
const camera=id=>{
  // Leave all fingers and all foot contacts in the orthographic frustum.
  const ext=id.startsWith('stride_')?.72:/^(idle|nod$|wink$|shake_head$|look_|bow$|tilt_head$)/.test(id)?.718:1.52;
  const align=(x,a=16)=>Math.ceil(x/a)*a;
  if(look==='portrait')return {frame:'head',top:1.635,width:align(resolution*.48),height:align(resolution*.53),meter:resolution,sample,capture:cut};
  return {frame:'full',top,width:align(resolution*ext),height:align(resolution*(top+.03)),meter:resolution,sample,capture:cut};
};
async function shoot(page,wear){
 const faults=[];
 page.on('console',m=>{if(m.type()==='error'){faults.push(m.text());console.error(m.text().slice(0,750))}});
 page.on('pageerror',e=>faults.push(e.message));
 await page.addScriptTag({path:runtime});
 await page.addScriptTag({content:code});
 const info=await page.evaluate(parameters=>createRig(parameters),{...data,classic:true,wear:wear==='lab'?'labcoat':'classic'});
 console.log(wear,idHash.slice(0,12),info);
 for(const angle of data.stations)await page.evaluate(([d,s])=>window.setKey(d,s),[angle,bin('controls/'+angle+'.bin')]);
 const titleDir=path.join(dir,wear);fs.mkdirSync(titleDir,{recursive:true});
 const t0=Date.now();let frames=0;
 for(const id of registry){
    const a=await create(page,id),cam=camera(id);
    const clipDir=path.join(titleDir,id);fs.mkdirSync(clipDir,{recursive:true});
    const flag=path.join(clipDir,'take.json');
    let saved={version:2,wear,idHash,cam,preview,clip:a,frames:{}};
    if(fs.existsSync(flag)){
      const prev=JSON.parse(txt(flag));
      if(prev.idHash!==idHash || JSON.stringify(prev.cam)!==JSON.stringify(cam) || preview!==prev.preview)throw Error('Refusing to mix renders in '+clipDir+'. Choose a new --out.');
      saved=prev;
    }
    const n=a.poses.length-1,required=preview?new Set(Array.from({length:preview+1},(_,j)=>Math.round(j*n/preview))):null;
    for(let i=first;i<=Math.min(last,n);i++){
      if(required&&!required.has(i))continue;
      const png=path.join(clipDir,i+'.png');
      if(saved.frames[i]&&fs.existsSync(png))continue;
      const [image,meta]=await page.evaluate(o=>[render(o),window.plant],{...cam,...a.poses[i]});
      if(faults.length)throw Error(faults[0].slice(-960));
      fs.writeFileSync(png,Buffer.from(image.split(',')[1],'base64'));
      saved.frames[i]=meta;
      frames++;
      if(frames%12===0)fs.writeFileSync(flag,JSON.stringify(saved));
      if(frames%60===0)console.log(wear,id,i+'/'+n,'elapsed',Math.round((Date.now()-t0)/1000),'s,',Math.round(1000*frames/(Date.now()-t0)*10)/10,'fps');
    }
    fs.writeFileSync(flag,JSON.stringify(saved));
    console.log(wear,id,Object.keys(saved.frames).length,'frames',Math.round((Date.now()-t0)/1000)+'s');
 }
}
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking','--mute-audio']});
  try{
    for(const wear of costume==='both'?['classic','lab']:[costume]){
      const page=await browser.newPage({offline:true});
      try{await shoot(page,wear)}finally{await page.close()}
    }
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});


