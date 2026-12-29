// Stage prop in millimetres. Anchor between palm and index, independent
// of the camera. The delivery and return poses share one grip transform.
import * as T from 'three';
export function makeLetter(root,wrist){
 const group=new T.Group();
 group.name='Studio • sealed letter';
 root.add(group);group.visible=false;
 const swatches=new Map();
 function place(geom,x,y,z,color){
   if(!swatches.has(color))swatches.set(color,new T.MeshBasicMaterial({color,side:T.DoubleSide,toneMapped:false}));
   const item=new T.Mesh(geom,swatches.get(color));
   group.add(item);item.position.set(x,y,z);
   return item;
 }
 const panel=(points,z,color)=>{
   const shape=new T.Shape(points.map(p=>new T.Vector2(...p)));
   place(new T.ShapeGeometry(shape),0,0,z,color);
 };
 const ink=0x51383b;
 place(new T.BoxGeometry(120,78,4.5),0,39,0,ink);
 place(new T.BoxGeometry(118,76,5),0,39,0,0xe7d6bc);
 panel([[-58,1.5],[58,1.5],[58,76],[-58,76]],3,0xfffcf1);
 panel([[-58,1.5],[0,43],[58,1.5]],3.25,0x998375);
 panel([[-58,1],[0,41],[58,1]],3.55,0xfaf1df);
 panel([[-58,75],[0,23],[58,75]],3.82,0xd4c0ad);
 panel([[-58,76],[0,29],[58,76]],4,ink);
 panel([[-58,76],[0,31],[58,76]],4.31,0xfffcf2);
 function wax(r,y,z,col){
   const disc=[];
   for(let i=0;i<56;i++){
     const a=Math.PI*i/28,d=r*(1+.039*Math.sin(7*a)+.047*Math.cos(4*a));
     disc.push([Math.cos(a)*d,Math.sin(a)*d+y]);
   }
   panel(disc,z,col);
 }
 wax(11,33.5,4.62,0x60232a);
 wax(10,34.2,4.83,0xb3353e);
 wax(8,34.3,5.11,0x79202b);
 wax(6.9,34.1,5.38,0x9c2836);
 panel([[-4.4,30],[0,39],[4.4,30],[2.5,30],[0,36],[-2.7,30]],5.63,0xffcc91);
 panel([[-2.3,33.2],[2.3,33.2],[2.3,32],[-2.3,32]],5.81,0xffcc91);
 const smooth=T.MathUtils.smoothstep;
 const anchor=new T.Vector3();
 return (id,t)=>{
   const h=window.envelope;
   group.visible=(id==='reach'||id==='offer')&&Number.isFinite(h)&&h>=0&&h<2;
   if(!group.visible)return;
   const carry=id==='reach'?smooth(t,.404,.957):1-smooth(t,.006,.463);
   const pass=id==='offer'?smooth(t,.175,.355):0;
   anchor.set(.017,-.059,-.005).applyMatrix4(wrist.matrixWorld);
   root.worldToLocal(anchor);
   group.position.copy(anchor);
   group.position.x+=.011*carry+.042*pass;
   group.position.y+=-.014+.006*carry;
   group.position.z+=-.023+.015*carry;
   group.rotation.set(-.23+.13*carry,.14-.46*carry-.14*pass,-.052+.19*carry+.048*pass,'YXZ');
   // Keep the lower edge on the supporting fingers during the hand-off.
   const scale=smooth(h,0,.41)*(1-smooth(h,1.33,2));
   group.position.x-=(1-scale)*(.012+.017*pass);
   group.position.y-=(1-scale)*.003;
   group.scale.setScalar(.001*scale);
 };
}
