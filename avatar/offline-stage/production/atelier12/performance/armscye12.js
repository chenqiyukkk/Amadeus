// The flight jacket is worn below the shoulder. The shirt remains visible
// above the strap. Sew the inside half-ring of each flight sleeve to the
// actual side of the jacket, then distribute the tension down the facing.
// This runs only in the offline rig. Coordinates are in the actor's space.
import * as T from 'three';
import {s,gauss as G} from './sew10.js';
const v=()=>new T.Vector3();
export function panel(source,root){
 const g=source.geometry, p=g.attributes.position;
 const raw=new T.SkinnedMesh(g,source.material);
 raw.bind(source.skeleton,source.bindMatrix);
 const visible=g.clone(),geo=visible.attributes;
 // A CPU cloth pass gives the ink shell and the folded facing identical
 // vertices. Keep the pattern and its UVs unchanged for the textile shader.
 const neutral=new T.Skeleton([root],[new T.Matrix4()]);
 for(let i=0;i<p.count;i++){
   geo.skinIndex.setXYZW(i,0,0,0,0);
   geo.skinWeight.setXYZW(i,1,0,0,0);
 }
 source.traverse(m=>{
   if(m.geometry!==g)return;
   m.geometry=visible;
   m.bind(neutral,new T.Matrix4());m.frustumCulled=false;
 });
 const points=Array.from({length:p.count},v);
 const load=()=>{
    raw.bindMatrixInverse.copy(source.matrixWorld).invert();
    for(let k=0;k<points.length;k++)raw.getVertexPosition(k,points[k]);
 };
 const send=()=>{
    for(let k=0;k<points.length;k++)points[k].toArray(geo.position.array,3*k);
    geo.position.needsUpdate=true;visible.computeVertexNormals();
 };
 return {load,send,points};
}
export function armscye12({root,spine},style){
 if(style!=='classic')return;
 const by=n=>root.getObjectByName(n);
 const coat=panel(by('Draped shell'),root);
 if(coat.points.length!==73*49)throw Error('Flight jacket stations changed');
 const a=v(),b=v(),up=v(),fz=v(),sx=v(),point=v(),temp=v();
 const inv=new T.Matrix4();
 const sides=['R','L'].map(side=>{
    const sign=side==='R'?-1:1;
    const cuff=by('Sleeve10_classic_Flight_'+side);
    const bind=panel(by('Jacket | inner facing '+side),root);
    const shoulder=by('Shoulder_'+side),elbow=by('Elbow_'+side);
    const row=cuff.geometry.attributes.position.count/65-11;
    if(!(row>96&&row<125)||bind.points.length!==6*49)throw Error('Incompatible flight sleeve');
    const station=(i,j)=>coat.points[i*73+(sign===1?j:72-j)];
    const rail=Array.from({length:23},v);
    const read=(j,p)=>cuff.getVertexPosition(row*65+((j+64)%64),p);
    return ()=>{
      bind.load();
      const arm=elbow.getWorldPosition(a).sub(shoulder.getWorldPosition(b));
      arm.transformDirection(inv);
      const rise=s(-.85,.41,arm.y),above=s(-.18,.86,arm.y);
      const pull=s(.04,.84,arm.x*sign),reach=s(.22,.82,arm.z);
      const tight=.73*rise+.27*pull;
      for(let j=0;j<rail.length;j++){
        // The seam follows a single run of bicep vertices on the actual
        // mesh, including the back return. No interpolation in screen space.
        const idx=18-2*j-4*pull-5.8*above,lo=Math.floor(idx);
        read(lo,rail[j]);read(lo+1,temp);rail[j].lerp(temp,idx-lo);
      }
      for(let i=23;i<=48;i++){
        const u=s(24,48,i);
        const old=point.copy(station(i,0));
        for(let j=0;j<=22;j++){
          const p=station(i,j),tip=rail[j];
          const r=s(22,13,j),front=s(8,0,j),back=s(8,15,j);
          const z=(1-s(1,12,j));
          const wide=G(j-6,4.55);

          // The top matches the sleeve one for one. The front rail rounds
          // the shirt before turning over the edge. The folded inner panel
          // goes with it, including at extreme abduction.
          const change=s(.20,.91,tight+.23*reach);
          const blend=(s(36,48,i)*(1-change)+s(24,45,i)*change)*r;
          temp.copy(station(26,j)).lerp(tip,(i-26)/22);
          temp.addScaledVector(fz,(.023*front+.020*rise*z-.011*back)*Math.sin(Math.PI*(i-26)/22));
          temp.addScaledVector(sx,sign*(.004+wide*.004)*Math.sin(Math.PI*(i-26)/22));
          p.lerp(temp,blend);
          const bow=Math.sin(Math.PI*u);
          p.addScaledVector(sx,sign*(-.003*rise+.007*above)*z*bow+sign*.005*above*G(i-35,6)*s(48,43,i)*z);
          p.addScaledVector(fz,(.010*rise+.009*above+.004*reach)*bow*z+.025*above*G(j,5.7)*G(i-33,5.2)*s(22,30,i)*s(48,42,i));
          p.addScaledVector(up,(.008*tight+.005*above)*bow*r);
        }
        old.sub(station(i,0));
        for(let j=0;j<=5;j++)bind.points[i*6+j].sub(old);
      }
      let peak=0;
      for(let j=0;j<=13;j++)peak=Math.max(peak,station(48,j).distanceTo(rail[j]));
      bind.send();
      return peak*1000;
    };
 });
 return ()=>{
    root.updateMatrixWorld(true);
    inv.copy(spine.matrixWorld).invert();
    const torso=new T.Matrix4().copy(root.matrixWorld).invert().multiply(spine.matrixWorld);
    sx.set(1,0,0).transformDirection(torso);up.set(0,1,0).transformDirection(torso);fz.set(0,0,1).transformDirection(torso);
    coat.load();
    const seam=sides.map(f=>f());
    if(!(Math.max(...seam)<.001))throw Error('Sewn edge lost its anchor '+seam);
    root.userData.jacketSeamMm=seam;
    coat.send();
 };
}
