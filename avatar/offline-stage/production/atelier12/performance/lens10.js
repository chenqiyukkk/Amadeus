import {fittingStance} from './stance10.js';
import {silkResponse} from './silk.js';
import * as T from 'three';
import {heading,shapes} from './angles.js';
import {fringePass} from './shade.js';
import {variants} from './patches.js';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {changeOutfit,garmentHair} from './wardrobe.js';
import {suit} from './walker.js';
import {createActing,actingIds} from '../character/acting.js';
const decode=s=>Uint8Array.from(atob(s),c=>c.charCodeAt(0)).buffer;
window.createRig=async ({geometry,meta,stations,portrait,sideImage,vs,fs,classic=false,wear='classic'})=>{
 vs=garmentHair(vs,wear);
 const gltf=await new GLTFLoader().parseAsync(decode(window.__kurisuSource),'');
 const model=suit(gltf,{classic});
 changeOutfit(model,wear==='form'?'classic':wear);
 const update10=window.install10(model,wear);
 const {root,headJoint,spine,pose,ankles}=model;
 const silk=silkResponse(root);
 const act=createActing(model);
 const actor=new T.Group();actor.name='Ink • original portrait';
 headJoint.add(actor);actor.scale.set(1.033,1.031,1.018);actor.position.y=.00258;
 const binary=decode(geometry);
 const atlas=shapes(stations,binary.byteLength/20);
 window.setKey=(d,s)=>atlas.put(d,decode(s));
 const sheet=await new T.TextureLoader().loadAsync(portrait);
 sheet.colorSpace=T.NoColorSpace;sheet.anisotropy=8;
 const sideSheet=await new T.TextureLoader().loadAsync(sideImage);sideSheet.colorSpace=T.NoColorSpace;sideSheet.anisotropy=8;
 const params={around:{value:0},hairDepth:{value:null},shadowFrame:{value:new T.Vector4(0,0,0,0)},torso:{value:new T.Matrix3()},wardrobe:{value:classic?1:0},express:{value:new T.Vector4(0,0,0,0)},affect:{value:new T.Vector4(0,0,0,0)},flow:{value:new T.Vector4(0,0,0,0)},groom:{value:new T.Vector4(0,0,0,0)},gravity:{value:new T.Vector4()},swing:{value:new T.Vector4()},sideSheet:{value:sideSheet},yaw:{value:0},turn:{value:0},glance:{value:0},blink:{value:0},sheet:{value:sheet},speed:{value:0},clockPhase:{value:0},drag:{value:0}};
 for(const d of meta){
   const {nu,nv,kind,flip,offset,side,thick,name}=d;
   const source=new Float32Array(binary,offset,(nu+1)*(nv+1)*5);
   const v=[],uv=[],index=[];
   for(let k=0;k<source.length;k+=5){v.push(source[k],source[k+1],source[k+2]);uv.push(source[k+3],source[k+4]);}
   for(let j=0;j<nv;j++)for(let i=0;i<nu;i++){
     const a=j*(nu+1)+i,b=a+nu+1;
     index.push(...(flip?[a,a+1,b,a+1,b+1,b]:[a,b,a+1,a+1,b,b+1]));
   }
   const geom=new T.BufferGeometry();
   geom.setIndex(index);
   geom.setAttribute('position',new T.Float32BufferAttribute(v,3));
   geom.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
   atlas.bind(geom,offset/20);geom.computeVertexNormals();
   // The authored stream stores +Y down. Convert normals to world coordinates.
   const normals=geom.attributes.normal;
   for(let k=0;k<normals.count;k++)normals.setXYZ(k,-normals.getX(k),normals.getY(k),-normals.getZ(k));
   function put(stroke){
     const uniforms={...params,part:{value:parseInt(name)},lining:{value:name.startsWith('17')?1:0},side:{value:side},form:{value:kind},stroke:{value:stroke}};
     const mat=new T.ShaderMaterial({uniforms,vertexShader:vs,fragmentShader:fs,side:stroke?T.BackSide:T.DoubleSide,toneMapped:false});
     const obj=new T.Mesh(geom,mat);obj.frustumCulled=false;obj.name=name;actor.add(obj);
   }
   put(0);if(kind===0||kind===4)put(thick);
 }
 const scene=new T.Scene(),camera=new T.OrthographicCamera(-.28,.28,1.63,.97,.2,6);
 camera.position.z=2.75;scene.add(root);
 const renderer=new T.WebGLRenderer({powerPreference:"high-performance",alpha:true,antialias:true,preserveDrawingBuffer:true});
 renderer.setClearColor(0,0);
 // Cloth receives a small, offset contact shadow from the actual finger
 // silhouettes. Render the hands separately, without their outline shells.
 const contactMap=new T.WebGLRenderTarget(8,8,{minFilter:T.LinearFilter,magFilter:T.LinearFilter});
 const xy=new T.Vector4(),contact={value:contactMap.texture},field={value:xy};
 root.traverse(obj=>{
   if(/^Body_(Palm|Index|Middle|Thumb|Ring|Little)_[LR]$/.test(obj.name)&&obj.isMesh)obj.layers.enable(5);
   const u=obj.material?.uniforms;
   if(u?.kind&&obj.material.fragmentShader?.includes('contactField')){
     u.contactField=field;u.fingerSilhouette=contact;
   }
 });
 function filmShadow(width,height,ppu,sample,enabled){
   xy.set(1/(width*sample),1/(height*sample),ppu/width,enabled?ppu/height:0);
   if(!enabled)return;
   contactMap.setSize(width,height);
   const bits=camera.layers.mask;
   camera.layers.set(5);renderer.setRenderTarget(contactMap);renderer.clear();
   renderer.render(scene,camera);renderer.setRenderTarget(null);
   camera.layers.mask=bits;
 }
 const fringe=fringePass(scene,camera,actor,headJoint,renderer,vs,params);
 const out=document.createElement('canvas'),ctx=out.getContext('2d');
 let size='';
 const rad=Math.PI/180;
 window.prepareCue=(id,t)=>{pose();return act.apply({id,t})};
 window.ids=actingIds;
 // Right hand passes over the fringe and releases it into the temple.
 // All times refer to the same contact beats as the hand IK. The inner
 // strand loses contact first. Free lengths lag, and release independently.
 function groom(id,t){
    const v=params.groom.value;
    if(id!=='fix_hair'||t<=.255||t>=.981){v.set(0,0,0,0);return;}
    const ramp=(a,b)=>T.MathUtils.smoothstep(t,a,b);
    const follow=(a,b,c,hz,damping)=>{
       if(t<c)return ramp(a,b);
       // Underdamped oscillator, released from rest.
       const tau=(t-c)*2.10, w=2*Math.PI*hz;
       return (Math.cos(w*tau)+damping*Math.sin(w*tau))*Math.exp(-damping*w*tau)
              *(1-ramp(.875,.981));
    };
    v.set(follow(.255,.451,.47,2.37,.615),follow(.275,.530,.578,1.97,.564),
          follow(.340,.598,.646,2.32,.546),follow(.447,.665,.718,2.13,.586));
 }
 let lastAct=false;
 window.render=({orbit=null,capture=false,id=null,t=0,yaw=0,look=yaw,flow=[0,0,0,0],swing=[0,0,0,0],phase=0,step=0,travel=0,drag=0,blink=0,glance=0,
    wink=0,open=0,smile=0,blush=0,surprise=0,brow=0,squint=0,down=0,weight=0,sway=0,
    frame='head',width=700,height=820,scale=1,sample=1,x=0,top=null,meter=null,targets=null,roll=0,pitch=0})=>{
    let cue;
    if(id){
      cue=window.prepareCue(id,t);
      look=cue.look;pitch=cue.pitch;roll=cue.roll;yaw=cue.turn;lastAct=true;
    }else{
      if(lastAct){act.reset();lastAct=false;}
      pose({yaw:yaw*rad,look:look*rad,phase,step,travel,targets});headJoint.rotateZ(roll*rad);headJoint.rotateX(pitch*rad);
    }
    if(orbit!=null){
      pose({targets:fittingStance()});
      root.rotation.y=orbit*rad;
      root.updateMatrixWorld(true);
    }
    root.updateMatrixWorld(true);
    update10({id,t,orbit,yaw,look,phase,step,travel,targets,roll,pitch});
    silk(id,t);
    const azimuth=heading(headJoint,camera),bodyAngle=heading(spine,camera);
    if(!window.detailOnly)atlas.show(azimuth);
    params.around.value=Math.abs(azimuth);
    groom(id,t);
    headJoint.updateMatrix();
    params.torso.value.setFromMatrix4(headJoint.matrix);
    params.yaw.value=azimuth;params.turn.value=bodyAngle;params.speed.value=step;
    params.flow.value.fromArray(flow);
    params.swing.value.fromArray(swing);params.clockPhase.value=phase*Math.PI*2;params.drag.value=drag;
    params.blink.value=blink;params.glance.value=glance;
    params.express.value.set(wink,open,smile,blush);
    params.affect.value.set(surprise,brow,squint,down);
    params.gravity.value.set(pitch*rad,roll*rad,weight,sway);
    const ppu=meter||(frame==='head'?width/.42:height/1.741);
    const first=top??(frame==='head'?1.631:840/ppu);
    camera.left=-width/2/ppu-x;camera.right=width/2/ppu-x;camera.top=first;camera.bottom=first-height/ppu;
    camera.updateProjectionMatrix();
    if(size!==[width,height,sample,capture].join('/')){
      size=[width,height,sample,capture].join('/');
      out.width=width;out.height=height+(capture?Math.ceil(ppu*.51):0);
      renderer.setSize(width*sample,out.height*sample);ctx.imageSmoothingQuality='high';
    }
    const strip=out.height-height;
    renderer.setViewport(0,strip*sample,width*sample,height*sample);
    filmShadow(width,height,ppu,sample,!capture&&['adjust_tie','cross_arms','reach','offer'].includes(id));
    if(window.detailOnly){actor.visible=false;}else fringe(sample,ppu);
    params.shadowFrame.value.z-=strip*sample*params.shadowFrame.value.x;
    renderer.render(scene,camera);
    const coord=o=>{const v=o.getWorldPosition(new T.Vector3());return [(v.x+x)*ppu+width/2,(first-v.y)*ppu,v.z*ppu]};
    const onHead=(u,v,z)=>{
      const a=actor.localToWorld(new T.Vector3(u*.00036,.213-v*.00036,z*.00036-.010));
      return [(a.x+x)*ppu+width/2,(first-a.y)*ppu,a.z*ppu];
    };
    const centre=onHead(-Math.sin(look*rad)*35,557-12*Math.abs(Math.sin(look*rad)),252);
    window.plant={tips:['IndexDIP_R','MiddleDIP_R','RingDIP_R','Wrist_R','Wrist_L'].map(n=>coord(root.getObjectByName(n))),headDeg:azimuth/rad,torsoDeg:bodyAngle/rad,L:coord(ankles.L),R:coord(ankles.R),pivot:coord(headJoint),mouth:centre,
      cue, hand:cue?[(cue.palm[0]+x)*ppu+width/2,(first-cue.palm[1])*ppu]:null,
      eyeA:onHead(-95,405,210),eyeB:onHead(95,405,210),forehead:onHead(0,340,270),neck:onHead(0,630,180)};
    if(renderer.getContext().isContextLost())throw Error('context lost');
    if(sample===1&&!capture)return renderer.domElement.toDataURL();
    ctx.clearRect(0,0,out.width,out.height);
    if(capture)variants({out,renderer,camera,scene,params,width,height,sample,ppu,plant:window.plant,id});
    // Resolve and transfer the full set in a single readback.
    ctx.drawImage(renderer.domElement,0,0,width,out.height);
    return out.toDataURL();
 };
 // Bake the head's neutral, unlit surface appearance for the editable
 // Blender review file. Only the offline renderer uses view-dependent masks.
 window.bake=(name,width,height,options={})=>{
   const piece=actor.children.find(o=>o.name===name);
   const targetScene=new T.Scene();
   // Set a neutral expression explicitly. Vector4 defaults to w=1 in
   // Three.js and the UV pass may follow any previous on-camera pose.
   const neutral={...piece.material.uniforms,
     express:{value:new T.Vector4().fromArray(options.express||[0,0,0,0])},
     affect:{value:new T.Vector4().fromArray(options.affect||[0,0,0,0])},
     yaw:{value:options.yaw||0},turn:{value:options.turn||0},
     blink:{value:options.blink||0},glance:{value:options.glance||0},
     shadowFrame:{value:new T.Vector4(0,0,0,0)},hairDepth:{value:null}};
   const mat=new T.ShaderMaterial({uniforms:neutral,vertexShader:
    'varying vec3 comb;varying vec3 ref;varying vec2 st;varying vec3 norm;void main(){comb=position;ref=position;st=uv;norm=normal;gl_Position=vec4(uv.x*2.-1.,1.-uv.y*2.,0.,1.);}',
    fragmentShader:fs,side:T.DoubleSide});
   const mesh=new T.Mesh(piece.geometry,mat);mesh.frustumCulled=false;
   const data=mesh.geometry.index.array;
   const reversed=data[1]===1;
   if(reversed){mesh.scale.x=-1;}
   targetScene.add(mesh);renderer.setSize(width,height);
   renderer.render(targetScene,camera);
   const png=renderer.domElement.toDataURL();
   mat.dispose();size='';return png;
 };
 const gl=renderer.getContext(),ext=gl.getExtension('WEBGL_debug_renderer_info');
 return [headJoint.getWorldPosition(new T.Vector3()).toArray(),actor.children.length,ext?gl.getParameter(ext.UNMASKED_RENDERER_WEBGL):'WebGL'];
};
