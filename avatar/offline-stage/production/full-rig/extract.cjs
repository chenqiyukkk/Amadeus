'use strict';
// Extract the posed skeleton and both actual costumes without a renderer.
// The binary interchange is discarded after building. It is not a runtime asset.
const {fs,path,work,project,stage,source,body,head,plan,modules,dep,hash,digest,text,json,cache,check,report,signature}=require('./shared.cjs');
const perf=require(path.join(stage,'performances.cjs'));
const menu=json(plan),rad=Math.PI/180;
const labels=Object.fromEntries(menu.map(m=>[m.id,m.label]));
Object.assign(labels,{idle:'原位待机',idle_study:'走神观察',idle_breathe:'轻呼吸',idle_shift:'换重心',
  reach:'拾起',store:'收起',offer:'递出',return_file:'归还'});
for(let i=1;i<=6;i++)for(const s of ['l','r'])labels['stride_'+s+i]='向'+(s==='l'?'左':'右')+'走 · '+i;
function runtime(){
  const c=dep('esbuild').buildSync({
    stdin:{contents:"export * as T from 'three';export {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';export {suit} from 'body';export * from 'performer';",resolveDir:stage},
    alias:{bones:path.join(body,'src'),body:path.join(stage,'walker.js'),performer:source},
    nodePaths:[modules],bundle:true,platform:'node',format:'cjs',write:false
  }).outputFiles[0].text;
  const exp={};new Function('module','require',c)(exp,require);
  return exp.exports;
}
const {GLTFLoader,suit,createActing,actingIds,T}=runtime();
const V=(...a)=>new T.Vector3(...a),M=()=>new T.Matrix4(),Q=()=>new T.Quaternion();
const diff=(a,b)=>Math.max(...a.elements.map((n,i)=>Math.abs(n-b.elements[i])));
global.self=global;
async function rig(classic){
  // This is the exact 145-node GLB read by shoot.cjs, embedded in the supplied lab.js.
  const encoded=text(path.join(body,'runtime/lab.js')).split('"')[1];
  check(encoded&&encoded.startsWith('Z2xU'), 'Missing embedded laboratory GLB');
  const glb=Buffer.from(encoded,'base64');
  const data=await new GLTFLoader().parseAsync(glb.buffer.slice(glb.byteOffset,glb.byteOffset+glb.byteLength),'');
  const model=suit(data,{classic}),act=createActing(model);
  const {pose,headJoint,root}=model;
  pose();act.reset();root.updateMatrixWorld(true);
  const names=new Map([[root,'Root']]);
  root.traverse(o=>{if(o.isBone)names.set(o,o.name)});
  for(const side of ['R','L']){
    const shoe=model.ankles[side].children.find(o=>o.name==='Boot_cuff');
    names.set(shoe,'BootShaft_'+side);
  }
  // Independent pick-up attachment. Place it at the actual hand anchor of acting.js.
  const grip=new T.Object3D();root.getObjectByName('Wrist_R').add(grip);
  grip.position.set(.016,-.033,-.003);names.set(grip,'Grip_R');
  root.updateMatrixWorld(true);
  const parentOf=o=>{for(let a=o.parent;a;a=a.parent)if(names.has(a))return a;return null};
  const bones=[...names].map(([o,name],index)=>{
    check(o,'Missing joint '+name);
    const parent=parentOf(o),rest=o.matrixWorld.clone();
    const local=(parent?parent.matrixWorld.clone().invert():M()).multiply(rest);
    check(diff(rest,M().setPosition(V().setFromMatrixPosition(rest)))<1e-7,'Unexpected rest rotation at '+name);
    return {o,name,index,parent,parentName:names.get(parent)||null,rest,inv:local.invert(),xyz:V().setFromMatrixPosition(rest).toArray()};
  });
  const byName=Object.fromEntries(bones.map(j=>[j.name,j]));
  check(bones.length===Object.keys(byName).length,'Duplicate joints');
  const meshes=[];
  root.traverseVisible(o=>{
    if(!o.isMesh||o.material.uniforms?.outline?.value>0)return;
    const kind=o.material.uniforms?.kind?.value;
    check(Number.isInteger(kind),'Unknown cloth '+o.name);
    const rigid=names.get(o)||names.get(parentOf(o));
    check(rigid,'Unattached surface '+o.name);
    const label=o.name.startsWith('Boot_')?o.name+'_'+rigid.slice(-1):o.name;
    const shared=/^Body_(Thumb|Index|Middle|Ring|Little|Nail|Palm|Neck)/.test(o.name);
    meshes.push({o,label,kind,rigid,shared});
  });
  let active=false;
  function sample(p){
    if(p.id){
      pose();act.apply(p);active=true;
    }else{
      if(active){act.reset();active=false}
      const {yaw=0,look=yaw,phase,step,travel,targets,pitch=0,roll=0}=p;
      pose({yaw:yaw*rad,look:look*rad,phase,step,travel,targets});
      headJoint.rotateZ(roll*rad);headJoint.rotateX(pitch*rad);
    }
    root.updateMatrixWorld(true);
  }
  return {model,root,act,pose,headJoint,bones,byName,meshes,sample,glbHash:hash(glb)};
}
function binary(name){
  const fd=fs.openSync(cache(name),'w');let offset=0;
  return {
    append(a){
      const dest={offset,count:a.length},data=Buffer.from(a.buffer,a.byteOffset,a.byteLength);
      fs.writeFileSync(fd,data);offset+=a.byteLength;return dest;
    },close(){fs.closeSync(fd)}
  };
}
function bodyGeometry(avatar,wear,bin){
  const doc=[];
  for(const {o,label,kind,rigid,shared} of avatar.meshes){
    if(shared&&wear==='lab')continue;
    const g=o.geometry;if(!g.attributes.normal)g.computeVertexNormals();
    const {position,normal,uv,skinIndex,skinWeight}=g.attributes,n=position.count;
    const get=(attr,k)=>{const a=new Float32Array(n*k);if(attr)for(let i=0;i<n;i++)for(let j=0;j<k;j++)a[k*i+j]=attr.getComponent(i,j);return a};
    const p=get(position,3),no=get(normal,3),uvs=get(uv,2);
    const ids=new Uint16Array(n*4),weights=new Float32Array(n*4);
    const index=g.index?Uint32Array.from(g.index.array):Uint32Array.from({length:n},(_,i)=>i);
    const bind=o.isSkinnedMesh?o.bindMatrix:o.matrixWorld;
    const src=o.skeleton;
    if(src)for(const [j,b] of src.bones.entries()){
      check(diff(b.matrixWorld.clone().multiply(src.boneInverses[j]),M())<1e-6,'Bind mismatch '+label+' '+b.name);
    }
    let lo=V(1e5,1e5,1e5),hi=V(-1e5,-1e5,-1e5),pt=V();
    for(let j=0;j<n;j++){
      pt.fromBufferAttribute(position,j);lo.min(pt);hi.max(pt);
      if(!src){ids[j*4]=avatar.byName[rigid].index;weights[j*4]=1;continue}
      let sum=0;
      for(let k=0;k<4;k++){
        const w=skinWeight.getComponent(j,k),b=src.bones[skinIndex.getComponent(j,k)];
        check(w>-1e-6&&b,'Invalid bone weight in '+label);
        if(w>0){weights[j*4+k]=w;ids[j*4+k]=avatar.byName[b.name].index;sum+=w}
      }
      check(Math.abs(sum-1)<1e-5,'Non-unit weight in '+label);
    }
    doc.push({name:label,part:shared?'skin':wear,kind,lo:lo.toArray(),hi:hi.toArray(),bind:bind.elements,
      position:bin.append(p),normal:bin.append(no),uv:bin.append(uvs),ids:bin.append(ids),weights:bin.append(weights),triangles:bin.append(index)});
  }
  return doc;
}
// Named face controls also work with Blender's "Disable Auto Run" setting.
// The Blender preview picks from discrete ink samples, keeping a closed eyelid crisp.
const headControls=['Facing','Eyes','Mouth','Hair pitch','Hair roll','Fringe lag','Fringe press','Temple press','Lock lift','Tip lift',
  'Nape drift','Shoulder drift','Tip drift','Hair bounce','Hair impulse'];
function grooming(id,t){
  // Mirror the four hand-release envelopes in performance/lens.js. These
  // curves also exist in the fallback neutral head, allowing a later sync
  // to attach the matching shape keys without replacing any Action data.
  if(id!=='fix_hair'||t<=.255||t>=.981)return [0,0,0,0];
  const ramp=(a,b)=>T.MathUtils.smoothstep(t,a,b);
  function follow(a,b,c,hz,damping){
    if(t<c)return ramp(a,b);
    const tau=(t-c)*2.10,w=2*Math.PI*hz;
    return (Math.cos(w*tau)+damping*Math.sin(w*tau))*Math.exp(-damping*w*tau)*(1-ramp(.875,.981));
  }
  return [follow(.255,.451,.47,2.37,.615),follow(.275,.530,.578,1.97,.564),
          follow(.340,.598,.646,2.32,.546),follow(.447,.665,.718,2.13,.586)];
}
function faceKeys(p){
  const {blink=0,wink=0,smile=0,squint=0,surprise=0,glance=0,down=0,brow=0,open=0,blush=0}=p;
  const eyes=blush>.52&&blink>.73?23:blush>.25&&wink>.73?21:
    Math.abs(wink)>.73?(wink>0?4:5):Math.abs(wink)>.24?(wink>0?14:15):
    blink>.73?(smile>.46?12:3):blink>.27?2:surprise>.46?6:brow<-.34?7:
    squint>.42?13:blush>.78?22:blush>.32?20:glance<-.55?8:glance>.55?9:down>.6?10:down<-.55?11:smile>.45?1:0;
  const lips=open>.64?(surprise>.46?7:smile>.15?4:6):open>.16?3:smile>.68?2:smile>.27?1:smile<-.25?5:0;
  const angle=p.look||0,yaw=Math.abs(angle),view=(yaw>73.4?2:yaw>54?6:yaw>33?0:4)+(angle>0?1:0);
  const side=yaw>18;
  const pitch=(p.pitch||0)+.32*(p.weight||0)/rad,roll=(p.roll||0)+.26*(p.sway||0)/rad;
  // The source head uses .36 mm per unit. The artist-facing controls use mm.
  const flow=(p.flow||[0,0,0,0]).map(v=>v*.36);
  return [angle,side&&blink<.25&&Math.abs(wink)<.24?(view<4?16:20)+view:eyes,side&&open<.16?8+view:lips,
          pitch,roll,p.swing?.[0]||0,...grooming(p.id,p.t),...flow,flow[3]*Math.sign(p.yaw||0)];
}
async function motions(avatar,out,probeBin,lab){
  const {root,bones,model,act,sample}=avatar;
  const tracks=[],scratch=M(),inv=M(),tmp=V(),q=Q(),scale=V();
  const page={evaluate:async(fn,[id,n])=>Array.from({length:n+1},(_,i)=>{model.pose();return act.apply({id,t:i/n})})};
  const keys=[];let frames=0,maxDrift=0;
  // Integer frame probes come from Three's own skinning, not from the exported curves.
  const watched=avatar.meshes.filter(m=>/Body_(Palm|Index|Thumb|Sleeve)_|Boot_(upper|sole|cuff)_|Oxford|Silk blade|Draped shell/.test(m.label))
    .map(({o,label})=>{
      const p=o.geometry.attributes.position;
      return {o,label,points:Array.from({length:8},(_,i)=>Math.floor((.07+i*.121)*p.count))};
    });
  const labWatch=lab.meshes.filter(m=>/^Body_(?:Coat_shell_[12]|Coat_hem|Sleeve_[RL]|Cuff_[RL]|Tie_blade|Coat_neck_roll_[RL]|Button_2)$/.test(m.label))
    .map(({o,label})=>({o,label,points:Array.from({length:8},(_,i)=>Math.floor((.0625+i*.125)*o.geometry.attributes.position.count))}));
  const capture=(list,dx)=>{
    const data=new Float32Array(list.length*8*3);
    let z=0;
    for(const {o,points} of list)for(const k of points){
      tmp.fromBufferAttribute(o.geometry.attributes.position,k);
      if(o.isSkinnedMesh)o.applyBoneTransform(k,tmp);
      tmp.applyMatrix4(o.matrixWorld);tmp.x+=dx;
      tmp.toArray(data,z);z+=3;
    }
    return probeBin.append(data);
  };
  const wanted=['wave','bow','look_left','cross_arms','heart','dance','stretch','thumbs_up','check_time','reach','offer','stride_l6','stride_r4'];
  const seen=new Set();
  for(const spec of perf.schedule){
    const id=spec[0];
    check(labels[id]&&!seen.has(id),'Unregistered or duplicate clip '+id);seen.add(id);
    if(spec[3]){model.pose();act.reset()}
    const clip=await perf.create(page,id),n=clip.poses.length;
    const samples=new Float32Array(n*bones.length*10),controls=[];
    const test=wanted.includes(id)?new Set([0,Math.round(.22*(n-1)),Math.round(.45*(n-1)),Math.round(.61*(n-1)),n-1]):new Set([0,Math.round((n-1)/2),n-1]);
    const checks=[];
    const travel=clip.poses.at(-1).travel||0;
    const offset=clip.steps>0?-travel:0;
    const last=Array.from(bones,()=>Q());
    for(let i=0;i<n;i++){
      const p=clip.poses[i];sample(p);
      const dx=(p.travel||0)+offset;
      controls.push(faceKeys(p));
      for(const b of bones){
        const j=(i*bones.length+b.index)*10;
        if(b.parent)inv.copy(b.parent.matrixWorld).invert();else inv.identity();
        scratch.copy(b.inv).multiply(inv).multiply(b.o.matrixWorld);
        if(!b.parent)scratch.elements[12]+=dx;
        scratch.decompose(tmp,q,scale);
        // Hair support joints are neutral in the source body. Carry the
        // supplied spring cues on them as an editable Blender approximation.
        if(b.name==='HairBack'||b.name==='HairCurl'){
          const curl=b.name==='HairCurl',s=p.swing||[0,0,0,0];
          q.setFromEuler(new T.Euler((p.weight||0)*.024,(curl?s[1]:s[2])*.42,
              (p.sway||0)*.034+(curl?-.15:.29)*s[3]+(curl?-.08:.12)*s[0],'YXZ'));
        }
        if(q.dot(last[b.index])<0)q.set(-q.x,-q.y,-q.z,-q.w);
        last[b.index].copy(q);
        tmp.toArray(samples,j);q.toArray(samples,j+3);scale.toArray(samples,j+7);
      }
      if(test.has(i)){
        lab.sample(p);
        const verts=capture(watched,dx),labVerts=capture(labWatch,dx);
        const landmarks={};
        for(const key of ['Head','Spine','Wrist_R','Wrist_L','Ankle_R','Ankle_L','Grip_R']){
          const v=tmp.setFromMatrixPosition(avatar.byName[key].o.matrixWorld);v.x+=dx;landmarks[key]=v.toArray();
        }
        checks.push({i,landmarks,verts,labVerts});
      }
      if(id.startsWith('stride_')){
        for(const side of ['R','L']){
          const ankle=tmp.setFromMatrixPosition(model.ankles[side].matrixWorld);
          const expected=p.world[side];
          maxDrift=Math.max(maxDrift,Math.abs(ankle.x+(p.travel||0)-expected.x),Math.abs(ankle.z-expected.z));
        }
      }
    }
    check(samples.every(Number.isFinite),'Non-finite animation '+id);
    frames+=n;
    tracks.push({id,display:labels[id],index:tracks.length+1,seconds:clip.seconds,fps:clip.fps,steps:clip.steps,travel,offset,n,
        samples:out.append(samples),controls,checks});
  }
  check(maxDrift<1e-6,'Unexpected ankle slide '+maxDrift);
  check(actingIds.every(id=>seen.has(id)),'Incomplete acting source');
  console.log('Sampled',tracks.length,'source clips,',frames,'poses, walking target error',maxDrift.toExponential(3),'m');
  const describe=({label,points})=>({name:label,points});
  return {tracks,frames,maxDrift,watch:watched.map(describe),labWatch:labWatch.map(describe)};
}
async function main(){
  fs.mkdirSync(work,{recursive:true});
  const inputs=signature(),classic=await rig(true);
  const meta={v:2,inputs,headControls,glb:classic.glbHash,head:path.basename(head),bones:classic.bones.map(({name,parentName,xyz})=>({name,parent:parentName,xyz}))};
  const lens=text(path.join(stage,'lens.js'));
  meta.headScale=lens.match(/actor\.scale\.set\(([^)]+)\)/)?.[1]?.split(',').map(Number)||[1,1,1];
  meta.headOffset=+(lens.match(/actor\.position\.y\s*=\s*([-\d.]+)/)?.[1]||0);
  const bodies=binary('body.bin'),motion=binary('motion.bin'),probes=binary('probes.bin');
  const cloth=classic.meshes[0].o.material.fragmentShader;
  fs.writeFileSync(cache('cloth.glsl'),cloth);
  try{
    meta.meshes=bodyGeometry(classic,'classic',bodies);
    const lab=await rig(false);
    check(classic.bones.every((b,i)=>b.name===lab.bones[i].name&&diff(b.rest,lab.bones[i].rest)<1e-9),'Costume skeleton mismatch');
    meta.meshes.push(...bodyGeometry(lab,'lab',bodies));
    Object.assign(meta,await motions(classic,motion,probes,lab));
  }finally{bodies.close();motion.close();probes.close()}
  check(inputs.hash===signature().hash,'Source changed while sampling. Retry after the current revision is stable.');
  const timing=meta.tracks.map(t=>[t.id,t.display,t.seconds,t.n,t.fps,t.offset,t.controls]);
  inputs.bodyHash=hash(JSON.stringify([inputs.bodyHash,digest(cache('body.bin')),digest(cache('motion.bin')),
      digest(cache('cloth.glsl')),meta.bones,meta.meshes,headControls,timing]));
  report(cache('rig.json'),meta);
  console.log('Source',inputs.hash.slice(0,16),meta.bones.length,'joints,',meta.meshes.length,'surfaces + head,',meta.headScale,meta.headOffset);
}
module.exports={rig,faceKeys,grooming,main};
if(require.main===module)main().catch(e=>{console.error(e);process.exitCode=1});
