// Two sewn half-patterns. Their inner leg edges meet below the fly.
// Topstitched facings are drawn in their own continuously skinned coordinates.
import {binder,start,end,curve,gauss as B,mix,s,sat,signed,abs,sin,cos,PI,max,min,sign,pow,sqrt,torsoWeights,trouserWeights} from './sew10.js';
const fabric=start+`
 float side=sign(p.x);
 vec2 q=vec2(a,y);
 vec3 black=vec3(.064,.053,.079);
 if(kind==111||kind==112||kind==118){
   // Indigo cotton. Put the shade behind the pocket opening and lower welt.
   float light=smoothstep(-.19,-.071,d);
   c=mix(vec3(.105,.086,.115),dye,light);
   float cut=(1.-smoothstep(.13,.26,abs(d-.55)))*smoothstep(-.05,.39,d);
   c+=vec3(.031,.024,.026)*cut;
   c+=vec3(.014,.012,.017)*smoothstep(.45,.84,d);
   if(kind==111){
     if(z>8.){
       float key=smoothstep(8.,39.,z);
       float low=stroke(q,vec2(7.,814.+6.*side),vec2(64.,827.+13.*side),-2.35,1.6);
       float pocket=stroke(q,vec2(71.,871.),vec2(117.,841.),-7.5,2.45);
       float crease=stroke(q,vec2(84.,866.),vec2(95.,840.),3.4,1.6);
       float diag=stroke(q,vec2(33.,826.+side*4.),vec2(97.,834.+side*5.),3.1,2.4);
       c=mix(c,black,key*(.27*low+.38*pocket+.25*crease+.25*diag));
       c+=key*.026*stroke(q,vec2(71.,869.),vec2(117.,839.),-7.5,1.15);
       float zip=ink(p.x-1.6-.025*(y-845.),.63)*smoothstep(822.,839.,y);
       float tail=stroke(p.xy,vec2(2.,819.),vec2(14.,858.),-2.1,.69);
       c=mix(c,black,key*clamp(zip+.42*tail,0.,1.));
     }else{
       c=mix(c,black,ink(a,.58)*.6*smoothstep(827.,854.,y));
       c+=.022*stroke(q,vec2(27.,850.),vec2(91.,858.),-1.4,1.1);
     }
     c=mix(c,black,.58*ink((u-.5)*390.,.59));
     c+=.023*ink((u-.5)*390.-2.35,.44);
     c*=.88+.12*(1.-smoothstep(864.,869.,y));
   }else if(kind==112){
     float st=ink(v-1.95,.42);
     c*=.83+.17*smoothstep(-.5,.35,d);
     c+=vec3(.034,.03,.039)*st;
     c=mix(c,black,.76*ink(v-17.6,.76)+.94*ink(v,.6));
     c*=.93+.07*smoothstep(.3,2.4,abs(v-17.));
     c=mix(c,black,.68*ink((u-.5)*393.,.58));
   }else c*=.75;
 }else if(kind==113){
    // Ivory leather, a rolled edge and one fine row of stitches.
    c=mix(vec3(.672,.619,.649),dye,smoothstep(-.34,.075,d));
    c+=.042*smoothstep(.65,.86,d);
    c=mix(c,vec3(.498,.449,.471),.38*ink(abs(v)-12.1,.47));
    c+=.043*ink(abs(v)-11.25,.47);
    c=mix(c,edge,.82*ink(abs(v)-14.38,.54));
    c*=1.-.17*ink(abs(a-58.),5.8)*step(22.,z);
    c*=1.-.19*(1.-smoothstep(23.,26.,a))*step(32.,z);
    if(z>52.&&p.x>27.&&p.x<53.){
      float r=length(vec2(mod(p.x-27.,8.)-4.,v));
      c=mix(c,vec3(.44,.371,.364),.89*(1.-smoothstep(.59,1.31,r)));
    }
 }else if(kind==114){
   c=mix(black,dye,smoothstep(-.21,.24,d));
   c+=.043*ink(abs(u)-2.54,.47);
   c*=.74+.26*smoothstep(-.08,.54,d);
 }else if(kind==115){
   float gleam=1.-smoothstep(.6,6.3,abs(p.x+7.4+.73*(y-887.)));
   float rim=1.-smoothstep(.26,.83,u);
   vec3 metal=mix(vec3(.66,.489,.293),vec3(.934,.799,.545),smoothstep(-.3,.72,d+.21));
   vec3 plateTint=mix(vec3(.781,.639,.393),vec3(.921,.792,.553),smoothstep(871.,902.,y+.24*p.x));
   c=mix(plateTint,metal,rim);
   c*=1.-.31*ink(u-.56,.081);
   c+=vec3(.114,.104,.099)*gleam;
   c+=vec3(.08,.08,.11)*(1.-smoothstep(.1,2.4,abs(p.x+1.2+.73*(y-887.))));
   c+=.078*ink(u-.815,.07);
   c=mix(vec3(.205,.139,.137),c,smoothstep(.06,.22,u));
   edge=vec3(.175,.126,.126);
 }else if(kind==116){
   c=mix(black,dye,smoothstep(-.23,.05,d));
   c+=.027*ink(v-.9,.38);
   c*=1.-.48*ink(v-3.25,.64);
 }else if(kind==117){
   c=mix(vec3(.37,.24,.14),dye,smoothstep(-.39,.05,d));
   c+=.103*smoothstep(.72,.90,d);
 }
`+end;
const main=curve([
 [795,126.7,-73,82],[814,128,-81,89],[837,127,-84,94],[856,123.6,-81,95],[872,116.2,-75,92],
 [887,110.7,-69,87],[901,106.6,-65,84],[905,103,-63,83]
]);
const leg=curve([
 [770,56.5,-53.2,74.3],[778,57.2,-54.6,76.8],[800,59.5,-58.5,78.8],[820,61,-66.5,82.8],
 [840,62,-69.5,86]
]);
function seat(u,h,side,ease=0){
 const theta=u*PI;
 const [_,wr,b,f]=main(h);
 const [__,r,bk,fr]=leg(h);
 const across=sin(theta),forward=cos(theta),ax=sin(theta*2-PI/2),az=cos(theta*2-PI/2);
 const cx=(side<0?63:59)-.022*(h-775);
 const vx=abs(ax);
 const rise=s(793,835,h);
 // Accelerate the fork at the front and rear to leave room for the leg.
 const sideCut=s(.07,.48,across);
 const alpha=mix(s(791,825,h),rise,sideCut);
 const taper=1-s(778,802,h);
 const inseam=s(-.76,-.99,ax);
 const yy=h+taper*(2.5*ax+1.8*az+side*.65)+(1-rise)*2.9*inseam;
 const rawx=mix(cx+(r+ease)*ax,(.5+.5*ax)*(cx+r+ease),s(784,808,h)*inseam);
 const x=side*mix(rawx,signed(across,.915)*(wr+ease),rise);
 const shift=s(805,846,h)*(1-s(854,893,h));
 let z=mix(mix(bk-ease,fr+ease,.5+.5*signed(az,.93)),mix(b-ease,f+ease,.5+.5*signed(forward,.82)),alpha);
 z+=(1-alpha)*(1-abs(ax))*az*1.1;
 
 // The volume is carried by the two upper legs before the gusset
 // meets the centre seam. Match the tangent at the change of section.
 const X=abs(x);
 const crown=B(h-813,19.6)*s(793,810,h)*(1-s(820,842,h));
 const sideFull=B(X-47,39)*crown;
 z+=sideFull*(8.5*s(36,76,z)-9.1*s(-24,-59,z));
 const round=(d)=>.5*(d+sqrt(d*d+4.84));
 const front=78.5+16*s(792,848,h)+ease;
 const rear=59.8+24.4*s(790,844,h)+ease;
 const joinZone=s(793,812,h)*(1-s(825,848,h));
 z+=joinZone*(round(-z-rear+.00059*X*X)-round(z-front+.00021*X*X));

 const fore=s(25,76,z);
 const swale=yy-833-.18*(X-63)-side*5;
 const dart=B(swale,4.6)-.66*B(swale+6.,5.2);
 z+=shift*fore*(1.78*dart*B(X-68,43)-.85*B(X-12,6)+.7*B(X-4,6));
 z-=shift*s(-12,-68,z)*(1.8*B(X-55,32)-2.1*B(X,12));
 // A fitted facing continues smoothly under the belt. Use the same
 // rise and pelvic/spinal mix as the leather at the overlap.
 const Y=yy+rise*(.026*x+.00027*x*x)-shift*1.3*B(X-55,12);
 const v=Y-887.6-.00032*x*x-.015*x,tuck=s(-38,-15.4,v);
 if(tuck>0){
    const pad=ease-3.95;
    const mid=11+.012*v;
    const rw=114.4-.201*v+pad,rz=85.4-.223*v+pad;
    const r=Math.hypot(x/rw,(z-mid)/rz);
    const shrink=1-tuck*max(0,1-1/max(1,r));
    return [x*shrink,Y,mid+(z-mid)*shrink];
 }
 return [x,Y,z];
}
function oval(t,w,b,f){
  return [w*sin(t),mix(b,f,.5+.5*cos(t))];
}
function waist(t,v,extra=0){
 const w=114.4-v*.201+extra,b=-74.4+v*.235-extra,f=96.4-.211*v+extra;
 const [x,z]=oval(t,w,b,f);
 return [x,887.6+v+.00032*x*x+.015*x,z];
}
export function makeShorts(model){
 const {root}=model;
 for(const n of ['Waistband','Tailored shorts','Turn-up R','Turn-up L']){
   const o=root.getObjectByName(n);if(o)o.removeFromParent();
 }
 const draw=binder(model,fabric);
 for(const [side,tag] of [[-1,'R'],[1,'L']]){
   const opt={flip:side<0,weights:(x,y,z)=>y>861?torsoWeights(x,y):trouserWeights(x,y,z),cat:'Shorts'};
   draw('Shorts • '+tag,111,'#24212A',88,56,(u,v)=>seat(u,mix(777,900,v),side),{...opt,w:.68});
   // A five-point return under the rolled cuffs gives a shaped lower rim.
   const cuff=curve([[0,2,-2.1],[1,.46,-1.06],[2,0,.7],[3,.39,1.75],[4,1.6,2.35],[5,5.2,2.42],[6,11,2.22],[7,15.4,2.28],[8,17.9,2.27],[9,18.5,1.74],[10,18.1,.4],[11,16,-1.3]]);
   draw('Turn-up '+tag,112,'#322C35',88,28,(u,v)=>{
     let [_,lift,inflate]=cuff(11*v);
     let pt=seat(u,775+lift,side,inflate);
     pt[1]+=1.78*sin(PI*2*u+side*.28)+.9*cos(2*PI*u);
     return [...pt,u,lift];
   },{...opt,w:.78});
   // Inset welt follows the curved surface. A narrow seam bridges the upper edge.
   let patch=(u,v)=>{
     const h=870.7-31.6*u-8.6*4*u*(1-u)+v*3.8;
     const a=.163+.204*u+.019*sin(PI*u);
     const p=seat(a,h,side,1.2*sin(PI*v)+.64);
     return [...p,u,v*3.8];
   };
   draw('Diagonal pocket '+tag,116,'#302B34',34,6,patch,{...opt,w:0});
   const [X,Y,Z]=patch(.096,.56);
   draw('Pocket rivet '+tag,117,'#C6A375',20,12,(u,v)=>{
      const phi=(v-.5)*PI;
      return [X+2.1*sin(2*PI*u)*cos(phi),Y+2.1*sin(phi),Z+1.57*cos(2*PI*u)*cos(phi)];
   },{weights:trouserWeights,cat:'Shorts',closed:true,w:.44});
 }
 // Waist foundation under the belt hides the lower termination of the blouse.
 draw('Lined waist',118,'#28232d',92,10,(u,v)=>{
    const [x,y,z]=waist(2*PI*u,mix(-18,15.8,v),-1.9);
    return [x,y,z];
 },{closed:true,w:.72,cat:'Shorts'});
 const leather=curve([[0,-11,-5.7],[1,-14,-3.3],[2,-14.55,-1],[3,-13.6,.22],[4,-11,.37],[5,0,.45],[6,10.5,.41],[7,13.8,.13],[8,14.55,-.93],[9,14.1,-3.8],[10,12,-6.7],[11,-11,-5.7]]);
 draw('Waistband',113,'#E9E1DB',108,30,(u,v)=>{
   const [_,yy,push]=leather(11*v);
   return [...waist(2*PI*u,yy,push),u,yy];
 },{closed:true,loop:true,w:.78,cat:'Belt'});
 for(let [i,a] of [.516,-.516,1.58,-1.58,2.71,-2.71].entries()){
    draw('Keeper '+(i+1),114,'#332B34',28,24,(u,v)=>{
      const t=2*PI*u;
      const dx=4.7*signed(sin(t),.45),thick=1.35*signed(cos(t),.52);
      const h=mix(-18.3,17.1,v);
      const push=mix(-2.9,2.53,s(17.5,13.8,abs(h)))+thick;
      return [...waist(a+dx/105+.007*(v-.5),h,push),dx,v];
    },{closed:true,w:.55,cat:'Belt'});
 }
 const plate=curve([[0,.13,93.1],[1,21.35,93.7],[2,22.4,94.9],[3,22.7,98.7],[4,22.55,100.8],
   [5,21.8,101.7],[6,20.65,102.5],[7,19.82,102.55],[8,19.5,101.96],[9,18.4,102.2],[10,13.7,102.6],[11,.05,102.8]]);
 draw('Gilt buckle',115,'#E2C484',72,44,(u,v)=>{
   const t=PI*2*u;
   const [_,r,d]=plate(11*v);
   const x=r*signed(sin(t),.26),h=r*.651*signed(cos(t),.335);
   const f=min(1,max(0,(v*11-2.65)/9.4));
   return [x,887.3+h+.015*x,d-h*.196-.00135*x*x,f,v];
 },{closed:true,flip:true,w:.63,cat:'Belt'});
}
