// Pattern adjustments for the short jacket, its lining and the cotton shirt.
// Dimensions in millimetres. Changes are applied in bind space so the actual
// cloth, its outline and the exported surface use identical positions.
import * as T from 'three';
import {fitDrape} from './drape11.js';
const {sin,cos,exp,PI,abs,min,max,sign}=Math;
const ss=T.MathUtils.smoothstep;
const bell=(v,w)=>exp(-((v/w)**2));
const mix=(a,b,t)=>a+(b-a)*t;
const Z=new T.Vector3(), B=new T.Vector3();
function finish(g,cols=0){
  const p=g.attributes.position;
  p.needsUpdate=true;
  g.computeVertexNormals();
  if(cols){
    // Lofted Oxford is split down the front for the UV seam.
    const n=g.attributes.normal;
    for(let i=0;i<p.count;i+=cols){
      Z.fromBufferAttribute(n,i).add(B.fromBufferAttribute(n,i+cols-1)).normalize();
      for(const k of [i,i+cols-1])n.setXYZ(k,Z.x,Z.y,Z.z);
    }
  }
  g.computeBoundingBox();
  g.computeBoundingSphere();
}
// The shirt enters the trousers behind the belt. Use the fitted torso as
// the inner block for those hidden rows too, so the folded hem remains a
// separate layer when the other garments are removed in the authoring file.
function tuckIntoBelt(mesh,body){
  if(!body)return;
  const inner=body.geometry.attributes,ring=inner.position;
  let count=1;
  while(count<ring.count&&inner.uv.getY(count)===inner.uv.getY(0))count++;
  if(count<3||ring.count%count)throw Error('Missing lower torso rings');
  const {position:p,uv}=mesh.geometry.attributes;
  for(let i=0;i<p.count;i++){
    const y=p.getY(i);
    if(y>=.913)continue;
    const angle=uv.getX(i)*(count-1);
    const index=min(count-2,Math.floor(angle)),u=angle-index;
    let row=0;
    while(row+2*count<ring.count&&ring.getY(row+count)<y)row+=count;
    const v=(y-ring.getY(row))/(ring.getY(row+count)-ring.getY(row)),j=row+index;
    const sample=key=>mix(mix(ring.getComponent(j,key),ring.getComponent(j+1,key),u),
      mix(ring.getComponent(j+count,key),ring.getComponent(j+count+1,key),u),v);
    const a=2*PI*uv.getX(i),blend=ss(y,.902,.913);
    const radius=.00265;
    p.setX(i,mix(sample(0)+radius*sin(a),p.getX(i),blend));
    p.setZ(i,mix(sample(2)+radius*cos(a),p.getZ(i),blend));
  }
}
function cotton(mesh,form){
  const g=mesh.geometry,p=g.attributes.position,uv=g.attributes.uv;
  const w=g.attributes.skinWeight.clone();
  if(p.count!==89*109)throw Error('Incompatible Oxford pattern');
  // The waist is lightly bloused over the waistband. Pleats are pressed from
  // the side seam towards the tuck and end before the placket. The two fronts
  // are cut independently, with more bias on the pocket side.
  for(let i=0;i<p.count;i++){
    const X=p.getX(i)*1000,x=abs(X),d=sign(X),y=p.getY(i)*1000,z=p.getZ(i)*1000;
    const theta=2*PI*uv.getX(i),a=sin(theta),h=cos(theta);
    const side=ss(x,23,58);
    const hem=y-.20*x+d*3;
    const oldHem=2.2*bell(hem-910,8)-1.8*bell(hem-922,6)+2.5*bell(hem-938,12);
    const oldDart=.48*x+y-1146+d*4;
    const old=oldHem+ss(x,11,51)*(2.1*bell(oldDart,10)-1.7*bell(oldDart+10,7))+
      3.4*(bell(x+.22*(y-1227)-104,6)-.76*bell(x+.22*(y-1227)-92,7))*ss(x,65,110)*bell(y-1206,66);
    const path=d<0?y-906-.44*x-.0013*(x-51)**2:y-920-.58*x+.0018*(x-60)**2;
    const tuck=(3.5*bell(path-8,10)-1.4*bell(path+3,9))*bell(x-62,44);
    const roll=bell(y-925-.105*x+d*3,16);
    const foldPath=d<0?y-910-.54*(x-9):y-916-.34*(x-24);
    const pocketTuck=(2.6*bell(foldPath-6,10)-.76*bell(foldPath+4,8))*bell(x-56,43)*ss(y,907,924);
    const drape=(4.31*roll+1.27*bell(y-979,31))*ss(y,904,921)+pocketTuck;
    const rib=x+.183*(y-1130)-87+d*3;
    const seam=(2.8*bell(rib+11,10)-1.62*bell(rib,7))*bell(y-1093,63);
    const press=x-.65*(1147-y)-18+d*5;
    const bias=(1.66*bell(press-11,10)-.97*bell(press,6.4))*bell(y-1103,44);
    // The sleeve seam has a single shallow valley. Sweep the adjacent panel
    // towards the shoulder point instead of sculpting a lump at the armpit.
    const arm=x-.105*(y-1206)-98+d*2;
    const pinch=(2.0*bell(arm+11,10)-1.5*bell(arm,6))*bell(y-1259,46);
    const back=(2.3*bell(x-66+.1*(y-1100),13)-1.2*bell(x-79+.1*(y-1100),9))*bell(y-1089,110);
    const face=ss(h,0,.36);
    const ease=1.55*bell(y-1060,55)+1.1*bell(y-1123,33);
    const front=2.5*bell(y-1139,73)+pinch+seam+bias+ease;
    const shift=side*(h*(drape+tuck-old+mix(back,front,face))-max(0,h)*ss(x,12,57)*bell(y+.34*x-1164,8)*1.8);
    const dx=a*side*(.69*drape-.9*oldHem+1.3*bell(y-1061,59)-1.25*bell(y-1119,44)-.9*bell(y-1210,63));
    p.setXYZ(i,(X+dx)*.001,y*.001,(z+shift)*.001);
    if(y>1062){
      // Ramp from the shoulder seam into an almost stationary pocket panel.
      const f=ss(x,76,126)*ss(y,1136,1292);
      const stress=f*(.294-.158*ss(z,-30,48))+.036*ss(x,79,118)*bell(y-1185,48);
      w.setXYZW(i,0,1-stress,d<0?stress:0,d>0?stress:0);
    }
  }
  g.setAttribute('skinWeight',w);
  tuckIntoBelt(mesh,form);
  finish(g,89);
  mesh.userData.swatch='#f1f0f4';
  // Exact triangle sampling of the right front. The other half of the
  // shirt may have different shaping and is deliberately never mirrored.
  return (x,y)=>{
    let r=0;
    while(r<107&&p.getY(89*(r+1))<y)r++;
    const j=r*89,u=(y-p.getY(j))/(p.getY(j+89)-p.getY(j));
    let k=j;
    while(k<j+20&&mix(p.getX(k+1),p.getX(k+90),u)<x)k++;
    const i=p.getX(k+1),a=p.getX(k+89),b=p.getZ(k+1),c=p.getZ(k+89);
    const edge=mix(i,a,u),surface=mix(b,c,u);
    if(x>edge)return surface+(x-edge)*(p.getZ(k+90)-c)/(p.getX(k+90)-a);
    return surface+(x-edge)*(b-p.getZ(k))/(i-p.getX(k));
  };
}
function pocket(obj,surface){
  const g=obj.geometry,{position:p,uv}=g.attributes;
  for(let i=0;i<p.count;i++){
    const u=uv.getX(i),x=p.getX(i),v=uv.getY(i);
    const fall=(1.3*(u-.5)+.95*sin(PI*u))*ss(v,0,.52);
    const y=p.getY(i)-.001*(fall-.82*(1-ss(v,0,.47)));
    const z=surface(x,y)+.00088+.00162*sin(PI*u)*ss(v,0,.33)+.00075*ss(v,.70,1);
    p.setXYZ(i,x,y,z);
  }
  finish(g);
  obj.userData.swatch='#f1f0f4';
}
// One lined edge under each front. The facing doubles back onto the inside
// by 8 mm, with the same weights and exact stitch coordinates as its shell.
function lining(source,side){
  const geo=source.geometry,{position:p,skinWeight:w,skinIndex:si}=geo.attributes;
  const xyz=[],uv=[],skin=[],weights=[],tri=[];
  const M=5;
  for(let i=0;i<49;i++){
    const k=i*73+(side>0?0:72),x=p.getX(k),y=p.getY(k),z=p.getZ(k);
    const h=ss(y,1.14,1.22);
    for(let j=0;j<=M;j++){
      const t=j/M,s=sin(t*PI),index=xyz.length/3;
      const px=x+side*.001*(2.2*t**2-2.1*s),py=y-.0004*s;
      const pz=z-.001*(8.4*t-1.3*s+1.6*h*t);
      xyz.push(px,py,pz);
      uv.push(t,i/48);
      for(let c=0;c<4;c++){
        skin.push(si.getComponent(k,c));
        weights.push(w.getComponent(k,c));
      }
      if(!i||!j)continue;
      const n=index-M-1,tr=[n-1,n,index-1,index-1,n,index];
      tri.push(...(side<0?tr:tr.reverse()));
    }
  }
  const g=new T.BufferGeometry();
  g.setAttribute('position',new T.Float32BufferAttribute(xyz,3));
  g.setAttribute('skinWeight',new T.Float32BufferAttribute(weights,4));
  g.setAttribute('skinIndex',new T.Uint16BufferAttribute(skin,4));
  g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
  g.setIndex(tri);finish(g);
  const mat=new T.MeshBasicMaterial({side:T.DoubleSide,color:'#533f37',toneMapped:false});
  const panel=new T.SkinnedMesh(g,mat);
  panel.name='Jacket | inner facing '+(side>0?'L':'R');
  mat.name=panel.name;
  panel.userData={swatch:'#533f37',garment:'classic',support:source.name};
  source.add(panel);
  panel.bind(source.skeleton,source.bindMatrix);
  panel.frustumCulled=false;
}
// Facing rail, from under the pocket to the lip of the sleeve cuff. Blend
// by distance along the panel, preserving the original underarm topology.
const facingRail=[
  [109.0,1121.6,68.2],[113.8,1135.3,71.8],[118.2,1147.2,73.2],
  [121.9,1157.2,73.7],[124.0,1164.1,73.6],[125.4,1169.1,73.1],
  [126.3,1174.1,72.4],[127.1,1178.9,71.5],[127.8,1183.6,70.4],
  [128.5,1188.1,69.1],[129.2,1192.7,67.2],[130.0,1197.3,64.9],
  [130.8,1201.9,61.9],[131.6,1206.5,58.1],[132.6,1211.1,53.6],
  [134.1,1215.6,48.2],[136.1,1219.8,41.7],[138.5,1223.7,34.5],
  [141.0,1227.1,26.6],[143.5,1229.8,18.1],[145.9,1231.9,9.3]
];
function jacket(mesh){
  const g=mesh.geometry,p=g.attributes.position,uv=g.attributes.uv,w=g.attributes.skinWeight;
  if(p.count!==73*49)throw Error('Incompatible jacket pattern');
  const stations=[];
  const base=Array.from({length:73},(_,i)=>p.getY(i)*1000);
  const neck=Array.from({length:73},(_,i)=>{
    const k=p.count-73+i;
    const radius=p.getX(k)*1000,y=p.getY(k)*1000;
    const seam=1207.+21.7*(radius/131)**2+1.04*sin(radius*.025);
    return [y,y-seam];
  });
  for(let i=0;i<p.count;i++){
    const u=uv.getX(i),dist=min(u,1-u),d=u<.5?1:-1;
    const X=p.getX(i)*1000,x=abs(X),y=p.getY(i)*1000,z=p.getZ(i)*1000;
    const front=bell(dist,.075),hem=1-ss(y,764,951);
    const fold=ss(y,1060,1178)*(1-ss(y,1182,1220));
    // The opening sits over the chest and over the lateral belt seam.
    // Roll the edge away under the armband at the top of the pattern.
    const draw=8.0+5.25*fold+2.7*bell(y-945,72)-4.8*bell(y-1039,36)-6.4*ss(y,1172,1215)-5.9*bell(y-1205,36);
    const lift=7.4*bell(y-838,76)+16.9*bell(y-1159,53)+31*bell(y-1194,20)+10*bell(y-1213,15);
    const turn=2.62*bell(dist-.01,.013)-1.2*bell(dist-.046,.023);
    const biasLine=bell(y-.013*X*X-830,24)-.45*bell(y-.012*X*X-856,17);
    const bow=ss(dist,.27,.44)*bell(X,67)*biasLine;
    // Unpick the former high-frequency hem ripple. The largest fold now
    // falls from the left shoulder blade into one off-centre kick at the hem.
    const down=1-ss(y,740,1170),rear=ss(dist,.15,.31);
    const ripple=4.3*sin(PI*u*11)*down;
    const dart=x-.123*(1060-y)-50+d*5;
    const drag=bell(y-923,140)*(3.0*bell(dart+9,19)-1.3*bell(dart-17,16));
    const seam=1.9*bell(dist-.167,.021)-1.5*bell(dist-.199,.032);
    const cord=2.1*bell(dist-.056,.019)*ss(y,776,897);
    const tail=2.6*bell(X+56,30)-1.9*bell(X-88,18);
    // Let the facing finish under the set-in sleeve. Its last stations
    // continue the outward tangent, removing a visible hook at the seam.
    const returnToBand=ss(Math.floor(i/73),41.4,47.8)*bell(dist,.082);
    const ax=X+d*(-front*draw+4.2*front*ss(y,1165,1220)+8.1*returnToBand+turn*.42+ss(dist,.024,.127)*(1-ss(dist,.18,.33))*seam*down+cord);
    const funnel=ss(y,1136,1264);
    const az=z-4.2*returnToBand+front*(lift+1.02*d*bell(y-921,70)+1.44*bell(y-1162,53))+turn+ripple*.89-rear*(drag+10*hem+tail*down+8.5*funnel+4.4*bow);
    // The front turns around the rib cage, rather than extending forwards
    // under the pocket. Preserve the radius about the centre back line so
    // the facing can slip underneath the armband without cutting the shirt.
    const row=Math.floor(i/73);
    const arc=.174*ss(row,22.5,31.3)*(1-ss(row,34.3,46.5))*bell(dist,.133);
    let nx=ax*cos(arc)+d*(az-11)*sin(arc);
    let nz=11+(az-11)*cos(arc)-d*ax*sin(arc);
    const back=ss(dist,.085,.43);
    const curve=782-20*back+1.47*cos(9.1*u+.73)-1.41*d*front+3.2*bell(dist-.19,.089);
    const [crown,release]=neck[i%73];
    let ny=y+hem*(curve-base[i%73]-50)+1.7*d*front*bell(y-966,72)-release*ss(y,1113,crown)-15.6*front*ss(y,1157,crown)+2.8*returnToBand;
    if(row>=28){
      const [fx,fy,fz]=facingRail[row-28];
      const slip=bell(dist,.064);
      // Compute offsets from the same station for both sides. Do not mirror
      // the back bias or either previously re-cut edge on the next row.
      if(i%73===0)stations[row]=[fx-d*nx,fy-ny,fz-nz];
      const [dx,dy,dz]=stations[row];
      nx+=d*dx*slip; ny+=dy*bell(dist,.057); nz+=dz*slip;
    }
    p.setXYZ(i,nx*.001,ny*.001,nz*.001);
    // The sleeve cap rotates with the humerus. The rear panel remains
    // supported by the scapula when the forearms cross or reach forward.
    if(y>1060){
      const release=ss(-nz,-1.5,39.4)*ss(y,1056,1176);
      const lead=(w.getZ(i)+w.getW(i))*(1-.815*release);
      w.setXYZW(i,0,1-lead,d<0?lead:0,d>0?lead:0);
    }
    if(y<890){
      const l=ss(X,-46,46),s=.412*(1-ss(ny,699,856));
      w.setXYZW(i,1-s,0,s*(1-l),s*l);
    }
  }
  // Keep both welt and lower band widths independent of the varying number
  // and height of the shoulder rows. Store distances to the nearest hem.
  for(let i=0;i<p.count;i++){
    const lo=1000*(p.getY(i)-p.getY(i%73));
    const hi=1000*(p.getY(p.count-73+i%73)-p.getY(i));
    uv.setY(i,mix(lo,550-hi,ss(lo,96,362))/550);
  }
  uv.needsUpdate=w.needsUpdate=true;
  finish(g);
  mesh.userData.swatch='#bb9c7a';
  for(const d of [-1,1])lining(mesh,d);
}
const helpers=`
// All marks are in deformed pattern coordinates. Side pressure is varied
// with the arm joints, never the view angle. Analytic edge coverage preserves
// thin tapering lines when the panel passes through a three-quarter view.
float printLine(vec2 q,vec2 a,vec2 b,float arcHeight,float width,float weight){
  vec2 ab=b-a,ap=q-a;
  float L=length(ab);
  float t=clamp(dot(ap,ab)/(L*L),0.,1.);
  float cup=4.*t*(1.-t);
  float s=dot(ap,vec2(-ab.y,ab.x))/L-arcHeight*cup;
  float wd=width*cup*(1.+weight*(2.*t-1.));
  float aa=clamp(.55*fwidth(s),.22,.92);
  float c=smoothstep(0.,.086,cup);
  return c*(1.-smoothstep(wd-aa,wd+aa,abs(s)))*min(1.,wd/aa*2.);
}
float cutLine(float d,float w){
  float aa=clamp(.52*fwidth(d),.23,1.13);
  return 1.-smoothstep(w-aa,w+aa,abs(d));
}
float hemStep(float edge,float coord){
  float aa=clamp(.53*fwidth(coord),.29,1.21);
  return smoothstep(edge-aa,edge+aa,coord);
}
#define F(a,b,c,d,e,f,g) printLine(p,vec2(a,b),vec2(c,d),e,f,g)
`;
const shirtInk=`
     float d=pt.x<0.?-1.:1.;
     float pull=pt.x<0.?drapeLift.x:drapeLift.y;
     float forwardPull=pt.x<0.?drapeLift.z:drapeLift.w;
     float folded=pt.x<0.?drapeFold.x:drapeFold.y;
     float pinch=drapeFold.z+.62*drapeFold.w;
     float forward=cos(6.28318530718*tailor.x);
     float face=smoothstep(.035,.48,forward),rear=smoothstep(.07,.39,-forward);
     // The poplin spans the torso as a single light plane. Only the side
     // seam catches the diffuse turn, preserving the printed values in
     // three-quarter views. Work in the original paper-pattern coordinates.
     float wall=1.-smoothstep(-.28,.23,l);
     float shade=(.57-.31*smoothstep(1230.,1322.,y))*wall;
     float lift=pull*smoothstep(23.,109.,x)*smoothstep(921.,1142.,y);
     float b=y-12.*lift+5.2*folded*smoothstep(28.,100.,x);
     float shadeInk=0.,inkLine=0.,white=0.,penumbra=0.;
     p=vec2(x,b);
     if(forward>.01){
       float nearCollar=1299.-1.28*abs(x-32.)+.36*(x-32.)+2.*d;
       float collarShade=(1.-smoothstep(38.,58.,x))*smoothstep(nearCollar-1.7,nearCollar+.35,b);
       float collarLip=1255.+1.86*(x-14.)-d*2.6;
       float turnUnder=hemStep(collarLip,b)*(1.-smoothstep(33.,47.,x));
       shadeInk=max(.76*collarShade,.87*turnUnder);
       inkLine+=.29*F(12.,1252.+4.*d,39.,1300.,.51,.53,.28);
       shadeInk=max(shadeInk,.50*F(12.,1317.,43.,1295.,-4.,3.,.26));
       white+=.55*F(34.,1284.,64.,1322.,1.7,1.7,-.22);
       // Turn the set-in sleeve with a single broken, inked valley.
       float apex=104.+3.8*d-2.*pull;
       float toe=1176.+5.8*d+4.*pull-9.*forwardPull;
       float hanging=112.+1.7*d+1.3*forwardPull;
       inkLine+=.37*F(49.,1334.,109.,1307.,-.82,.5,.23);
       inkLine+=.47*F(hanging,1307.,108.-6.*pull,1230.+8.*pull,4.1,.66,.03);
       float hold=1.-smoothstep(toe+43.,toe+109.,b);
       float lip=apex+.0011*(b-toe-51.)*(b-toe-51.);
       float first=F(apex-4.3*d,1284.-14.*d,lip-1.,toe,1.42,5.3+2.9*pull,.38);
       float second=F(123.,1241.+8.*d+7.*forwardPull,lip+1.,toe-7.,1.3,6.3+1.4*pull,.19);
       float underSeam=hemStep(lip-5.3,x)*(1.-hemStep(lip+15.,x))*hold;
       underSeam*=smoothstep(toe-6.,toe+13.,b);
       shadeInk=max(shadeInk,(.74+.10*pull)*max(max(first,second),.83*underSeam));
       float fork=F(88.+2.7*d,1231.-8.2*d+14.*pull,lip-4.,toe+10.,1.2,2.71+pull,.38);
       shadeInk=max(shadeInk,(.54+.12*pull)*fork);
       white+=.75*F(98.,1292.,lip-6.,toe+28.,2.3,3.4,.04);
       white+=.47*F(122.,1262.+4.*d,lip+6.,toe+20.,.26,2.7,-.14);
       // One continuous cast, biased towards the pocket-side panel. Its
       // lower edge breaks into angular darts rather than two round patches.
       float plain=1.-step(0.,d);
       float centre=54.+3.5*d-4.*pull+3.2*folded;
       float edge=x-centre;
       float apexHeight=1192.-2.6*d+7.4*forwardPull;
       float high=apexHeight-(.0069+.0018*d)*edge*edge+.11*d*edge;
       high+=pull*(4.6+.12*edge)-3.6*folded;
       float low=1108.+2.81*d+(.0091-.0019*d)*edge*edge;
       low+=sqrt(edge*edge+8.)*(.225+.063*plain)+(.09+.074*d)*edge;
       low+=smoothstep(16.,39.,edge)*(6.+.46*pull);
       // Hand-cut light returns interrupt the shade. The pocket panel
       // folds back at a shallower angle, so its V is wider and higher.
       float ptA=35.1+5.1*pull-3.*folded;
       float ptB=40.5-4.2*forwardPull+3.*pinch;
       float cutPlain=max(0.,min((x-ptA+5.7)/5.7,(ptA+3.4-x)/3.4));
       float cutPocket=max(0.,min((x-ptB+2.7)/2.7,(ptB+11.4-x)/11.4));
       low+=mix((8.8+2.2*folded)*cutPocket,(10.6+6.6*pull)*cutPlain,plain);
       low+=6.8*forwardPull+9.6*folded+2.8*pinch+pull*(.24*edge+7.);
       float cutD=hemStep(0.,b-low)*(1.-hemStep(0.,b-high));
       float border=1.-smoothstep(86.,118.,x);
       float minor=F(18.,1156.,35.+d*11.,1076.-d*12.,-.44,5.1+.73*d,-.07);
       float shortDart=F(25.,1144.,39.+3.*d,1101.+11.*d,1.1,3.6,-.18);
       float band=max(cutD,max((.88-.08*plain)*minor,plain*.26*shortDart));
       float lightSide=.771+.029*wall+.008*d+.149*smoothstep(1101.,1177.,b);
       shadeInk=max(shadeInk,lightSide*band*border);
       // A pulling crease connects one shoulder to the opening. The
       // loose side retains a small pool of light underneath the welt.
       float tensionCut=F(110.,1233.,77.-4.*d,1144.-5.*d,-4.4,6.8,.28);
       shadeInk=mix(shadeInk,min(.23,shadeInk),tensionCut*min(.94,.14+.82*pull+.62*forwardPull));
       white+=.67*F(16.,1181.+4.*d,63.+9.*d,1201.-2.2*d,-4.5,5.6,.26);
       white+=.51*F(32.+7.*d,1106.,47.,1060.-9.*d,1.1,4.3,-.34);
       // Long waist darts keep an unbroken outer edge. Raise and reorient
       // them only on the loaded side of the garment.
       float seam=82.+4.1*d-4.7*pull;
       float under=1184.+7.3*d+11.*pull;
       float sideFold=F(113.,under,seam,1012.+4.*d+36.*pull,-7.3,7.2+.91*d+.9*forwardPull,-.17);
       shadeInk=max(shadeInk,.81*sideFold);
       inkLine+=.24*F(113.,under-3.,seam,1068.,-5.2,.56,-.27);
       white+=.68*F(92.,1141.,seam-8.,1052.,-4.6,5.3,-.04);
       shadeInk=max(shadeInk,pull*.71*F(119.,1219.,59.,1158.,-2.6,7.7,-.12));
       shadeInk=max(shadeInk,forwardPull*.65*F(101.,1228.,55.,1162.,3.3,5.,-.16));
       shadeInk=max(shadeInk,folded*.71*F(91.,1129.,15.,1089.,3.6,8.4,-.2));
       shadeInk=max(shadeInk,forwardPull*.64*F(111.,1286.,58.,1204.,-1.8,5.9,.18));
       inkLine+=.32*forwardPull*F(101.,1270.,72.,1211.,-1.4,.69,.11);
       white+=.81*pull*F(98.,1228.,41.,1180.,-2.3,4.8,.03);
       white+=.61*forwardPull*F(92.,1274.,51.,1198.,-1.7,5.2,.15);
       white+=.80*folded*F(90.,1103.,28.,1073.,4.1,4.1,-.14);
       // The two tucked fronts have separate folds: a wider, lower pleat
       // on the plain side, and two shorter ones below the pocket.
       p=vec2(pt.x,b-(9.*pull-5.*folded)*smoothstep(9.,85.,x));
       float leftTuck=F(-91.,950.,-25.,905.,-5.5,9.7,-.26);
       float above=F(-67.,990.+14.*pull,-22.,955.,-1.1,4.8,.22);
       float rightTuck=F(97.,946.,16.,908.,6.3,6.5,-.39);
       float origami=F(60.,973.,15.,956.,1.8,5.5,.06);
       shadeInk=max(shadeInk,max(max(.84*leftTuck,.41*above),max(.81*rightTuck,.70*origami)));
       white+=.89*F(-88.,967.,-12.,913.,-7.4,5.1,-.1);
       white+=.78*F(94.,957.,24.,923.,3.8,5.9,-.17);
       inkLine+=.28*F(-90.,949.,-22.,907.,-5.1,.68,-.22);
       inkLine+=.24*F(94.,938.,24.,913.,3.2,.61,-.22);
       shadeInk=max(shadeInk,.46*F(86.,1024.,80.,944.,-5.,3.7,.36));
       shadeInk=max(shadeInk,.56*F(-89.,1034.,-85.,937.,2.2,4.6,.24));
       shadeInk=max(shadeInk,pinch*.54*F(15.,1168.,65.,1052.,-5.,6.4,-.41));
       shadeInk=max(shadeInk,folded*.74*F(-96.,1044.,64.,984.,6.5,6.1,-.16));
       white+=.66*folded*F(-84.,1035.,66.,980.,6.1,4.81,-.16);
       float tuck=905.+.049*x+.035*pt.x;
       shadeInk=max(shadeInk,.72*(1.-smoothstep(tuck,tuck+8.,y)));
       // The placket stays under the blade and becomes visible only where
       // the free end lifts away. Cast width follows knot and tie tip.
       float blade=13.2-.017*(y-1150.)+2.6*sin(.018*(y-1000.))*(1.-smoothstep(1120.,1260.,y))*d;
       blade=min(blade,1.+.635*(y-907.));
       blade+=bladeShadow*d*(1.-smoothstep(908.,1143.,y));
       float tieCast=1.-smoothstep(blade+1.,blade+2.5,x-3.8*d);
       shadeInk=max(shadeInk,.71*tieCast);
       penumbra+=.17*tieCast;
       inkLine+=.21*cutLine(pt.x-12.8,.50)*(1.-smoothstep(1188.,1263.,y));
       shadeInk*=face;
       inkLine*=face;
       white*=face;
     }else{
       p=vec2(x,b+.047*pt.x);
       float pullBack=.53*F(116.,1307.,93.,1203.,2.7,5.1,.58);
       float yoke=1264.+.00089*x*x;
       inkLine+=rear*(.46*cutLine(yoke-b,.49)+.53*F(120.,1306.,103.,1229.,2.,.65,-.24));
       shadeInk=rear*max(pullBack,.54*F(66.,1336.,121.,1287.,-4.,2.4,.13));
       shadeInk=max(shadeInk,rear*(.45+.18*pull)*F(87.,1181.,56.,990.,-4.1,4.9,.62));
       shadeInk=max(shadeInk,rear*.67*F(94.,962.,20.,919.,-1.2,4.6,.11));
       white=rear*.73*F(98.,1294.,75.,1235.,2.9,6.2,.32);
     }
     shade=max(shade,shadeInk);
     float rim=smoothstep(45.,120.,x)*smoothstep(1127.,1305.,y);
     col=mix(vec3(.949,.943,.965)-vec3(.032,.032,.023)*rim,vec3(.667,.657,.733),clamp(shade,0.,1.));
     col+=vec3(.063,.057,.049)*min(white,1.)*(1.-shade);
     col=mix(col,vec3(.352,.328,.397),clamp(penumbra+.69*inkLine,0.,1.));
     col*=.976+.024*smoothstep(-.50,.85,l);
`;
const coatInk=`
     float u=min(tailor.x,1.-tailor.x),h=tailor.y*550.;
     float d=pt.x<0.?-1.:1.;
     float lift=pt.x<0.?drapeLift.x:drapeLift.y;
     float reach=pt.x<0.?drapeLift.z:drapeLift.w;
     float crossLoad=pt.x<0.?drapeFold.x:drapeFold.y;
     float turn=drapeAir.x;
     float binding=u*(576.-89.*smoothstep(822.,1031.,y)+82.*smoothstep(1052.,1162.,y));
     float panel=1.-smoothstep(.10,.23,u),rear=smoothstep(.13,.255,u);
     float shade=.61*(1.-smoothstep(-.23,.11,l));
     float inkLine=0.,shine=0.;
     // A broad dark inner facing rests just inside the rolled front edge.
     // Depth narrows near the elbow and opens as the arm carries the gore.
     float belt=1.-smoothstep(820.,1034.,y);
     float ridge=39.+9.*sin(.014*y+.44*d)-6.4*belt+6.*d;
     ridge-=16.*smoothstep(1115.,1210.,y);
     float fold=hemStep(10.,binding)*(1.-hemStep(ridge,binding));
     shade=max(shade,fold*(.81+.14*smoothstep(1090.,1164.,y)));
     shade=max(shade,.51*(1.-smoothstep(1.,4.,binding)));
     shine+=.50*cutLine(binding-5.,3.4)*panel;
     inkLine+=.71*cutLine(binding-10.,.67)+.60*cutLine(binding-1.,.58);
     p=vec2(binding,y+.026*pt.x-4.9*lift);
     float a=F(83.,1024.,31.,751.,3.+turn*4.,12.,-.45);
     float c=F(68.,1166.,31.,974.,-8.,11.5,.12);
     shade=max(shade,.62*panel*a);
     shade=max(shade,(.75-.23*lift)*panel*c);
     // Underarm compression folds over the front facing instead of reading
     // as a narrow vertical strip. Shadow and pen are anchored to the band.
     float ease=lift+.36*reach;
     float gusset=F(39.,1192.,116.,1089.,-10.5,13.4,-.33);
     float fan=F(79.,1156.,38.,1051.,-3.,12.2,.26);
     shade=max(shade,(.18+.65*ease)*max(gusset,fan)*panel);
     shade=max(shade,.69*crossLoad*F(26.,1164.,82.,1144.,-1.7,6.1,-.14));
     shine+=.22*panel*F(64.,951.,28.,801.,1.5,5.2,-.39);
     shine+=.54*ease*panel*F(46.,1186.,100.,1079.,-7.8,4.,-.21);
     inkLine+=.49*lift*panel*F(40.,1190.,90.,1110.,-6.5,.81,-.05);
     if(z<21.){
       p=vec2(pt.x,y+.032*pt.x);
       // Two suspended side folds open at the rib knit. The rear centre
       // sags between them. Its dark underside is a single cupped plane,
       // rounded at the bottom and cut sharply at the two upper corners.
       float mid=pt.x+3.5-6.5*turn;
       float offset=abs(mid);
       float r=offset/(55.+.045*mid);
       float t=min(1.,r);
       float high=835.+36.*pow(t,1.55)+.047*mid+2.2*turn;
       float low=high-33.*(1.-pow(t,1.55));
       float cup=hemStep(low,y)*(1.-hemStep(high,y))*(1.-smoothstep(.94,1.,r));
       shade=max(shade,.79*cup*rear);
       float path=x-114.-(.195+.043*d)*(y-891.)-2.1*d+1.1*turn;
       // Broader triangular breaks, with a short narrow end taper at the
       // shoulder blade and one very quiet line down the long axis.
       float apex=931.-14.*d+12.*lift;
       float fanWidth=2.+16.*(1.-smoothstep(729.,apex,y));
       float grille=1.-hemStep(fanWidth,abs(path-3.2*sin(y*.021+d)));
       grille*=1.-smoothstep(apex-49.,apex,y);
       float side=F(-114.,1092.,-67.,823.,-6.3,9.1,.04);
       float kick=F(107.,1095.,59.,864.,7.5,7.4,-.18);
       float shadeEdge=.78*max(grille,max(.82*side,.79*kick));
       shade=max(shade,shadeEdge*rear);
       float over=smoothstep(28.,102.,x)*(1.-smoothstep(101.,139.,x));
       shade=max(shade,.69*rear*over*(1.-hemStep(865.-.55*pt.x+14.*turn,y))*grille);
       inkLine+=rear*(.49*F(-106.,1057.,-68.,839.,-5.5,.83,-.27)+.39*F(105.,1043.,75.,896.,4.4,.73,.27));
       float yoke=1048.+.0011*x*x-.06*pt.x;
       inkLine+=rear*.26*cutLine(y-yoke,.55);
       shine+=rear*(.31*F(86.,973.,61.,850.,3.5,6.4,-.23)+.26*F(-107.,1025.,-82.,845.,-4.1,7.2,.21));
       shade=max(shade,.24*rear*smoothstep(875.,1090.,y)*(1.-smoothstep(29.,120.,x)));
     }
     if(!gl_FrontFacing)shade=max(.94,shade);
     col=mix(tan,vec3(.424,.324,.24),clamp(shade,0.,1.));
     col+=vec3(.086,.073,.065)*min(shine,1.);
     col=mix(col,mocha,clamp(inkLine,0.,1.));
     if(!gl_FrontFacing)col=mix(col,mocha,.42);
     float stripeA=hemStep(3.,h)-hemStep(16.,h);
     float stripeB=hemStep(24.,h)-hemStep(38.,h);
     vec3 tape=mix(vec3(.16,.127,.127),vec3(.932,.914,.896),stripeA+stripeB);
     tape*=1.-.275*clamp(shade+.35*inkLine,0.,1.);
     if(!gl_FrontFacing)tape*=.74;
     col=mix(tape,col,hemStep(42.,h));
     col=mix(col,ink,.86*cutLine(h-42.,.72));
     col=mix(col,ink,.89*cutLine(binding-.6,.72));
     col=mix(col,mocha,.31*smoothstep(530.,546.,h));
     col=mix(col,ink,.86*cutLine(h-549.,1.19));
     col=mix(col,mocha,.48*cutLine(h-542.,.63));
`;
const pocketInk=`
      float u=tailor.x,v=tailor.y;
      float fall=1.3*(u-.5)+.95*sin(3.14159265*u);
      float rim=y+fall;
      float inset=min(u,1.-u)*47.5*smoothstep(.08,.36,v);
      float trim=(1.-hemStep(1252.,rim))*hemStep(1250.8,rim);
      float band=hemStep(1239.4,rim)-hemStep(1246.4,rim);
      float edge=1.-hemStep(.93,inset);
      float shade=.73*(1.-smoothstep(1186.,1203.,y));
      col=mix(oxford,soft,shade);
      col=mix(col,vec3(.285,.278,.417),band);
      col=mix(col,ink,.83*max(trim,cutLine(rim-1239.2,.62)));
      col=mix(col,ink,edge*(.27+.57*hemStep(1239.,rim)));
      col=mix(col,soft,.68*cutLine(rim-1237.,1.1));
      p=vec2(x,y);
      float fold=F(29.,1217.,55.,1196.,-3.5,.71,.18);
      col=mix(col,soft,.68*fold);
      col*=1.-.025*(1.-smoothstep(.1,.72,u));
`;

// Wool keeps extra ease, broader planes and quieter folds than the poplin.
const overcoatInk=`
   float low=685.;
   float sway=sin(p.y*.009+p.x*.022);
   float seam=10.;
   shade=.70*(1.-smoothstep(-.18,.09,l));
   if(z>0.){
     float placket=1.-smoothstep(1135.,1142.,y);
     pen+=.84*line(p.x-seam,.59)*placket;
     pen+=.24*line(p.x-seam-3.,.44)*placket;
     float ledge=1162.+bias*3.4-.114*x+.0041*(x-39.)*(x-39.);
     float fall=bias<0.?1092.+.30*x+.0017*(x-52.)*(x-52.):1152.-.62*x;
     // The upper toggle bears the overlap. One broad crease trails down
     // towards the far pocket and a shorter one lifts the near leading edge.
     float drag=dart(vec2(p.x,y),vec2(27.,1114.),vec2(96.,1073.),-4.8,8.);
     float edgeTurn=dart(vec2(p.x,y),vec2(-42.,1124.),vec2(-93.,1143.),-2.1,4.8);
     shade=max(shade,.46*drag+.31*edgeTurn);
     float plane=smoothstep(fall-2.,fall+2.,y)*(1.-smoothstep(ledge-1.,ledge+1.,y));
     shade=max(shade,.37*plane*smoothstep(8.,54.,x)*smoothstep(8.,67.,z));
     glow+=.22*dart(vec2(p.x,y),vec2(-119.,1198.),vec2(-65.,1128.),-2.2,4.1);
     float lift=101.+3.5*bias;
     shade=max(shade,.72*C(120.,1293.,lift,1164.,-5.3,6.4));
     pen+=.49*C(120.,1292.,lift,1164.,-5.2,.65);
     shade=max(shade,.65*C(117.,1198.,81.+6.*bias,1019.+16.*bias,-7.+1.8*bias,8.4));
     shade=max(shade,.65*C(119.,1222.,87.,1149.-8.*bias,4.,4.7));
     glow+=.82*C(105.,1236.,92.,1163.,-3.,5.4);
     q=vec2(x,y+5.*bias);
     shade=max(shade,.68*C(92.,961.-16.*bias,132.+4.*bias,low+6.,-7.,9.));
     shade=max(shade,.59*C(121.,895.,154.,low+18.,-6.,8.));
     glow+=.48*C(87.,950.,114.,low+58.,-5.4,7.);
     pen+=.33*C(86.,961.,106.,low+85.,-3.2,.53);
     pen+=.37*line(y-1206.-.075*x,.64);
     for(int i=0;i<3;i++){
       float d=1113.-108.*float(i)+(i==0?9.2:0.);
       shade=max(shade,.53*dart(vec2(p.x,y),vec2(-45.,d-8.),vec2(45.,d-11.),-1.8,4.));
     }

   }else{
     pen+=.43*line(p.x,.58)+.34*line(x-68.-.05*(930.-y),.52)*smoothstep(935.,1040.,y);
     // Let the back flare out below the fishtail seam, keeping one side
     // in tension. No long parallel shadow bars in the uncompressed wool.
     float shift=clamp((966.+26.*bias-y)/267.,0.,1.);
     float pleat=abs(x-71.-18.*shift-7.*bias*shift-4.*shift*shift);
     float fall=1.-smoothstep(12.*shift,12.*shift+1.7,pleat);
     shade=max(shade,.68*fall*smoothstep(.0,.12,shift));
     float vent=clamp((864.-y)/171.,0.,1.);
     float join=abs(p.x-6.*vent);
     shade=max(shade,.69*(1.-smoothstep(8.*vent,8.*vent+1.,join))*smoothstep(.0,.15,vent));
     pen+=.38*C(0.,867.,2.,697.,.67,.62);
     if(wool){
       float edge=1143.+.0058*x*x;
       float coverage=smoothstep(4.,44.,-z)*(1.-smoothstep(1270.,1339.,y));
       shade=max(shade,.58*coverage*smoothstep(edge-1.3,edge+1.,y)*(1.-smoothstep(113.,131.,x)));
     }
   }
   pen+=.29*line(y-low-9.+.028*x+2.*sway,.5);
   shade=max(shade,.38*(1.-smoothstep(.0,.01,edge))*smoothstep(1135.,1141.,y));
`;

// Query the outer back, including the shell's shaped shoulder allowance.
// A short return under the hood is rolled into the upper yoke. In the old
// cut the hood and back occupied the same depth across both shoulder blades.
function coatBack(shell){
  const p=shell.geometry.attributes.position,n=101,count=p.count/n;
  const z=(i,x)=>{
    const j=i*n+50;let k=0;
    while(k<23&&p.getX(j-k-1)<x*.001&&p.getX(j-k-1)>p.getX(j-k))k++;
    const at=j-k;
    const u=(x*.001-p.getX(at))/max(.00001,p.getX(at-1)-p.getX(at));
    return 1000*mix(p.getZ(at),p.getZ(at-1),min(1,max(0,u)));
  };
  return (x,y)=>{
    let i=count-1;
    while(i>1&&p.getY(i*n+50)>y*.001)i--;
    if(i+1===count)return z(i,abs(x));
    const t=(y*.001-p.getY(i*n+50))/(p.getY(i*n+n+50)-p.getY(i*n+50));
    return mix(z(i,abs(x)),z(i+1,abs(x)),t);
  };
}
const hoodInk=`
   float t=cut.y;
   shade=.47*(1.-smoothstep(-.26,.33,l));
   float drape=1164.+.0045*x*x-.049*p.x;
   pen=.51*line(y-drape,.69)*(1.-smoothstep(71.,119.,x));
   pen+=.37*line(p.x,.49)*smoothstep(1158.,1196.,y);
   q=vec2(p.x,y);
   shade=max(shade,.53*C(119.,1293.,55.,1201.,-4.7,6.8));
   shade=max(shade,.40*C(-115.,1301.,-39.,1212.,2.6,8.3));
   shade=max(shade,.24*C(103.,1339.,21.,1294.,-3.8,4.5));
   glow+=.39*C(107.,1294.,49.,1205.,-5.2,4.3);
   glow+=.31*C(-96.,1294.,-40.,1225.,4.8,5.2);
   pen+=.28*line((t-.935)*185.,.61);
   shade=max(shade,.38*(1.-smoothstep(.008,.056,t)));
   pen=max(pen,.84*(1.-smoothstep(.001,.008,t)));
`;
// One smoothly lofted fabric panel wraps from the centre seam of the hood
// up round the neck. Stations run from folded bottom to the collar roll.
// [station, centre height, side height, width, centre z, depth, wrap angle].
const hoodSections=[
  [0,1158,1244,145,28,131,1.014],[.08,1174,1252,150,28,136,1.036],
  [.24,1206,1268,157,23,138,1.091],[.48,1251,1291,161,13,129,1.136],
  [.62,1283,1306,159,8,117,1.244],[.74,1307,1310,141,6,106,1.203],
  [.82,1327,1314,128,6,96,1.17],[.91,1347,1319,103,5,84,1.11],
  [.975,1361,1324,84,4,76,1.06],[1,1362,1326,78,4,73,1.02]
];
function hoodStation(v){
  const j=max(1,hoodSections.findIndex(row=>row[0]>=v));
  const b=hoodSections[j-1],c=hoodSections[j],a=hoodSections[max(0,j-2)],d=hoodSections[min(hoodSections.length-1,j+1)];
  const dt=c[0]-b[0],t=(v-b[0])/dt;
  return b.map((m,i)=>mix(m,c[i],ss(t,0,1))+dt*t*(1-t)*((1-t)*(c[i]-a[i])/(c[0]-a[0])-t*(d[i]-m)/(d[0]-b[0])));
}
function hood(obj,back,lining=false){
  const g=obj.geometry,p=g.attributes.position,uv=g.attributes.uv,w=g.attributes.skinWeight;
  for(let i=0;i<p.count;i++){
    const u=uv.getX(i),v=uv.getY(i),k=1-2*u;
    const [,base,high,wid,centre,depth,arc]=hoodStation(v);
    const t=k*arc,a=sin(t),h=cos(t);
    const shaping=bell(v-.43,.32);
    const ridge=shaping*(3.4*bell(abs(k)-.51,.145)-2.2*bell(abs(k)-.69,.12)+1.9*bell(k,.13));
    const ease=ss(v,0,.07)*(1-ss(v,.925,1))*ss(min(u,1-u),0,.046);
    const inset=lining?3.25*ease:0;
    const x=(wid+ridge)*a,y=mix(base,high,abs(k)**1.78)+1.3*sin(2.6*t+3.*v);
    const nominal=centre-(depth+ridge)*h;
    const bias=1-ss(y,1330,1362);
    const spacing=2.25+ease*(4.7+.49*ridge);
    const support=back(x,y)-spacing;
    const z=mix(min(nominal,support),support,bias);
    p.setXYZ(i,(x-inset*a)*.001,y*.001,(z+inset*h)*.001);
    const f=.38*ss(abs(x),84,145)*ss(y,1151,1310);
    w.setXYZW(i,0,1-f,x<0?f:0,x>0?f:0);
  }
  w.needsUpdate=true;
  finish(g);obj.userData.swatch=lining?'#a28366':'#e0c59e';
  if(lining)return;
  const mat=obj.material.clone(),frag=mat.fragmentShader;
  const head='}else if(kind==65||kind==71||kind==62||kind==76){',i=frag.indexOf(head);
  const j=frag.indexOf('}else if(kind==61||kind==63||kind==69',i);
  if(i<0||j<0)throw Error('Unknown hood material');
  mat.fragmentShader=frag.slice(0,i+head.length)+hoodInk+frag.slice(j);
  mat.name='Double hood • folded wool';obj.material=mat;
}
function winterCoat(root){
  const lookup=key=>root.getObjectByName('winter | '+key);
  const shell=lookup('Princess coat shell');
  if(!shell)return;
  const mat=shell.material,frag=mat.fragmentShader;
  const mark='} else if(kind==64||kind==70){';
  const i=frag.indexOf(mark),j=frag.indexOf('}else if(kind==65||kind==71||kind==62||kind==76){',i);
  if(i<0||j<0)throw Error('Unknown outerwear pattern');
  mat.fragmentShader=frag.slice(0,i+mark.length)+overcoatInk+frag.slice(j);
  mat.needsUpdate=true;
  // The compressed back of the duffle leaves a channel under the long
  // hair. Preserve the original hair volume and draw the hood up against
  // the torso. Leave more ease outside the shoulder blades.
  const backPanel=shell.geometry.attributes.position;
  for(let i=0;i<backPanel.count;i++){
    const x=backPanel.getX(i)*1000,y=backPanel.getY(i)*1000,z=backPanel.getZ(i)*1000;
    const height=ss(y,1084,1172)*(1-ss(y,1255,1349));
    const back=ss(-z,1,40)*(1-ss(abs(x),92,143));
    backPanel.setZ(i,(z+14.4*height*back)*.001);
  }
  finish(shell.geometry);
  // The side locks fall over the shoulder. Press the high shoulder and
  // the front facings together into the same cut, preserving the V opening.
  for(const part of [shell,...['Pointed hood facing','Shoulder storm flap','Braided hood loop','Loop stopper'].flatMap(
    key=>[' L',' R'].map(side=>lookup(key+side)))]){
    const p=part.geometry.attributes.position;
    for(let i=0;i<p.count;i++){
      const x=abs(p.getX(i))*1000,y=p.getY(i)*1000,z=p.getZ(i)*1000;
      const ease=15.1*ss(z,14,48)*ss(x,43,71)*(1-.58*ss(x,82,112))*bell(y-1318,38);
      p.setZ(i,(z-ease)*.001);
    }
    finish(part.geometry);
  }
  const rear=coatBack(shell);
  hood(lookup('Folded hood'),rear);
  hood(lookup('Hood lining'),rear,true);
  // Seat the brass/wood closures and their leather tabs inside the outer
  // face of the wool. The outside of each rope meets the toggle shaft.
  const atFront=(x,y)=>{
    const p=shell.geometry.attributes.position,n=101;
    let j=0;
    while(j+n<p.count&&p.getY(j+n)<y)j+=n;
    if(j+n>=p.count)return p.getZ(j);
    const face=k=>{
      let i=k;
      while(i<k+22&&p.getX(i+1)<x)i++;
      const u=(x-p.getX(i))/(p.getX(i+1)-p.getX(i));
      return mix(p.getZ(i),p.getZ(i+1),u);
    };
    const t=(y-p.getY(j))/(p.getY(j+n)-p.getY(j));
    return mix(face(j),face(j+n),t);
  };
  const adjust=(key,depth,baseY=null)=>{
    const part=lookup(key),p=part.geometry.attributes.position;
    for(let k=0;k<p.count;k++){
      const x=abs(p.getX(k)),y=p.getY(k);
      // Give the folded forearm a clear path below the upper closure.
      // Translate the whole button assembly, including the backing tabs.
      const delta=y>1.08?.0092:0;
      p.setY(k,y+delta);
      p.setZ(k,p.getZ(k)-.001*depth+atFront(x,y+delta)-atFront(x,y));
      if(baseY!=null){
        const t=y*1000-baseY;
        const shorten=(baseY===1113?6.6:4.25)*(1-ss(t,-16,-1));
        p.setY(k,p.getY(k)+.001*shorten);
        p.setZ(k,p.getZ(k)+atFront(x,p.getY(k))-atFront(x,y+delta));
      }
    }
    finish(part.geometry);
  };
  for(let k=0;k<3;k++){
    adjust('Horn toggle '+k,3.9,1113-108*k);
    for(const side of [-1,1]){
      adjust('Leather patch '+k+' '+side,2.7);
      for(const b of [-1,1])adjust('Toggle rope '+k+' '+side+' '+b,2.28);
    }
  }
}

function reprint(mesh,ink){
  const mat=mesh.material,frag=mat.fragmentShader;
  const i=frag.indexOf('if(kind==20){'),j=frag.indexOf('if(contactField.w>0.');
  if(i<0||j<0)throw Error('Unknown fabric cut for '+mesh.name);
  // Specialize the garment pass. Retain the same hand occlusion sampling,
  // vertex entry point and tension uniforms as all the other tailored parts.
  mat.fragmentShader=(frag.slice(0,i)+ink+'  }\n'+frag.slice(j)).replace('void main(){',helpers+'\nvoid main(){');
  mat.needsUpdate=true;
}
export function fitBlouse(model,wear='classic'){
  const {root}=model;
  const oxford=root.getObjectByName('Oxford');
  if(!oxford||wear==='lab')return;
  const welt=root.getObjectByName('Pocket welt'),coat=root.getObjectByName('Draped shell');
  const height=cotton(oxford,root.getObjectByName('Anatomy_Torso'));
  if(wear==='winter')winterCoat(root);
  reprint(oxford,shirtInk);
  if(welt){
    pocket(welt,height);
    reprint(welt,pocketInk);
  }
  if(coat&&coat.visible&&wear==='classic'){
    jacket(coat);
    reprint(coat,coatInk);
  }
  return fitDrape(model,wear);
}
