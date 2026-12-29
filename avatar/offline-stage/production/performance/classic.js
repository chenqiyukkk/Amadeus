// Tailored to the existing armature and the supplied classic standing sheet.
// Garment sections in mm: y / half width / back / front / lateral centre / opening.
import * as T from 'three';
const {sin,cos,PI,max,min,abs,pow}=Math;
const smooth=T.MathUtils.smoothstep;
function interpolate(rows,intervals) {
  const a=[];
  for(let i=0;i<rows.length-1;i++){
    const p=rows[max(0,i-1)],u=rows[i],v=rows[i+1],q=rows[min(rows.length-1,i+2)];
    for(let j=0;j<intervals;j++){
      const f=j/intervals;
      a.push(u.map((x,k)=>{
        const den0=(v[0]-p[0])||1,den1=(q[0]-u[0])||1,step=v[0]-u[0];
        const m=(v[k]-p[k])*step/den0,n=(q[k]-u[k])*step/den1;
        return x+(v[k]-x)*f*f*(3-2*f)+m*f*(1-f)**2+n*f*f*(f-1);
      }));
    }
  }
  a.push(rows[rows.length-1]);return a;
}
function loft(kind,name,rows,parent,palette,field,shape=null,sub=3,N=52) {
  const lines=interpolate(rows,sub),xyz=[],idx=[],si=[],sw=[],uv=[];
  for(const [i,line] of lines.entries()){
    const [y,r,b,f,c=0,gap=0]=line;
    for(let j=0;j<=N;j++){
      const u=j/N,angle=gap+2*(PI-gap)*u,a=sin(angle),h=cos(angle);
      const p=[c+r*a,y,(b+f+h*(f-b))*.5];
      if(shape)shape(p,a,h,u);
      xyz.push(...p.map(v=>v*.001));uv.push(u,i/(lines.length-1));
      if(palette){
        if(palette.bones.length===6 && p[1]>1060)si.push(0,1,4,5);
        else si.push(0,1,2,3);
        sw.push(...field(...p));
      }
      if(i&&j){
        const k=i*(N+1)+j,m=k-N-1;
        idx.push(m-1,m,k-1,k-1,m,k);
      }
    }
  }
  const g=new T.BufferGeometry();
  g.setAttribute('position',new T.Float32BufferAttribute(xyz,3));
  g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
  g.setIndex(idx);g.computeVertexNormals();
  if(palette){
    g.setAttribute('skinIndex',new T.Uint16BufferAttribute(si,4));
    g.setAttribute('skinWeight',new T.Float32BufferAttribute(sw,4));
  }
  const m=palette?new T.SkinnedMesh(g):new T.Mesh(g);
  m.name=m.material.name=name;m.userData.paint=kind;
  parent.add(m);
  if(palette){m.bind(palette,new T.Matrix4());m.frustumCulled=false}
  return m;
}
// Open panels are specified by horizontal sections, inner to outer edge.
// Their stitch coordinates run continuously even on a tapered or asymmetric tip.
function panel(kind,name,rows,sign,parent,palette,field,camber=0){
 const rings=interpolate(rows,4),N=16;
 const pos=[],uv=[],idx=[],ids=[],weights=[];
 for(let i=0;i<rings.length;i++){
   const [y,x1,z1,x2,z2]=rings[i];
   for(let j=0;j<=N;j++){
     const u=j/N,x=sign*(x1+u*(x2-x1)),z=z1+u*(z2-z1)+camber*4*u*(1-u);
     pos.push(x*.001,y*.001,z*.001);
     uv.push(u,i/(rings.length-1));
     ids.push(0,1,2,3);weights.push(...field(x,y,z));
     if(i&&j){
       const k=i*(N+1)+j,m=k-N-1;
       const tris=[m-1,m,k-1,k-1,m,k];
       idx.push(...(sign===1?tris:tris.reverse()));
     }
   }
 }
 const g=new T.BufferGeometry();
 g.setAttribute('position',new T.Float32BufferAttribute(pos,3));
 g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
 g.setAttribute('skinIndex',new T.Uint16BufferAttribute(ids,4));
 g.setAttribute('skinWeight',new T.Float32BufferAttribute(weights,4));
 g.setIndex(idx);g.computeVertexNormals();
 const mesh=new T.SkinnedMesh(g);
 mesh.name=mesh.material.name=name;mesh.userData.paint=kind;
 parent.add(mesh);mesh.bind(palette,new T.Matrix4());mesh.frustumCulled=false;
}
export function classicSuit(root,legs,base,spine){
  root.updateMatrixWorld(true);
  const [hipR,kneeR,,hipL,kneeL]=legs.bones;
  const cloth=new T.Skeleton([base,spine,hipR,hipL]);
  const jacket=new T.Skeleton([base,spine,hipR,hipL,root.getObjectByName('Shoulder_R'),root.getObjectByName('Shoulder_L')]);
  const torso=(x,y,z)=>{
    const chest=smooth(y,861,1034);
    return [1-chest,chest,0,0];
  }
  const trouser=(x,y,z)=>{
    const l=smooth(x,-42,42),weight=.88*(1-smooth(y,736,849));
    return [1-weight,0,(1-l)*weight,l*weight];
  };
  // White fitted blouse. The collar, throat and knot use the lab armature.
  loft(20,'Oxford',[
    [889,85,-49,72],[915,97,-56,79],[937,99,-57,80],[954,95,-51,76],
    [987,89,-50,69],[1027,86,-48,67],[1072,91,-56,75],[1112,100,-64,88],
    [1149,107,-67,100],[1184,113,-68,110],[1214,115,-69,109],[1250,112,-69,92],
    [1282,122,-65,73],[1304,126,-59,62],[1317,115,-53,56],[1337,76,-44,53],
    [1358,42,-33,50],[1362,31,-25,43]
  ],root,cloth,torso,(p,a,h)=>{
    const yy=p[1],x=abs(p[0]);
    p[2]-=max(0,h)*5.6*(1-smooth(x,0,48))*smooth(yy,1080,1190)*(1-smooth(yy,1190,1280));
    p[1]+=2.6*sin(a*15.4)*h*(1-smooth(yy,921,959));
  },4,68);
  // Back of the short jacket is open at the shoulders. Its hem follows
  // the hips with a small flare and two visible pale piping bands.
  loft(21,'Draped shell',[
    [747,140,-109,121,0,1.03],[762,140,-110,120,0,1.03],[791,138,-109,113,0,1.01],
    [835,136,-103,104,0,.999],[918,121,-83,98,0,.998],[964,115,-73,89,0,.992],
    [1037,102,-66,82,0,1.005],[1121,118,-83,104,0,.955],[1177,132,-88,131,0,.885],
    [1210,135,-86,119,0,.903],[1234,133,-80,89,0,.982],[1248,131,-71,76,0,1.109],
    [1264,124,-64,63,0,1.215]
  ],root,jacket,(x,y,z)=>{
    if(y>1060){
      const a=smooth(abs(x),64,121)*smooth(y,1062,1240);
      const move=a*(.885-.19*smooth(abs(z+18),23,63));
      return [0,1-move,x<0?move:0,x>0?move:0];
    }
    if(y>861)return torso(x,y,z);
    const f=trouser(x,y,z);return [.57+.43*f[0],0,f[2]*.43,f[3]*.43];
  },(p,a,h,u)=>{
    const x=smooth(abs(a),.55,.92),down=1-smooth(p[1],740,1170);
    p[1]+=x*17*down+4*sin(7*u)*down;
    const armhole=smooth(p[1],1130,1254)*x;
    p[0]+=(p[0]<0?-1:1)*armhole*(4.5-min(1,abs(h))*7);
    p[2]-=armhole*13.;
    p[2]-=6*sin(PI*u*11.)*down;
  },4,72);
  loft(22,'Waistband',[
    [866,103,-69,92],[870,107,-73,97],[882,106,-72,96],
    [901,103,-67,91],[905,101,-62,84]
  ],root,cloth,torso,(p,a,h)=>{p[1]+=4*a*a+2*a;},3,80);
  // Shorts over fully opaque tights. Two leg openings rotate independently.
  loft(23,'Tailored shorts',[
    [803,113,-73,80],[808,119,-82,86],[830,120,-85,97],[852,116,-81,99],
    [871,110,-76,95],[889,104,-67,88],[894,102,-64,85]
  ],root,cloth,trouser,(p,a,h)=>{p[1]-=(1-smooth(p[1],805,831))*(17*abs(a)+15*(1-h));},3,72);
  for(const [sgn,s,hip,knee] of [[-1,'R',hipR,kneeR],[1,'L',hipL,kneeL]]){
    const leg=new T.Skeleton([base,hip,knee,legs.feet[s]]);
    const weight=(x,y,z)=>{const a=smooth(y,742,848);return[a,1-a,0,0];};
    const cx=sgn===-1?-60:56;
    loft(24,'Turn-up '+s,[
      [775,55,-54,71,cx],[778,57,-57,74,cx],[790,58,-60,77,cx],
      [800,59,-64,81,cx],[822,58,-66,85,cx],[848,51,-61,79,cx],[852,47,-51,73,cx]
    ],root,leg,weight,(p,a,h)=>{
      p[1]+=5*a*sgn+4*h;
      p[0]+=sgn*(1-smooth(p[1],771,806))*1.6;
    },3,48);
  }
  // Silk tie hangs above the shirt. A modeled blade keeps its dark edge in profile.
  loft(25,'Silk blade',[
    [908,.45,87,89,1],[920,8,86,91,1],[938,17,84,92,1],[951,18,82,89,1],
    [1002,16,72,81,1],[1066,15,77,87,1],[1130,13,96,106,1],[1181,13,109,118,1],
    [1214,11,109,117,1],[1250,10,94,102,1],[1283,8,77,85,1],[1293,7.8,75,82,1],[1300,7.5,73,81,1]
  ],root,cloth,torso,null,4,20);
  // Stiff collar insert and gold stud.
  loft(26,'Classic neckband',[
    [1336,24,-11,67],[1344,25,-12,68],[1361,25,-12,68],[1371,24,-11,66]
  ],root,cloth,torso,null,2,48);
  for(const side of [-1,1]){
    panel(32,'Tie loop '+side,[
      [1297,6,77,8,77],[1306,-.2,78,10,77],[1317,.05,74,14,73],
      [1338,9,69,20,65],[1348,11,64,22,63]
    ],side,root,cloth,torso,1.7);
    panel(30,'Collar facing '+side,[
      [1304,28,68,28.25,68],[1309,24,72,31,65],[1320,14,76,38,61],
      [1325,12.8,76,42,59],[1338,12.2,73,47,54],[1344,11.7,73,41,53],
      [1352,11,72,35,52],[1368,10,70,32,47],[1376,22,58,30,45],[1379,28.7,50,29,49]
    ],side,root,cloth,torso,3.8);
  }
  loft(33,'Knot',[
    [1283,6.6,74,86,1],[1286,8.5,73,89,1],[1302,11.8,72,87,1],
    [1305,10,72,86,1],[1306,6,73,82,1],[1307,1,74,79,1]
  ],root,cloth,torso,null,3,38);
  panel(34,'Pocket welt',[
    [1191,47,106,47.1,106],[1194,42,109,53,103],[1209,25,113,72,92],
    [1232,26,106,73,83],[1240,26,102,73,79],[1250,26,96,74,75],[1252,26,96,74,75]
  ],1,root,cloth,torso,4.7);
  const all=[];root.traverseVisible(o=>{if(o.isMesh&&!o.userData.paint)all.push(o)});
  for(const mesh of all){
    const n=mesh.userData.sourceName||mesh.name;
    if(/Coat_|Pocket_|Button_|Tie_(blade|knot)|Shirt_front|Body_Collar_|Shirt_stand/.test(n))mesh.visible=false;
    if(/Sleeve_[RL]$/.test(n)){
      const geom=mesh.geometry=mesh.geometry.clone(),pt=geom.attributes.position;
      for(let i=0;i<pt.count;i++){
        const y=pt.getY(i),x=pt.getX(i),sgn=Math.sign(x);
        const band=smooth(y,1.054,1.167)*(1-smooth(y,1.209,1.253));
        const roll=smooth(y,1.19,1.218)*(1-smooth(y,1.231,1.256));
        const scale=1+.193*band+.235*roll;
        const cx=sgn*(.123+.09*(1.117-y)),cz=-.023;
        pt.setXYZ(i,cx+(x-cx)*scale,y,cz+(pt.getZ(i)-cz)*scale);
      }
      geom.computeVertexNormals();
      mesh.userData.paint=27;
    }
    if(/Stocking_[RL]$/.test(n))mesh.userData.paint=28;
    if(/Sleeve_hem|Cuff_/.test(n))mesh.userData.paint=29;
  }
}
