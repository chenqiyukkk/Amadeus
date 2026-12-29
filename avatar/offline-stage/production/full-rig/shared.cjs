'use strict';
// All inputs stay read-only. Generated intermediates and proofs are local to full-rig.
const fs=require('node:fs'), path=require('node:path'), crypto=require('node:crypto');
const here=__dirname,work=path.join(here,'.build'),output=path.join(here,'Atelier-Full-Rig.blend');
const abs=(p)=>path.resolve(here,p);
function findProject(start){
  let dir=path.resolve(start);
  while(true){
    if(fs.existsSync(path.join(dir,'avatar','kurisu3d','runtime','lab.js')))return dir;
    const next=path.dirname(dir);if(next===dir)break;
    dir=next;
  }
  throw Error('Set AMADEUS_ROOT to the folder containing avatar/kurisu3d.');
}
const project=process.env.AMADEUS_ROOT?abs(process.env.AMADEUS_ROOT):findProject(here);
const stage=abs(process.env.RIG_STAGE||'../performance');
const source=abs('../character/acting.js'),plan=abs('../planning/actions.json');
const body=path.join(project,'avatar/kurisu3d'),head=abs(process.env.ATELIER_HEAD||path.join(stage,'Atelier-Head.blend'));
const modules=process.env.BODY_MODULES?abs(process.env.BODY_MODULES):abs('../node_modules');
const dep=k=>require(require.resolve(k,{paths:[path.dirname(modules),here,project]}));
const hash=buf=>crypto.createHash('sha256').update(buf).digest('hex');
const digest=f=>hash(fs.readFileSync(f)),text=f=>fs.readFileSync(f,'utf8'),json=f=>JSON.parse(text(f));
const cache=f=>path.join(work,f);
const check=(flag,msg)=>{if(!flag)throw Error(msg)};
const report=(name,data)=>fs.writeFileSync(name,JSON.stringify(data,null,2)+'\n');
const signature=()=>{
  const files=[source,plan,head,path.join(body,'runtime/lab.js'),
      ...['arms.js','legs.js','rig.js','walk.js','face.js'].map(k=>path.join(body,'src',k)),
      ...['walker.js','boots.js','classic.js','fabric.js','lens.js','paint.glsl','vertex.glsl','performances.cjs','volume.bin','volume.json'].map(k=>path.join(stage,k)),
      ...['art-review/Kurisu-2D/portrait/front.png','art-review/Kurisu-2D/art/head.png'].map(k=>path.join(project,k))];
  const filesHash=Object.fromEntries(files.map(f=>[path.basename(f),digest(f)]));
  // Head-only refresh is safe across changes in the portrait or its shader.
  // A new body, clothing mesh, bone sampler or clip schedule requires a rebuild.
  // performances.cjs is checked by its actual output in extract.cjs.
  const headParts=new Set([path.basename(head),'volume.bin','volume.json','vertex.glsl','paint.glsl','lens.js','front.png','head.png','performances.cjs']);
  const bodyInputs=Object.entries(filesHash).filter(([name])=>!headParts.has(name));
  return {files:filesHash,hash:hash(JSON.stringify(filesHash)),bodyHash:hash(JSON.stringify(bodyInputs))};
};
module.exports={fs,path,here,work,output,project,stage,source,plan,body,head,modules,dep,hash,digest,text,json,cache,check,report,signature};
