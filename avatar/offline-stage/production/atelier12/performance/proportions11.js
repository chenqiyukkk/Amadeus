// Atelier 11 • physical dimensions at bind time, in millimetres.
// The pattern attributes deliberately remain in their drafting space so dye,
// topstitching and hard/soft boundaries move with the cloth.
import {curve,s,gauss as B,mix} from './sew10.js';
const knots=[
 [0,0],[158,158],[181,181],[229,237],[297,336],[353,416],
 [411,491],[461,545],[533,618],[651,732],[747,825],[800,878],
 [855,933],[883,961],[904,982],[927,1003],[973,1035],
 [1020,1070],[1080,1115],[1127,1151],[1187,1199],
 [1235,1240],[1277,1277],[1330,1330],[1400,1400]
];
const grade=curve(knots);
function elevation(y){
 if(y<181||y>1277)return 0;
 return grade(y)[1]-y;
}
function weld(g){
 // Re-use only coincident points with matching normals on the original sheet.
 const p=g.attributes.position,n=g.attributes.normal;
 const first=new Map(),twins=[];
 for(let i=0;i<p.count;i++){
   const code=[p.getX(i),p.getY(i),p.getZ(i)].map(v=>Math.round(1e6*v)).join('/');
   const j=first.get(code);
   if(j===undefined)first.set(code,i);
   else if(n.getX(i)*n.getX(j)+n.getY(i)*n.getY(j)+n.getZ(i)*n.getZ(j)>.95)twins.push([i,j]);
 }
 g.computeVertexNormals();
 for(const [i,j] of twins){
   const a=n.getX(i)+n.getX(j),b=n.getY(i)+n.getY(j),c=n.getZ(i)+n.getZ(j),w=1/Math.max(.00001,Math.hypot(a,b,c));
   n.setXYZ(i,a*w,b*w,c*w);n.setXYZ(j,a*w,b*w,c*w);
 }
 g.computeBoundingBox();g.computeBoundingSphere();
}
function panel(name,part){
 if(name.startsWith('Hosiery'))return 'leg';
 if(name.startsWith('Anatomy_Torso'))return 'body';
 if(name.startsWith('Anatomy_Leg'))return 'leg';
 if(name==='Draped shell'||name.startsWith('Jacket |'))return 'jacket';
 if(/^(winter|labcoat) \|/.test(name))return 'coat';
 if(/^(Oxford|Pocket welt|Silk blade)$/.test(name)||part>=111&&part<=118)return 'tailored';
 return '';
}
const jacketLift=curve([[600,14],[690,15],[741,19],[795,37],[850,66],[887,77],[902,78]]);
export function grade11(model){
 const {root}=model,active=new Set(),materials=new Map();
 root.traverse(o=>{
    const area=panel(o.name,o.userData.paint);
    if(area)active.add(o.geometry);
 });
 root.traverse(o=>{
   if(!o.isMesh||!active.has(o.geometry))return;
   const g=o.geometry,area=panel(o.name,o.userData.paint);
   if(!g.attributes.block11){
     const p=g.attributes.position,uv=g.attributes.uv;
     g.setAttribute('block11',p.clone());
     for(let i=0;i<p.count;i++){
       const x=p.getX(i)*1000,y=p.getY(i)*1000,z=p.getZ(i)*1000;
       if(y<181||y>1277)continue;
       const arm=area==='body'?s(1.001,1.98,uv.getX(i)):0;
       if(arm===1)continue;
       let lift=elevation(y);
       if(area==='jacket'&&y<902)lift=jacketLift(y)[1];
       if(area==='coat')lift*=.46+.54*s(540,847,y);
       let dx=-.041*B(y-996,98)*s(824,938,y)+.006*B(y-852,58);
       const depth=-.023*B(y-1012,97)*s(870,953,y);
       // Preserve neck and armholes. Waist compression affects all layers,
       // including shirt, waistband, belt, lining and the jacket side darts.
       let dz=depth;
       if(area==='jacket'){
         dx-=.028*B(y-877,115)*s(57,121,Math.abs(x));
         dx+=.013*(1-s(732,910,y)); dz+=.03*(1-s(733,870,y));
       }
       if(area==='coat'&&o.name.startsWith('winter |')){
         dx-=.047*B(y-942,124)*s(51,110,Math.abs(x));
       }
       const amount=1-arm;
       p.setXYZ(i,x*(1+dx*amount)*.001,(y+lift*amount)*.001,z*(1+dz*amount)*.001);
     }
     p.needsUpdate=true;weld(g);
   }
   if(!o.material.vertexShader)return;
   let mat=materials.get(o.material);
   if(!mat){
     const old=o.material;
     mat=old.clone();mat.uniforms=old.uniforms;
     mat.vertexShader='attribute vec3 block11;\n'+old.vertexShader.replace(/\bposition\b/g,'block11');
     // begin_vertex is expanded by Three after this change. Actual positions,
     // normals and skin matrices therefore all use the new bind geometry.
     materials.set(old,mat);
   }
   o.material=mat;
 });
}
