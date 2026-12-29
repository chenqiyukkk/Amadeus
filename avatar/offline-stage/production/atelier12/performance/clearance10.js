// A relaxed hanging forearm clears the hip and free outer shell. Contact
// actions release this adjustment while the lifted hand follows its target.
export function fitClearance({root},wear){
 const rays=['R','L'].map(side=>{
   const arm=root.getObjectByName('Shoulder_'+side);
   const wrist=root.getObjectByName('Wrist_'+side);
   const s=side==='R'?-1:1,p=new T.Vector3(),q=new T.Quaternion();
   const elbow=root.getObjectByName('Elbow_'+side),e=new T.Vector3(),axis=new T.Vector3(0,0,1),extra=new T.Quaternion();
   const shape=pose=>{
     if(!pose||pose.orbit!=null||(!pose.id&&!pose.targets))return;
     arm.parent.worldToLocal(wrist.getWorldPosition(p));
     arm.parent.worldToLocal(elbow.getWorldPosition(e));
     const ramp=T.MathUtils.smoothstep;
     // Resolve the elbow independently when the forearm swings across the
     // waist. Counter-roll the lower arm so the hand stays close to the hip.
     const window=ramp(arm.position.y-p.y,.27,.38)*ramp(s*p.x,.087,.144)*(1-ramp(s*e.x,.140,.165));
     const swing=ramp(p.z,-.039,.007);
     const hinge=ramp(p.z,.005,.116);
     const reach=.009*ramp(p.z,.03,.107)*(1-ramp(s*p.x,.156,.184));
     const out=(.016*swing+.015*hinge+reach)*(1-ramp(p.z,.158,.249));
     // During the weight transfer the trailing hand clears the moving
     // hem. Match all outfits to the heaviest coat on this same motion.
     const drift=.019*ramp(-(pose.targets?.sway||0)*s,.008,.038);
     const theta=window*out+drift;
     if(theta<1e-7)return;
     arm.quaternion.premultiply(q.setFromAxisAngle(axis,s*theta));
     elbow.quaternion.premultiply(extra.setFromAxisAngle(axis,-s*(theta-drift)*.54));
     arm.updateMatrixWorld(true);
   };
   const separate=(pose)=>{
     arm.parent.worldToLocal(wrist.getWorldPosition(p));
     const span=arm.position.y-p.y;
     if(span<=.32 || s*p.x<.095)return;
     const z=Math.abs(p.z+.018);
     const lateral=.187-.0024*(1-T.MathUtils.smoothstep(p.z,-.026,-.006));
     const ramp=T.MathUtils.smoothstep;
     const h=ramp(span,.32,.427)*(1-ramp(z,.036,.171))*ramp(s*p.x,.095,.155);
     const d=lateral-s*p.x;
     const ease=.5*(d+Math.sqrt(d*d+.00015))*(1-ramp(s*p.x,.197,.24));
     if(h*ease<=1e-9)return;
     const theta=Math.min(.091,h*ease/span);
     q.setFromAxisAngle(new T.Vector3(0,0,1),theta*s);
     arm.quaternion.premultiply(q);
     arm.updateMatrixWorld(true);
   };
   return pose=>{separate(pose);shape(pose);};
 });
 return pose=>{
  if(!pose || pose.orbit!=null || (!pose.id&&!pose.targets))return;
  for(const alter of rays)alter(pose);
 };
}
import * as T from 'three';
