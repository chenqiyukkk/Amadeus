'use strict';
// Compare each real pressed expression to an independent whole-frame render.
// Any occluding sleeve, hand and hair must survive the replacement. A fully
// hidden mouth may legitimately have no webp overlay in the packed page.
const path=require('path'),fs=require('fs'),assert=require('assert/strict'),{spawnSync}=require('child_process');
const {sharp,archive,arg}=require('./page.cjs');
const {abs,round,min,max}=Math;
const base=path.resolve(arg('raw')),out=path.resolve(arg('out'));
const press=process.argv.includes('--press'),reuse=process.argv.includes('--reuse');
const wear=arg('wear','lab');
const renderer=path.resolve(__dirname,'../performance/render.cjs');
const shots=[['stride_l2',.49,'wide lid'],['stride_r4',.28,'lid mid'],['stride_r4',.704,'wide small'],['idle',.48,'left right up down half lid wide'],
 ['fix_hair',.266,'lid wide'],['fix_hair',.425,'lid wide'],['fix_hair',.62,'lid small'],
 ['wink',.45,'mid lid'],['clap',.5,'wide lid'],['facepalm',.51,'wide small'],['laugh',.35,'shut mid'],
 ['yawn',.47,'mid shut'],['rub_eye',.498,'lid wide'],['shrug',.59,'mid lid'],['reach',.98,'down right lid mid'],['offer',.48,'lid wide']];
const values={shut:{open:0},small:{open:.29},mid:{open:.6},wide:{open:1},lid:{blink:1},half:{blink:.56},
 left:{glance:-1.24},right:{glance:1.24},up:{down:-1.04},down:{down:1.16}};
const types=Object.keys(values);
const input=[],job=[];let rig,meter;
for(const [id,t,keys] of shots){
  const dir=path.join(base,wear,id);
  const take=JSON.parse(fs.readFileSync(path.join(dir,'take.json')));
  const i=round(t*(take.clip.poses.length-1));
  assert(take.frames[i],id+' '+i);
  if(!rig){rig=take.idHash;meter=take.cam.meter}
  assert.equal(rig,take.idHash);
  for(const key of keys.split(' ')){
    const f=take.frames[i];
    const stored=f.patches.find(x=>x[0]===key);
    if(!stored)continue;
    const name=[id,i,key].join('-');
    const p={...take.cam,...take.clip.poses[i],...values[key],capture:false};
    input.push([name,p]);
    job.push({name,id,i,key,take:take.cam,frame:f,dir,stored});
  }
}
assert(job.length>28);
const request=path.join(out,'request.json');
if(!reuse){
   assert(!fs.existsSync(out)||fs.readdirSync(out).length===0,'Use a fresh output directory');
   fs.mkdirSync(out,{recursive:true});
   fs.writeFileSync(request,JSON.stringify(input));
   const c=spawnSync(process.execPath,[renderer,request,out],{windowsHide:true,cwd:path.dirname(renderer),stdio:'inherit',env:{...process.env,CLASSIC:wear==='classic'?'1':'',DEBUG_PAINT:''}});
   assert.equal(c.status,0,'Renderer failed');
}else assert.equal(fs.readFileSync(request,'utf8'),JSON.stringify(input));
const read=async p=>sharp(p).ensureAlpha().raw().toBuffer({resolveWithObject:true});
sharp.cache(false);sharp.concurrency(1);
const pack=press?archive():null;
let book=null;
if(pack){
  assert.equal(pack.manifest.rig,rig);
  const src=pack.script.toString('utf8').split('const book=')[1].split(';\n')[0];
  const full=JSON.parse(src);book=full.ppu===meter?full:full.compact;
  assert.equal(book.ppu,meter);
}
async function compare(item){
   const {dir,i,id,key,stored,name,frame,take}=item;
   const flat=await read(path.join(out,name+'.png'));
   const W=flat.info.width,H=flat.info.height;
   let sx=0,sy=0,left=0,top=0;
   const [,x,y,r,h,u,v]=stored;
   let tile=[u,v,r,h,x,y],drawing=null;
   if(!book)drawing=await read(path.join(dir,i+'.png'));
   else{
      const record=book.wardrobe[wear][id].frames[i];
      drawing=await read(pack.bytes(record.page));
      const [a,b,w,g,m,n]=record.rect;
      sx=a;sy=b;left=m+W/2;top=n+take.top*meter;
      assert(Number.isInteger(left)&&Number.isInteger(top));
      const part=record.patches.find(p=>types[p[0]]===key);
      tile=part?[...part.slice(1,5),part[5]+left,part[6]+top]:null;
   }
   const B=drawing.data,D=drawing.info.width,F=flat.data;
   let changed=0,bad=0,missed=0,peak=0,delta=0,inside=0,spill=0;
   for(let j=max(0,y-12);j<min(H,y+h+12);j++)for(let a=max(0,x-14);a<min(W,x+r+14);a++){
      const f=(j*W+a)*4;
      const s=((j-top+sy)*D+(a-left+sx))*4;
      if(B[s+3]<235||F[f+3]<235)continue;
      let c=s;
      if(tile&&a>=tile[4]&&a<tile[4]+tile[2]&&j>=tile[5]&&j<tile[5]+tile[3])
        c=((tile[1]+j-tile[5])*D+tile[0]+a-tile[4])*4;
      const d=max(abs(B[c]-F[f]),abs(B[c+1]-F[f+1]),abs(B[c+2]-F[f+2]));
      const before=max(abs(B[s]-F[f]),abs(B[s+1]-F[f+1]),abs(B[s+2]-F[f+2]));
      if(before>=20)changed++;
      if(before>=32&&d>=32)missed++;
      if(d>20&&before<=5)spill++;
      if(d>16)bad++;
      delta+=d;inside++;peak=max(peak,d);
   }
   assert(inside>150);
   return {name,visible:!!tile,changed,peak,spill,missed,bad,mae:+(delta/inside).toFixed(5)};
}
(async()=>{
 const rows=[];
 try{for(const item of job)rows.push(await compare(item))}
 finally{pack?.close()}
 const worst=key=>rows.reduce((a,b)=>a[key]>=b[key]?a:b);
 const stats={rig,wear,meter,pressed:press,tests:rows.length,omitted:rows.filter(x=>!x.visible).length,changed:rows.reduce((n,r)=>n+r.changed,0),worstMae:worst('mae'),worstSpill:worst('spill'),peak:max(...rows.map(t=>t.peak))};
 const errors=rows.filter(r=>r.spill>3||r.missed>max(6,r.changed*.012)||r.mae>.26);
 fs.writeFileSync(path.join(out,press?'pressed.json':'strip.json'),JSON.stringify({stats,rows,errors},null,2));
 console.log('Full-frame expressions',wear,meter,press?'page':'strip',rows.length,'omitted',stats.omitted,'worst MAE',stats.worstMae.mae,'peak',stats.peak,'spill',stats.worstSpill.spill,'errors',errors.length);
 if(errors.length){console.log(errors.slice(0,4));process.exitCode=1}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
