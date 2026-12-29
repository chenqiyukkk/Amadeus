// Long lab coat. Solve the moving cross sections in the pelvis frame,
// keeping the lining, placket, pocket welt and buttons on the same surface.
import * as T from 'three';
import {s,mix,abs,min,max,sqrt,curve} from './sew10.js';
import {panel} from './armscye12.js';
const v=()=>new T.Vector3(),inverse=new T.Matrix4();
const pattern=curve([
 [.38,.181,.144],[.50,.18,.141],[.61,.168,.135],[.73,.157,.127],
 [.815,.149,.119],[.915,.134,.110],[.980,.127,.102]
]);
const vector=(leg,y)=>{
 const [top,middle,bottom]=leg;
 const mid=Math.min(middle.y,top.y-.15);
 // Fit one broad arc over the patella. Below it the hem falls mostly
 // vertically instead of following each flexion of the lower leg.
 const transition=.117,d=y-mid;
 const blend=d>=transition?0:d<=-transition?-d:(transition-d)**2/(4*transition);
 const out=k=>{
    const u=(top[k]-middle[k])/(top.y-mid),v=(middle[k]-bottom[k])/(mid-bottom.y);
    return middle[k]+u*d+(u-.19*v)*blend;
 };
 return [out('x'),out('z')];
};
export function skirt12({root,legs},wear){
 if(wear!=='labcoat')return;
 const parts=[];
 const find=name=>root.getObjectByName('labcoat | '+name);
 for(const name of ['Princess coat shell','Turned hem','Overlapping placket','Porcelain button 2','Patch pocket R','Patch pocket L','Pocket flap R','Pocket flap L']){
   const m=find(name);
   if(!m)throw Error('Missing lab cloth '+name);
   const rest=m.geometry.attributes.position;
   const weights=[];
   for(let i=0;i<rest.count;i++){
     const y=rest.getY(i);
     if(y>.972)continue;
     const x=rest.getX(i),z=rest.getZ(i);
     const [,r,d]=pattern(y);
     const a=1-s(.740,.972,y);
     weights.push({i,x,y,z,xx:x/r,zz:(z-.009)/d,r,d,a,key:Math.round(y*1000)});
   }
   const work=panel(m,root);
   parts.push({work,weights});
 }
 const points=legs.bones.map(v);
 const right=points.slice(0,3),left=points.slice(3,6);
 const sections=new Map();
 return ()=>{
   root.updateMatrixWorld(true);
   inverse.copy(root.matrixWorld).invert();
   for(let i=0;i<points.length;i++)legs.bones[i].getWorldPosition(points[i]).applyMatrix4(inverse);
   const deviation=(k,x,y,z)=>points[k].distanceTo(new T.Vector3(x,y,z));
   const delta=max(deviation(1,-.071,.545,.001),deviation(4,.067,.545,.015),
      .65*deviation(2,-.067,.074,-.013),.65*deviation(5,.063,.074,.007));
   const movement=s(.003,.077,delta);
   sections.clear();
   for(const {work,weights} of parts){
      work.load();
      if(movement>0)for(const {i,x,y,z,xx,zz,r,d,a,key} of weights){
        let sample=sections.get(key);
        if(!sample){
           const h=key*.001;
           const [aX,aZ]=vector(right,h),[bX,bZ]=vector(left,h);
           const dx=(bX-aX)*.5/r,dz=(bZ-aZ)*.5/d;
           const len=max(.001,Math.hypot(dx,dz));
           // Fit the two moving knees inside a common silhouette. They
           // displace the lining together, without two isolated bumps.
           const gap=(.073+.014*s(.56,.79,h))/min(r,d);
           const expansion=len+gap-1;
           const slack=.5*(expansion+sqrt(expansion**2+.011));
           sample={cx:(aX+bX)*.5+.002,cz:(aZ+bZ)*.5-.009,
                   dx:dx/len,dz:dz/len,slack};
           sections.set(key,sample);
        }
        const {cx,cz,dx,dz,slack}=sample;
        const u=dx*xx+dz*zz,w=dz*xx-dx*zz;
        const q=work.points[i];
        const width=.14*s(.05,.65,slack);
        const X=x+cx+r*(slack*u*dx-width*w*dz);
        const Z=z+cz+d*(slack*u*dz+width*w*dx);
        // Shorten the raised quadrant by the amount taken up by the knee.
        // Preserve the tucked edge with its original drafting offsets.
        const lift=min(.039,.88*((X-x)**2+(Z-z)**2))*s(.790,.484,y);
        const strength=a*movement;
        q.x=mix(q.x,X,strength);q.z=mix(q.z,Z,strength);
        q.y=mix(q.y,y+lift,strength);
      }
      work.send();
   }
 };
}
