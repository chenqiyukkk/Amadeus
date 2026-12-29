import {instepLift} from './lower10.js';
// Fuse the underlayer across the hips. From the instep to the shoulder
// there is one connected vertex graph, with a common pelvic saddle.
import * as T from 'three';
import {PI,sin,cos,mix,s,sat,signed,curve,abs,max,min,gauss as G} from './sew10.js';
import {formPoint} from './torso10.js';
export function fitJoin(model){
 const {root}=model,at=name=>root.getObjectByName(name);
 const core=at('Anatomy_Torso');
 const R=at('Anatomy_LegAndFoot_R'),L=at('Anatomy_LegAndFoot_L');
 if(!core||!R||!L)return;
 const upper=[at('Anatomy_Arm_L'),at('Anatomy_Arm_R')];
 const attach=upper.every(Boolean);
 const joints=[...new Set([core,R,L,...upper.filter(Boolean)].flatMap(o=>o.skeleton.bones))];
 const id=o=>joints.indexOf(o);
 const points=[],uv=[],skin=[],weights=[],idx=[];
 function add(x,y,z,b,w){
   const i=points.length/3;
   points.push(x,y,z);uv.push(x,y);
   skin.push(...b);weights.push(...w);
   return i;
 }
 function copy(o,i){
   const {position:p,skinIndex:k,skinWeight:w}=o.geometry.attributes;
   return add(p.getX(i),p.getY(i),p.getZ(i),[0,1,2,3].map(j=>id(o.skeleton.bones[k.getComponent(i,j)])),[0,1,2,3].map(j=>w.getComponent(i,j)));
 }
 function zip(a,b,flip=false){
   if(a.length!==b.length)throw Error('Ring length');
   for(let j=1;j<a.length;j++){
     const t=[a[j-1],a[j],b[j-1],b[j-1],a[j],b[j]];
     if(flip)t.reverse();
     idx.push(...t);
   }
 }
 const base=id(model.base),leg=id(model.legs.bones[0]),left=id(model.legs.bones[3]);
 const top=core.geometry.attributes.position;
 let prev=null,anchor=null;
 if(!attach){
   for(let i=0;i<top.count;i+=97){
     if(top.getY(i)<.8589)continue;
     const row=Array.from({length:96},(_,j)=>copy(core,i+j));row.push(row[0]);
     if(prev)zip(prev,row);else anchor=row;
     prev=row;
   }
 }else{
   // Replace the overlap between the shoulder cap and the chest with an
   // oval armhole. The arm and the torso share every edge around it.
   const connections=[new Array(48),new Array(48)];
   const heights=[];
   for(let i=0;i<top.count;i+=97){
     let h=1e3*top.getY(i);
     if(h>=858.9&&h<=1120)heights.push(h);
   }
   heights.push(1128,1139,1150,1160);
   const lowIndex=heights.length;
   for(let j=0;j<=10;j++)heights.push(1170+j*14.4);
   heights.push(1321,1327,1332,1337,1342,1347,1352,1358,1364,1370,1376);
   const spine=id(model.spine);
   for(const [i,h] of heights.entries()){
     const row=[];
     for(let j=0;j<96;j++){
       const sign=j<=48?1:-1,which=sign<0?1:0;
       const r=i-lowIndex,col=sign===1?j:96-j;
       const dx=col-29,dy=r-5;
       const rho=max(abs(dx)/7,abs(dy)/5);
       if(rho<.99999){row.push(-1);continue;}
       let angle=col*(2*PI/96),yy=h,blend=0,link;
       if(rho<=2.6&&h>1095&&h<1363){
         // Trace the 14 by 10 perimeter starting at the axilla. In front,
         // the positive local Z edge occurs one-quarter of a turn later.
         const ex=dx/rho,ey=dy/rho;
         let slot=abs(ey+5)<1e-4?(-ex+48)%48:
              abs(ex+7)<1e-4?12+ey:abs(ey-5)<1e-4?24+ex:36-ey;
         const f=slot*PI/24;
         const yGoal=1242-72*cos(f);
         const zGoal=-12.1+36.5*sin(f)+2.5*cos(f);
         let lo=.88,hi=2.90;
         for(let k=0;k<13;k++){
            const mid=.5*(lo+hi);
            if(formPoint(mid/(2*PI),yGoal)[2]>zGoal)lo=mid;else hi=mid;
         }
         blend=s(2.55,1,rho)*s(1095,1140,h)*s(1363,1326,h);
         angle+=blend*(.5*(lo+hi)-(29+ex)*(2*PI/96));
         yy+=blend*(yGoal-1242-ey*14.4);
         if(abs(rho-1)<.0001)link=Math.round(slot)%48;
       }
       const P=formPoint(sign*angle/(2*PI),yy);
       const lift=s(1297,1343,yy);
       P[0]+=lift*sin(angle)*7.78*sign - sign*G(yy-1154,29)*s(64,110,abs(P[0]))*9.6;
       P[2]+=s(1280,1319,yy)*(20.55*max(0,cos(angle))+.55);
       const [x,y,z]=P;
       const arm=upper[which];
       const armJoint=id(arm.skeleton.bones[0]),cap=id(arm.skeleton.bones[1]);
       const rise=s(861,1034,y);
       const joint=s(78,119,abs(x))*s(1130,1270,y)*(.13-.065*s(-30,45,z));
       const motion=mix(joint,.19+.11*s(1148,1282,y),s(.0,1.,blend));
       const u=s(1180,1300,y);
       const k=add(x*.001,y*.001,z*.001,[base,spine,armJoint,cap],
         [1-rise,rise-motion,motion*(1-u),motion*u]);
       row.push(k);
       if(link!==undefined)connections[which][link]=k;
     }
     row.push(row[0]);
     if(prev){
        for(let j=1;j<=96;j++){
          const a=prev[j-1],b=prev[j],c=row[j-1],d=row[j];
          if(min(a,b,c,d)>=0)idx.push(a,b,c,c,b,d);
        }
     }else anchor=row;
     prev=row;
   }
   for(const [which,arm] of upper.entries()){
     const leftHand=which===0,sign=leftHand?1:-1;
     const joint=id(arm.skeleton.bones[0]),clavicle=id(arm.skeleton.bones[1]);
     const src=arm.geometry.attributes.position;
     let row0=-1,previous=null;
     if(src.count%49!==0||connections[which].some(x=>x===undefined))throw Error('Armhole');
     for(let i=0;i<src.count/49;i++){
       if(src.getY(i*49)>1.138)break;
       const row=Array.from({length:48},(_,j)=>{
          const v=copy(arm,i*49+j);uv[v*2]=2;return v;
       });
       row.push(row[0]);
       if(previous)zip(previous,row,!leftHand);
       row0=i;previous=row;
     }
     const fromY=1000*src.getY(row0*49);
     const boundary=connections[which];
     const n=src.count/49-1;
     const sample=(j,h)=>{
       let k=row0;
       while(k<n-1&&src.getY((k+1)*49+j)*1e3<h)k++;
       const i=49*k+j;
       const w=sat((h*.001-src.getY(i))/(src.getY(i+49)-src.getY(i)));
       return [0,1,2].map(c=>mix(src.getComponent(i,c),src.getComponent(i+49,c),w)*1e3);
     };
     const nRings=32;
     for(let i=1;i<nRings;i++){
       const row=[];
       const t=i/nRings;
       for(let j=0;j<48;j++){
         const k=boundary[j];
         const [X,Y,Z]=points.slice(3*k,3*k+3).map(p=>p*1e3);
         const angle=PI*j/24,out=.5-.5*cos(angle);
         const y=mix(fromY,Y,t);
         const q=sample(j,y);
         const transition=mix(.42,.942,out);
         const dome=s(transition,1,t);
         const a=sin(PI*dome);
         const x=mix(q[0],X,dome)+sign*a*(.9*out+1.8*(1-out))+sign*(1-out)*2.2*G(y-1155,13)*sin(PI*t);
         const z=mix(q[2],Z,dome)+a*1.1*sin(angle);
         const pull=s(mix(.16,.52,out),1,t);
         const slide=s(1229,1316,y)*(.84+.13*(1-s(100,150,abs(x))));
         const packed=weights.slice(k*4,k*4+4);
         const jointW=mix(1-slide,packed[2],pull);
         const v=add(x*.001,(y+a*1.71*out)*.001,z*.001,[base,spine,joint,clavicle],
           [0,pull*packed[1],jointW,mix(slide,packed[3],pull)]);
         row.push(v);uv[v*2]=2*(1-pull);
       }
       row.push(row[0]);zip(previous,row,!leftHand);previous=row;
     }
     zip(previous,[...boundary,boundary[0]],!leftHand);
     arm.removeFromParent();
   }
 }
 const contour=curve([[748,115.3,-45.8,67.95],[768,116,-46.5,68.6],
   [783,116.65,-47.7,69.5],[792,117.5,-50,70.5],[804,118.3,-58,72.8],
   [822,119,-71,77.5],[838,118.5,-76,80.8],[859,114,-72,82]]);
 const seams=new Map();
 for(const [side,limb] of [[-1,R],[1,L]]){
   const mapping=[],attr=limb.geometry.attributes.position;
   let last=-1;
   if((attr.count-2)%48!==0)throw Error('Anatomical leg station count');
   for(let i=0;i<attr.count-2;i+=48){
      if(attr.getY(i)>.751)break;
      for(let j=0;j<48;j++)mapping.push(copy(limb,i+j));
      last=i;
   }
   mapping[attr.count-2]=copy(limb,attr.count-2);
   const f=limb.geometry.index.array;
   for(let k=0;k<f.length;k+=3){
     const a=mapping[f[k]],b=mapping[f[k+1]],c=mapping[f[k+2]];
     if(a!=null&&b!=null&&c!=null)idx.push(a,b,c);
   }
   const low=attr.getY(last)*1e3;
   let ring=Array.from({length:49},(_,j)=>mapping[last+(side*(j-12)+96)%48]);
   const bottom=ring.map(i=>points.slice(i*3,i*3+3).map(n=>n*1e3));
   const heights=[754,760,766,772,778,782,785,788,790,791.5,793.5,796,799,802,805,809,813,818,823,828,833,838,843,848,854];
   for(const h of heights){
     const row=[];
     for(let j=0;j<=48;j++){
       const u=j/48;
       // The inner seams share a single vertex at 790. Above that height
       // the two front edges and the two back edges share the midline.
       if(j===48&&h<=790){row.push(row[0]);continue;}
       const link=(j===0||j===48)&&h>=790;
       const key=h*100+j;
       if(link&&seams.has(key)){row.push(seams.get(key));continue;}
       const [_,w,b,front]=contour(h);
       const arc=PI*.5*(1-sat((h-790)/60))**2.05;
       const angle=-arc+u*(PI+2*arc);
       const cx=mix(-2,0,s(792,843,h)),a=sat((sin(angle)+sin(arc))/(1+sin(arc)));
       const blend=s(798,851,h);
       let x=cx+side*(w-.94*side*(1-blend))*signed(a,1-.097*blend);
       const c=cos(angle),thigh=s(754,790,h);
       let z=mix(b,front,.5+.5*signed(c,1-.14*blend));
       z-=s(.1,.73,-c)*blend*(4.05*G(abs(x)-52,36)-1.52*G(x,14));
       z+=s(.1,.7,c)*blend*1.64*G(x,74);
       const waist=formPoint(side*u/2,h);
       const topJoin=s(835,859,h),bottomJoin=s(low,790,h);
       x=mix(bottom[j][0],mix(x,waist[0],topJoin),bottomJoin);
       z=mix(bottom[j][2],mix(z,waist[2],topJoin),s(low,785,h));
       const wHip=s(742,848,h),l=s(-25,21,x);
       const at=add(x*.001,h*.001,z*.001,[base,leg,left,base],[wHip,(1-wHip)*(1-l),(1-wHip)*l,0]);
       row.push(at);if(link)seams.set(key,at);
     }
     zip(ring,row,side===-1);ring=row;
   }
   const upper=Array.from({length:49},(_,j)=>anchor[(96+side*j)%96]);
   zip(ring,upper,side===-1);
 }
 // Relax the cap and axillary crease over the actual one-ring neighbours.
 // Smooth the three driver weights on the same patch so elevation does
 // not reveal the joining line of the two patterns.
 if(attach){
   const graph=new Map();
   for(let i=0;i<idx.length;i+=3){
     for(let j=0;j<3;j++){
       let k=idx[i+j],y=points[3*k+1],x=abs(points[3*k]);
       if(y<1.126||y>1.345||x<.058)continue;
       if(!graph.has(k))graph.set(k,new Set());
       graph.get(k).add(idx[i+(j+1)%3]).add(idx[i+(j+2)%3]);
     }
   }
   const patch=[];
   for(const [k,set] of graph){
     let y=points[3*k+1],x=abs(points[3*k]);
     const strength=s(.058,.092,x)*s(1.126,1.169,y)*s(1.345,1.323,y);
     patch.push([k,[...set],strength]);
   }
   for(let step=0;step<12;step++){
     const before=points.slice(),old=weights.slice();
     for(let [k,surround,factor] of patch){
       const f=step%3===2?-.27*factor:.585*factor;
       for(let d=0;d<3;d++){
         let sum=0;
         for(let j of surround)sum+=before[3*j+d];
         points[3*k+d]=mix(before[3*k+d],sum/surround.length,f);
       }
       const d=skin[4*k],q=skin[k*4+2],r=skin[k*4+3];
       if(d!==base||skin[4*k+1]!==id(model.spine))continue;
       let count=0,w0=0,w1=0,w2=0;
       for(let j of surround){
          if(skin[4*j]!==d||skin[4*j+2]!==q||skin[4*j+3]!==r)continue;
          count++;w0+=old[4*j+1];w1+=old[4*j+2];w2+=old[4*j+3];
       }
       if(count){
         for(const [i,w] of [w0,w1,w2].entries())weights[4*k+1+i]=mix(old[4*k+1+i],w/count,.49*factor);
       }
     }
   }
 }
 // Soften the two tight junctions. Only the vertices next to each
 // saddle participate, preserving the visible outlines of the limbs.
 const soften=[];
 for(let i=0;i<points.length;i+=3){
   const x=abs(points[i])*1e3,y=points[i+1]*1e3,z=points[i+2]*1e3;
   const factor=max(G(x,12)*G(y-790,11)*G(z-11,24),
        G(x-106,20)*G(y-1168,17)*G(z+8,26));
   if(factor>.02)soften[i/3]={w:factor,adj:new Set()};
 }
 for(let i=0;i<idx.length;i+=3){
   for(let j=0;j<3;j++){
     const o=soften[idx[i+j]];if(!o)continue;
     o.adj.add(idx[i+(j+1)%3]).add(idx[i+(j+2)%3]);
   }
 }
 let doRelax=Object.entries(soften);
 for(let step=0;step<17;step++){
   const src=points.slice();
   for(let [ni,obj] of doRelax){
     const k=Number(ni);
     for(let i=0;i<3;i++){
       let sum=0;for(const p of obj.adj)sum+=src[p*3+i];
       points[3*k+i]=mix(src[3*k+i],sum/obj.adj.size,.58*obj.w);
     }
   }
 }
 // The blue fitting suit has its own high neck. Capture the allowance as
 // a workshop-only shape and tuck the actual foundation into the neck socket.
 // The cut of the boot lifts the heel. Keep the shoe-last correction
 // separate from the collar so flat shoes can be fitted independently.
 const fitting={},flatFoot={};
 for(let i=0;i<points.length;i+=3){
    const y=points[i+1]*1e3;
    if(y>=132)continue;
    const z=points[i+2]*1e3-(points[i]<0?-13:7);
    const h=instepLift(y,z);
    if(h<=1e-7)continue;
    flatFoot[i/3]=[points[i],-points[i+2],points[i+1]];
    points[i+1]+=h*.001;
 }
 for(let i=0;i<points.length;i+=3){
   const y=points[i+1]*1e3;
   if(y<=1283)continue;
   const x=points[i]*1e3,z=points[i+2]*1e3;
   const upper=s(1283,1339,y),stiff=s(1338,1361,y);
   const side=s(115,62,abs(x));
   const socket=upper*side;
   if(socket<=.0001)continue;
   fitting[i/3]=[x*.001,-z*.001,y*.001];
   points[i]=x*(1-socket*(.127+.224*stiff))*.001;
   points[i+2]=(z-(z-10.5)*socket*(.19+.22*stiff))*.001;
 }
 const g=new T.BufferGeometry();
 for(const [key,attr,n] of [['position',points,3],['uv',uv,2],['skinWeight',weights,4]]){
    g.setAttribute(key,new T.Float32BufferAttribute(attr,n));
 }
 g.setAttribute('skinIndex',new T.Uint16BufferAttribute(skin,4));g.setIndex(idx);
 g.computeVertexNormals();
 const body=new T.SkinnedMesh(g,core.material);
 body.name=attach?'Anatomy_Torso_Arms_Legs':'Anatomy_Torso_and_legs';body.userData={...core.userData,connected:true,fitting,flatFoot};
 body.frustumCulled=false;
 body.bind(new T.Skeleton(joints),new T.Matrix4());
 body.visible=false;
 R.removeFromParent();L.removeFromParent();core.removeFromParent();root.add(body);
 root.traverse(o=>{if(o.userData.support===core.name)o.userData.support=body.name});
}
