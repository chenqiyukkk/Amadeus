'use strict';
const path=require('path'),fs=require('fs');
const deps=process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules');
const app=process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../../..');
const base=path.resolve(process.env.PERFORMANCE||path.resolve(__dirname,'.'));
const source=require(path.join(deps,'esbuild')).buildSync({
 stdin:{contents:`${require('./install10.cjs').stage()}
import {fittingStance} from './stance10.js';import * as T from 'three';import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';import {suit} from './walker.js'; import {createActing} from '${path.resolve(base,'../character/acting.js').replaceAll('\\','/')}';module.exports={T,GLTFLoader,suit,createActing,install10,fittingStance};`,resolveDir:base},
 alias:{bones:path.join(app,'avatar/kurisu3d/src')},nodePaths:[deps],platform:'node',format:'cjs',write:false,bundle:true,
}).outputFiles[0].text;
const m={exports:{}};Function('module','require',source)(m,require);
const {T,GLTFLoader,suit,createActing,install10,fittingStance}=m.exports;
const b=Buffer.from(fs.readFileSync(path.join(app,'avatar/kurisu3d/runtime/lab.js'),'utf8').split('"')[1],'base64');
const {PI,sin,cos,min,max,abs}=Math,rad=PI/180;
const wp=o=>o.getWorldPosition(new T.Vector3());
const wq=o=>o.getWorldQuaternion(new T.Quaternion());

(async()=>{
 const gltf=await new GLTFLoader().parseAsync(b.buffer.slice(b.byteOffset,b.byteOffset+b.byteLength),'');
 globalThis.window={};const model=suit(gltf,{classic:true});const update=install10(model,'classic');const act=createActing(model);
 const {pose,root,headJoint}=model;pose();root.updateMatrixWorld(true);update({});
 const names=require('../rig/form10-classic.json').bones.map(b=>b.name);
 const rig=names.map(n=>root.getObjectByName(n)),inv=rig.map(o=>wq(o).invert());
 let posed=false
 const Q=new T.Quaternion(),vec=new T.Vector3()
 const jointWorld=()=>Object.fromEntries(rig.map((o,i)=>{
       const v=wp(o),q=wq(o).multiply(inv[i]),scl=o.getWorldScale(new T.Vector3());
       return [names[i],[v.x,-v.z,v.y,q.w,q.x,-q.z,q.y,scl.x,scl.z,scl.y]];
    }));
 const keys=require('./schedule10.json')[1].poses.map((p,index)=>{
    const t=p.targets
    if(p.id){
       pose()
       window.envelope=p.envelope;act.apply(p)
       posed=true
    }else{
       if(posed)act.reset()
       posed=false
       pose({yaw:p.yaw*rad,look:p.look*rad,phase:p.phase,step:p.step,travel:p.travel,targets:t})
       headJoint.rotateZ(p.roll*rad);headJoint.rotateX(p.pitch*rad)
    }
    root.updateMatrixWorld(true);
    update(p);
    const ray=vec.set(0,0,1).applyQuaternion(headJoint.getWorldQuaternion(Q).invert())
    const head=(Math.atan2(-ray.x,ray.z)/rad+360)%360
    const bones=jointWorld();
    const prop=root.getObjectByName('Studio • sealed letter')
    let letter
    if(prop?.visible&&prop.scale.x>1e-7){
      const v=wp(prop),q=wq(prop.parent).multiply(prop.quaternion)
      letter=[v.x,-v.z,v.y,q.w,q.x,-q.z,q.y,prop.scale.x]
    }
    const twist=root.getObjectByName('Shoulder_R').rotation.x-root.getObjectByName('Shoulder_L').rotation.x;
    const wind=(5*Math.tanh(.95*twist)+(root.userData.bladeDrift||0))*.001;
    const s=(a,b)=>p.id==='adjust_tie'?T.MathUtils.smoothstep(p.t,a,b):0;
    const tie=[s(.265,.358)*(1-s(.61,.745)),
      s(.264,.454)*(1-s(.454,.596))-.74*s(.479,.61)*(1-s(.61,.746)),
      s(.298,.55)*(1-s(.706,.906)),s(.718,.764)*(1-s(.764,.87)),wind/.01];
    return {bones,head,letter,tie,stance:t&&['R','L'].map(s=>t[s])};
 });
 if(JSON.stringify(keys).includes('null'))throw Error('Non-finite transform');
 fs.writeFileSync('../../audit/keys.json',JSON.stringify(keys));
 act.reset();pose();
 pose({targets:fittingStance()});root.updateMatrixWorld(true);update({orbit:0});
 const neutral=jointWorld();
 fs.writeFileSync('../../audit/stance.json',JSON.stringify(neutral));
 console.log(keys.length,names.length,'Stand',neutral.Ankle_R.slice(0,3),neutral.Ankle_L.slice(0,3));
})().catch(e=>{console.error(e);process.exitCode=1});
