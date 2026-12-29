// UV-space flat swatches for Blender's inspection mode. They deliberately
// use the neutral pose and do not replace the animated shader pass.
import * as T from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {changeOutfit} from './wardrobe.js';
import {suit} from './walker.js';
import {createActing} from '../character/acting.js';
function atlas(o){
 const source=o.geometry,seq=source.index.array,attr=source.attributes.position;
 const c=Math.max(...seq.slice(0,6))-1;
 const wrap=seq[6*c-5]===0;
 const n=attr.count;
 const cap=(n%c===2);
 const rows=(n-(cap?2:0))/c;
 if(c<3||rows<2||rows!==Math.floor(rows))throw Error('Chart shape '+o.name+' '+[c,rows]);
 const W=o.name==='Oxford'||o.name.includes('Princess coat')||o.name==='Draped shell';
 let width=W?1536:c>=46?768:c>=25?512:256;
 let height=W?1536:rows>=60?1024:rows>29?640:rows>12?384:192;
 if(/Keeper|Gilt|Knot|stud|buckle|Rivet|Clasp|Pin|button|eye |Button|patch|Tooth|Pull|horn/i.test(o.name)){
   width=256;height=256;
 }
 const span=c-(wrap?0:1);
 const g=source.toNonIndexed(),map=[];
 for(let i=0;i<seq.length;i+=3){
   let row=seq.subarray(i,i+3);
   const seam=wrap&&row.some(x=>(x%c)===c-1);
   for(let v of row){
      const k=Math.floor(v/c);
      if(k>=rows){
        map.push(.5,v===rows*c?0:1);continue;
      }
      map.push(seam&&v%c===0?1:(v%c)/span,k/(rows-1));
   }
 }
 // Exclude end plates from the swatch bake. The caps take the terminal
 // material of each hose, toe, heel or hardware part in the inspection view.
 if(cap)g.setDrawRange(0,seq.length-c*6);
 g.setAttribute('chart',new T.Float32BufferAttribute(map,2));
 return {g,spec:{cols:c,rows,wrap,cap,width,height}};
}
export async function start(wear,install){
 const data=Uint8Array.from(atob(window.__kurisuSource),c=>c.charCodeAt(0)).buffer;
 const gltf=await new GLTFLoader().parseAsync(data,'');
 const model=suit(gltf,{classic:true});changeOutfit(model,wear);
 const steps=install(model,wear);createActing(model);
 const {root}=model;model.pose();root.updateMatrixWorld(true);steps({});
 const renderer=new T.WebGLRenderer({alpha:true,antialias:true,preserveDrawingBuffer:true});
 const camera=new T.OrthographicCamera(-1,1,1,-1,.1,7);
 camera.position.z=2.7;
 const list={};
 root.traverseVisible(o=>{
    if(!o.isMesh||!o.name||o.name.endsWith('_Ink')||o.userData.ink||o.material.uniforms?.outline?.value>0||o.userData.anatomy)return;
    if(o.parent?.isMesh&&!o.userData.garment)return;
    if(/^Body_/.test(o.name))return;
    if(!o.material.isShaderMaterial||!o.geometry.index)return;
    list[o.name]=o;
 });
 window.paintPiece=name=>{
   const o=list[name],m=o.material;
   const {g,spec}=atlas(o);
   const v='attribute vec2 chart;\n'+m.vertexShader;
   const vertexShader=v.slice(0,v.lastIndexOf('}'))+'\ngl_Position=vec4(chart*2.-1.,0.,1.);\n}';
   const fragmentShader=m.fragmentShader.replaceAll('gl_FrontFacing','true');
   const material=new T.ShaderMaterial({vertexShader,fragmentShader,uniforms:m.uniforms,side:T.DoubleSide,depthTest:false,depthWrite:false,toneMapped:false});
   const scene=new T.Scene(),obj=new T.Mesh(g,material);scene.add(obj);obj.frustumCulled=false;
   renderer.setSize(spec.width,spec.height);
   renderer.setClearColor(0,0);
   renderer.render(scene,camera);
   const result=renderer.domElement.toDataURL();
   g.dispose();material.dispose();
   return {spec,result};
 };
 return Object.keys(list);
}
