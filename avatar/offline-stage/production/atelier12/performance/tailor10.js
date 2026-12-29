import * as T from 'three';
import {makeShorts} from './shorts10.js';
import {curve,gauss as B,mix,s,signed,abs,sin,cos,PI,max,min,sign} from './sew10.js';
// A rolled edge, a shallow centre dimple and the fold under the knot.
// Keep the same hand contact and swing uniforms as the original track.
const bladeH=curve([
  [908, .53,94.3,1.10],[919,8.25,93.4,1.77],[932,16.7,91.3,2.25],[935,17.93,91.2,2.41],
  [941,18.08,90.9,2.57],[971,17.37,88.5,2.59],[1011,16.3,89.3,2.94],
  [1052,15.58,96.0,3.00],[1085,14.82,105.4,2.83],[1115,14.1,117.3,2.81],
  [1150,13.2,130.25,2.85],[1184,12.4,136.9,2.94],[1200,12.17,136.75,2.88],
  [1214,11.5,133.48,2.97],[1250,10.32,108.3,3.03],[1267,9.21,93.2,3.29],
  [1283,8.38,82.1,3.20],[1294,7.1,78.5,2.69],[1300,5.72,78.5,2.29]
]);
function remodel(o,fit,N=0){
 if(!o)return;
 const g=o.geometry;
 const p=g.attributes.position,uv=g.attributes.uv;
 for(let i=0;i<p.count;i++){
   const [x,y,z]=fit(p.getX(i)*1e3,p.getY(i)*1e3,p.getZ(i)*1e3,uv.getX(i),uv.getY(i));
   p.setXYZ(i,x*.001,y*.001,z*.001);
 }
 p.needsUpdate=true;g.computeVertexNormals();
 if(N>0){
   const a=new T.Vector3(),b=new T.Vector3(),no=g.attributes.normal;
   for(let i=0;i<p.count;i+=N+1){
     a.fromBufferAttribute(no,i).add(b.fromBufferAttribute(no,i+N)).normalize();
     for(let k of [i,i+N])no.setXYZ(k,a.x,a.y,a.z);
   }
 }
 g.computeBoundingBox();g.computeBoundingSphere();
}
const ramp=`
     p=vec2(pt.x,y);
     float cx=1.+2.7*sin((y-1000.)*.018)*(1.-smoothstep(1120.,1260.,y));
     float blade=abs(pt.x-cx);
     float top=smoothstep(1178.,1181.6,y+.071*blade*blade+.22*pt.x);
     vec3 wine=mix(vec3(.344,.071,.119),vec3(.446,.089,.139),smoothstep(924.,1172.,y));
     vec3 cloth=mix(wine,vec3(.606,.141,.165),top);
     col=cloth*(.86+.16*smoothstep(-.34,.56,l));
     float light=smoothstep(.57,.91,l);
     col*=1.-.17*(1.-smoothstep(-.19,.14,l));
     float tuck=ARC(.8,1286.,2.6,1238.,-.52,2.53);
     float shine=ARC(-5.1,1285.,-4.9,1189.,-1.36,1.56);
     col*=1.-.42*tuck-.17*ARC(4.3,1288.,8.1,1260.,-.32,1.9);
     col+=vec3(.107,.055,.044)*shine+vec3(.031,.017,.016)*light;
     col+=vec3(.041,.014,.010)*ARC(-8.2,1255.,-13.,1133.,-.97,1.47);
     col*=1.-.112*ARC(6.8,1287.,5.,1227.,1.4,1.7);
     col+=vec3(.067,.031,.032)*ARC(-10.4,1162.,-15.2,952.,-.48,1.54);
     col+=vec3(.035,.021,.025)*ARC(11.,1134.,15.,939.,1.01,.85);
     col*=1.-.087*ARC(-12.,966.,3.,923.,-.6,1.);
     if(y>1280.+.032*blade*blade+.17*pt.x)col*=.62;
     if(y<915.+1.35*blade-.078*pt.x)col*=.88;
     col*=1.-.11*stripe(y-913.-1.37*blade+.078*pt.x,.61);
`;
const knot=`
     p=vec2(pt.x,y);
     float under=1.-smoothstep(-.02,.38,l);
     float fold=1.-smoothstep(-.8,.94,y-1293.+.44*pt.x+.027*pt.x*pt.x);
     col=mix(vec3(.674,.154,.176),vec3(.398,.071,.104),max(under,.57*fold));
     col+=vec3(.121,.065,.061)*ARC(-8.8,1295.,6.3,1302.,.81,2.31);
     col*=1.-.19*ARC(-2.7,1284.,.87,1294.,-.4,1.52);
     col*=1.-.23*ARC(5.,1286.,11.,1303.,-.65,1.7);
     if(y<1284.+.10*pt.x+.017*x*x||y>1306.-.026*x*x)col*=.61;
`;
function restitch(obj,key,next,frag){
 const material=obj.material;
 const a='}else if(kind=='+key+'){',b='}else if(kind=='+next+'){';
 const src=material.fragmentShader,k=src.indexOf(a),h=src.indexOf(b,k+1);
 if(k<0||h<0)throw Error('Missing textile pass '+key);
 material.fragmentShader=src.substring(0,k+a.length)+frag+src.slice(h);
 material.needsUpdate=true;
}
export function fitTailor(model,wear){
 if(wear==='lab')return;
 makeShorts(model);
 const {root}=model;
 const find=n=>root.getObjectByName(n);
 let blade=find('Silk blade'),knotObj=find('Knot');
 remodel(blade,(x,y,z,u,v)=>{
    const [_,radius,centre,thick]=bladeH(y),a=signed(sin(u*2*PI),.71),f=signed(cos(u*2*PI),.61);
    const t=1-s(1114,1258,y),lower=1-s(929,984,y);
    const dx=1+2.7*sin((y-1000)*.018)*t+.72*lower;
    const X=radius*a+dx;
    const Y=y+.068*a*radius*lower;
    const welt=-1.3*a*a+1.21*a*t;
    const dimple=(-2.4*B(a-.082,.216)+1.14*B(a+.39,.22)+.87*B(a-.54,.23))*B(y-1274,30);
    const free=wear==='classic'||wear==='shirt';
    const depth=centre+thick*f+welt+dimple+3.25*B(y-1264,17.5)-2.38*B(y-965,90)-4.5*s(944,908,y);
    return [X,Y,free?depth:mix(z,depth,s(1135,1197,y))];
 },32);
 restitch(blade,25,26,ramp);
 blade.userData.cat='Tie';
 remodel(knotObj,(x,y,z,u,v)=>{
    const a=sin(2*PI*u),f=cos(2*PI*u);
    const h=s(1282,1305,y);
    return [1+(x-1)*(1.053-.04*h),y+(.093-.067*h)*(x-1)+1.15*(1-a*a)*h-.65,
      z+1.22*max(0,f)*B(y-1298-3.6*a,4.45)-.42*a+1.44*B(y-1294,12)];
 },38);
 restitch(knotObj,33,34,knot);
 knotObj.userData.cat='Tie';
 for(const side of [-1,1]){
   const loop=find('Tie loop '+side);
   remodel(loop,(x,y,z,u,v)=>{
     const h=s(1299,1339,y);
     return [x+.42*(1-h)*side,y+side*.55*(1-h),z+1.1*4*u*(1-u)+.8*B(y-1314,19)];
   });
   loop.userData.cat='Tie';
   for(const part of ['Collar fold ','Collar facing ']){
     const o=find(part+side);
     remodel(o,(x,y,z,u,v)=>{
       const lip=s(1338,1296,y),a=B(y-1326,16);
       const ease=4*u*(1-u)*a;
       return [x+side*(1.45*ease-.9*lip+.53*side*a),y-1.6*lip+.77*side*lip-.91*ease,z+1.28*ease+1.61*lip-.81*B(y-1361,14)*u];
     });
     o.userData.cat='Collar';
   }
 }
 // Underturn returns into the Oxford at the rear, with a thin navy welt
 // continuing from the facing only to the front of each shoulder.
 const stand=find('Turned collar stand');
 remodel(stand,(x,y,z,u,v)=>{
   const side=s(0,33,z),flange=s(1350,1323,y)*(1-.73*side);
   return [x*(1-.191*flange),y+3.1*flange,z+15.8*flange*s(18,-26,z)-3.8*flange];
 });
 restitch(stand,36,37,`
    float v=tailor.y;
    col=mix(soft,oxford,.32+.49*smoothstep(-.21,.43,l));
    float lip=smoothstep(35.,51.,z);
    float base=mix(.291,.248,lip);
    col=mix(col,soft,.36*(1.-smoothstep(.10,.39,v)));
    col=mix(col,vec3(.298,.301,.414),lip*(1.-smoothstep(base-.02,base+.02,v)));
    col=mix(col,ink,.82*stripe((v-base)*47.,.54)*lip);
    if(v>.959)col=ink;
 `);
 for(const n of ['Turned collar stand','Classic neckband','Collar brass stud'])find(n).userData.cat='Collar';
}
