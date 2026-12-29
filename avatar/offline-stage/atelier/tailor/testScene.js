import * as T from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {suit} from './suit.js';
window.test=async()=>{
 const gltf=await new GLTFLoader().parseAsync(Uint8Array.from(atob(window.__kurisuSource),c=>c.charCodeAt(0)).buffer,'');
 const {root,pose,headJoint}=suit(gltf);
 const names=new Set();root.traverseVisible(m=>{if(m.isMesh&&m.name)names.add(m.userData.sourceName||m.name)});
 if([...names].some(n=>!/^Body_|^Boot_/.test(n)))throw Error('old head part');
 const ankle=s=>root.getObjectByName('Ankle_'+s).getWorldPosition(new T.Vector3());
 const socket=headJoint.getWorldPosition(new T.Vector3());
 if(socket.distanceTo(new T.Vector3(0,1.393,.021))>1e-7)throw Error('head bind origin');
 const soles=[];
 root.traverseVisible(o=>{if(o.name==='Boot_heel'||o.name==='Boot_sole')soles.push(o)});
 function floor(){
   let y=Infinity;
   const v=new T.Vector3();
   for(const m of soles){
     const p=m.geometry.attributes.position;
     for(let i=0;i<p.count;i++) y=Math.min(y,v.fromBufferAttribute(p,i).applyMatrix4(m.matrixWorld).y);
   }
   return Math.abs(y);
 }
 const stats={sole:0,drift:0,floor:0,turnLift:0,lookError:0};
 for(const sign of [-1,1])for(let i=0;i<=96;i++){
   const f=i/96,yaw=sign*Math.PI/2;
   pose({yaw,look:yaw*.72,travel:f*.64,step:1});
   if(root.position.x)throw Error('root drift');
   stats.sole=Math.max(stats.sole,floor());
   const lead=sign>0?'L':'R';
   const support=f<.5?lead:(lead==='L'?'R':'L');
   const foot=ankle(support);
   const offset=sign*foot.x+f*.64;
   stats.drift=Math.max(stats.drift,Math.abs(offset-(f<.5?.158:.478)));
   stats.floor=Math.max(stats.floor,Math.abs(foot.y-.074));
   pose({yaw:yaw*f,look:yaw*Math.sqrt(f)});
   stats.sole=Math.max(stats.sole,floor());
   const head=new T.Vector3(0,0,1).applyQuaternion(headJoint.getWorldQuaternion(new T.Quaternion()));
   stats.lookError=Math.max(stats.lookError,Math.abs(Math.atan2(head.x,head.z)-yaw*Math.sqrt(f)));
   const heights=[ankle('L').y,ankle('R').y];
   stats.turnLift=Math.max(stats.turnLift,Math.max(...heights)-.074);
   stats.floor=Math.max(stats.floor,Math.abs(Math.min(...heights)-.074));
   for(const phase of [.125,.25,.375,.625,.75,.875]){
     pose({yaw:yaw*f,phase,step:T.MathUtils.smoothstep(f,.65,1)});
     stats.sole=Math.max(stats.sole,floor());
   }
 }
 if(stats.sole>1e-6||stats.drift>1e-6||stats.floor>1e-6||stats.turnLift>.027||stats.lookError>1e-6)throw Error(JSON.stringify(stats));
 console.log(JSON.stringify(stats));
 const scene=new T.Scene(),camera=new T.OrthographicCamera(-.34,.34,1.66,-.042,.5,5);
 camera.position.z=2.75;scene.add(root);
 const renderer=new T.WebGLRenderer({alpha:true,antialias:true,preserveDrawingBuffer:true});
 renderer.setSize(680,1702);renderer.setClearColor(0,0);
 const poses=[[0,0,0],[.5,0,0],[1,0,0],[1,0,1],[1,.25,1],[-1,.5,1],[0,0,0]];
 const images=[];
 for(const [angle,phase,step] of poses){
   const yaw=angle*Math.PI/2;
   pose({yaw,look:yaw*.8,phase,step});
   renderer.render(scene,camera);
   images.push(renderer.domElement.toDataURL().split(',')[1]);
 }
 if(images[0]!==images.pop())throw Error('frame history');
 const strip=document.createElement('canvas');strip.width=1920;strip.height=708;
 const ctx=strip.getContext('2d');
 ctx.fillStyle='#a2b4bf';ctx.fillRect(0,0,1920,708);
 for(const [j,src] of images.entries()){
   const img=new Image();img.src='data:image/png;base64,'+src;await img.decode();
   ctx.drawImage(img,0,200,680,1500,j*320,0,320,708);
 }
 const sheet=strip.toDataURL().split(',')[1];
 strip.width=8*250;strip.height=2*556;
 ctx.fillStyle='#b4c1c8';ctx.fillRect(0,0,strip.width,strip.height);
 for(let i=0;i<16;i++){
   pose({yaw:i>=8?Math.PI/2:Math.PI*i/14,step:i>=8?1:0,phase:i/8});
   renderer.render(scene,camera);
   ctx.drawImage(renderer.domElement,0,200,680,1500,(i%8)*250,i>=8?556:0,250,556);
 }
 const steps=strip.toDataURL().split(',')[1];
 Object.assign(camera,{left:-.126,right:.126,top:1.424,bottom:1.122});camera.updateProjectionMatrix();
 renderer.setSize(1008,1208);
 strip.width=1512;strip.height=906;
 ctx.fillStyle='#aaa';ctx.fillRect(0,0,strip.width,strip.height);
 for(const [j,yaw] of [0,.61].entries()){
   pose({yaw});
   renderer.render(scene,camera);
   ctx.drawImage(renderer.domElement,j*756,0,756,906);
 }
 return [...images,sheet,steps,strip.toDataURL().split(',')[1]];
};
