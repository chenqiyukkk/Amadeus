'use strict';
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const {create,schedule,ids}=require('./performances.cjs');
const arg=(key,def='')=>process.argv.slice(2).find(s=>s.startsWith('--'+key+'='))?.slice(key.length+3)??def;
let dir=path.resolve(arg('out','../assets/rushes')),costume=arg('wear','classic');
const resolution=Number(arg('meter','1024')),sample=+arg('sample','2'),preview=+arg('slices','0'),cut=arg('patches','1')!=='0';
const all=arg('clips','all'),first=+arg('start','0'),last=+arg('end','9999');
const registry=all==='all'?ids:all==='walk'?ids.filter(n=>n.startsWith('stride_')):all==='gestures'?ids.slice(0,48):all.split(',');
const look=arg('view','full');
if(!registry.every(n=>ids.includes(n)) || !['lab','classic','both','shirt','labcoat','winter','form'].includes(costume) ||
   !(resolution>128&&resolution<=4096) || ![1,2,3].includes(sample))throw Error('Invalid production option');
process.chdir(__dirname);
const mods=process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules'),root=process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..');
const {chromium}=require(path.join(mods,'playwright-core'));
const code=require(path.join(mods,'esbuild')).buildSync({stdin:{contents:require('./install10.cjs').stage()+"import './lens10.js';window.install10=install10;",resolveDir:__dirname},bundle:true,write:false,nodePaths:[mods],alias:{bones:path.join(root,'avatar/kurisu3d/src')},minify:true}).outputFiles[0].text;
const read=f=>fs.readFileSync(f),txt=f=>read(f).toString('utf8'),bin=f=>read(f).toString('base64');
const runtime=path.join(root,'avatar/kurisu3d/runtime/lab.js');
const data={geometry:bin('volume.bin'),stations:JSON.parse(txt('stations.json')),meta:JSON.parse(txt('volume.json')),vs:txt('vertex.glsl'),fs:txt('paint.glsl'),portrait:'data:image/png;base64,'+bin(path.join(root,'art-review/Kurisu-2D/portrait/front.png')),sideImage:'data:image/png;base64,'+bin(path.join(root,'art-review/Kurisu-2D/art/head.png'))};
const ink=crypto.createHash('sha256');for(const d of data.stations)ink.update(read('controls/'+d+'.bin'));
const idHash=crypto.createHash('sha256').update(ink.digest()).update(read(__filename)).update(read('footwork.cjs')).update(read('turn.cjs')).update(read('study.cjs')).update(code).update(JSON.stringify(data)).update(read(runtime)).update(read('performances.cjs')).update(read('../planning/actions.json')).update(read('shoot.cjs')).digest('hex');
async function shoot(page,wear){
 const faults=[];
 page.on('console',m=>{if(m.type()==='error'){faults.push(m.text());console.error(m.text().slice(0,750))}});
 page.on('pageerror',e=>faults.push(e.message));
 await page.addScriptTag({path:runtime});
 await page.addScriptTag({content:code});
 if(arg('detail')==='1')await page.evaluate(()=>window.detailOnly=true);
 const info=await page.evaluate(parameters=>createRig(parameters),{...data,classic:wear!=='lab',wear});
 console.log(wear,idHash.slice(0,12),info);

 if(arg("detail")!=="1")for(const angle of data.stations)await page.evaluate(([d,s])=>window.setKey(d,s),[angle,bin('controls/'+angle+'.bin')]);
 if(arg("batch")){
  const Plan=JSON.parse(txt(arg("batch")));
  for(const job of Plan){
    let {cam,pick,dir:target,w,h,top,meter,sample:factor=2,direction=-1,capture=false}=job;
    const poses=[],base=path.resolve(dir,target||cam);
    const feet=require('./footwork.cjs');
    fs.mkdirSync(base,{recursive:true});
    if(cam==='gesture')poses.push(...require('./turn.cjs').make(job.deg,job.style,direction));
    else if(cam==='step')poses.push(...feet.turnaround(direction));
    else if(cam==='walk')poses.push(...feet.roundtrip(direction).map(p=>({...p,x:-.42*direction})));
    else if(cam==='edit')poses.push(...await sequence(page));
    else if(cam==='angles')poses.push(...job.angles.map(orbit=>({orbit})));
    else if(cam==='modules')poses.push(...job.poses);
    else if(cam==='spin'||cam==='head'||cam==='bust'){
       for(let i=0;i<(job.n||(cam==='head'?360:450));i++)poses.push({orbit:direction*360*i/(job.n||(cam==='head'?360:450))});
    }else throw Error('Unknown camera '+cam);
    const meta={},startTime=Date.now(),ids=pick||poses.map((p,i)=>i);
    const filestr=i=>String(i).padStart(3,'0')+'.png';
    console.log(cam,ids.length,base);
    for(const i of ids){
      const options={frame:'full',width:w,height:h,top,meter,sample:factor,capture,...poses[i]};
      if(!poses[i])throw Error('bad index '+cam+'/'+i);
      const [image,m]=await page.evaluate(o=>{window.envelope=o.envelope;return [render(o),window.plant]},options);
      if(faults.length)throw Error(faults[0].slice(-1100));
      fs.writeFileSync(path.join(base,filestr(i)),Buffer.from(image.split(',')[1],'base64'));
      meta[i]={options,...m};
      if(i%90===0)console.log(i,Date.now()-startTime);
    }
    fs.writeFileSync(path.join(base,'meta0.json'),JSON.stringify(meta));
    fs.writeFileSync(path.join(base,'camera.json'),JSON.stringify({info,idHash,wear,cam,job,ms:Date.now()-startTime},null,2));
  }
  return;
 }
 fs.mkdirSync(dir,{recursive:true});
 const angles=arg("angles"),W=+arg("w","520"),H=+arg("h","576"),meta={},poses=[];
 if(angles) for(const a of angles.split(",").map(Number))poses.push({orbit:a});
 else if(arg("cam")==="step")poses.push(...require('./footwork.cjs').turnaround(+arg("dir",-1)));
 else if(arg("cam")==="walk")poses.push(...require('./footwork.cjs').roundtrip(+arg("dir",-1)));
 else if(arg("cam")==="head"){for(let i=0;i<360;i++)poses.push({orbit:-i})}
 else if(arg("cam")==="spin"){
   for(let i=0;i<450;i++)poses.push({orbit:-.8*i});
 }else poses.push(...await sequence(page));
 let picks=arg("pick")?arg("pick").split(",").map(Number):poses.map((p,i)=>i).filter(i=>i>=first&&i<=last);
 const startTime=Date.now();
 if(arg("also")){poses.push(...await sequence(page));picks.push(...(arg("also")==="all"?Array.from({length:450},(_,i)=>i+450):arg("also").split(",").map(x=>450+parseInt(x))));}
 for(const i of picks){
   if(i>=450){fs.mkdirSync(dir+"-edit",{recursive:true})}
   const options={frame:"full",width:W,height:H,top:+arg("top","1.632"),meter:resolution,sample,capture:false,...poses[i]};
   const [image,m]=await page.evaluate(o=>{window.envelope=o.envelope;return [render(o),window.plant]},options);
   if(faults.length)throw Error(faults[0].slice(-1100));
   fs.writeFileSync(path.join(i>=450?dir+'-edit':dir,String(i%450).padStart(3,'0')+'.png'),Buffer.from(image.split(',')[1],'base64'));
   meta[i]={options,...m};if(i%30===0)console.log(i,Date.now()-startTime);
 }
 if(arg("also")){
    const edit={};for(const k in meta)if(k>=450){edit[k-450]=meta[k];delete meta[k]}
    fs.writeFileSync(path.join(dir+"-edit",'meta0.json'),JSON.stringify(edit));
 }
 fs.writeFileSync(path.join(dir,'meta'+first+'.json'),JSON.stringify(meta));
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


async function sequence(page){
 const {settle,expression}=require('./performances.cjs');
 const E=t=>t<=0?0:t>=1?1:t*t*(3-2*t),pan=(i,a,b)=>E((i-a)/(b-a)),arc=(i,a,b,c,d)=>pan(i,a,b)*pan(i,d,c);
 const acts=[[0,33,'idle'],[33,139,'turn'],[139,196,'wave'],[196,264,'adjust_tie'],[264,346,'cross_arms'],[346,373,'reach'],[373,390,'hold'],[390,450,'offer']];
 const result=[];
 for(const [start,end,action] of acts){
   const n=end-start,id=action==='hold'?'reach':action;
   const ts=Array.from({length:n},(_,j)=>action==='hold'?1:j/n);
   const cs=action==='turn'?null:await page.evaluate(([id,times])=>times.map(t=>prepareCue(id,t)),[id,ts]);
   for(let j=0;j<n;j++){
     const i=start+j,t=ts[j],p={};
     if(action==='turn'){
       const h=arc(i,33,72,91,139);
       Object.assign(p,{look:-(88.5+.85*Math.sin((i-55)*.085))*h,yaw:-66*arc(i,38,80,97,139),pitch:1.9*Math.sin(h*Math.PI)-1.2*h-.83*h*Math.sin((i-57)*.096),roll:1.1*Math.sin(h*Math.PI),glance:-.86*arc(i,33,40,48,69)+.62*arc(i,92,99,109,132),smile:-.12*h,phase:t});
     }else{
       const {turn,look,pitch,roll,energy}=cs[j];
       const e=id==='reach'?pan(t,0,.75):id==='offer'?pan(t,1,.26):energy;
       Object.assign(p,{id,t,look,pitch,roll,yaw:turn},expression(id,t,e));
       if(i>=361&&i<=422)p.envelope=pan(i,361,374)+pan(i,411,422);
     }
     if(i>=369&&i<405){p.down=(p.down||0)+.6*arc(i,369,379,391,405);p.glance=(p.glance||0)-.34*arc(i,369,380,389,405)}
     p.blink=Math.max(p.blink||0,...[23,109,202,320,381,439].map(k=>arc(i,k-3,k,k+1,k+4)));
     Object.assign(p,shot(i));result.push(p);
   }
 }
 settle(result,30);
 // Two damped links behind the moving roots, evaluated at 120 Hz.
 // The first rides the nape. The second lags with the longer sections.
 let neck=0,tip=0,neckSpeed=0,tipSpeed=0,last=0;
 for(let i=0;i<result.length;i++){
   const p=result[i],r=p.roll*Math.PI/180,a=p.look*Math.PI/180;
   const target=66*Math.sin(a)+69*r;
   for(let k=1;k<=4;k++){
     const dt=1/120,g=last+(target-last)*k/4;
     neckSpeed+=dt*(156*(g-neck)-11.4*neckSpeed);
     neck+=dt*neckSpeed;
     tipSpeed+=dt*(76*(neck-tip)-7.3*tipSpeed);
     tip+=dt*tipSpeed;
   }
   last=target;
   const drift=(.71*Math.sin(i*.067)+.29*Math.sin(.092*i+.38))*arc(i,0,38,421,450);
   const n=neck-target,d=tip-target;
   p.flow=[.76*n+3.5*drift,.77*d+5.8*drift,1.12*d+9.0*drift,.35*n];
   p.swing[0]+=n*.0022+.015*drift;
   p.swing[1]+=n*.0032+.013*drift;
   p.swing[2]+=d*.0029+.026*drift;
   p.phase=i/152;
 }
 return result;
 function shot(i){
   if(arg("cam")!=="edit"&&!arg("also")&&!arg("batch"))return {};
   const a=arc(i,33,72,91,139);
   if(i<139)return {meter:Math.round(1670+172*pan(i,0,117)),top:1.665,x:.028*a};
   if(i<196)return {meter:1280,top:1.68,x:.055};
   if(i<264)return {meter:1700,top:1.625,x:0};
   if(i<346)return {meter:1300,top:1.66,x:0};
   return {meter:Math.round(1210+110*pan(i,346,426)),top:1.681,x:0};
 }
}
