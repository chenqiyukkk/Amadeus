import * as T from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {rigModel} from '../../kurisu3d/src/rig.js';
import {createLegs} from '../../kurisu3d/src/legs.js';
import {route} from '../../kurisu3d/src/walk.js';
import {stylize} from '../../kurisu3d/src/ink.js';
const width=480,height=800,scale=470,top=1.66;
const counts={idle:20,turnLeft:21,walkLeft:24,turnRight:21,walkRight:24,reach:40,wave:40};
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
 window.frame=(clip,i)=>{
   const n=counts[clip],loop=/walk|idle/.test(clip),t=loop?i%n/n:Math.min(i/(n-1),1);
   const p={smile:.47,pitch:.015};
   let w=null;
   if(clip==='idle'){
     p.breath=.42*sin(2*PI*t);p.roll=.005*sin(2*PI*t);
   }else if(/Left|Right/.test(clip)){
     const dir=clip.endsWith('Left')?-1:1;
     const path=route(0,dir*2.33);
     const u=loop?1:ease(t,0,1);
     w=path.sample(path.duration/9*(3+(loop?2*t:0)));
     if(!loop){
       for(const [s,x,z] of [['R',-.067,-.013],['L',.063,.007]]){
         const a=ease(t,...(s===(dir>0?'L':'R')?[0,.50]:[.50,1]));
         const f=w[s];
         // Keep the supporting foot fixed in world space as the hips rotate.
         const h=w.yaw,r=h*u;
         const X=x+(cos(h)*f.x+sin(h)*f.z-x)*a;
         const Z=z+(cos(h)*f.z-sin(h)*f.x-z)*a;
         f.x=cos(r)*X-sin(r)*Z;f.z=sin(r)*X+cos(r)*Z;
         f.yaw=(h+f.yaw)*a-r;
         f.y=.074-w.y*u+.049*sin(PI*a)**2;
       }
       w.y*=u;w.yaw*=u;w.stride*=u;
     }
     p.yaw=dir*(.28*sin(PI*u)-.38*u);
     p.pitch+=.035*u;
     p.sway=.018*w.stride;
   }else if(clip==='reach'){
     p.reach=ease(t,0,.38)*ease(1-t,0,.38);
     p.grasp=ease(t,.43,.53)*ease(1-t,.18,.36);
     p.pitch+=.14*p.reach;p.yaw=-.16*p.reach;p.gazeX=-.74*p.reach;p.gazeY=-.6*p.reach;
   }else{
     p.lift=ease(t,0,.29)*ease(1-t,0,.29);
     p.wave=sin(PI*7*t)*p.lift;p.roll=.055*p.lift;p.smile+=.39*p.lift;
   }
   root.rotation.y=w?.yaw||0;root.position.y=w?.y||0;
   rig.update(p,0);
   legs.update(w);
   if(w){
     spine.rotation.y+=.085*w.stride;
     for(const [s,a] of [['R',1],['L',-1]]){
       root.getObjectByName('Shoulder_'+s).rotateX(.32*w.stride*a);
       root.getObjectByName('Elbow_'+s).rotateX(-.13*Math.abs(w.y));
     }
   }
   renderer.render(scene,camera);
   if(renderer.getContext().isContextLost())throw Error('context lost');
   return {png:renderer.domElement.toDataURL(),palm:pixel(rig.arms.grip),R:pixel(legs.feet.R),L:pixel(legs.feet.L),support:w?.support};
 };
 return {counts,width,height,scale};
};


