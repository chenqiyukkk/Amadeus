// Atelier 11 • Sculpt and footwear. Millimetres in pattern space, graded by proportions11.
// The hip/ankle anchors, +125 mm toe and −48 mm heel match turn.cjs exactly.
// The leg continues into a sculpted foot, independently of hosiery or footwear.
import * as T from 'three';
const { PI, sin, cos, abs, max, min, exp }=Math;
const mix=(a,b,t)=>a+(b-a)*t;
const smooth=(a,b,x)=>T.MathUtils.smoothstep(x,a,b);
const bump=(d,w)=>exp(-((d/w)**2));

// Nonuniform cubic Hermite profiles. Zero tangent at a local extremum prevents
// overshoot across the narrow malleoli, the knee fold and the ground contact.
function profile(rows){
  const slopes=rows.map((r,i)=>r.map((x,k)=>{
    const before=rows[i-1],after=rows[i+1];
    if(!before)return (after[k]-x)/(after[0]-r[0]);
    if(!after)return (x-before[k])/(r[0]-before[0]);
    const left=(x-before[k])/(r[0]-before[0]),right=(after[k]-x)/(after[0]-r[0]);
    return left*right<=0?0:2*left*right/(left+right);
  }));
  return function sample(y){
    let i=0;
    while(i+2<rows.length&&rows[i+1][0]<y)i++;
    const a=rows[i],b=rows[i+1],d=b[0]-a[0],t=T.MathUtils.clamp((y-a[0])/d,0,1),s=1-t;
    return a.map((v,k)=>mix(v,b[k],t*t*(3-2*t))+t*s*d*(s*slopes[i][k]-t*slopes[i+1][k]));
  };
}
function stations(rows,segments=3){
  const list=[];
  for(let i=0;i<rows.length-1;i++){
    const n=typeof segments==='number'?segments:segments(rows[i][0],rows[i+1][0]);
    for(let j=0;j<n;j++)list.push(mix(rows[i][0],rows[i+1][0],j/n));
  }
  list.push(rows[rows.length-1][0]);
  return list;
}

// Height, lateral shift away from the centreline, half breadth, posterior &
// anterior offsets. The final four rows use the same block as the hip piece.
// Offsets below the ankle include metatarsals, heel cushion and sloped instep.
const legRows=[
 [14.5,0,20,-27,100],[15.8,0,25,-32,111],[19,0,27.2,-35,115],
 [23,0,28.2,-36,116],[28,0,28.4,-36.3,114],[33,0,27.8,-36,109],
 [38,0,26.1,-35,98],[44,0,24.8,-34,76],[54,0,22.6,-31,46],
 [65,.2,21.3,-27,35],[75,.5,21,-24.8,29],[86,.9,20.2,-23,25.6],
 [101,.91,19.2,-21.7,23.5],[122,1.04,19.5,-22.3,22.9],
 [153,1.1,19.15,-23.5,22.2],[178,1.4,19.0,-23.8,22.35],
 [198,1.15,19.2,-25.6,22.9],[225,1.84,21.2,-29.4,23.5],
 [255,3.76,24.05,-34.1,24.35],[282,5.32,27.05,-39.0,25.3],
 [310,6.95,30.25,-43.55,26.5],[337,7.65,32.8,-46.75,27.7],
 [357,7.4,33.32,-46.3,28.55],[379,6.1,33.06,-43.0,29.25],
 [397,3.4,32.1,-39.05,30.05],[417,-.5,30.45,-35.1,31.8],
 [434,-2.85,29.15,-32.7,33.4],[449,-4.25,29,-32.1,34.85],
 [461,-4.8,28.98,-32.45,35.7],[475,-5.0,29.0,-33.3,36.15],
 [493,-5.1,29.15,-35.3,36.8],[513,-5.1,29.85,-37.7,38.45],
 [541,-4.95,32.25,-40.7,41.4],[570,-4.65,35.6,-44.05,45.55],
 [605,-4.1,38.98,-47.8,49.85],[650,-3.1,44.2,-51.65,53.5],
 [710,-2.7,50.9,-55.9,56.6],[748,-3.5,53,-58.1,58.3],
 [775,-4,54,-59,59],[800,-5,55,-60,60],[815,-5.1,54,-59.5,59.4],
 [827,-5.3,51,-57,56]
];
const legAt=profile(legRows);
const legSamples=stations(legRows,(a,b)=>max(2,Math.ceil((b-a)/(a<100?5:a<500?8:11))));

// Shoemaker's last. The sole, heel and welt are independent, rigid pieces.
// Clearance over the arch is built into the underside rather than painted on.
const upperRows=[
 [9.3,32,-44,122.4],[12.5,33.1,-45,124.9],[18,33.8,-45.7,125.4],
 [24,33.75,-45.4,123.8],[31,32.9,-44.8,118.9],[37,31.6,-44,110.3],
 [45,30.1,-43,94],[53,28.95,-41,75],[61,27.7,-39.5,59],
 [69,26.85,-37.9,49.4],[77,26.1,-35.6,43.6],[87,25.85,-33.1,39.2],
 [99,25.55,-32.9,35.8],[110,25.8,-32.25,34.15],[125,26.2,-32.25,32.8],
 [143,26.5,-32.0,31.9],[156,26.9,-32.1,32.15],[158,25.5,-31.0,31.8],
 [159,22.6,-28.6,28.7]
];
const upperAt=profile(upperRows);
const toeBand=[
 [0,31.65,-47,125],[1.5,33.15,-47.7,127.35],[3.7,34.2,-48,128.2],
 [6.65,34.5,-47.9,128.3],[9.5,34.2,-47.5,127.6],[11.35,33.6,-46.9,126.2]
];
const heelRows=[
 [0,16.6,-48,-14.6],[1.45,16.97,-48.3,-14.1],[3.3,17,-48.25,-13.92],
 [4,16.5,-47.9,-14.1],[13,16.95,-47.35,-13.75],[24,17.85,-46.85,-12.3],
 [32,19.2,-46.6,-9.6],[37,21.15,-46.2,-6.3],[42.6,22.1,-44.9,-.72]
];
// A sloping footbed through the instep, independent of sole locks.
function bootPitch(y,z){
 return 24*(1-smooth(0,73,z))*(1-smooth(40,132,y));
}
// The rear of the foot sits on the sloped footbed, not inside the block heel.
// Used by the connected body as well as the fitted hose. The unshod foot is
// retained by fitJoin as a separately editable shape.
export function instepLift(y,z){
 const seat=12.18*(1-smooth(-3,55,z))*(1-smooth(25,78,y));
 return bootPitch(y,z)+seat;
}
const weltRows=[
 [8.28,34.2,-47.3,127.45],[9.45,34.95,-47.95,128.2],[10.6,34.92,-48.1,128.08],
 [11.85,34.3,-47.3,127.31],[12.65,33.48,-46.25,125.7]
];
const upperSamples=stations(upperRows,3);

const palette={
 Stocking:'#44373e', Anatomy:'#667589', Outsole:'#211c24', Heel:'#29212a',
 Welt:'#493738', Upper:'#413236', Fold:'#49383a', Tape:'#211a23', Tooth:'#b6a18a', Pull:'#cbb597'
};

export function fitLower(model,wear='classic'){
 const {root,base,legs}=model;
 const update=[];
 root.traverse(o=>{
   if(o.isMesh&&(/^Body_Stocking_[LR]$/.test(o.name)||/^Boot_/.test(o.name)))o.visible=false;
 });
 for(const [side,ankle] of Object.entries(legs.feet)){
   const sign=side==='R'?-1:1;
   const x0=sign<0?-67:63,z0=sign<0?-13:7;
   const knee=ankle.parent,hip=knee.parent;
   const patella=new T.Bone();
   patella.name='Patella_'+side;
   patella.position.copy(knee.position);
   hip.add(patella);
   root.updateMatrixWorld(true);
   const rig=new T.Skeleton([base,hip,patella,knee,ankle]);
   const neutral=new T.Quaternion();
   // Driver shared by the skin, hose and boot. The far limb only darkens
   // when another limb actually crosses its projected centreline.
   const cue={value:new T.Vector4()};
   const opposite=legs.feet[sign<0?'L':'R'];
   const crossed=(a,b,shoe=false)=>{
     const A=a.matrixWorld.elements,B=b.matrixWorld.elements;
     const shift=shoe?38.5:0;
     const depth=(B[14]-A[14])*1000+shift*(B[10]-A[10]);
     const gap=abs((B[12]-A[12])*1000+shift*(B[8]-A[8]));
     const width=shoe?104+45*(abs(A[8])+abs(B[8])):127;
     return smooth(10,91,depth)*(1-smooth(32,width,gap));
   };
   update.push(()=>{
     patella.position.copy(knee.position);
     const bend=smooth(.018,.352,abs(knee.quaternion.x));
     // A patella glides caudally as the tendon turns around the condyles.
     // Preserve a long tangency in front and a soft fold at the knee pit.
     patella.quaternion.slerpQuaternions(neutral,knee.quaternion,.50-.027*bend);
     patella.position.y-=.0022*bend;
     patella.position.z+=.00078*bend;
     patella.scale.set(1+.003*bend,1,1+.002*bend);
     cue.value.set(bend,crossed(knee,opposite.parent),crossed(hip,opposite.parent.parent),crossed(ankle,opposite,true));
     patella.updateMatrixWorld(true);
   });
   function field(y,front,rigid){
     if(rigid)return [4,0,0,0,1,0,0,0];
     if(y>=600){
       const pelvis=smooth(742,848,y);
       return [0,1,0,0,pelvis,1-pelvis,0,0];
     }
     if(y<300){
       const calf=smooth(70,150,y);
       return [3,4,0,0,calf,1-calf,0,0];
     }
     // The kneecap remains broad over the bend. Spread the transition over
     // an extra two centimetres on the extensor side and pinch behind it.
     const flex=smooth(-.9,.52,front);
     const fraction=smooth(397-24*flex,521+25*flex,y);
     const centre=4*fraction*(1-fraction)*(.52+.14*flex);
     const thigh=fraction*(1-centre);
     return [1,2,3,0,thigh,centre,(1-fraction)*(1-centre),0];
   }
   // Parametric sheets have independent physical coordinates and dye marks.
   // 'closed' wraps the rings. 'caps' closes the ends of a solid part.
   function part(label,type,rows,n,point,{closed=true,caps=true,ink=0,rigid=false,anatomy=false}={}){
     const positions=[],marks=[],idx=[],weights=[],joints=[];
     const count=n+(closed?0:1);
     const write=(x,y,z,a,b,c)=>{
       positions.push((x0+x)*.001,y*.001,(z0+z)*.001);
       marks.push(a,b);
       const w=field(y,c,rigid);
       joints.push(w[0],w[1],w[2],w[3]);weights.push(w[4],w[5],w[6],w[7]);
     };
     for(let i=0;i<rows.length;i++)for(let j=0;j<count;j++){
       const q=j/n,t=2*PI*q;
       const [x,y,z,u=sin(t),v=cos(t),f=cos(t)]=point(rows[i],sin(t),cos(t),q);
       write(x,y,z,u,v,f);
       if(i&&j<n){
         const a=i*count+j,b=i*count+(j+1)%count;
         idx.push(a-count,b-count,a,a,b-count,b);
       }
     }
     if(closed&&caps){
       // The toe and waist take cross strips, round sections take a fan.
       for(const top of [false,true]){
         const start=top?(rows.length-1)*count:0,center=positions.length/3;
         if(type==='Outsole'||type==='Welt'){
           // Follow the actual instep across the bottom instead of bridging
           // the arch between toe and heel with planar triangles.
           const tri=(a,b,c)=>{if(top)idx.push(a,b,c);else idx.push(c,b,a);};
           for(let i=0;i<n/2;i++){
             const l=start+(n-i)%n,r=start+i,ln=start+n-i-1,rn=r+1;
             if(i)tri(l,r,ln);
             if(i+1<n/2)tri(ln,r,rn);
           }
           continue;
         }
         let x=0,y=0,z=0;
         for(let j=0;j<n;j++){
           const k=(start+j)*3;
           x+=positions[k];y+=positions[k+1];z+=positions[k+2];
         }
         // Keep the cap centre over the metatarsal arch. Averaging both
         // ends of the pitched last would cut through the heel wedge.
         const arch=(!top&&type==='Stocking')?4.65:0;
         write(1000*x/n-x0,1000*y/n+arch,1000*z/n-z0,0,0,0);
         for(let j=0;j<n;j++){
           const a=start+j,b=start+(j+1)%n;
           if(top)idx.push(center,a,b);else idx.push(center,b,a);
         }
       }
     }
     const geo=new T.BufferGeometry();
     geo.setAttribute('position',new T.Float32BufferAttribute(positions,3));
     geo.setAttribute('uv',new T.Float32BufferAttribute(marks,2));
     geo.setAttribute('skinIndex',new T.Uint16BufferAttribute(joints,4));
     geo.setAttribute('skinWeight',new T.Float32BufferAttribute(weights,4));
     geo.setIndex(idx);geo.computeVertexNormals();
     const mesh=(stroke)=>{
       const m=new T.SkinnedMesh(geo,paint(type,stroke,sign,x0,z0,wear,cue));
       m.name=label+'_'+side+(stroke?'_Ink':'');
       m.userData.swatch=stroke?'#1e171d':palette[type];
       if(anatomy)m.userData.anatomy=true;
       m.frustumCulled=false;
       m.bind(rig,new T.Matrix4());
       return m;
     };
     const main=mesh(0);
     if(ink)main.add(mesh(ink*.001));
     main.visible=!anatomy;
     root.add(main);
     return main;
   }
   for(const anatomy of [true,false]){
     const offset=anatomy?-1.35:0;
     part(anatomy?'Anatomy_LegAndFoot':'Hosiery',anatomy?'Anatomy':'Stocking',legSamples,48,(h,s,c)=>{
       const [y,shift,w,b,f]=legAt(h),out=sign*s;
       const sole=1-smooth(30,67,y);
       const legAxis=mix(mix(z0,sign<0?1:15,smooth(84,487,y)),11,smooth(450,775,y));
       let z=legAxis-z0+.5*(f+b)+(.5*(f-b)+offset)*c;
       let x=sign*shift+(w+offset)*s;
       // Oblique lateral ankle and a higher, fuller inner ankle. The two
       // heads of the calf taper at different heights behind the shin.
       x+=s*(.85*bump(y-(out<0?87:74),11)+1.07*bump(y-502,24)*max(0,-out));
       // The lateral bulge sits just higher, while the medial lobe travels
       // down the Achilles and disappears gradually against the tibial edge.
       x+=s*bump(y-(348+20*out),51)*(1.06-1.1*c);
       x-=s*bump(y-273,74)*(.22+.34*out);
       x+=s*(.6*bump(y-646,69)*max(0,out)-.63*bump(y-566,59)*max(0,-out));
       x+=s*.52*bump(y-445-5*out,14)*abs(out);
       // Ease the inside of both thighs under the shorts’ turned seam.
       // Start above the 748 mm ring shared with the pelvic saddle.
       x+=sign*.61*smooth(748,765,y)*bump(y-778,19)*max(0,-out)**4;
       z-=1.9*bump(y-(347+19*out),43)*max(0,-c)*(.89-.18*out);
       z+=max(0,c)**4*(1.23*bump(y-460+4*out,17)-.28*bump(y-436,11));
       z+=.85*bump(y-459-4*out,13)*max(0,-c)**3*(.83-.28*out);
       z+=max(0,c)**5*.69*bump(y-384,50);
       // The inner longitudinal arch is narrower than the ball of the foot.
       x*=1+sole*(.35*c*c+.17*c-(.17-.065*out)*bump(z-23,35));
       x-=sign*3*sole*bump(z-102,31);
       const arched=y+sole*(6.7*bump(z+21,36)+(2.9-3*out)*bump(z-23,25))+
         .7*sole*abs(s)**3+(anatomy?1.2*sole:0);
       return [x,arched+(anatomy?0:instepLift(arched,z)),z,out,c,c];
     },{anatomy,ink:anatomy?0:.94});
   }
   const last=(w,b,f,s,c,mode=1)=>{
     const z=.5*(f+b+(f-b)*c),out=s*sign;
     const instep=bump(z-21,33)*(.115-.049*out);
     const x=w*s*(1+mode*(.375*c*c+.088*c-instep))-
       3.1*sign*mode*bump(z-101,35)*(1-c*c);
     return [x,z];
   };
   for(const [type,arr] of [['Heel',heelRows],['Outsole',toeBand],['Welt',weltRows]]){
     const sample=profile(arr);
     part('Boot10_'+type,type,stations(arr,2),52,(h,s,c)=>{
       const [y,w,b,f]=sample(h);
       if(type==='Heel')return [s*w*(1+.31*c*c),y,(f+b+(f-b)*c)*.5,s*sign,c];
       const [x,z]=last(w,b,f,s,c);
       // Taper the waist of the sole under the laced quarter. A straight
       // planform here would peek past the vamp in a near-frontal view.
       const heelTaper=1-.105*(1-smooth(-17,30,z));
       return [x*heelTaper,y+(1-smooth(-3,54,z))*(15-y*.33)+bootPitch(0,z),z,s*sign,c];
     },{rigid:true,ink:type==='Welt'?.32:.78});
   }
   const shapeUpper=(h,s,c)=>{
     const [y,w,b,f]=upperAt(h),foot=1-smooth(33,73,y);
     let [x,z]=last(w,b,f,s,c,foot);
     const out=sign*s;
     const drag=y-64-14*out;
     const pinch=(.91*bump(drag,7)-.82*bump(drag-7,5.3)+.91*bump(y-80+9*out,6))*(.32+.68*c*c);
     x+=pinch*s;
     z+=pinch*c;
     const mark=smooth(125,155,y);
     const quarter=8*(1-smooth(-3,54,z))*(1-smooth(12,49,y));
     x*=1-.069*(1-smooth(-17,30,z))*(1-smooth(17,54,y));
     return [x,y+quarter+bootPitch(y+quarter,z)+mark*(2*out-9*max(0,c)**3),z,out,c];
   };
   // Leave the opening hollow. Lips are turned back into the shaft to avoid
   // capping a cylinder through the ankle when the foot moves.
   const topSamples=[...upperSamples,160,161.5,163.5,166.5];
   part('Boot10_Vamp','Upper',topSamples,56,(h,s,c)=>{
     if(h<=159)return shapeUpper(h,s,c);
     const [x,y,z,out]=shapeUpper(159,s,c);
     const t=(h-159)/7.5;
     return [x*(.983+.03*t),y-(h-159),z*(.98+.04*t),out,c,c];
   },{ink:.77,caps:false});

   // A real open cuff. The outer leaf hangs lower and folds away from the
   // zip. Each interior return has a rolled lip and the same ankle weights.
   const foldAt=(u,q,lining=0)=>{
     const slit=.117+.241*u**3+1.02*(1-u)**2.59;
     const t=mix(slit,2*PI-slit,q);
     const c=cos(t),s=sin(t),out=sign*s,front=max(0,c);
     // Bias-cut leather. Read the long straight lower edge in profile
     // and the shallow crescent only at the heel.
     const hem=95.4-14.6*c-1.35*out+.9*sin(3*t)*sign;
     const lip=175.8+1.34*out+1.8*max(0,-c)-23.35*front**4;
     const y=mix(hem,lip,u);
     const flare=2.35*(.94+.06*out)*(1-u)**1.95;
     const roll=1.5*bump(u,.037)+1.1*bump(u-1,.028);
     const corner=.78*bump(Math.min(q,1-q),.022)*bump(u-.4,.25);
     const depth=.93*sin(2*t*sign-.32+1.26*u)*sin(PI*u);
     const w=43.65-12.4*u+flare+.18*out-lining-roll;
     const d=46.65-10.55*u+1.15*front-lining-.75*roll+corner;
     return [(w+depth)*s,y,(d+depth)*c-2.4*(1-u),Math.min(q,1-q)*2,u,c];
   };
   const foldRows=[0,.008,.020,.036,.056,...Array.from({length:20},(_,i)=>.08+.045*i),.96,.978,.992,1];
   part('Boot10_Cuff','Fold',foldRows,56,(u,s,c,q)=>foldAt(u,q),{closed:false,caps:false,ink:0});
   // Inner facing and the narrow leather returns on each cut edge.
   part('Boot10_Lining','Tape',foldRows,56,(u,s,c,q)=>foldAt(u,1-q,2.2),{closed:false,caps:false});
   for(const [sideName,u] of [['Top',1],['Skirt',0]]){
     part('Boot10_'+sideName,'Welt',[0,1.2,2.2],56,(v,s,c,q)=>foldAt(u,u?q:1-q,v),{closed:false,caps:false});
   }
   for(const edge of [0,1]){
     part('Boot10_Edge'+edge,'Tape',foldRows,2,(u,s,c,q)=>foldAt(u,edge,(edge?q:1-q)*2.2),{closed:false,caps:false});
   }

   // Zip tape runs down the fitted vamp. The teeth are a narrow metal strip
   // with woven marks. Keep contact clear through the soft ankle flexion.
   const zipAt=(h,x,d)=>{
     const [,w]=upperAt(h),s=x/w,c=Math.sqrt(1-s*s);
     const [a,y,z]=shapeUpper(h,s,c);
     return [a,y,z+d,s,c,c];
   };
   const zipper=stations([[52],[58],[64],[74],[88],[105],[125],[137],[145],[154]],5);
   for(const [name,w,d] of [['Tape',5.8,1.15],['Tooth',2.25,1.48]]){
     part('Boot10_'+name,name,zipper,6,(h,s,c,q)=>zipAt(h,mix(-w,w,q),d),{closed:false,caps:false});
   }
   const pullRows=[[118,2],[119,3.32],[121,3.55],[133,3.2],[136,4.1],[140,3],[141,1.7]];
   const pullAt=profile(pullRows);
   part('Boot10_Pull','Pull',stations(pullRows,2),12,(h,s,c)=>{
     const [,w]=pullAt(h),p=zipAt(h,s*w+.174*(134-h)*sign,4.6+1.35*c);
     p[3]=s;p[4]=c;return p;
   },{ink:.51});
 }
 return ()=>{for(const refresh of update)refresh();};
}
const vs=`
 #include <common>
 #include <skinning_pars_vertex>
 uniform float outline;
 uniform vec2 origin;
 varying vec3 pos,nn;
 varying vec2 stitch;
 void main(){
   #include <beginnormal_vertex>
   #include <skinbase_vertex>
   #include <skinnormal_vertex>
   #include <begin_vertex>
   #include <skinning_vertex>
   pos=position*1000.;
   pos.xz-=origin;
   stitch=uv;
   nn=normalize(normalMatrix*objectNormal);
   vec4 view=modelViewMatrix*vec4(transformed,1.);
   view.xyz+=nn*outline;
   gl_Position=projectionMatrix*view;
 }
`;
const fs=`
 uniform float outline;
 uniform float hand;
 uniform float hem,coat;
 uniform vec4 legShape;
 varying vec3 pos,nn;
 varying vec2 stitch;
 float peak(float x,float width){
   float a=x/width;
   return exp(-a*a);
 }
 float line(float x,float width){
   float aa=max(.28,.7*fwidth(x));
   return 1.-smoothstep(width-aa,width+aa,abs(x));
 }
 float cut(float x){
   float aa=max(.34,.65*fwidth(x));
   return smoothstep(-aa,aa,x);
 }
 float slash(vec2 p,vec2 a,vec2 b,float sag,float width){
   vec2 e=b-a,v=p-a;
   float t=clamp(dot(v,e)/dot(e,e),0.,1.);
   float f=4.*t*(1.-t),d=dot(v,vec2(-e.y,e.x))/length(e);
   return line(d-sag*f,width*f)*smoothstep(0.,.19,f);
 }
 void main(){
   if(outline>0.){gl_FragColor=vec4(.095,.076,.100,1.);return;}
   vec3 n=normalize(nn)*(gl_FrontFacing?1.:-1.);
   float lit=dot(n,normalize(vec3(-.46,.45,.88)));
   float soft=smoothstep(-.16,.81,lit);
   float plane=smoothstep(.08,.16,lit);
   float rim=peak(n.z-.29,.17)*soft;
   float x=pos.x*hand,y=pos.y,z=pos.z,u=stitch.x,v=stitch.y;
   vec3 col=vec3(.1);
   #ifdef DYE_Stocking
     // Layered ink. One broad lit plane carries the sheer fabric. The inner
     // thigh, kneecap and calf read at desktop scale without a glossy stripe.
     float front=smoothstep(-.02,.82,v);
     float back=1.-smoothstep(-.91,-.26,v);
     float outer=peak(n.z-.28,.23);
     float flex=legShape.x;
     vec3 base=vec3(.254,.211,.216),deep=vec3(.168,.137,.155);
     float lift=.043*peak(y-464.,36.)-.047*u;
     float facet=smoothstep(-.04,.095,lit+lift);
     col=mix(deep,base,.26*soft+.74*facet);
     col+=vec3(.021,.016,.014)*soft;
     float skin=peak(y-630.,136.)+.44*peak(y-337.,83.)+.54*peak(y-467.,24.);
     col+=vec3(.021,.017,.013)*front*skin*(.36+.64*soft);
     float inner=smoothstep(.52,.87,-u)*smoothstep(-.5,.48,v);
     col-=vec3(.039,.033,.035)*inner*(.36+.64*peak(y-626.,133.));
     float hollow=457.+4.2*u*u-2.*flex;
     float shadow=peak(y-441.+2.*u,14.5);
     col-=vec3(.021,.017,.019)*front*shadow*(.65+.35*flex)*smoothstep(-1.,.15,-u);
     float crease=slash(vec2(x,y),vec2(-20.,hollow+6.),vec2(19.,hollow-1.),-1.5,1.55+flex);
     col-=back*vec3(.046,.036,.04)*crease*(.47+.53*flex);
     float patella=slash(vec2(x,y),vec2(-18.,453.),vec2(11.,448.),-2.4,1.34+flex);
     col-=vec3(.017,.013,.014)*front*patella*(.33+.67*flex);
     float cap=peak(y-464.+3.5*flex,18.)*peak(u+.19,.49);
     col+=vec3(.03,.025,.02)*cap*front*soft;
     float thigh=slash(vec2(x,y),vec2(-5.-11.*hand,532.),vec2(-4.-13.*hand,664.),2.4*hand,4.6);
     float shin=slash(vec2(x,y),vec2(4.-8.*hand,232.),vec2(11.-11.*hand,372.),2.5,3.65);
     col+=vec3(.03,.026,.023)*front*soft*(thigh+.73*shin);
     col+=vec3(.019,.017,.017)*peak(v-.18,.46)*peak(n.x+.34,.39)*(peak(y-629.,105.)+.74*peak(y-328.,69.));
     col+=vec3(.019,.016,.016)*outer*soft;
     float cuff=767.+6.*u-5.*v-2.*u*u;
     float hemShade=cut(y-cuff);
     // The lowered jacket shades the stocking below the back hem.
     float rearEdge=619.+10.*u+25.*max(v,0.);
     float wrap=coat*(1.-smoothstep(-.45,.37,v-.28*u));
     hemShade=max(hemShade,wrap*cut(y-rearEdge));
     if(hem>0.)hemShade=max(hemShade,cut(y-hem+8.*u+12.*v));
     col*=1.-hemShade*.245;
     col*=1.-.115*peak(y-769.,12.);
     col*=.805+.195*cut(y-186.-4.*u+10.*max(v,0.));
     float contact=mix(legShape.w,legShape.y,smoothstep(116.,426.,y));
     contact=mix(contact,legShape.z,smoothstep(477.,750.,y));
     col*=1.-.27*contact;
   #endif
   #ifdef DYE_Anatomy
     col=mix(vec3(.289,.343,.433),vec3(.40,.459,.537),plane);
     col+=vec3(.026,.035,.036)*peak(y-462.,34.)*soft;
   #endif
   #ifdef DYE_Heel
     col=mix(vec3(.091,.071,.087),vec3(.182,.144,.145),.48*plane+.52*soft);
     if(y<3.6)col*=.67;
     col+=vec3(.07,.05,.04)*line(y-3.6,.34);
   #endif
   #ifdef DYE_Outsole
     col=mix(vec3(.071,.061,.081),vec3(.15,.119,.133),.32*plane+.68*soft);
     col*=.72+.28*cut(y-3.);
   #endif
   #ifdef DYE_Welt
     col=mix(vec3(.122,.095,.118),vec3(.306,.228,.211),.52*soft+.48*plane);
     col+=vec3(.057,.046,.042)*smoothstep(.2,.35,n.y);
   #endif
   #ifdef DYE_Upper
     col=mix(vec3(.096,.076,.091),vec3(.213,.171,.176),.73*plane+.27*soft);
     float bend=y-69.-10.*u;
     col-=vec3(.043,.032,.032)*line(bend,1.05)*abs(u);
     col+=vec3(.032,.024,.022)*soft*line(bend+3.,1.7)*abs(u);
     float cap=y-34.4+.0048*x*x+.11*(z-120.)-.064*x*hand;
     float nose=cut(z-77.);
     col+=vec3(.068,.055,.041)*nose*line(cap,3.1-.003*x*x)*soft*cut(25.-abs(x));
     col*=1.-.16*nose*line(y-30.-.19*(118.-z)+.11*abs(x),.59);
     float stitchline=z-72.-.38*(y-21.);
     col-=vec3(.046,.039,.039)*line(stitchline,.71)*abs(u);
     col+=vec3(.024,.021,.018)*line(stitchline+1.74,.52)*abs(u);
     float panel=z+10.-.36*(y-31.);
     col-=vec3(.043,.036,.036)*line(panel,.62);
     col*=1.-.23*cut(y-86.-14.*v);
     col+=vec3(.021,.018,.018)*rim;
   #endif
   #ifdef DYE_Fold
     col=mix(vec3(.119,.097,.113),vec3(.234,.181,.178),.77*plane+.23*soft);
     // A single tapered leaf opens over the zip. Its stitched lower edge
     // and long flat planes replace the cinched ring at mid-cuff.
     float lip=v-.54-2.1*u;
     col+=vec3(.035,.026,.025)*cut(lip*77.);
     col-=vec3(.059,.041,.039)*line(lip*30.,.91);
     col+=vec3(.033,.025,.024)*peak(v-.86,.17)*(.32+.68*soft);
     float crease=slash(vec2(u*78.,v*73.),vec2(17.,10.),vec2(9.,60.),1.1,1.4);
     col-=vec3(.029,.023,.022)*crease;
     float edge=min(min(v,1.-v)*76.,u*103.);
     col+=vec3(.039,.029,.024)*soft*line(edge-3.4,.6);
     col=mix(vec3(.077,.055,.074),col,cut(edge-1.26));
     col-=vec3(.03,.022,.02)*line((1.-u)*81.,.82);
   #endif
   #ifdef DYE_Tape
     col=mix(vec3(.074,.060,.079),vec3(.154,.114,.136),.62*soft+.38*plane);
   #endif
   #ifdef DYE_Tooth
     float row=mod(y+step(0.,x)*1.65,3.3);
     col=mix(vec3(.158,.127,.124),vec3(.572,.526,.481),(.46+.54*soft)*mix(.64,smoothstep(.2,1.25,row),1.-smoothstep(.85,2.4,fwidth(y))));
     col*=1.-.26*line(x,.39);
   #endif
   #ifdef DYE_Pull
     col=mix(vec3(.315,.266,.251),vec3(.783,.752,.657),.37*soft+.63*plane);
     col+=vec3(.126,.113,.104)*line(y-135.,.88);
     col*=1.-.77*cut(1.55-abs(u*3.4))*cut(4.-abs(y-126.));
   #endif
   #if !defined(DYE_Stocking) && !defined(DYE_Anatomy)
     col*=1.-.24*legShape.w;
   #endif
   gl_FragColor=vec4(col,1.);
 }
`;
function paint(type,outline,sign,x0,z0,wear,cue){
 const mat=new T.ShaderMaterial({
   uniforms:{legShape:cue,coat:{value:wear==='classic'?1:0},outline:{value:outline},origin:{value:new T.Vector2(x0,z0)},hand:{value:sign},
     hem:{value:wear==='labcoat'?333:wear==='winter'?574:0}},
   defines:{['DYE_'+type]:1},vertexShader:vs,fragmentShader:fs,
   side:outline?T.BackSide:T.DoubleSide,toneMapped:false
 });
 mat.name='L11_'+type+(outline?'_Ink':'');
 return mat;
}
