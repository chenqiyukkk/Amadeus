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
      if(shape)shape(p,a,h,u,i*(N+1)+j);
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
function panel(kind,name,rows,sign,parent,palette,field,camber=0,fit=null){
 const rings=interpolate(rows,4),N=16;
 const pos=[],uv=[],idx=[],ids=[],weights=[];
 for(let i=0;i<rings.length;i++){
   const [y,x1,z1,x2,z2]=rings[i];
   for(let j=0;j<=N;j++){
     const u=j/N,x=sign*(x1+u*(x2-x1)),z=z1+u*(z2-z1)+camber*4*u*(1-u);
     pos.push(x*.001,y*.001,fit?fit(x,y,u):z*.001);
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
  // The torso stays entirely internal. Its rings are independent of the
  // garment pattern: waist, rib cage, shoulder girdle and the base of the neck.
  // Each station is [height, half width, dorsal extent, ventral extent] in mm.
  const body=[
    [889,88,-45,67],[915,94,-50,73],[937,94,-50,73],[954,93,-47,70],
    [987,89,-46,64],[1027,87,-46,63],[1072,95,-54,75],[1112,107,-62,96],
    [1149,117,-66,117],[1184,122,-67,129],[1214,122,-66,124],[1250,119,-65,101],
    [1282,125,-61,71],[1295,127,-57,61],[1305,124,-54,57],[1315,113,-50,54],
    [1337,68,-39,48],[1358,37,-28,45],[1362,28,-22,40]
  ];
  const bell=(t,w)=>Math.exp(-((t/w)**2));
  const contact=(x,y,z)=>{
    if(y<1061)return torso(x,y,z);
    // Shoulder socket influence dies before the pocket and tie. Retain a
    // broad spine anchor above the scapula when an arm is fully raised.
    const joint=smooth(abs(x),76,126)*smooth(y,1146,1290);
    const lead=joint*(.31-.16*smooth(z,-32,49));
    return [0,1-lead,x<0?lead:0,x>0?lead:0];
  };
  const support=loft(35,'Internal shoulder and rib support',body,root,jacket,contact,(p,a,h)=>{
    const x=abs(p[0]),y=p[1];
    // Shoulder blades on either side of the spine and the tapered rib line.
    p[2]-=max(0,-h)*bell(y-1245,79)*(5*bell(x-66,28)-2.4*bell(x,21));
    p[2]+=max(h,0)*(9.5*smooth(x,7,61)-3.2*(1-smooth(x,0,49)))*bell(y-1187,66);
    p[0]+=a*(2.2*bell(y-1175,90)+1.6*bell(y-929,38));
  },6,88);
  support.visible=false;
  support.material.colorWrite=false;
  support.material.depthWrite=false;
  const foundation=support.geometry.attributes.position;
  // Separate ease allowances [height, side, back, front]. These are offsets
  // from the support, including extra fabric at the belt and shoulder seam.
  const ease=interpolate([
    [889,4,5,5],[915,9,7,6],[937,11,8,7],[954,8,6,6],
    [987,8,7,6],[1027,7,6,6],[1072,6,6,6],[1112,6,6,6],
    [1149,6,6,5],[1184,6,6,4],[1214,6,6,4],[1250,6,5,4],
    [1282,6,6,5],[1295,6,6,5],[1305,6,5,5],[1315,6,5,5],
    [1337,5,5,5],[1358,5,5,5],[1362,3,3,3]
  ],6);
  const blouse=loft(20,'Oxford',body,root,jacket,contact,(p,a,h,u,k)=>{
    const [yy,sideEase,backEase,frontEase]=ease[Math.floor(k/89)];
    p[0]=foundation.getX(k)*1000+sideEase*a;
    p[2]=foundation.getZ(k)*1000+h*(h<0?backEase:frontEase);
    const x=abs(p[0]),side=Math.sign(a);
    const hem=yy-.20*x+side*3;
    const full=2.2*bell(hem-910,8)-1.8*bell(hem-922,6)+2.5*bell(hem-938,12);
    const dart=.48*x+yy-1146+side*4;
    const drape=2.1*bell(dart,10)-1.7*bell(dart+10,7);
    const arm=smooth(x,65,110)*bell(yy-1206,66);
    const gathers=bell(x+.22*(yy-1227)-104,6)-.76*bell(x+.22*(yy-1227)-92,7);
    p[0]+=a*(full+1.7*bell(yy-1121,42));
    p[2]+=h*(full+smooth(x,11,51)*drape+3.4*gathers*arm);
    p[2]+=max(h,0)*smooth(x,12,57)*bell(yy+.34*x-1164,8)*1.8;
    p[1]+=2.6*sin(a*15.4)*h*(1-smooth(yy,921,959));
  },6,88);
  // The shell shares support weights, not positions; at any gait phase the
  // shoulder-to-waist offsets remain in the local frame of the moving ribs.
  for(const attr of ['skinIndex','skinWeight'])blouse.geometry.setAttribute(attr,support.geometry.attributes[attr]);
  blouse.userData.support=support.name;
  // Back of the short jacket is open at the shoulders. Its hem follows
  // the hips with a small flare and two visible pale piping bands.
  loft(21,'Draped shell',[
    [747,140,-109,121,0,1.03],[762,140,-110,120,0,1.03],[791,138,-109,113,0,1.01],
    [835,136,-103,104,0,.999],[918,121,-83,98,0,.998],[964,115,-73,89,0,.992],
    [1037,104,-72,85,0,1.005],[1121,124,-89,118,0,1.018],[1177,134,-89,127,0,1.069],
    [1210,132,-88,111,0,1.146],[1234,125,-84,96,0,1.235],[1248,123,-79,77,0,1.315],
    [1264,120,-73,61,0,1.365]
  ],root,jacket,(x,y,z)=>{
    if(y>1060){
      const a=smooth(abs(x),64,121)*smooth(y,1062,1240);
      // The edge nearest the placket rests on the moving rib cage.
      // Fade arm pull along the facing so it clears the shirt on backswing.
      const facing=smooth(z,13,60)*(1-smooth(y,1151,1215));
      const move=a*(.73-.125*smooth(abs(z+18),23,63))*(1-.79*facing);
      return [0,1-move,x<0?move:0,x>0?move:0];
    }
    if(y>861)return torso(x,y,z);
    const f=trouser(x,y,z);return [.57+.43*f[0],0,f[2]*.43,f[3]*.43];
  },(p,a,h,u)=>{
    const x=smooth(abs(a),.55,.92),down=1-smooth(p[1],740,1170);
    p[1]+=x*17*down+4*sin(7*u)*down;
    p[0]+=a*7;
    const armhole=smooth(p[1],1130,1254)*x;
    p[0]+=(p[0]<0?-1:1)*armhole*(4.5-min(1,abs(h))*7);
    p[2]-=armhole*5.5;
    p[1]-=armhole*(32.+7.*smooth(h,-.25,.46));
    p[0]+=a*1.4*smooth(p[1],1140,1217)*smooth(h,-.16,.37);
    // The coat falls from the shoulder blades in two broad ridges.
    // Let the rear hem hang lower in the middle, and open out at the sides.
    const flank=smooth(-h,-.05,.63);
    const ridge=abs(p[0])-.135*(1060-p[1])-52+Math.sign(a)*4;
    const pleat=(5*bell(ridge,14)-2.8*bell(ridge+19,12))*bell(p[1]-904,124);
    p[2]-=4.3*sin(PI*u*11.)*down+flank*(pleat+6*bell(p[1]-892,82));
    p[1]-=flank*down*(8-2.3*bell(ridge-10,15));
    p[0]+=a*down*(5.5+2.2*sin(PI*u*7.));
  },4,72);
  loft(22,'Waistband',[
    [866,103,-69,92],[870,107,-73,97],[882,106,-72,96],
    [901,103,-67,91],[905,101,-62,84]
  ],root,cloth,torso,(p,a,h)=>{p[0]+=a*7;p[1]+=4*a*a+2*a;},3,80);
  // Shorts over fully opaque tights. Two leg openings rotate independently.
  const pelvicRings=[
    [803,111,-68,74],[808,117,-76,80],[830,118,-79,92],[852,114,-75,93],
    [871,108,-71,89],[889,102,-62,83],[894,100,-59,80]
  ];
  const pelvis=loft(35,'Internal hip support',pelvicRings,root,cloth,trouser,null,3,72);
  pelvis.visible=pelvis.material.colorWrite=pelvis.material.depthWrite=false;
  const hipFit=pelvis.geometry.attributes.position;
  const shorts=loft(23,'Tailored shorts',pelvicRings,root,cloth,trouser,(p,a,h,u,k)=>{
    p[0]=hipFit.getX(k)*1000+a*9;
    p[2]=hipFit.getZ(k)*1000+h*5.6;
    p[1]-=(1-smooth(p[1],805,831))*(17*abs(a)+15*(1-h));
  },3,72);
  for(const attr of ['skinIndex','skinWeight'])shorts.geometry.setAttribute(attr,pelvis.geometry.attributes[attr]);
  shorts.userData.support=pelvis.name;
  for(const [sgn,s,hip,knee] of [[-1,'R',hipR,kneeR],[1,'L',hipL,kneeL]]){
    const leg=new T.Skeleton([base,hip,knee,legs.feet[s]]);
    const weight=(x,y,z)=>{const a=smooth(y,742,848);return[a,1-a,0,0];};
    const cx=sgn===-1?-60:56;
    loft(24,'Turn-up '+s,[
      [775,55,-54,71,cx],[778,57,-57,74,cx],[790,58,-60,77,cx],
      [800,59,-64,81,cx],[822,58,-66,85,cx],[848,51,-61,79,cx],[852,47,-51,73,cx]
    ],root,leg,weight,(p,a,h)=>{
      p[1]+=5*a*sgn+4*h;
      p[0]+=(sgn+a)*3.5;
      p[0]+=sgn*(1-smooth(p[1],771,806))*1.6;
    },3,48);
  }
  // Silk tie hangs above the shirt. A modeled blade keeps its dark edge in profile.
  loft(25,'Silk blade',[
    [908,.45,87,89,1],[920,8,86,91,1],[938,17,84,92,1],[951,18,82,89,1],
    [1002,16,72,81,1],[1066,15,78,91,1],[1100,14,87,101,1],[1130,13,105,117,1],[1155,13,116,129,1],[1184,12.5,124,137,1],
    [1214,11,122,134,1],[1250,10,97,111,1],[1283,8,71,84,1],[1293,7.8,75,82,1],[1300,7.5,73,81,1]
  ],root,cloth,torso,(p,a,h)=>{
    p[0]+=2.7*sin((p[1]-1000)*.018)*(1-smooth(p[1],1120,1260));
    p[2]+=1.6*a*max(0,h)-max(0,h)*1.8*(1-smooth(abs(a),0,.48))*smooth(p[1],1240,1280);
  },5,32);
  // A continuous turned collar joins both facing tips behind the neck.
  // Its upper ring folds inward; the lower seam lies on the shoulder yoke.
  loft(36,'Turned collar stand',[
    [1327,79,-48,63,0,.68],[1336,63,-49,65,0,.62],[1346,50,-42,67,0,.63],
    [1363,44,-40,67,0,.60],[1373,44,-40,66,0,.62],[1377,43,-39,65,0,.66],
    [1379,40,-36,62,0,.68]
  ],root,cloth,torso,(p,a,h)=>{
    p[1]+=smooth(p[1],1332,1376)*(2.3-4.6*h);
    p[1]-=6.3*a*a*(1-smooth(p[1],1331,1358));
  },4,52);
  // Stiff collar insert and gold stud.
  loft(26,'Classic neckband',[
    [1336,24,-11,67],[1344,25,-12,68],[1361,25,-12,68],[1368,24,-11,66]
  ],root,cloth,torso,null,2,48);
  loft(37,'Collar brass stud',[
    [1351.45,.1,67.,68.7],[1352.5,3.0,66.4,69.8],
    [1355.8,4.4,66.3,70.3],[1359.1,3.0,66.4,69.8],[1360.15,.1,67.,68.7]
  ],root,cloth,torso,null,3,24);
  for(const side of [-1,1]){
    panel(32,'Tie loop '+side,[
      [1297,6,77,8,77],[1306,-.2,78,10,77],[1317,.05,74,14,73],
      [1338,9,69,20,65],[1348,11,64,22,63]
    ],side,root,cloth,torso,1.7);
    // The underside has its own bevel. This catches the light when the
    // face turns, keeping the folded points clear in profile.
    panel(31,'Collar fold '+side,[
      [1297,33,68,33.2,68],[1305,26.5,73,37.7,65],[1320,15.5,75.8,46,61],
      [1325,14.1,75.5,49,58],[1338,13.5,72,50,52],[1344,13,72,46,51],
      [1352,12.3,71,41,50],[1368,11,69.5,37,46],[1375,12,68,36,45],[1379,31,49,35,45]
    ],side,root,cloth,torso,4.2);
    panel(30,'Collar facing '+side,[
      [1298,33,70,33.2,70],[1305,27,74,37,66],[1320,16,77,45,62],
      [1325,14.8,77,48,59],[1338,14.2,74,49,53],[1344,13.7,74,45,52],
      [1352,13,73,40,51],[1368,12,71,36,47],[1375,13,70,35,46],[1379,32,50,34,47]
     ],side,root,cloth,torso,4.2);
  }
  loft(33,'Knot',[
    [1283,6.6,74,86,1],[1286,8.5,73,89,1],[1302,11.8,72,87,1],
    [1305,10,72,86,1],[1306,6,73,82,1],[1307,1,74,79,1]
  ],root,cloth,torso,null,3,38);
  panel(34,'Pocket welt',[
    [1191,47,106,47.1,106],[1194,42,109,53,103],[1209,25,113,72,92],
    [1232,26,106,73,83],[1240,26,102,73,79],[1250,26,96,74,75],[1252,26,96,74,75]
  ],1,root,cloth,torso,0,(x,y,u)=>{
    // Interpolate the actual deformed blouse grid rather than using
    // fixed-depth pocket corners that disappear when the size changes.
    const pos=blouse.geometry.attributes.position;
    const at=(row)=>{
       let k=row*89;
       while(pos.getX(k+1)<x*.001 && k<row*89+21)k++;
       const f=(x*.001-pos.getX(k))/(pos.getX(k+1)-pos.getX(k));
       return pos.getZ(k)+f*(pos.getZ(k+1)-pos.getZ(k));
    }
    let j=0;while(pos.getY((j+1)*89)<y*.001)j++;
    const a=pos.getY(j*89),b=pos.getY((j+1)*89);
    return at(j)+(at(j+1)-at(j))*(y*.001-a)/(b-a)+.00115+.00135*sin(PI*u);
  });
  const all=[];root.traverseVisible(o=>{if(o.isMesh&&!o.userData.paint)all.push(o)});
  for(const mesh of all){
    const n=mesh.userData.sourceName||mesh.name;
    if(/Coat_|Pocket_|Button_|Tie_(blade|knot)|Shirt_front|Body_Collar_|Shirt_stand/.test(n))mesh.visible=false;
    if(/Sleeve_[RL]$/.test(n)){
      const geom=mesh.geometry=mesh.geometry.clone(),pt=geom.attributes.position;
      const marks=new Float32Array(pt.count*2);
      for(let i=0;i<pt.count;i++){
        const y=pt.getY(i),x=pt.getX(i),sgn=Math.sign(x);
        // The jacket gathers around a slanted bicep strap. Roll the upper
        // opening outwards; the white sleeve continues above this edge.
        const yy=y*1000,xx=abs(x)*1000,zz=pt.getZ(i)*1000;
        const cx=118+.16*max(0,1167-yy)-.070*max(0,987-yy);
        const r=xx-cx,front=zz+19;
        marks[i*2]=r; marks[2*i+1]=yy;
        const bell=(dy,w)=>Math.exp(-((dy/w)**2));
        const upper=smooth(yy,1110,1160)*(1-smooth(yy,1220,1279));
        const wrist=smooth(yy,884,925);
        const rolled=bell(yy-1216,23);
        const tuck=bell(yy-1162,14);
        const elbow=bell(yy-1034,48);
        const lower=bell(yy-918,28);
        const ripple=(bell(yy-1091+.62*r,9)-bell(yy-1107+.62*r,6))*.039
          +.066*bell(yy-984-.61*r,15)-.036*bell(yy-999-.61*r,12);
        const fold=bell(yy-1220-.19*r+.05*front,9);
        // The source cuff already has a large overhang. Inset the roll
        // so the sleeve follows the upper arm into the same armscye.
        const sx=1+.16*wrist+.038*upper-.218*rolled-.058*tuck+.026*elbow+.097*lower+ripple+.041*fold;
        const sz=1+.08*wrist-.011*upper-.241*rolled-.050*tuck+.045*elbow+.106*lower+ripple+.028*fold;
        const flare=2.2*upper+2.3*elbow+4*lower+4*wrist+6.5*smooth(yy,1070,1210);
        const cap=bell(yy-1309,27);
        const height=yy+(.40*r-.04*front)*bell(yy-1222,49)+.08*r*bell(yy-1160,23)
          -cap*(6.2+.35*r);
        pt.setXYZ(i,sgn*(cx+flare+r*sx)*.001,height*.001,(front*sz-19)*.001);
      }
      geom.setAttribute("uv",new T.BufferAttribute(marks,2));
      geom.computeVertexNormals();
      mesh.userData.paint=27;
    }
    if(/Stocking_[RL]$/.test(n))mesh.userData.paint=28;
    if(/Sleeve_hem|Cuff_/.test(n))mesh.userData.paint=29;
  }
}




