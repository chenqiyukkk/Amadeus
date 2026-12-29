// Skin detail in the supplied rig's rest space. The ink follows exactly the
// same skinning transforms as the visible mesh, including the left-hand IPs.
import * as T from 'three';
const V=(...v)=>new T.Vector3(...v);
const frag=`
varying vec3 h,n;
uniform float outline;
uniform int part;
uniform vec4 joint;
float cut(float d){return 1.-smoothstep(-.13,.13,d);}
float line(vec2 p,vec2 a,vec2 b,float w,float bend){
 vec2 v=b-a; float t=clamp(dot(p-a,v)/dot(v,v),0.,1.);
 float arch=4.*t*(1.-t);
 return cut(length(p-a-t*v-vec2(v.y,-v.x)*bend*arch/length(v))-w*arch);
}
void main(){
 if(outline>0.){
   float blend=part==0?(1.-smoothstep(14.,23.,abs(h.x+2.4)))*(1.-smoothstep(-5.,.3,h.y)):
      smoothstep(joint.x+9.,joint.x+17.,h.y);
   if(part==1||part==2||part==5)blend*=.7;
   gl_FragColor=vec4(mix(vec3(.258,.15,.113),vec3(.764,.457,.362),blend),1.);
   return;
 }
 vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);
 float light=dot(normalize(vec3(-.48,.69,.74)),N);
 float dark=1.-smoothstep(-.028,.073,light);
 float edge=1.-smoothstep(.10,.28,abs(N.z));
 float blush=0.,details=0.,glint=0.,crease=0.;
 if(part==0){
   vec2 p=h.xy;
   float inner=1.-smoothstep(151.,158.,h.z);
   float thenar=line(p,vec2(17.,8.),vec2(-1.,27.),.62,-2.3);
   float arch=line(p,vec2(-18.,9.),vec2(5.,4.),.46,.74);
   float wrist=line(p,vec2(-13.,34.),vec2(12.,35.),.58,-1.4);
   float web=line(p,vec2(4.,11.),vec2(19.,6.5),.55,.88);
   crease=inner*max(max(thenar,arch),max(wrist,web));
   float bone=line(p,vec2(-11.,-2.),vec2(-7.,14.),.34,.5);
   bone=max(bone,line(p,vec2(11.,-1.),vec2(8.,12.),.34,-.42));
   details+=(1.-inner)*.67*bone;
   blush=.45*exp(-dot(p*vec2(.035,.14),p*vec2(.035,.14)));
   // Broken cast shadow from the rolled shirt cuff. Avoid painting
   // a straight circumferential stripe at the wrist.
   float cuff=38.5-abs(p.x)*.36+2.8*sin(.17*p.x);
   float cuffShadow=smoothstep(cuff-.45,cuff+.45,p.y);
   float hollow=1.-smoothstep(.8,1.2,length((p-vec2(14.,11.))*vec2(.14,.23)));
   float ridge=1.-smoothstep(.50,1.,length((p-vec2(10.,22.))*vec2(.087,.068)));
   dark=max(dark,.25*cuffShadow+.25*inner*hollow+.14*inner*smoothstep(12.,18.,p.x)*smoothstep(1.,21.,p.y));
   glint=.17*inner*ridge;
   for(int i=0;i<3;i++){
     float u=float(i);
     vec2 base=vec2(8.8-10.9*u,-4.3+.65*u);
     float t=p.y-base.y;
     float f=abs(p.x-base.x-.12*t);
     float shade=(1.-smoothstep(.09,1.34,f+.19*t))*(1.-smoothstep(.8,5.9,t));
     crease=max(crease,.74*shade);
   }
 }else{
   float y=h.y, x=h.x, inside=1.-smoothstep(-2.,2.,h.z);
   float r=joint.w;
   float a=line(h.xy,vec2(-.87*r,joint.x),vec2(.6*r,joint.x-.45),.32,.43);
   float b=line(h.xy,vec2(-.66*r,joint.y+.4),vec2(.77*r,joint.y),.25,.51);
   details=(.18+.30*inside)*max(a,b);
   float tip=y-joint.z;
   blush=.92*exp(-.011*tip*tip)+.51*exp(-.055*(y-joint.x)*(y-joint.x));
   float ny=(tip-1.07*r)/(.605*r);
   vec2 nail=abs(vec2(x/(.475*r),ny));
   float d=pow(pow(nail.x,2.5)+pow(nail.y,2.5),.4)-1.;
   float mask=smoothstep(2.1,4.6,h.z);
   details=max(details,.82*mask*cut((abs(d)-.057)*3.));
   glint=mask*cut((d+.042)*3.)*(.26+.41*(1.-smoothstep(-.87,-.43,ny)));
   glint+=inside*.63*line(vec2(x,tip),vec2(-.61*r,.44*r),vec2(.48*r,.34*r),.19,.101*r);
 }
 vec3 base=mix(vec3(.983,.889,.817),vec3(1.,.813,.727),.40*blush);
 vec3 col=mix(base,vec3(.858,.641,.541),max(.84*dark,.50*edge));
 col=mix(col,vec3(.999,.976,.911),glint);
 col=mix(col,vec3(.822,.545,.428),max(.84*crease,.94*details));
 gl_FragColor=vec4(col,1.);
}`;
const vert=`
#include <common>
#include <skinning_pars_vertex>
attribute vec3 restHand;
varying vec3 h,n;
uniform float outline;
uniform vec3 wrist;
uniform int part;
uniform vec4 joint;
void main(){
 h=restHand;
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 #include <skinning_vertex>
 n=normalize(normalMatrix*objectNormal);
 vec4 v=modelViewMatrix*vec4(transformed,1.);
 vec4 origin=viewMatrix*vec4(wrist,1.);
 // Rest-space fit already includes the entire hand and its skeleton.
 // Feather the back shell at each knuckle so intersecting finger
 // roots produce one clean stroke instead of overlapping black crescents.
 float base=part==0?(1.-smoothstep(13.,23.,abs(h.x+2.4)))*(1.-smoothstep(-4.,1.2,h.y)):
     smoothstep(joint.x+8.,joint.x+16.,h.y);
 if(part==1||part==2||part==5)base*=.72;
 v.xyz+=n*outline*(1.-.91*base);
 gl_Position=projectionMatrix*v;
}`;
export function sculptHands(root){
 root.updateMatrixWorld(true);
 const smooth=T.MathUtils.smoothstep;
 for(const side of ['L','R']){
   const left=side==='L',sign=left?1:-1;
   const wrist=root.getObjectByName('Wrist_'+side);
   const delta=left?7.3:0;
   // Reshape around the anatomical wrist in bind space. The wrist itself
   // stays fixed; the fingers have longer phalanges and narrower sections.
   const wy=left?852:834, kn=797+delta;
   function fit(x,y,z,thumb=false,mid=false){
     const blend=1-smooth(y,wy-5,wy+12),length=(y-wy)*.101+Math.min(0,y-kn)*.117;
     // Keep the knuckles in a gentle arc while tapering the heel toward
     // the cuff. Apply this same transformation to the finger pivots.
     const shaft=smooth(y,kn-18,kn+6);
     const wristLine=smooth(y,kn+1,kn+34);
     const width=1-blend*(.055+.023*shaft+.058*wristLine)-.027*smooth(y,kn+19,kn+41)*(1.-smooth(y,wy+3,wy+19));
     // The broadest part of the section is between the knuckle ridge
     // and the heel, not inside the cuff. Minimise the change at the fingers.
     const bowl=smooth(y,kn-10,kn+12)*(1-smooth(y,kn+26,wy+1));
     const depth=1-blend*(.139+.037*shaft+.026*wristLine+.044*bowl)
                -.082*smooth(y,kn+18,wy+4)*(1-smooth(y,wy+10,wy+30));
     const a=thumb?.34:0;
     return [sign*(156+(x-156)*depth)*.001,(y+blend*length-(thumb?8.7:0)+(mid?Math.min(0,y-kn)*.058:0))*.001,
              (-32+(z+32)*width+a)*.001];
   }
   const placed=[];
   for(const name of ['Thumb','Index','Middle','Ring','Little']){
     for(const part of ['','IP','DIP']){
       const bone=root.getObjectByName(name+part+'_'+side);
       if(!bone)continue;
       const v=bone.getWorldPosition(V()).multiplyScalar(1000);
       placed.push([bone,V(...fit(sign*v.x,v.y,v.z,name==="Thumb",name==="Middle"))]);
     }
   }
   for(const [bone,v] of placed){
     bone.position.copy(bone.parent.worldToLocal(v));
     bone.updateMatrixWorld(true);
   }
   root.updateMatrixWorld(true);
   const rest=[[0,0,0,0],[805,808,784.9,6.35],[778,765,754.6,5.9],[775,761,748.2,6.1],
               [777,764,752.8,5.6],[784,775,765.6,4.84]];
   const restL=[[0,0,0,0],[812,815,792.2,6.35],[785,771,759.2,5.9],[782,767,752.8,6.1],
               [784,770,757.4,5.6],[791,781,770.2,4.84]];
   for(const [part,name] of ['Palm','Thumb','Index','Middle','Ring','Little'].entries()){
     const mesh=root.getObjectByName('Body_'+name+'_'+side);
     // The old detached nail caps crossed the silhouette when curled.
     const cap=root.getObjectByName('Body_Nail_'+name+'_'+side);
     if(cap)cap.visible=false;
     const joint=(left?restL:rest)[part];
     const at=V();
     const apply=m=>{
       const g=m.geometry=mesh.geometry.clone(),p=g.attributes.position;
       const hand=new Float32Array(p.count*3);
       for(let i=0;i<p.count;i++){
         const x=sign*p.getX(i)*1000,y=p.getY(i)*1000,z=p.getZ(i)*1000;
         if(!part){
           // Raised thenar pad and a shallow depression in the centre of the palm.
           const u=z+34,v=y-797-delta;
           const inner=1-smooth(x,143,155);
           const pad=(a,b,r,d)=>Math.exp(-(((u-a)/r)**2+((v-b)/d)**2));
           const flesh=(1.5*pad(15,20,9,14)-1.42*pad(-3,13,10,11)+.45*pad(-15,15,9,14))*inner;
           // Sculpt the styloids, palm heel and thumb saddle separately.
           const d=Math.exp(-(((v-34)/10)**2));
           const radius=1-.121*d-.072*pad(-4,19,32,17);
           const zeta=.24*pad(18,11,9,11)+1.95*pad(-19,21,9,15)-.62*pad(18,24,7,12);
           p.setXYZ(i,sign*(155+(x-155)*radius-flesh)*.001,y*.001,
             (-31+(z+31)*(1-.083*d)+zeta)*.001);
           // Engrave the four interdigital spaces into the palm's leading arc.
           const cleft=(a)=>Math.exp(-(((u-a)/3.25)**2));
           const arch=1.7*pad(-18,-7,7,8)+.5*pad(7,-10,8,7);
           const valley=(cleft(8.2)+cleft(-2.85)+cleft(-13.9))*(1.-smooth(v,-7.,2.));
           p.setY(i,p.getY(i)+.001*(arch+valley*1.33+smooth(-u,9,23)*(1-smooth(v,-4,12))*1.5));
           hand.set([u,v,x],3*i);
         }else{
           const base=[0,826,797,797,797,799][part]+delta;
           const shaft=base-y,bend=Math.max(joint[0]-y,0),end=Math.max(joint[1]-y,0);
           const mid=part===1 ? 149-.37*shaft+.61*bend :
             [0,0,155,159,160,161][part]+(left?.037:.013)*shaft-.185*bend-.173*end;
           const depth=part===1 ? -21+.19*shaft-.38*bend :
             [0,0,-20,-31,-42,-52][part]-.189*shaft-.078*bend;
           const u=z-depth,v=x-mid;
           const swell=y0=>Math.exp(-(((y-y0)/3.3)**2));
           const web=1-smooth(shaft,0,11);
           const knuckle=1+(.055*swell(joint[0])+.032*swell(joint[1])-.099)*(1-web);
           const radius=knuckle*(1-(part===1?.10:.12)*(1-web))*(1-.22*(1-smooth(y,joint[2]+.8,joint[2]+9)));
           const taper=part===1?1.:.96;
           p.setXYZ(i,sign*(mid+v*radius)*.001,y*.001,(depth+u*(1+(radius-1)*taper))*.001);
           hand.set([u,y,v],3*i);
         }
       }
       for(let i=0;i<p.count;i++)p.setXYZ(i,...fit(sign*p.getX(i)*1000,p.getY(i)*1000,p.getZ(i)*1000,part===1,part===3));
        if(m.isSkinnedMesh)m.skeleton.calculateInverses();
        g.setAttribute('restHand',new T.BufferAttribute(hand,3));g.computeVertexNormals();
       const outline=m===mesh?0:.00057;
       m.material=new T.ShaderMaterial({vertexShader:vert,fragmentShader:frag,side:outline?T.BackSide:T.DoubleSide,
         toneMapped:false,uniforms:{outline:{value:outline},part:{value:part},joint:{value:new T.Vector4(...joint)},wrist:{value:at}}});
       m.onBeforeRender=()=>{at.setFromMatrixPosition(wrist.matrixWorld)};
     };
     for(const child of mesh.children)if(child.isMesh)apply(child);
     apply(mesh);
   }
 }
}
