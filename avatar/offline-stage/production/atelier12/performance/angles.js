import * as T from 'three';
// Orthographic camera sight line expressed in the head and chest local
// coordinate systems. Never fold the back half of the circle over the face.
export function heading(joint,camera) {
 const q=joint.getWorldQuaternion(new T.Quaternion()).invert();
 const ray=camera.getWorldDirection(new T.Vector3()).negate().applyQuaternion(q);
 return Math.atan2(-ray.x,ray.z);
}
export function interpolate(values,deg) {
 const n=values.length;
 const at=i=>values[(i+n)%n]+360*Math.floor(i/n);
 deg=(deg%360+360)%360;
 let j=0;while(j+1<n&&values[j+1]<=deg)++j;
 const len=at(j+1)-at(j),u=(deg-at(j))/len,v=1-u;
 // Cubic Hermite. Each station has the same derivative on both sides.
 const out=len*u*v*v/(at(j+1)-at(j-1)),inc=-len*u*u*v/(at(j+2)-at(j));
 return [[(j+n-1)%n,j,(j+1)%n,(j+2)%n],[-out,v*v*(1+2*u)-inc,u*u*(3-2*u)+out,inc]];
}
export function shapes(stations,total){
 const keys=new Map(),segments=[];
 function put(deg,data){let pose=new Int16Array(data);if(pose.length!==total*3)throw Error('length of '+deg);keys.set(deg,pose)}
 function bind(geo,index){
   const attr=new T.BufferAttribute(new Float32Array(geo.attributes.position.count*3),3);
   attr.setUsage(T.DynamicDrawUsage);geo.setAttribute('keyed',attr);segments.push([attr,3*index]);
 }
 let last=NaN;
 function show(a){
   const d=a*180/Math.PI;
   if(Math.abs(d-last)<1e-9)return;
   last=d;
   let [idx,f]=interpolate(stations,d);
   let [A,B,C,D]=idx.map(i=>keys.get(stations[i]));
   const [p,q,r,s]=f.map(x=>x/16);
   if(!A||!B||!C||!D)throw Error('missing shape keys '+idx);
   for(const [attr,k] of segments){
     let dst=attr.array;
     for(let i=0;i<dst.length;++i){let j=k+i;dst[i]=A[j]*p+B[j]*q+C[j]*r+D[j]*s}
     attr.needsUpdate=true;
   }
 }
 return {bind,put,show};
}