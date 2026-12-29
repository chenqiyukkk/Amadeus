// Millimetres in the fitted A pose. Use the same rest joints for every pattern.
import * as T from 'three';
export const {PI,sin,cos,sqrt,abs,min,max,sign,exp,pow}=Math;
export const sat=x=>min(1,max(0,x)),s=(a,b,x)=>{let u=sat((x-a)/(b-a));return u*u*(3-2*u)};
export const mix=(a,b,t)=>a+(b-a)*t, gauss=(x,w)=>exp(-((x/w)**2)), signed=(x,e)=>sign(x)*pow(abs(x),e);
// Nonuniform cubic interpolation. Each ordinate is monotone between its knots.
export function curve(table){
 const d=(p,q,j)=>(q[j]-p[j])/(q[0]-p[0]),m=(a,b)=>a*b<=0?0:2*a*b/(a+b);
 const tangents=table.map((p,i)=>p.map((v,j)=>i===0?d(p,table[1],j):i===table.length-1?d(table[i-1],p,j):m(d(table[i-1],p,j),d(p,table[i+1],j))));
 return x=>{
   let i=0;while(i<table.length-2&&table[i+1][0]<x)i++;
   const a=table[i],b=table[i+1],h=b[0]-a[0],t=sat((x-a[0])/h);
   return a.map((v,j)=>mix(v,b[j],t*t*(3-2*t))+h*t*(1-t)*((1-t)*tangents[i][j]-t*tangents[i+1][j]));
 };
}
export const vertex=`
#include <common>
#include <skinning_pars_vertex>
uniform float outline;
varying vec3 p,n;
varying vec2 uv0;
void main(){
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 #include <skinning_vertex>
 p=position*1000.;n=normalize(normalMatrix*objectNormal);uv0=uv;
 vec4 v=modelViewMatrix*vec4(transformed,1.);
 v.xyz+=outline*n;
 gl_Position=projectionMatrix*v;
}`;
export const start=`
uniform float outline;uniform int kind;uniform vec3 dye;
varying vec3 p,n;
varying vec2 uv0;
float ink(float d,float w){float a=clamp(.56*fwidth(d),.27,1.2);return 1.-smoothstep(-a,a,abs(d)-w);}
float band(float a,float b,float val){float e=clamp(.53*fwidth(val),.23,1.3);return smoothstep(a-e,a+e,val)*(1.-smoothstep(b-e,b+e,val));}
float stroke(vec2 q,vec2 a,vec2 b,float h,float r){
 vec2 v=b-a,m=q-a;float t=clamp(dot(m,v)/dot(v,v),0.,1.),w=4.*t*(1.-t);
 float d=dot(m,vec2(-v.y,v.x))/length(v)-h*w;
 return ink(d,r*w)*smoothstep(.0,.12,w);
}
void main(){
 vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);
 float d=dot(N,normalize(vec3(-.40,.56,.87)));
 float a=abs(p.x),y=p.y,z=p.z,u=uv0.x,v=uv0.y;
 vec3 edge=vec3(.094,.074,.097),c=dye;
`;
export const end=`
 if(outline>0.)c=edge;
 gl_FragColor=vec4(c,1.);
}`;
export const torsoWeights=(x,y)=>{const t=s(861,1034,y);return[1-t,t,0,0]};
export const trouserWeights=(x,y,z)=>{
 const t=s(742,848,y),b=s(-21,21,x);
 return [t,0,(1-t)*(1-b),(1-t)*b]
};
export function binder(model,fragment){
 const {root,base,spine,legs}=model;
 const skeleton=new T.Skeleton([base,spine,legs.bones[0],legs.bones[3],root.getObjectByName('Shoulder_R'),root.getObjectByName('Shoulder_L')]);
 const colors=new Map();
 function pigment(kind,col,w){
   const id=kind+' '+col+' '+w;
   if(colors.has(id))return colors.get(id);
   const dye=new T.Vector3(...col.match(/[0-9A-Fa-f]{2}/g).map(x=>parseInt(x,16)/255));
   const m=new T.ShaderMaterial({vertexShader:vertex,fragmentShader:fragment,toneMapped:false,side:w?T.BackSide:T.DoubleSide,uniforms:{outline:{value:w*.001},kind:{value:kind},dye:{value:dye}}});
   colors.set(id,m);return m;
 }
 return function surface(name,kind,col,U,V,point,{weights=torsoWeights,closed=false,loop=false,w=.76,flip=false,anatomy=false,cat=''}={}){
   const p=[],uv=[],k=[],a=[],idx=[];
   for(let i=0;i<=V;i++)for(let j=0;j<=U;j++){
     const u=j/U,v=i/V;
     const [x,y,z,us=u,vs=v]=point(u,v,i,j);
     p.push(x*.001,y*.001,z*.001);uv.push(us,vs);
     const b=weights(x,y,z,u,v);
     a.push(b[0],b[1],b[2],b[3]);k.push(0,1,...(b[4]?[4,5]:[2,3]));
     if(i&&j){
       const e=i*(U+1)+j,o=e-U-1;
       if(flip)idx.push(o-1,e-1,o,e-1,e,o);
       else idx.push(o-1,o,e-1,e-1,o,e);
     }
   }
   const g=new T.BufferGeometry();
   g.setAttribute('position',new T.Float32BufferAttribute(p,3));
   g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
   g.setAttribute('skinIndex',new T.Uint16BufferAttribute(k,4));
   g.setAttribute('skinWeight',new T.Float32BufferAttribute(a,4));
   g.setIndex(idx);g.computeVertexNormals();
   const nr=g.attributes.normal;
   function weld(a,b){
     const vec=new T.Vector3().fromBufferAttribute(nr,a).add(new T.Vector3().fromBufferAttribute(nr,b)).normalize();
     for(const j of [a,b])nr.setXYZ(j,vec.x,vec.y,vec.z);
   }
   if(closed)for(let i=0;i<=V;i++)weld(i*(U+1),i*(U+1)+U);
   if(loop)for(let i=0;i<=U;i++)weld(i,i+V*(U+1));
   function create(width){
     const m=new T.SkinnedMesh(g,pigment(kind,col,width));
     m.userData={paint:kind,swatch:col,anatomy,cat,ink:width>0};
     m.name=(width?'Outline • ':'')+name;m.bind(skeleton,new T.Matrix4());m.frustumCulled=false;return m;
   }
   const m=create(0);root.add(m);
   if(w>0)m.add(create(w));
   if(anatomy)m.visible=false;
   return m;
 };
}
