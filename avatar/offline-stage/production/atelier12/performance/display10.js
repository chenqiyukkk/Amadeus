// A neutral, opaque fitting suit for the anatomical inspection pass.
// Only show the anatomical support and the original hands, neck and head.
import * as T from 'three';
import {start,end,vertex} from './sew10.js';
const frag=start+`
 vec3 slate=vec3(.396,.462,.545),dark=vec3(.255,.313,.394),light=vec3(.560,.623,.690);
 vec3 piping=vec3(.645,.746,.798);
 float facing=smoothstep(-.085,.02,d);
 c=mix(dark,slate,facing);
 c+=.013*smoothstep(.54,.91,d);
 c=mix(c,light,.28*(1.-smoothstep(.02,.26,abs(N.z))));
 if(kind==1&&y>798.&&u<.975){
   float inset=a-79.+.042*(y-1030.)-.00053*(y-1098.)*(y-1098.);
   float seam=ink(inset,.88)*smoothstep(931.,957.,y)*(1.-smoothstep(1290.,1319.,y));
   c=mix(c,dark,.17*smoothstep(-1.2,.5,inset)*smoothstep(929.,958.,y));
   c=mix(c,piping,.73*seam);
   c=mix(c,dark,.79*band(901.,914.,y));
   c=mix(c,piping,.55*ink(y-914.,.82));
   c=mix(c,dark,smoothstep(1328.,1330.,y-.019*a));
   c=mix(c,piping,.79*ink(y-1325.-.019*a,.71));
 }else if(kind==2||u>.97){
    c=mix(c,dark,.71*band(808.,904.,y));
    c=mix(c,piping,.69*ink(y-904.,.83));
    c=mix(c,piping,.45*ink(y-916.,.60));
 }else{
    c=mix(c,dark,.64*band(-20.,129.,y));
    c=mix(c,piping,.67*ink(y-130.,.8));
 }
 c*=.94+.06*smoothstep(.03,.5,d);
 edge=vec3(.185,.228,.295);
`+end;
function pigment(kind,width){
 return new T.ShaderMaterial({vertexShader:vertex,fragmentShader:frag,toneMapped:false,side:width?T.BackSide:T.DoubleSide,uniforms:{outline:{value:width},kind:{value:kind},dye:{value:new T.Vector3(.4,.46,.54)}}});
}
export function displayForm({root},wear,requested){
 if(requested!=='form')return;
 const all=[];
 root.traverse(o=>{if(o.isMesh&&!o.parent?.isMesh)all.push(o);});
 for(let m of all){
   if(m.userData.anatomy){
      const kind=m.name.includes('Torso')?1:/Leg|Foot/.test(m.name)?3:2;
      m.visible=true;
      if(m.userData.fitting){
        m.geometry=m.geometry.clone();
        const p=m.geometry.attributes.position;
        for(let [k,v] of Object.entries({...m.userData.fitting,...m.userData.flatFoot}))p.setXYZ(+k,v[0],v[2],-v[1]);
        p.needsUpdate=true;m.geometry.computeVertexNormals();
      }
      for(const ch of m.children)if(ch.isMesh)ch.visible=false;
      m.material=pigment(kind,0);
      const outline=new T.SkinnedMesh(m.geometry,pigment(kind,.00062));
      outline.bind(m.skeleton,m.bindMatrix);outline.frustumCulled=false;
      m.add(outline);
   }else if(!/^Body_(Neck|Palm_|Index_|Middle_|Thumb_|Ring_|Little_|Nail_)/.test(m.name))m.visible=false;
 }
}
