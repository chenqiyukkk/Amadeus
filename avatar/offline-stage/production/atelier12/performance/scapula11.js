// Slide the shoulder centres on the ribcage before resolving the sleeve caps.
// Every sample is absolute, including the return to neutral after a seek.
import {s} from './sew10.js';
import * as T from 'three';
export function shoulders11({root}){
 const relax=new T.Quaternion(),forward=new T.Vector3(0,0,1);
 const pair=['R','L'].map(k=>{
   const a=root.getObjectByName('Shoulder_'+k);
   return {a,w:root.getObjectByName('Wrist_'+k),p:a.position.clone(),sg:k==='R'?-1:1};
 });
 return ({id,t=0,targets,orbit})=>{
   const span=(a,b,c,d)=>s(a,b,t)*(1-s(c,d,t));
   for(const {a,w,p,sg} of pair){
     a.position.copy(p);
     let x=0,y=0,z=0;
     if(id==='wave'){
       const lift=span(.024,.302,.672,.958);
       if(sg<0){
         x=-4*lift;y=22*lift+1.4*lift*Math.cos(17.32*t);z=5*lift;
       }else{y=-1.8*lift;z=-1.2*lift}
     }else if(id==='cross_arms'){
       const high=sg<0,grip=high?span(.029,.315,.717,.988):span(.097,.407,.65,.925);
       x=(high?-9:-6)*grip;y=(high?-7:4)*grip;z=(high?39:27)*grip;
     }else if(id==='adjust_tie'){
       const e=span(.03,.308,.683,.973);x=-2.2*e;z=4*e;y=(sg<0?3:1.9)*e;
     }else if(!id&&targets&&orbit==null){
       const amount=(targets.arm||0)*sg;
       z=-17*amount; y=-2.3*amount;
     }
     // In the inspection stance the humerus settles in the socket. A
     // small abduction keeps the wrist clear of the hip as the clavicle
     // returns inward. Release before contact IK takes over.
     if(id||targets||orbit!=null){
       const radius=2*Math.acos(Math.min(1,Math.abs(a.quaternion.w)));
       const carrying=(id==='offer'||id==='reach')&&sg<0;
       const carry=carrying?(id==='offer'?1-s(.67,.90,t):s(.02,.28,t)):0;
       const rest=(1-s(.145,.557,radius))*(1-carry);
       x-=8*rest;
       // At rest the palm turns slightly towards the outside of the thigh.
       // Fade away before the letter, tie, wave or crossed-arm contact.
       const loose=rest*(1-s(.215,.572,2*Math.acos(Math.min(1,Math.abs(w.quaternion.w)))));
       w.rotateY(-sg*.324*loose);
       w.rotateZ(-sg*.078*loose);
       a.quaternion.premultiply(relax.setFromAxisAngle(forward,sg*.0153*rest));
     }
     a.position.x+=sg*x*.001;a.position.y+=y*.001;a.position.z+=z*.001;
   }
   root.updateMatrixWorld(true);
 };
}
