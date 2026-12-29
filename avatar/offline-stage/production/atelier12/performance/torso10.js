// Torso forms a single support between the pelvic girdle and the nape.
// The pre-existing fitting cages are drafting guides only.
import {binder,start,end,curve,gauss as B,mix,s,signed,abs,sin,cos,PI,max,min,sign} from './sew10.js';
export const bodySections=[
 [794,91,-48,52],[803,103,-60,65],[818,115,-74,73],[837,118,-76,80],
 [859,114,-72,82],[879,105,-63,78],[904,97,-51,72],
 [937,92,-47,67],[975,87,-44,62],[1007,83,-42,59],[1034,84,-43,62],
 [1075,92,-50,70],[1118,104,-58,91],[1150,111,-62,115],[1183,117,-64,124],
 [1212,118,-62,117],[1249,116,-60,92],[1272,120,-58,75],[1288,123,-54,62],
 [1300,120,-49,54],[1311,110,-45,49],[1320,90,-41,47],
 [1332,64,-34,43],[1346,42,-25,42],[1361,34,-20,42],[1376,31,-18,44]
];
const shape=curve(bodySections);
export function formPoint(u,y0){
 const r=2*PI*u,a=sin(r),h=cos(r);
 const [y,radius,back,front]=shape(y0),hip=1-s(863,951,y);
 const x=signed(a,1-.097*hip)*radius;
 const ax=abs(x),dorsal=s(-.04,-.60,h),pectoral=s(.06,.61,h);
 let z=mix(back,front,.5+.5*signed(h,1-.14*hip));
 // Flexible rib arc, sternum, clavicle and shoulder blade.
 z+=pectoral*((9*B(ax-55,32)-4*B(ax,22))*B(y-1189,56)
   +2.45*B(y-1301-.12*ax,9)*B(ax-52,45)-1.7*B(ax,15)*B(y-1313,22)
   +1.45*B(ax-33,29)*B(y-1059,79)+2.1*B(y-897,48)*B(ax,70));
 z+=dorsal*(3.55*B(ax,16)*B(y-1156,169)-4.8*B(ax-61,27)*B(y-1241,65)
     +3.4*B(ax,30)*B(y-995,74)-3.8*B(ax-51,36)*B(y-855,45));
 const socket=s(89,119,ax);
 const yy=y+socket*(3.7*B(y-1304,15)-7.1*B(y-1221,47))
    -hip*(1-s(794,825,y))*(5+7.7*B(ax-72,44)-6.1*B(ax,21));
 return [x,yy,z];
}
export function fitTorso(model,wear){
 const {root}=model;
 for(let n of ['Internal shoulder and rib support','Internal hip support']){
    const o=root.getObjectByName(n);if(o){o.visible=false;o.userData.draft=true}
 }
 const mat=start+`
  c*=mix(.79,1.,smoothstep(-.11,-.025,d));
  c+=vec3(.032,.037,.041)*smoothstep(.59,.85,d);
 `+end;
 const draw=binder(model,mat);
 // Match the exact anatomical landmarks with denser rings at the armholes.
 const ys=bodySections.flatMap(([h],j)=>j?Array.from({length:5},(_,k)=>mix(bodySections[j-1][0],h,(k+1)/5)):[h]);
 const form=draw('Anatomy_Torso',110,'#667589',96,ys.length-1,(u,v,i)=>formPoint(u,ys[i]),{
  closed:true,w:.62,cat:'Torso',anatomy:true,weights:(x,y,z)=>{
    if(y>1050){
      const pull=s(72,123,abs(x))*s(1158,1291,y)*(.29-.13*s(-30,43,z));
      return [0,1-pull,x<0?pull:0,x>0?pull:0,1];
    }
    const spine=s(861,1034,y);
    const limb=(1-s(742,848,y))*s(1,42,abs(x))*.92;
    return [1-spine-limb,spine,x<0?limb:0,x>0?limb:0];
  }});
 form.userData.boundaries=['Body_Neck','Shoulder_R','Shoulder_L','Hip_R','Hip_L'];
 for(const n of ['Oxford','Tailored shorts','Draped shell']){
   const item=root.getObjectByName(n);if(item)item.userData.support=form.name;
 }
 for(const obj of [...root.children]){
   if(obj.userData.draft)root.remove(obj);
 }
}
