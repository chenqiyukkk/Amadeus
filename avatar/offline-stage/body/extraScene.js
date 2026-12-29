import * as T from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {rigModel} from '../../kurisu3d/src/rig.js';
import {createLegs} from '../../kurisu3d/src/legs.js';
import {pose} from './extraPose.js';
import {stylize} from '../../kurisu3d/src/ink.js';
const width=480,height=800,scale=470,top=1.66;
const counts={nod:28,shake:32,explain:40,think:40,bow:40,shrug:32,cheer:36,offer:40};
const {sin,cos,PI}=Math, ease=T.MathUtils.smoothstep;
window.start=async()=>{
 const gltf=await new GLTFLoader().parseAsync(Uint8Array.from(atob(window.__kurisuSource),c=>c.charCodeAt(0)).buffer,'');
 const nodes=gltf.scene.children.slice(),rig=rigModel(gltf),root=rig.root;
 const [base,spine]=rig.bones;
 // The two welt pairs are RRLL in the original GLB.
 [nodes[62],nodes[63]]=[nodes[63],nodes[62]];
 const legs=createLegs({root,base,spine,nodes});
 stylize(root);
 const scene=new T.Scene(),camera=new T.OrthographicCamera(-width/2/scale,width/2/scale,top,top-height/scale,.5,5);
 camera.position.z=2.75;
 scene.add(root);
 const renderer=new T.WebGLRenderer({alpha:true,antialias:true,preserveDrawingBuffer:true});
 renderer.setSize(width*2,height*2);
 renderer.setClearColor(0,0);
 const pixel=o=>{
   const v=o.getWorldPosition(new T.Vector3());
   return [width/2+scale*v.x,(top-v.y)*scale].map(x=>+x.toFixed(3));
 };
 const V=(...v)=>new T.Vector3(...v), Q=new T.Quaternion();
 function arm(side,amount,target,axis,normal,pole){
   const sign=side==='R'?-1:1;
   const rotations=pose(V(sign*.116,1.28,-.016),V(sign*.126,1.064,-.028),V(sign*.156,side==='R'?.834:.852,-.03),
      V(...target),V(...axis),V(...normal),V(...pole),side);
   for(const [j,name] of ['Shoulder','Elbow','Wrist'].entries()){
     root.getObjectByName(name+'_'+side).quaternion.slerpQuaternions(Q,rotations[j],amount);
   }
   root.getObjectByName('SleeveFold_'+side).quaternion.slerpQuaternions(Q,rotations[1],amount/2);
 }
 window.frame=(clip,i)=>{
   const t=i/(counts[clip]-1);
   const env=(a,b,c,d)=>ease(t,a,b)*ease(1-t,1-d,1-c);
   const hold=env(0,.34,.63,1),body=env(.015,.39,.59,.99),trail=env(.06,.44,.66,1);
   const p={smile:.47,pitch:.015};
   let lean=0,turn=0,raise=0;
   const arms=[];
   switch(clip){
     case 'nod':{
       const dip=env(.1,.39,.415,.76),settle=env(.61,.78,.79,1);
       p.pitch+=.32*dip-.044*settle-.04*env(0,.1,.11,.23);
       p.blink=env(.19,.31,.34,.46);p.smile+=.32*hold;
       lean=.061*env(.14,.45,.47,.88);
       break;
     }
     case 'shake':{
       const s=sin(4*PI*t)*env(0,.17,.76,1);
       p.yaw=.39*s;p.roll=-.045*s;p.pitch+=.052*hold;
       p.thinking=.82*body;p.smile-=.43*body;
       turn=.065*sin(4*PI*t-.48)*hold;
       break;
     }
     case 'explain':{
       const beat=sin(4*PI*t)*hold;
       p.sway=.044*body;p.yaw=-.19*trail;p.roll=-.06*hold;
       p.listening=.65*hold;turn=-.13*body;
       arms.push(['R',hold,[-.339,1.17+.049*beat,.19],[-.88,.25,.46],[.25,1,.1],[-.19,-1,-.3]]);
       break;
     }
     case 'think':
       p.sway=-.044*body;p.yaw=.18*trail;p.roll=-.12*hold;p.pitch+=.09*hold;
       p.thinking=hold;p.gazeX=.7*trail;p.gazeY=.26*trail;p.smile-=.42*hold;p.grasp=.27*hold;
       arms.push(['R',hold,[-.052,1.326,.168],[.55,.84,-.16],[.75,-.52,-.6],[-.18,-1,-.1]]);
       break;
     case 'bow':
       lean=.47*body;p.pitch+=.213*hold;p.blink=env(.12,.24,.68,.82);
       p.smile+=.23*body;
       break;
     case 'shrug':
       raise=.024*body;p.roll=.156*trail;p.yaw=-.1*body;p.listening=hold;
       p.sway=-.025*body;p.smile-=.18*hold;
       for(const s of [-1,1])arms.push([s<0?'R':'L',s<0?hold:body,[s*.333,1.24+raise,.156],[s*.89,.36,.28],[-s*.34,1,.15],[s*.14,-1,-.25]]);
       break;
     case 'cheer':{
       const pump=env(.26,.44,.47,.69);
       p.grasp=env(.05,.25,.74,.95);p.sway=-.055*body;p.roll=.08*hold;
       p.smile+=.49*hold;p.mouth=.46*pump;lean=.062*trail;
       arms.push(['R',hold,[-.224,1.285+.114*pump,.164],[.17,.98,.07],[1,-.16,.18],[-.6,-1,.2]]);
       break;
     }
     case 'offer':
       p.sway=-.018*body;p.pitch+=.14*trail;p.smile+=.31*body;lean=.135*body;
       for(const s of [-1,1])arms.push([s<0?'R':'L',hold,[s*.052,1.088,.366],[-s*.24,.07,1],[0,1,-.07],[s*.54,-1,-.36]]);
       break;
   }
   rig.update(p,0);
   spine.rotation.x+=lean;spine.rotation.y+=turn;
   spine.position.y+=raise;
   if(clip==='bow'){
     for(const side of ['R','L'])root.getObjectByName('Shoulder_'+side).rotateX(-lean*.89);
   }
   arms.forEach(a=>arm(...a));
   if(clip==='cheer'){
     for(const finger of ['Index','Middle','Ring','Little']){
       root.getObjectByName(finger+'IP_R').rotateZ(.44*p.grasp);
       root.getObjectByName(finger+'DIP_R').rotateZ(.43*p.grasp);
     }
   }
   renderer.render(scene,camera);
   if(renderer.getContext().isContextLost())throw Error('context lost');
   return {png:renderer.domElement.toDataURL(),palm:pixel(rig.arms.grip)};
 };
 return {counts,width,height,scale};
};

