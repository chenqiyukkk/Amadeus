import * as T from 'three';
import {rigModel} from 'bones/rig.js';
import {createLegs} from './legs11.js';
import {route} from 'bones/walk.js';
import {dress} from './fabric.js';
const {sin,cos,PI,abs}=Math;
const smooth=T.MathUtils.smoothstep, mix=T.MathUtils.lerp;
export const stride=.64;
// Takes ownership of a fresh Kurisu Lab GLTFLoader result. All geometry
// is in metres. Parent the replacement head under headJoint at local zero.
// One cycle at 24 fps / 24 frames is 0.64 m/s. Supply phase OR travel.
// At phase 0 the foot on the target side leads, at 0.5 the other leads.
// Ramp step at startup/stop, avoiding a change in direction mid-stride.
export function suit(gltf,{classic=false}={}){
 const nodes=gltf.scene.children.slice();
 const rig=rigModel(gltf),{root}=rig;
 const [base,spine,headJoint]=rig.bones;
 // Move the physical hip and thorax hinge, preserving the supplied head,
 // hair, hands and shoulder landmarks in world space at rest.
 base.position.y+=.078;
 for(const c of spine.children)c.position.y-=.078;
 root.updateMatrixWorld(true);
 [nodes[62],nodes[63]]=[nodes[63],nodes[62]];
 const legs=createLegs({root,base,spine,nodes});
 headJoint.children.forEach(c=>c.visible=false);
 root.traverse(o=>{
   if(o.isMesh&&!o.material.name.startsWith('Body_'))o.visible=false;
 });
 dress(root,legs,{classic,base,spine});
 const path=route(0,2.33);
 const cycleOrigin=path.sample(path.duration/3).x;
 const collars=['R','L'].map(s=>{
   const ankle=legs.feet[s];
   const cuff=ankle.children.find(o=>o.name==='Boot_cuff');
   // A soft shaft follows the calf while the outsole follows ankle IK.
   cuff.geometry.translate(0,-.015,0);
   cuff.position.y=.015;
   return {ankle,cuff};
 });
 // Each stance pose contains world-space sole locks. Head and shoulder
 // lead are independent of these locks. Preserve the authored segment lengths
 // and distribute axial rotation over the thigh, shin and ankle.
 const limb=['R','L'].map((side,i)=>{
   const [hip,knee,ankle]=legs.bones.slice(i*3,i*3+3);
   const u=knee.position.clone(),l=ankle.position.clone();
   const U=u.length(),L=l.length();
   const thigh=u.clone().normalize(),shin=l.clone().normalize();
   const restAxis=u.clone().add(l).normalize();
   const restPole=u.clone().addScaledVector(restAxis,-u.dot(restAxis)).normalize();
   const sg=i===0?-1:1;
   const shoulder=root.getObjectByName('Shoulder_'+side);
   const elbow=root.getObjectByName('Elbow_'+side),fold=root.getObjectByName('SleeveFold_'+side);
   const wrist=root.getObjectByName('Wrist_'+side);
   const rot=new T.Quaternion(),footRot=new T.Quaternion(),axis=new T.Vector3(),pole=new T.Vector3(),up=new T.Vector3(),low=new T.Vector3();
   return (t,h)=>{
     const f=t[side],yaw=f.heading-h;
     const X=f.x-t.x,Z=f.z-t.depth,C=cos(h),S=sin(h);
     axis.set(C*X-S*Z,f.y+t.drop,C*Z+S*X).sub(base.position).sub(hip.position);
     const span=axis.length();
     if(span>U+L+1e-8)throw Error('Stance leg out of reach '+side+' at '+t.i);
     axis.divideScalar(span);
     const lateral=.102*sg+.62*yaw;
     pole.set(sin(lateral),0,cos(lateral)).lerp(restPole,1-(t.active??1));
     pole.addScaledVector(axis,-pole.dot(axis)).normalize();
     const along=(U*U-L*L+span*span)/(2*span);
     up.copy(axis).multiplyScalar(along).addScaledVector(pole,Math.sqrt(Math.max(0,U*U-along*along)));
     low.copy(axis).multiplyScalar(span).sub(up).normalize(); up.normalize();
     knee.position.copy(u); ankle.position.copy(l);
     hip.quaternion.setFromUnitVectors(thigh,up).premultiply(rot.setFromAxisAngle(up,-yaw*.48));
     rot.setFromUnitVectors(shin,low).premultiply(footRot.setFromAxisAngle(low,-yaw*.69));
     knee.quaternion.copy(hip.quaternion).invert().multiply(rot);
     ankle.rotation.set(f.pitch,yaw,0,'YXZ');
     ankle.quaternion.premultiply(rot.invert());
     shoulder.rotation.set(t.arm*sg+t.relax*.065+(t.bias||0),sg*.046*t.relax,sg*(t.relax*.055+t.spread));
     const bend=-.139*t.relax+.275*sg*t.arm+(t.carry?.[side]||0);
     elbow.rotation.set(bend,0,0);fold.rotation.set(.5*bend,0,0);
     wrist.rotation.set(-sg*t.arm*.18+.082*(t.curl||0),sg*.126*(t.curl||0),-sg*t.relax*.045);
     if(t.curl!==undefined){
       const q=t.curl*Math.PI/180*(sg===1?.83:1);
       const shape=[[-20,10,9,0],[-11,6,10,5],[-8,10,17,8],[-5,16,21,10],[0,20,25,10]];
       ['Thumb','Index','Middle','Ring','Little'].forEach((n,i)=>{
          const [d,u,b,c]=shape[i],get=k=>root.getObjectByName(n+k+'_'+side);
          get('').rotation.set(q*d,0,-sg*u*q);
          get('IP').rotation.set(0,0,-sg*b*q);
          if(i)get('DIP').rotation.set(0,0,-sg*c*q);
       });
     }
   };
 });
 const upAxis=new T.Vector3(0,1,0);
 function contactPose(t,yaw,look){
    // At rest a 0.44 mm conservative shortening of the leg used to change
    // the knee silhouette by several pixels in the very first drawn cell.
    // Use the measured lengths through the ease-in instead. Do not change
    // the foot locations, the heading, or the 108 authored spin keys.
    if(t.active<.53){
      const c=cos(yaw),s=sin(yaw);
      let minimum=0;
      for(const [side,k] of [['R',0],['L',3]]){
        const f=t[side],x=f.x-t.x,z=f.z-t.depth;
        const h=legs.bones[k].position;
        const reach=legs.bones[k+1].position.length()+legs.bones[k+2].position.length();
        const delta=(c*x-s*z-base.position.x-h.x)**2+(s*x+c*z-base.position.z-h.z)**2;
        minimum=Math.max(minimum,base.position.y+h.y-f.y-Math.sqrt(Math.max(.1,reach*reach-delta)));
      }
      t={...t,drop:Math.max(minimum,t.drop*smooth(t.active,0,.53))};
    }
   root.position.set(t.x,-t.drop,t.depth);
   root.rotation.y=yaw;
   rig.update({smile:.47,breath:t.breath},0);
   spine.rotation.set(t.lean,t.twist,t.sway,'YXZ');
   headJoint.quaternion.copy(spine.quaternion).invert().multiply(new T.Quaternion().setFromAxisAngle(upAxis,look-yaw));
   limb[0](t,yaw);limb[1](t,yaw);
   for(const {ankle,cuff} of collars){
     cuff.quaternion.copy(ankle.quaternion).invert();
     cuff.quaternion.slerp(new T.Quaternion(),.22);
   }
   root.updateMatrixWorld(true);
 }
 let wasContact=false;
 // Gesture IK and the letter anchor are evaluated before sleeve fitting.
 // Reset the sliding shoulder origins even when the last pose was a seek.
 const glenoids=['R','L'].map(side=>{
   const bone=root.getObjectByName('Shoulder_'+side);
   return [bone,bone.position.clone()];
 });
 function pose({yaw=0,look=yaw,phase,step=0,travel=0,targets=null}={}){
   for(const [bone,neutral] of glenoids)bone.position.copy(neutral);
   root.userData.bladeDrift=targets?.tie||0;
   if(targets?.mode==='stance'){ wasContact=true;return contactPose(targets,yaw,look); }
   if(wasContact){root.getObjectByName('Wrist_L').quaternion.identity();wasContact=false;}
   const f=((phase??(abs(travel)/stride))%1+1)%1;
   const a=abs(yaw)/(PI/2),d=yaw<0?-1:1;
   const w=T.MathUtils.clamp(step,0,1);
   const run=path.sample(path.duration*(3+2*f)/9);
   const feet={};
   // Plant one foot while the other changes heading. Targets expressed in
   // world space before conversion to the rotating pelvis frame.
   let drop=0;
   for(const [s,x,z] of [['R',-.067,-.013],['L',.063,.007]]){
     const sign=s==='R'?-1:1;
     const u=sign===d?smooth(a,0,.5):smooth(a,.5,1);
     const X=mix(x,d*z,u),Z=mix(z,-d*x,u);
     const foot=run[d===1?s:(s==='R'?'L':'R')];
     const h=run.yaw;
     // route includes a small lateral pelvis arc. Cancel its projected
     // horizontal component because the external camera moves uniformly.
     const fore=cos(h)*foot.x+sin(h)*foot.z+run.x-cycleOrigin-f*stride;
     const lateral=cos(h)*foot.z-sin(h)*foot.x;
     const fx=mix(cos(yaw)*X-sin(yaw)*Z,-d*lateral,w);
     const fz=mix(sin(yaw)*X+cos(yaw)*Z,fore,w);
     const lift=mix(.026*sin(PI*u)**2,(foot.y+run.y-.074)*.66,w);
     feet[s]={x:fx,z:fz,y:.074+lift,yaw:(d*u*PI/2-yaw)*(1-w),pitch:foot.pitch*.62*w};
     if(targets){Object.assign(feet[s],targets[s]);continue;}
     const reach=(fx-(sign<0?-.061:.057))**2+(fz-.013)**2;
     drop=Math.max(drop,.804-lift-Math.sqrt(.804**2-reach));
   }
   // Crossfading into a stride can put the opposite shoes into swing.
   // Remove the common lift and fade out toe roll at ground contact.
   const common=Math.max(0,Math.min(feet.L.y,feet.R.y)-.074);
   if(common>1e-9){
     for(const foot of Object.values(feet)){
       foot.pitch*=Math.max(0,1-common/(foot.y-.074));
       foot.y-=common;
     }
     drop+=common;
   }
   drop=Math.max(drop,(-run.y-.009*sin(2*PI*f)**2)*w+.009*sin(2*PI*a)**2*(1-w));
   if(targets)drop=targets.drop;
   for(const f of Object.values(feet))f.y+=drop;
   root.position.set(0,w||a?-drop:0,targets?.depth??0);
   root.rotation.y=yaw;
   const swing=targets?targets.arm:d*run.stride*w;
   rig.update({smile:.47},0);
   spine.rotation.set(.035*w,.10*swing,.017*swing+.028*d*sin(2*PI*a)*(1-w),'YXZ');
   headJoint.quaternion.copy(spine.quaternion).invert().multiply(new T.Quaternion().setFromAxisAngle(new T.Vector3(0,1,0),look-yaw));
   legs.update(w||a?feet:null);
   for(const {ankle,cuff} of collars){
     cuff.quaternion.copy(ankle.quaternion).invert();
     cuff.quaternion.slerp(new T.Quaternion(),.22);
   }
   for(const [s,k] of [['R',1],['L',-1]]){
     root.getObjectByName('Shoulder_'+s).rotation.set(.382*k*swing+.024*w,0,-k*(.035*w+.042*sin(PI*a)));
     root.getObjectByName('Elbow_'+s).rotation.set(-(.131-.056*k*swing)*w,0,0);
     root.getObjectByName('SleeveFold_'+s).rotation.set(-(.131-.056*k*swing)*w*.5,0,0);
   }
   root.updateMatrixWorld(true);
 }
 pose();
 return {root,headJoint,spine,pose,ankles:legs.feet,legs,base,rig};
}



