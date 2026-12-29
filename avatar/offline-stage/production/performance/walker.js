import * as T from 'three';
import {rigModel} from 'bones/rig.js';
import {createLegs} from 'bones/legs.js';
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
 function pose({yaw=0,look=yaw,phase,step=0,travel=0,targets=null}={}){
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
     drop=Math.max(drop,.726-lift-Math.sqrt(.726**2-reach));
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
