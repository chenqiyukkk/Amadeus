// Amadeus • offline body performances. One neutral glTF, deterministic at any t.
// Call after suit.pose(), before expression / hair uniforms. No WebGL work here.
// The four file clips share a single held pose. No dissolve is needed at its seam.
import * as T from 'three';
import {makeLetter} from './letter.js';
import {sculptHands} from './hand.js';

export const actingIds = Object.freeze([
 'wave', 'nod', 'wink', 'raise_hand', 'explain', 'ponder',
 'shake_head', 'shrug', 'hands_on_hips', 'cheer', 'bow', 'salute',
 'peace', 'thumbs_up', 'heart', 'clap', 'high_five', 'shush',
 'facepalm', 'cross_arms', 'stretch', 'yawn', 'rub_eye', 'fix_hair',
 'adjust_tie', 'check_time', 'look_left', 'look_right', 'listen', 'tilt_head',
 'point_left', 'point_right', 'point_up', 'point_down', 'idea', 'beckon',
 'stop_palm', 'present', 'apologize', 'surprised', 'laugh', 'blush',
 'sigh', 'victory', 'balance', 'dance', 'welcome', 'farewell',
 'reach', 'offer', 'store', 'return_file', 'idle', 'idle_study',
 'idle_shift', 'idle_breathe'
]);

const { sin,cos,PI,sqrt,abs,max,min }=Math;
const rad=PI/180,tau=2*PI;
const V=(...v)=>new T.Vector3(...v), Q=()=>new T.Quaternion();
const I=Q(),lerp=T.MathUtils.lerp,step=T.MathUtils.smoothstep;
const sat=v=>min(1,max(0,v));
const bone=(root,name)=>{const b=root.getObjectByName(name);if(!b)throw Error('Amadeus rig lacks '+name);return b};
const digitNames=['Thumb','Index','Middle','Ring','Little'];
const pivots=[[[141,812,-17]],[[155,785,-24],[153,771,-27]],[[160,782,-35],[159,767,-39]],
              [[162,784,-46],[161,770,-50]],[[162,791,-55],[161,781,-57]]];

// Apply the same field to both the original coloured surface and ink shell.
// The input node and any non-mesh attachments keep their glTF transforms.
function bindSurface(part,skeleton,field){
 const convert=(src,parent)=>{
   const dst=new T.SkinnedMesh();
   T.Mesh.prototype.copy.call(dst,src,false);
   dst.frustumCulled=false;
   const g=dst.geometry=src.geometry.clone(),p=g.attributes.position;
   const indices=new Uint16Array(4*p.count),weights=new Float32Array(4*p.count),tmp=V();
   for(let j=0;j<p.count;j++){
     const y=tmp.fromBufferAttribute(p,j).applyMatrix4(src.matrixWorld).y;
     const [a,b,c=0]=field(y);
     indices[4*j+1]=1;indices[4*j+2]=skeleton.bones.length===3?2:0;
     weights[4*j]=a;weights[4*j+1]=b;weights[4*j+2]=c;
   }
   g.setAttribute('skinIndex',new T.BufferAttribute(indices,4));
   g.setAttribute('skinWeight',new T.BufferAttribute(weights,4));
   dst.bind(skeleton,src.matrixWorld);parent.add(dst);
   for(const c of src.children.slice())if(c.isMesh)convert(c,dst);else dst.add(c);
 };
 convert(part,part.parent);part.removeFromParent();
}

// The supplied left hand was rigid below each knuckle. Add IP and DIP joints
// at the measured pivots. Keep each nail rigid on the distal phalanx.
function rigLeft(root){
 if(root.getObjectByName('IndexIP_L'))return;
 root.updateMatrixWorld(true);
 const bindDigit=(parent,name,pos)=>{
   const b=new T.Bone();b.name=name+'_L';parent.add(b);
   b.position.copy(parent.worldToLocal(V(...pos).multiplyScalar(.001)));
   b.updateMatrixWorld(true);return b;
 };
 for(const [i,name] of digitNames.entries()){
   const base=bone(root,name+'_L');
   const [middle,end]=pivots[i];
   const ip=bindDigit(base,name+'IP',middle);
   const dip=end&&bindDigit(ip,name+'DIP',end);
   const skeleton=new T.Skeleton(dip?[base,ip,dip]:[base,ip]);
   bindSurface(bone(root,'Body_'+name+'_L'),skeleton,h=>{
     const y=h*1000,m=step(y,middle[1]-4,middle[1]+4),d=end?1-step(y,end[1]-4,end[1]+4):0;
     return [m,1-m-d,d];
   });
   if(dip)dip.attach(bone(root,'Body_Nail_'+name+'_L'));
 }
 root.updateMatrixWorld(true);
}

// Preserve the transition from the sleeve opening to the palm. The original
// palms extend 22–33 mm up the forearm. Rotating that hidden part rigidly
// with the fingers can push a skin-coloured tip out through the cuff.
function rigPalms(root){
 root.updateMatrixWorld(true);
 for(const side of ['R','L']){
   const palm=bone(root,'Body_Palm_'+side);
   if(palm.isSkinnedMesh)continue;
   const wrist=bone(root,'Wrist_'+side),elbow=wrist.parent;
   const y=wrist.getWorldPosition(V()).y;
   bindSurface(palm,new T.Skeleton([elbow,wrist]),h=>{
     const m=step(h,y-.005,y+.021);return [m,1-m];
   });
 }
 root.updateMatrixWorld(true);
}

// Splay, base flexion, IP flexion, distal flexion, optional axial rotation.
// Values are degrees in the right hand's rest frame, mirrored in the left.
const loose=[[0,0,0,0],[0,0,0,0],[0,0,0,0],[0,0,0,0],[0,0,0,0]];
const straight=[[-19,-4,3,0],[-11,-4,-7,-2],[-10,-2,-5,-2],[-9,-1,-4,-2],[-8,0,-3,-1]];
const open=[[-45,-5,-3,0],[-23,-6,-7,-3],[-12,-3,-6,-3],[0,-2,-4,-3],[13,0,-2,0]];
const cup=[[-21,10,10,0,-6],[-11,5,9,5],[-9,9,14,6],[-4,13,16,7],[2,17,20,9]];
const fist=[[-6,26,23,0,-18],[-11,42,74,42],[-10,49,78,44],[-9,53,80,44],[-7,56,82,44]];
const point=[[-26,12,15,0,-9],[-12,-4,-5,-2],fist[2],fist[3],fist[4]];
const Vsign=[[-7,25,20,0,-7],[-29,-4,-6,-3],[7,-3,-6,-4],fist[3],fist[4]];
const thumb=[[-81,-8,30,0,4],fist[1],fist[2],fist[3],fist[4]];
const pinch=[[-14,15,17,0,-29],[-9,9,26,17],[-7,21,36,24],[-5,27,44,30],[-2,31,53,32]];
// The supplied left palm extends farther from its wrist. Fit the two
// fingertips separately so the notch stays open through both heartbeats.
const heart=[[-13,91,16,0,-9],[-14,-2,83,24],[-10,3,88,24],[-8,9,77,32],[-7,14,75,34]];
const heartLeft=[heart[0],[-14,-2,83,36],[-10,3,88,35],[-8,9,77,40],heart[4]];
const prayer=[[-34,-23,10,0,-7],[-11,-7,-7,-3],[-10,-1,-6,-3],[-8,3,-5,-3],[-6,7,-4,-2]];
const shapes={loose,straight,open,cup,fist,point,Vsign,thumb,pinch,heart,prayer};
const resolveShape=s=>typeof s==='string'?shapes[s]:s;
function hands(a,b,u){
 const x=resolveShape(a),y=resolveShape(b);
 return x.map((r,i)=>[0,1,2,3,4].map(j=>lerp(r[j]||0,y[i][j]||0,u)));
}
const jointPose=(a=I,b=I,c=I,hand=loose)=>({bones:[a,b,c],hand});
const neutral=jointPose();
function blend(a,b,u){
 if(u<=0)return a;if(u>=1)return b;
 return {bones:a.bones.map((q,i)=>Q().slerpQuaternions(q,b.bones[i],u)),hand:hands(a.hand,b.hand,u)};
}

// Solve a wrist target in a side-local frame (millimetres). Positive X is
// always away from the torso. Fingers point along f, palm faces n, and pole
// gives the elbow plane. Arm lengths come directly from the supplied rig.
function armRig(root,side){
 const sign=side==='R'?-1:1;
 const find=n=>bone(root,n+'_'+side);
 const shoulder=find('Shoulder'),elbow=find('Elbow'),fold=find('SleeveFold'),wrist=find('Wrist');
 const digits=digitNames.map((name,i)=>[find(name),find(name+'IP'),i?find(name+'DIP'):null]);
 const s=shoulder.position.clone(),u=elbow.position.clone(),v=wrist.position.clone();
 const a=u.length(),b=v.length(),upper=u.normalize(),lower=v.normalize();
 const sym=([x,y,z])=>V(sign*x,y,z);
 function ik(x,y,z,f,n,pole=[.46,-1,-.24],hand='cup'){
   const yAxis=sym(f).normalize().negate(),zAxis=sym(n).multiplyScalar(-sign).cross(yAxis).normalize();
   const xAxis=yAxis.clone().cross(zAxis);
   const q=Q().setFromRotationMatrix(new T.Matrix4().makeBasis(xAxis,yAxis,zAxis));
   const line=sym([x,y,z]).multiplyScalar(.001).sub(s);
   // A soft reach limit avoids a corner in the elbow trajectory at full
   // extension (notably in the repeated downward indication).
   const d=line.length(),reach=a+b-.0005;
   const h=d>reach-.014?reach-.014*Math.exp((reach-.014-d)/.014)
     :d<.137?.123+.014*Math.exp((d-.137)/.014):d;
   line.normalize();
   const ahead=(a*a-b*b+h*h)/(2*h);
   const out=sym(pole);out.addScaledVector(line,-out.dot(line)).normalize();
   const joint=line.clone().multiplyScalar(ahead).addScaledVector(out,sqrt(max(0,a*a-ahead*ahead)));
   const r=Q().setFromUnitVectors(upper,joint.clone().normalize());
   const fore=line.multiplyScalar(h).sub(joint).normalize().applyQuaternion(r.clone().invert());
   const e=Q().setFromUnitVectors(lower,fore);
   const w=r.clone().multiply(e).invert().multiply(q);
   return jointPose(r,e,w,resolveShape(hand));
 }
 function fk(x=0,y=0,z=0,flex=0,wristX=0,wristY=0,wristZ=0,hand='loose'){
   const rot=(x,y,z)=>Q().setFromEuler(new T.Euler(-x*rad,sign*y*rad,sign*z*rad,'YXZ'));
   return jointPose(rot(x,y,z),rot(flex,0,0),rot(wristX,wristY,wristZ),resolveShape(hand));
 }
 function apply({bones,hand}){
   shoulder.quaternion.copy(bones[0]);elbow.quaternion.copy(bones[1]);wrist.quaternion.copy(bones[2]);
   fold.quaternion.slerpQuaternions(I,bones[1],.5);
   for(const [i,[kn,ip,dip]] of digits.entries()){
     const [spread,curl,bend,end,twist=0]=hand[i];
     kn.rotation.set(spread*rad,-sign*twist*rad,-sign*curl*rad,'XYZ');
     ip.rotation.set(0,0,-sign*bend*rad);if(dip)dip.rotation.set(0,0,-sign*end*rad);
   }
 }
 // Quadratic quaternion path through a loose preparatory bend. A common
 // hemisphere relative to the guide keeps the wrist from spinning on entry.
 function curve(target,guide,t){
   const s=1-t;
   return target.bones.map((q,i)=>{
     const p=guide.bones[i],u=p.w<0?-s*s:s*s,v=2*s*t,w=q.dot(p)<0?-t*t:t*t;
     return new T.Quaternion(p.x*v+q.x*w,p.y*v+q.y*w,p.z*v+q.z*w,u+p.w*v+q.w*w).normalize();
   });
 }
 // Uniform parameter steps in quaternion space do not imply uniform travel
 // at the fingertips. Use the arm's own arc length to pace each sweep. A
 // small angular term avoids rushing an in-place turn of the palm or elbow.
 function pace(target,guide,amount){
   const intervals=16,dist=[0];
   let prev=null;
   for(let i=0;i<=intervals;i++){
     const [q,e,w]=curve(target,guide,i/intervals);
     const j=elbow.position.clone().applyQuaternion(q);
     const fore=q.clone().multiply(e),axis=fore.clone().multiply(w);
     const palm=wrist.position.clone().applyQuaternion(fore).add(j);
     const tip=V(0,-.077,-.004).applyQuaternion(axis).add(palm);
     if(prev){
       const step=sqrt(tip.distanceToSquared(prev.tip)+.32*palm.distanceToSquared(prev.palm)
         +.31*j.distanceToSquared(prev.j)+.002*axis.angleTo(prev.axis)**2+.003*fore.angleTo(prev.fore)**2);
       dist.push(dist[i-1]+step);
     }
     prev={tip,palm,j,axis,fore};
   }
   const goal=amount*dist[intervals];
   let k=1;while(k<intervals&&dist[k]<goal)k++;
   const u=(k-1+(goal-dist[k-1])/max(1e-8,dist[k]-dist[k-1]))/intervals;
   return lerp(amount,u,.86);
 }
 function arc(target,amount,guide){
   if(amount<=0)return neutral;if(amount>=1)return target;
   const eased=amount+.75*(.5-amount)*amount*(1-amount);
   if(!guide)return blend(neutral,target,eased);
   const t=pace(target,guide,eased);
   return {bones:curve(target,guide,t),hand:hands(loose,target.hand,step(eased,.06,.91))};
 }
 const forward=ik(225,1070,236,[0,.02,1],[-1,0,0],[.4,-1,-.15]);
 const high=ik(345,1210,219,[.35,.56,.66],[-.66,0,.74],[.81,-1,-.25]);
 const inward=ik(126,1125,225,[-.36,.46,.73],[-.89,0,-.45],[.80,-1,-.05]);
 return {ik,fk,apply,arc,forward,high,inward,sign,wrist};
}

// Cue sheet. Coordinates use the spine's bind frame. All controls are analytic
// functions of t: random-access sampling and parallel baking give identical poses.
function perform(id,t,R,L){
 const ease=(a,b)=>step(t,a,b);
 const env=(a,b,c,d)=>ease(a,b)*(1-ease(c,d));
 const pulse=(a,b,c)=>env(a,b,b,c);
 const h=env(0,.32,.67,1),body=env(0,.36,.64,.99),late=env(.045,.41,.70,1);
 const rhythm=sin(tau*t),anticipate=pulse(0,.105,.28),after=pulse(.74,.91,1);
 const p={look:0,pitch:0,roll:0,turn:0,lean:0,tilt:0,shift:0,drop:0,rise:0,depth:0,energy:h,R:neutral,L:neutral};
 const put=(arm,pose,amount=h,guide=null)=>{p[arm===R?'R':'L']=arm.arc(pose,amount,guide)};
 const relaxed=(arm,s=body)=>put(arm,arm.fk(-5.1,0,3.8,8.4,0,-4,-3,'cup'),s);
 // Contact gestures use the same head-space points as the face surface.
 // They follow head pitch and roll through the neck joint, even mid-pose.
 const facial=(arm,x,y,z,f,n,pole,shape)=>{
   const s=arm.sign;
   const orient=(x,y,z)=>Q().setFromEuler(new T.Euler(x*rad,y*rad,z*rad,'YXZ'));
   const q=orient(p.lean,p.turn,p.tilt).invert().multiply(orient(p.pitch,p.look,p.roll));
   const rot=([a,b,c])=>{const w=V(s*a,b,c).applyQuaternion(q);return [s*w.x,w.y,w.z]};
   const [a,b,c]=rot([x,y,z]);
   return arm.ik(a,1393+b,21+c,rot(f),rot(n),pole,shape);
 };
 const hip=arm=>arm.ik(146,974,54,[-.48,-.62,.66],[-.86,.39,-.35],[1,.1,-.25],'straight');
 const think=arm=>facial(arm,47,-62,117,[-.486,.86,-.097],[-.45,-.46,-.87],[.29,-1,.14],[pinch[0],[-11,3,8,6],pinch[2],pinch[3],pinch[4]]);
 const cradle=[[-43,-3,4,0,-8],[-13,1,4,1],[-11,4,7,3],[-7,8,13,5],[-2,17,19,8]];
 const scoop=arm=>arm.ik(226,1066,269,[-.77,.099,.72],[-.04,1,-.25],[.52,-1,-.07],cradle);
 const held=arm=>arm.ik(93,1161,206,[-.85,.35,.4],[-.27,.91,-.62],[.52,-1,.15],[[-28,4,12,0,-8],[-13,0,5,1],[-10,4,10,4],[-8,11,14,6],[-5,18,25,10]]);
 const both=[R,L];
 switch(id){

 case 'wave':{
   const lift=env(0,.31,.69,1),w=sin(tau*(2.76*t-.12))*env(.19,.313,.698,.834);
   // The little finger follows the wrist later than the index. Soften the
   // finger fan on each return stroke and fold it on the way down.
   const trail=sin(tau*(2.76*t-.218))*env(.189,.334,.712,.862);
   const fan=env(.125,.337,.68,.848);
   const hello=hands(cup,[[-46+4*trail,1+3*w,3,0,-10],[-20+1.7*w,-3+2*w,-2,2],[-13,2+3*w,-2,1],[-6.2,8+5*trail,4+3*trail,2],[9-3*trail,15+6*trail,7+4*trail,4]],fan);
   const a=R.ik(244+13*w,1356+6*cos(t*tau*2.76),146,[.36*w,1,.085],[.13-.205*trail,.06,1],[.49,-1,.23],hello);
   put(R,a,lift,R.high);relaxed(L,body);
   p.look=-7*late+2*rhythm*h;p.roll=6*late+1.3*w;p.pitch=3.5*pulse(.31,.48,.69);
   p.turn=-6.6*body;p.tilt=1.4*body-.8*anticipate;p.shift=15*body;p.rise=4*body-2*after;
   break;
 }
 case 'nod':{
   const nod=pulse(.115,.359,.641),rebound=pulse(.475,.678,.91);
   p.pitch=-3.7*pulse(0,.12,.235)+18*nod-3*rebound+2.3*pulse(.69,.81,1);
   p.roll=-1.4*late;p.look=2*body;p.lean=4.1*pulse(.13,.411,.8)-.6*after;
   p.drop=5*pulse(.164,.43,.77);
   for(const arm of both)put(arm,arm.fk(3.7,0,1.2,.4),pulse(.19,.498,.926));
   break;
 }
 case 'wink':{
   const tuck=pulse(.037,.326,.887),kick=pulse(.16,.405,.724);
   p.roll=-10.3*tuck+2*after;p.look=-6.5*body;p.pitch=2.7*body-4.6*kick;
   p.tilt=-2*tuck;p.turn=5.1*body;p.shift=-8*tuck;p.rise=9*kick;
   put(L,L.fk(-6.5,0,8,7,3,-6,6,'cup'),pulse(.05,.406,.903));
   put(R,R.fk(4,0,4.7,8,-2,1,-4,'cup'),pulse(.072,.476,.94));
   break;
 }
 case 'raise_hand':{
   const up=env(.019,.407,.616,.995),lift=pulse(.26,.404,.552);
   put(R,R.ik(196,1677+11*lift,78,[.054,1,0],[0,0,1],[.86,-.55,.23],'straight'),up,R.high);
   relaxed(L,late);p.look=-12*late;p.pitch=-7.1*late+1.3*after;p.roll=-3.1*h;
   p.tilt=-1.8*body+.9*anticipate;p.turn=-5.4*body;p.shift=-15*body;
   p.rise=13*up+4*lift;p.drop=6*anticipate+4*after;
   break;
 }
 case 'explain':{
   const beat=9*pulse(.24,.39,.5)-5*pulse(.44,.53,.638)+7*pulse(.53,.665,.797);
   put(R,R.ik(310+beat*1.4,1169+beat*3.4,171,[.84,.23+.021*beat,.45],[-.23,1,.06],[.09,-1,-.18],'cup'),env(0,.295,.681,1),R.forward);
   put(L,L.ik(84,1026,184,[-.78,-.31,.31],[-.4,0,-.89],[.7,-1,-.2],'cup'),env(.046,.339,.723,1),L.inward);
   p.look=-19*env(.04,.338,.465,.721)+1.8*late;p.turn=-10*body;p.roll=-3.7*h;
   p.lean=2.4*late;p.tilt=1.6*body;p.shift=13*body;p.pitch=3.65*late-.32*beat;
   break;
 }
 case 'ponder':{
   const lift=env(.012,.359,.739,.989),turn=env(.201,.51,.739,.949);
   const glance=pulse(.453,.693,.941);
   p.look=13*turn-6.1*glance;p.turn=3.4*body;p.pitch=6.4*h-8.1*turn+2.6*glance;p.roll=5.9*late;
   p.tilt=1.5*late;p.shift=9*body;p.drop=3*late;p.lean=1.26*glance;
   put(R,think(R),lift,R.inward);
   put(L,L.ik(-78,1056,168,[-.96,.21,-.19],[-.14,.75,-.62],[.73,-1,.33],'cup'),env(0,.305,.78,1),L.inward);
   break;
 }
 case 'shake_head':{
   const h2=env(0,.159,.822,1),theta=sin(tau*(1.92*t+.03))*h2;
   p.look=20.4*theta*(1-.23*t);p.roll=-3.5*theta;p.pitch=3.8*body+1.1*theta;
   p.turn=3.3*sin(tau*(1.92*t-.048))*h2;p.shift=2.6*theta;
   put(R,R.fk(1,0,1.45,4,0,0,-1,'cup'),h2);put(L,L.fk(-2,0,1.63,3.8),late);
   break;
 }
 case 'shrug':{
   const high=env(.12,.35,.48,.805),drop=pulse(.565,.764,.91);
   for(const arm of both){
     const k=arm===R?1:-1;
     put(arm,arm.ik(310+8*k,1200+29*high+22*k,142,[.91,.32+.16*high,.26],[-.35,1,.1],[.24,-1,-.16],'open'),
       arm===R?h:env(.049,.356,.731,1),arm.forward);
   }
   p.rise=20*high-4*drop;p.roll=-8.7*late;p.pitch=-3.8*h+4*drop;p.shift=-8*h;
   p.turn=6.1*body;p.tilt=-1.53*late;p.look=-8.8*body;
   break;
 }
 case 'hands_on_hips':{
   const settle=pulse(.162,.34,.49);
   put(R,hip(R),env(0,.305,.744,.995),R.fk(2,0,27,12));
   put(L,hip(L),env(.064,.366,.706,.932),L.fk(2,0,25,11));
   p.roll=4.8*late;p.turn=9.6*body;p.look=-8.3*late;p.pitch=-6.8*h+4*settle;
   const settleBack=pulse(.352,.631,.91);
   p.tilt=4*body+.67*settleBack;p.shift=26*body+3*settleBack;p.drop=7*body+6*settle;
   p.look-=5.2*settleBack;p.pitch+=1.8*settleBack;
   break;
 }
 case 'cheer':{
   const pump=pulse(.208,.403,.57)+.69*pulse(.488,.639,.819);
   put(R,R.ik(207-10*pump,1240+147*pump,157,[.09,.94,.16],[-1,.18,.23],[.58,-1,.05],'fist'),env(0,.23,.725,1),R.forward);
   put(L,L.ik(125,1073+22*pump,189,[-.62,.43,.53],[-.53,.13,-.7],[.52,-1,-.17],'fist'),body,L.forward);
   p.shift=11*body;p.turn=-6.5*h;p.roll=5.6*late;p.look=-4.5*late;
   p.pitch=4*body-8.2*pump;p.lean=3.1*body;p.rise=8*pump;
   p.drop=8*pulse(.051,.224,.334)+6*pulse(.377,.521,.626)+4*after;
   break;
 }
 case 'bow':{
   const dip=env(.095,.407,.54,.946),follow=env(.071,.398,.6,.981);
   p.lean=25.6*dip-1.25*after;p.pitch=33.2*follow-2*after;
   p.depth=-42*dip;p.drop=10*dip;p.look=-.83*h;
   for(const arm of both)put(arm,arm.fk(22.7,0,.8,2.3,-2,0,0,'straight'),env(.131,.442,.582,.983));
   break;
 }
 case 'salute':{
   const up=env(.01,.373,.625,.989);
   put(L,L.fk(-2,-1.8,.4,3.4,0,0,0,'straight'),body);
   p.shift=-4*body;p.turn=-4.3*body;p.rise=9*up;p.pitch=-5*late+3.6*pulse(.38,.5,.629);
   p.roll=1.4*body;p.look=-5.6*late;
   put(R,facial(R,127,73,122,[-.976,.264,-.127],[.11,-.78,-.59],[1,-.1,.06],'straight'),up,R.high);
   break;
 }
 case 'peace':{
   const snap=pulse(.249,.409,.55),up=env(.014,.364,.656,.994);
   put(R,R.ik(151+13*snap,1376+17*snap,147,[.17+.12*snap,1,.05],[0,.03,1],[.52,-.97,.25],'Vsign'),up,R.high);
   put(L,hip(L),body,L.fk(2,0,24,10));
   p.roll=9.6*late;p.look=-6*late;p.pitch=-2.4*h+2.1*snap;p.tilt=2.9*body;
   p.shift=17*body;p.turn=5.4*h;p.rise=5*snap;
   break;
 }
 case 'thumbs_up':{
   const up=env(.013,.33,.676,1),punch=pulse(.233,.399,.62);
   put(R,R.ik(200,1264+27*punch,286+62*punch,[.44,.02,.91],[-.91,.02,.44],[.42,-1,.06],'thumb'),up,R.forward);
   relaxed(L,body);p.turn=8.2*body;p.pitch=7.5*pulse(.235,.439,.649)-2.8*late;
   p.shift=9*body;p.tilt=-1.4*h;p.roll=-4.4*late;p.lean=3.2*punch;p.look=-6.7*late;
   break;
 }


 case 'heart':{
   const lift=env(.037,.357,.734,.969),pulse1=pulse(.361,.477,.57),pulse2=pulse(.552,.647,.729);
   const beat=pulse1+.64*pulse2;
   for(const arm of both){
     const other=arm===L?1:0;
     put(arm,arm.ik(44+5*other,1225-11*other+16*beat,205+14*beat,[-.402,.91,.10],[-.91,-.43,.1],[.82,-.93,.13],other?heartLeft:heart),lift,arm.inward);
   }
   p.look=3.6*late;p.roll=-7.6*late;p.pitch=3.2*body-2.2*beat;
   p.lean=2.2*h+2.5*beat;p.rise=4*beat;p.drop=3*anticipate;
   break;
 }
 case 'clap':{
   // Three separate contacts. The hands accelerate into contact and pause
   // for a frame before opening, instead of passing through one another.
   const hit=(a,b)=>env(a-.09,a,b,b+.116);
   const clap=hit(.305,.325)+hit(.492,.509)+hit(.68,.702);
   const beat=pulse(.251,.351,.469)+pulse(.44,.536,.654)+pulse(.63,.742,.87);
   // Rotate both hands around their shared contact centre, keeping the
   // diagonal applause pose distinct from the upright clasp.
   const angle=rad*(9.5+4.5*beat),yaw=rad*(-11-7*clap);
   const ca=cos(angle),sa=sin(angle),cy=cos(yaw),sy=sin(yaw);
   for(const arm of both){
     const l=arm===L?1:0,s=arm.sign;
     const spread=(1-clap)*(l?78:104);
     const orient=([x,y,z])=>{
       const a=ca*x-s*sa*y;
       return [cy*a+s*sy*z,s*sa*x+ca*y,cy*z-s*sy*a];
     };
     const [x,y,z]=orient([19+2*l+spread,-40-11*l+spread*.135,2-4*l]);
     const aim=orient([.055*(1-clap)-.211*clap,.953,.395+.175*(1-clap)]);
     const to=arm.ik(x,1213+y+18*beat,224+z,aim,orient([-1,0,0]),[.41,-1,.08],'prayer');
     put(arm,to,arm===R?env(0,.219,.768,.993):env(.016,.231,.78,1),arm.inward);
   }
   p.shift=-4*body;p.lean=2.3*body;p.rise=4*beat;p.pitch=1.5*h+2.4*beat;p.roll=-3.3*late;
   break;
 }
 case 'high_five':{
   const push=env(.26,.479,.553,.786),recoil=pulse(.522,.643,.764);
   const up=env(0,.332,.649,1);
   const prep=R.ik(258,1382,117,[.28,.96,-.1],[0,.14,1],[.94,-.98,.04],'open');
   const hit=R.ik(158,1431,374,[.038,1,.07],[0,-.04,1],[.27,-1,.1],'open');
   put(R,blend(prep,hit,push),up,R.high);
   put(L,L.fk(-16,0,5.4,5,7,-3,0,'cup'),env(.109,.44,.527,.901));
   p.turn=11.5*push-6*up;p.lean=7.6*push-2.5*recoil;p.roll=4*late;p.look=-8*up;
   p.shift=-12*push;p.drop=7*anticipate+4*after;p.rise=11*push;p.pitch=-5*push+2*recoil;
   break;
 }
 case 'shush':{
   const quiet=env(.041,.367,.674,.994);
   put(L,L.fk(-9.5,-6,2,7,0,0,0,'cup'),late);
   p.pitch=3.7*quiet;p.roll=-4.2*quiet;p.tilt=-1.4*h;p.look=2.1*h;
   const closer=pulse(.244,.526,.786);
   p.lean=5*late+2.6*closer;p.shift=-7*body;p.drop=5*body;p.pitch+=1.23*closer;
   p.roll+=1.9*pulse(.422,.671,.91);
   put(R,facial(R,11,-53,122,[-.095,.99,-.18],[-.98,.05,-.18],[.87,-.91,.06],'point'),quiet,R.inward);
   break;
 }
 case 'facepalm':{
   const press=env(.261,.46,.72,.963),lift=env(.013,.355,.676,.996);
   relaxed(L,h);p.pitch=14*press-4.2*pulse(.028,.214,.371);
   const exhale=pulse(.382,.665,.912);
   p.look=-5*press;p.lean=5.6*press;p.roll=-3.3*h+1.8*exhale;p.turn=-1.7*h;p.drop=7*press;p.shift=8*h;
   p.rise=-6.31*exhale;p.pitch+=3.67*exhale;
   const up=facial(R,57,57,158,[-.51,.86,-.1],[-.1,-.04,-1],[.72,-.92,.02],'open');
   const down=facial(R,46,49,137,[-.63,.77,-.075],[-.08,-.13,-.99],[.53,-1,.11],'straight');
   put(R,blend(up,down,press),lift,R.inward);
   break;
 }
 case 'cross_arms':{
   // Lead with the upper forearm. Tuck the other palm behind its elbow
   // from below, then release in reverse order to clear both cuffs.
   const foldR=env(0,.331,.717,1),foldL=env(.074,.413,.633,.935);
   const elbow=pulse(.255,.418,.573);
   const across=R.ik(133,1231,223,[-.68,.52,.63],[-.79,-.13,-.62],[.78,-.92,.07]);
   const under=L.ik(188,1001,188,[-.55,.19,.77],[-.76,.34,-.55],[.7,-1,-.06]);
   const grip=[[-15,10,15,4,-9],[-13,10+elbow,27.5,13],[-10,10.55+elbow,27.3,13.5],[-7,13+elbow,26,12],[-5,13+elbow,22,10]];
   put(R,R.ik(-93,1173+2.2*elbow,128,[-.82,.37,-.393],[.44,-.245,-.89],[.82,-1,.82],grip),foldR,across);
   const tuck=hands(cup,fist,.36);
   tuck[0]=[-10,9,11,0,-12];
   put(L,L.ik(-66,1060+3*elbow,108,[-.84,.26,-.46],[.44,.75,-.53],[.87,-1,.62],tuck),foldL,under);
   p.shift=-26*body;p.tilt=4.8*late;p.turn=-17*body;p.roll=-4.2*late;p.look=7.1*late;
   p.pitch=-4.4*h+3.2*elbow;p.drop=5*body;p.rise=5.2*elbow;
   p.turn-=2*pulse(.361,.644,.91);
   break;
 }
 case 'stretch':{
   const climb=env(.041,.389,.655,.959),sway=sin(tau*(1.59*t-.267))*env(.269,.42,.634,.816);
   for(const arm of both){
     const arc=arm.ik(142,arm===R?1666:1653,66,[-.31,.95,.11],[-.77,-.15,.55],[.98,-.62,-.01],'straight');
     const together=arm.ik(arm===R?60:66,arm===R?1684:1677,arm===R?61:79,[-.685,.725,.12],[-.63,-.5,.49],[.92,-.6,-.1],'straight');
     const up=blend(arc,together,env(.223,.409,.668,.836));
     const via=arm.ik(358,1286,139,[.63,.7,.1],[-.3,.14,.9],[.71,-1,.02],'cup');
     put(arm,up,arm===R?climb:env(.079,.413,.68,.995),via);
   }
   p.look=6*sway;p.roll=3.8*sway;p.pitch=-9.5*late+4*after;p.lean=-4.2*body;
   p.tilt=4.3*sway;p.turn=2.6*sway;p.shift=19*sway;p.rise=16*climb;p.drop=5.8*anticipate+5.2*after;
   break;
 }
 case 'yawn':{
   const sleepy=env(.07,.379,.636,.922),catchUp=env(.13,.462,.595,.805);
   put(R,R.ik(44,1373,146,[-.68,.74,-.17],[-.13,-.07,-1],[.67,-1,.11],'cup'),sleepy,R.inward);
   put(L,L.ik(337,1492,73,[.19,1,.14],[-.58,-.09,.78],[1,-.8,.07],'fist'),catchUp,L.high);
   p.look=-5.2*sleepy;p.pitch=-8*catchUp+7*pulse(.639,.804,1);p.roll=7.4*sleepy;
   const inhale=pulse(.297,.491,.726);
   p.tilt=2.26*sleepy;p.shift=15*sleepy;p.lean=-2.5*sleepy+3.1*after;p.rise=8*catchUp+5*inhale;p.drop=6*after;
   p.pitch-=2.8*inhale;p.roll+=1.3*inhale;
   break;
 }
 case 'rub_eye':{
   const rub=env(.055,.334,.701,.96);
   const cycle=(t-.23)*3.84*tau,s=sin(cycle),c=cos(cycle);
   relaxed(R,body);p.pitch=8.3*rub;p.roll=-6.7*rub;p.look=4.1*rub;
   p.lean=3.54*late;p.shift=-14*h;p.turn=4.7*h;p.tilt=-2*body;p.drop=4.6*late;
   put(L,facial(L,57+9*c,43+5*s,149+2*c,[-.48-.088*s,.81,-.3],[-.84,-.51,-.38],[.75,-.76,.17],'fist'),rub,L.inward);
   break;
 }
 case 'fix_hair':{
   const lift=env(0,.309,.712,1),comb=ease(.264,.582),release=ease(.577,.807);
   p.look=8.3*late;p.turn=3.9*body;p.roll=-4.6*body+3.2*anticipate;
   p.pitch=5.6*h-7*env(.308,.566,.661,.874);p.shift=11*h;
   const touch=facial(R,35,52,137,[-.175,.96,-.116],[-.24,-.16,-1],[.9,-.84,.05],'open');
   const part=facial(R,100,48,95,[-.27,.91,-.14],[-.65,-.13,-.78],[.99,-.63,.14],'straight');
   const fall=facial(R,108,-65,73,[-.31,.92,-.08],[-.79,-.15,-.61],[.96,-.96,.16],'cup');
   put(R,blend(blend(touch,part,comb),fall,release),lift,R.inward);relaxed(L,body);
   break;
 }
 case 'adjust_tie':{
   const set=pulse(.264,.454,.596)-.74*pulse(.479,.61,.746);
   const straighten=env(.298,.55,.707,.92);
   put(R,R.ik(62,1249+10*set,166-2*set,[-.77,.52,-.44],[-.36,-.3,-.94],[.62,-1,.535],[[-18,12,16,0,-18],[-14,7,15+7*set,6],[-10,11,21+6*set,9],[-8,15,24+4*set,11],[-4,22,30+3*set,14]]),env(.019,.302,.676,.989),R.inward);
   put(L,L.ik(69,1173-43*straighten,169-11*straighten,[-.9,.32,-.145],[-.27,-.34,-.94],[.35,-1,.38],[[-38,-13,8,0,-6],[-14,1,7-3*straighten,4],[-10,5,9-3*straighten,5],[-9,9,13-4*straighten,7],[-6,14,18-4*straighten,10]]),env(.061,.339,.724,.99),L.inward);
   p.turn=2.3*body;p.look=-3.9*body;p.pitch=10.4*h-5.1*straighten;p.roll=2.8*late;
   p.rise=4*set;p.shift=-5*h;p.tilt=-.81*h;
   break;
 }
 case 'check_time':{
   const tilt=env(.249,.456,.604,.761),tap=pulse(.449,.571,.69);
   put(L,L.ik(14,1173+39*tilt,231,[-.94,-.17,.08],[-.09,-.89,.368],[.85,-.35,-.15],'cup'),env(0,.309,.695,1),L.inward);
   // Tap the cuff with the pad of the index finger. The other curled
   // fingers clear the back of the raised hand throughout the approach.
   const touch=[point[0],[-4,1,-1,-1],point[2],point[3],point[4]];
   const aim=[-.84+.032*tap,-.51+.02*tap,-.18-.159*tap];
   put(R,R.ik(62-25*tap,1306-39*tap,291-9*tap,aim,[.1,-.3,-.94],[1,.12,.23],hands(point,touch,tap)),env(.099,.424,.644,.955),R.inward);
   p.look=6*tilt;p.pitch=15*tilt+3*body;p.roll=-3.35*late;p.turn=5.2*body;
   p.lean=4.5*body;p.shift=-8.3*body;p.drop=3*tilt;
   break;
 }
 case 'look_left':case 'look_right':{
   const d=id==='look_left'?-1:1;
   const watch=env(.014,.272,.663,.941),follow=env(.09,.418,.657,1);
   p.look=d*(52*watch+5*pulse(.116,.298,.472)-2*after);
   p.turn=d*18.5*follow;p.pitch=-2.1*watch+4.8*pulse(.448,.606,.747);
   p.roll=-2.3*d*watch;p.shift=16*d*follow;p.tilt=-1.1*d*body;p.drop=3*follow;
   put(d<0?R:L,(d<0?R:L).fk(-8,0,3,5,3,1,-1,'cup'),late);
   put(d<0?L:R,(d<0?L:R).fk(5.7,0,2,4.4),follow);
   break;
 }
 case 'listen':{
   const cupEar=env(.011,.342,.703,.98),turn=env(.094,.408,.732,.969);
   put(R,R.ik(120,1379,48,[-.28,.95,-.04],[-.56,-.19,.86],[1,-.71,.07],'cup'),cupEar,R.high);
   put(L,L.fk(-7,0,5,3,-3,1,2,'cup'),body);
   p.look=14.5*turn;p.turn=6*body;p.roll=-7*turn;p.pitch=2.6*late;
   const listen=pulse(.361,.562,.78),hear=pulse(.489,.696,.853);
   p.lean=5.3*turn+2.9*listen;p.tilt=4.1*body+.92*listen;p.shift=11.4*body;p.drop=4.3*body;
   p.pitch+=2.55*listen;p.look+=4.2*hear;p.roll+=1.15*listen;
   break;
 }
 case 'tilt_head':{
   const tip=env(.037,.376,.613,.965);
   const query=pulse(.27,.429,.687),reply=pulse(.451,.667,.864);
   p.roll=12.2*tip-2.1*after+1.7*query-1.1*reply;p.look=-7*late+3.5*reply;p.pitch=2.7*h-1.7*query;p.shift=9*body;
   p.tilt=1.4*h;p.turn=3.27*body;p.rise=3.1*late;
   put(R,R.fk(1.8,0,2,1,-3,0,1,'cup'),late);
   put(L,L.fk(-4,0,1.5,6,0,0,-2),body);
   break;
 }

 case 'point_left':case 'point_right':{
   const left=id==='point_left',arm=left?R:L,other=left?L:R,d=left?-1:1;
   const push=pulse(.235,.384,.567),lead=env(.009,.276,.628,.939);
   const target=arm.ik((left?519:502)+9*push,1291+14*push,103,[1,.03,.03],[.09,-.92,.4],[.09,-1,.03],'point');
   put(arm,target,env(.067,.377,.711,1),arm.ik(332,1177,155,[.9,.17,.34],[.11,-.59,.77],[.11,-1,-.17]));
   put(other,hip(other),env(.026,.365,.686,.934),other.fk(0,0,19,11));
   p.look=d*(37*lead-11*pulse(.41,.663,.835));p.turn=d*11.8*body;p.roll=-3.4*d*late;
   p.pitch=-1.4*h+2.6*push;p.tilt=-2.2*d*body;p.shift=12*d*body;p.rise=5*push;
   break;
 }
 case 'point_up':{
   const punch=pulse(.29,.417,.628),hold=env(.028,.371,.69,.997);
   put(R,R.ik(293,1573+42*punch,103,[.16,.987,.032],[.06,0,.99],[.96,-.85,.15],'point'),hold,R.high);
   relaxed(L,late);
   p.pitch=-10.7*late;p.look=-22.3*body;p.turn=-7.3*h;p.roll=-4*h;
   p.tilt=-1.9*h;p.shift=-14*h;p.rise=9*hold+4*punch;p.drop=5*anticipate;break;
 }
 case 'point_down':{
   const jab=pulse(.178,.323,.449)+.88*pulse(.4,.557,.727),down=env(.001,.229,.738,.979);
   put(L,L.ik(276,980-74*jab,143,[.053,-1,.094],[-.19,-.05,.97],[.964,-.03,-.44],'point'),down,L.fk(7,0,24,24,0,39,0));
   put(R,R.fk(-10,0,4,6,-3,0,0,'cup'),late);
   p.look=19.2*h;p.pitch=12.4*late+1.65*jab;p.roll=4.8*late;p.turn=8.1*body;
   p.tilt=-3.33*h;p.lean=4.1*body;p.shift=-8*body;p.drop=5*jab;break;
 }
 case 'idea':{
   const spark=env(.373,.576,.732,1),beat=pulse(.44,.581,.691);
   const raise=R.ik(177,1392+49*beat,131,[.06,1,-.04],[.07,0,.99],[.77,-1,.06],'point');
   put(R,blend(think(R),raise,spark),env(0,.266,.724,1),R.inward);
   put(L,L.ik(142,1101+49*spark,196,[-.45,.68,.62],[-.47,-.39,-.86],[.55,-1,-.35],'fist'),h,L.forward);
   p.roll=6.4*h-11.4*spark;p.look=8.4*h-17.5*spark;p.pitch=5.5*h-11*spark;
   p.turn=-4.1*spark;p.shift=8*h-14*spark;p.drop=5*h-4*spark;p.rise=12*beat;
   break;
 }
 case 'beckon':{
   const up=env(.005,.278,.707,.995);
   const curl=pulse(.234,.34,.472)+pulse(.426,.549,.663)+.73*pulse(.606,.711,.819);
   const fingers=hands('open','fist',.73*curl);fingers[0]=cup[0];
   put(R,R.ik(244,1214+29*curl,281-52*curl,[-.12,.26+.79*curl,.88-.62*curl],[-.15,.94-.51*curl,-.33-.52*curl],[.53,-1,.02],fingers),up,R.forward);
   put(L,hip(L),body,L.fk(1,0,19,11));
   p.look=-6.6*body;p.roll=-4.2*late;p.turn=5.8*body;p.pitch=1.6*h+2.3*curl;
   p.tilt=-1.9*body;p.lean=2.45*body;p.shift=-9*body;p.rise=3.35*curl;
   break;
 }
 case 'stop_palm':{
   const stop=env(0,.259,.701,1),brace=pulse(.112,.279,.426);
   const relax=pulse(.336,.628,.899);
   put(L,L.ik(178,1282+9*brace-15*relax,363+22*brace-13*relax,[.038,.982,.16],[0,-.05,1],[.22,-1,-.11],'open'),stop,L.forward);
   put(R,R.fk(-12.5,-4,5.2,8,-4,0,0,'cup'),body);
   p.look=-4.2*h;p.roll=2.3*late;p.pitch=2.7*h;p.turn=-9.34*body;
   p.lean=-3.2*brace;p.shift=-13*body;p.depth=-11*body;p.drop=6*body;p.pitch+=2.8*relax;
   break;
 }
 case 'present':{
   const openOut=ease(.224,.525);
   for(const arm of both){
     const s=arm===R?1:-1;
     const center=arm.ik(119,1091,262,[-.21,.13,.95],[-.18,.93,-.18],[.37,-1,-.27],'cup');
     const show=arm.ik(321,1156+10*s,197,[.64,.11,.6],[-.20,.99,.07],[.43,-1,-.08],'open');
     put(arm,blend(center,show,openOut),arm===R?env(0,.24,.681,.958):env(.03,.269,.724,.999),arm.forward);
   }
   p.pitch=7.2*pulse(.051,.307,.574)-3.1*pulse(.456,.619,.819);p.roll=3.4*late;
   p.look=12.3*pulse(.038,.28,.54)-13.8*pulse(.366,.601,.813);p.turn=3.5*rhythm*h;
   p.lean=3.8*body;p.rise=5*late;p.shift=4.8*rhythm*h;
   break;
 }
 case 'apologize':{
   const clasp=env(0,.293,.742,1),bow=env(.24,.48,.576,.83);
   for(const arm of both){
     const y=arm===R?1227:1216;
     put(arm,arm.ik(arm===R?19.2:21.2,y+16*bow,194,[-.217,.973,.011],[-1,0,0],[.81,-1,.23],'prayer'),clasp,arm.inward);
   }
   p.pitch=7*clasp+16*bow;p.lean=13.5*bow;p.depth=-19*bow;p.drop=9*bow;p.rise=4*clasp;
   break;
 }
 case 'surprised':{
   const caught=env(.008,.313,.55,.993),spring=pulse(.05,.287,.453);
   for(const arm of both){
     const k=arm===R?1:-1;
     put(arm,arm.ik(151+34*spring,1260+k*29+81*spring,203,[.19*k,.99,.17],[-.44,0,.89],[.69,-.92,-.13],'open'),
       arm===R?caught:env(.024,.324,.586,.989),arm.forward);
   }
   p.look=-7.3*late;p.roll=-4.1*spring;p.pitch=-7.1*spring+2.5*pulse(.299,.473,.74);
   p.lean=-5.9*caught-2.4*spring;p.turn=3.56*caught;p.depth=-12*caught;
   p.drop=12*pulse(.202,.381,.64);p.rise=14.7*spring;p.shift=9*caught;break;
 }
 case 'laugh':{
   const cover=env(.017,.316,.766,.993),shake=sin(t*tau*4.33)*env(.202,.36,.711,.836);
   put(L,L.ik(44,1371+2*shake,148,[-.74,.706,-.12],[-.05,-.16,-1],[.62,-1,.11],'cup'),cover,L.inward);
   put(R,R.ik(79,1029,165,[-.917,.18,-.052],[-.04,.08,-1],[.614,-1,-.02],'straight'),body,R.inward);
   p.look=-5.7*body;p.roll=5.7*late;p.pitch=3.2*cover+1.86*shake;
   p.lean=4.7*cover+1.31*shake;p.tilt=2.4*body;p.turn=-4.2*body;p.shift=8.4*body;p.rise=4.6*shake;
   break;
 }
 case 'blush':{
   const cover=env(.062,.35,.728,1),peek=pulse(.47,.638,.736);
   for(const arm of both){
     const k=arm===R?1:-1;
     put(arm,arm.ik(63+7*peek,1377-14*peek+7*k,146,[-.274,.96,-.13],[-.48,-.08,-.89],[.46,-1,.16],'straight'),
         arm===R?cover:env(.012,.318,.686,.961),arm.inward);
   }
   p.look=-5.3*late;p.roll=5.9*body;p.pitch=10.6*cover-7.5*peek;p.lean=4.6*cover;
   const shy=pulse(.279,.485,.675);
   p.turn=-4.3*body;p.tilt=2.7*late+.68*shy;p.shift=14*body;p.drop=7*cover;p.rise=5.2*peek;
   break;
 }
 case 'sigh':{
   const breath=pulse(.01,.246,.527),fall=env(.288,.543,.682,.977);
   put(R,R.ik(65,1198+63*breath-42*fall,173,[-.568,.726,-.14],[-.19,-.23,-1],[.63,-1,.07],'straight'),env(.011,.272,.443,.794),R.inward);
   put(L,L.fk(4,0,1.7,1.3,-2),fall);
   p.pitch=-8.7*breath+14.5*fall;p.roll=5.1*fall;p.look=8.5*late;p.turn=3.5*late;
   p.lean=-3.2*breath+5.3*fall;p.rise=12.4*breath-5*fall;p.drop=8.7*fall;p.shift=8*fall;
   break;
 }
 case 'victory':{
   const up=env(.052,.389,.706,.963),pulseA=pulse(.178,.354,.54),pulseB=pulse(.505,.628,.737);
   for(const arm of both){
     const k=arm===R?1:-1;
     const punch=pulseA+.68*pulseB;
     put(arm,arm.ik(346-13*punch,1487+85*punch+15*k,123,[.44,.87,.13],[-.35,.19,.84],[.99,-.82,.14],'fist'),
       arm===R?up:env(.086,.418,.733,.995),arm.high);
   }
   p.pitch=-7.6*up;p.roll=-3.7*up;p.look=5.8*late;p.turn=3.1*h;
   p.rise=12*pulseA+9*pulseB;p.drop=10*anticipate+8*pulse(.365,.506,.612)+7*after;
   p.shift=6*pulseA-9*pulseB;
   break;
 }
 case 'balance':{
   const reach=env(.052,.326,.703,.964),sway=sin((t-.065)*tau)*env(.014,.21,.778,1);
   for(const arm of both){
     const k=arm===R?1:-1;
     put(arm,arm.ik(arm===R?545:529,1252+34*k*sway,52,[.94,.23*k*sway,.09],[.11,-.95,.17],[.08,-.99,-.1],'open'),
        arm===R?reach:env(0,.296,.732,1),arm.fk(2,0,41,8));
   }
   p.roll=6.1*sway;p.look=11*rhythm*h;p.pitch=6.1*late;p.turn=5.5*rhythm*h;
   p.shift=26*sway;p.tilt=-5.7*sway;p.lean=2.5*h;p.drop=4*h;
   break;
 }
 case 'dance':{
   const gate=env(0,.224,.789,1),s=sin((t-.07)*tau*2.29)*gate,c=cos((t-.07)*tau*2.29)*gate;
   const bounce=sin(tau*(4.58*t+.10))*gate;
   for(const arm of both){
     const dir=arm===R?1:-1;
     const up=arm.ik(282,1431,132,[.33,.94,.12],[-.17,.16,.902],[.74,-1,.19],'fist');
     const tucked=arm.ik(144,1074,148,[-.52,.26,.81],[-.79,-.26,-.54],[.75,-1,-.28],'fist');
     put(arm,blend(tucked,up,.5+.5*dir*s),gate,arm.forward);
   }
   p.look=12*c;p.pitch=-2.64*gate+2.83*bounce;p.roll=-5.5*s;p.turn=8.9*c;
   p.tilt=-5.7*s;p.shift=38*s;p.drop=13.8*gate+6.8*bounce+6.5*s*s;p.rise=3.4*c;
   const stepFoot=(n,dir)=>{
     const f=env(n-.106,n-.025,n+.025,n+.106);
     const lift=sin(PI*f);
     const m=p.feet[dir<0?'R':'L'];
     m.x+=dir*76*f;m.z+=31*f;m.y+=37*lift;m.yaw+=dir*14*f;m.pitch+=4*lift;
   };
   p.feet={R:{x:0,y:0,z:0,pitch:0,yaw:0},L:{x:0,y:0,z:0,pitch:0,yaw:0}};
   stepFoot(.181,-1);stepFoot(.397,1);stepFoot(.616,-1);stepFoot(.824,1);
   p.step=gate;if(!gate)p.feet=null;
   break;
 }
 case 'welcome':{
   const out=env(.081,.428,.74,.995),bow=pulse(.018,.232,.45);
   for(const arm of both){
     const near=arm.ik(112,1087,211,[-.54,.34,.76],[-.36,.67,.19],[.63,-1,.04],'cup');
     const wide=arm.ik(443,1167,188,[.82,.31,.47],[-.38,.78,.31],[.56,-1,.02],'open');
     put(arm,blend(near,wide,ease(.207,.536)),arm===R?env(.011,.251,.697,.947):env(.058,.29,.729,.98),arm.forward);
   }
   p.pitch=8.3*bow-3.7*out;p.lean=5.7*bow-1.8*out;p.roll=3.4*late;
   p.look=-6*rhythm*h;p.rise=7.4*out;p.drop=5.4*bow;
   break;
 }
 case 'farewell':{
   const lift=env(.069,.341,.77,1),wave=sin(tau*(2.136*t-.192))*env(.189,.349,.737,.868);
   put(L,L.ik(349+28*wave,1466-21*wave,103,[.174+.44*wave,1,.073],[-.14,.08,1],[.87,-.86,.16],'open'),lift,L.high);
   put(R,R.ik(73,1126,164,[-.81,.38,-.06],[-.14,-.21,-.97],[.68,-1,-.14],'cup'),body,R.inward);
   p.look=17.4*late;p.pitch=7.4*pulse(.042,.197,.344)-3.4*lift;p.roll=-5.7*late;
   p.lean=4.3*pulse(.067,.215,.355);p.turn=10.8*body;p.tilt=-2.6*late;p.shift=-14.3*body;
   p.rise=6.3*lift;p.drop=5.6*anticipate;break;
 }
 case 'reach':case 'offer':case 'store':case 'return_file':{
   // Lift the payload, settle in front of the lapel. All reverse transitions
   // start at this exact same wrist, fingers, elbow, head and foot frame.
   const rising=id==='reach',offer=id==='offer',down=id==='store';
   const grip=rising?ease(.404,.957):1-ease(.006,.463);
   const extension=rising?ease(0,.475):1-ease(.531,1);
   const out=extension*(1-grip);
   let goal=scoop(R);
   if(offer)goal=R.ik(90,1115,331,[-.70,.28,.88],[-.23,1,-.17],[.53,-1,-.36],cradle);
   if(down)goal=R.ik(164,945,144,[-.48,-.65,.44],[-.55,.42,-.75],[.67,-.22,-.79],'pinch');
   put(R,blend(goal,held(R),grip),extension,blend(R.forward,goal,.29));
   const assist=offer?env(.002,.292,.582,.979):0;
   const counter=L.fk(-6,0,4,8,0,0,-2,'cup');
   const carry=L.ik(86,1125,336,[-.71,.26,.85],[-.23,1,-.19],[.53,-1,-.36],cradle);
   put(L,blend(counter,carry,assist),extension);
   p.look=-8*grip+(down?-17:offer?0:-16)*out;p.turn=4*grip+(down?-6:offer?0:7.8)*out;
   p.pitch=9*grip+(down?16:offer?8:12)*out;p.roll=2.8*grip+(down?4:offer?0:3.6)*out;
   p.lean=1.6*grip+(down?7:offer?6.4:10.7)*out;p.tilt=.7*grip+(offer?0:2.2)*out;
   p.shift=4*grip-(offer?0:11)*out;p.drop=3*grip+(down?12:offer?5:10)*out;
   p.energy=extension;
   break;
 }
 case 'idle':case 'idle_breathe':{
   const breath=(1-cos(t*tau))*.5,k=id==='idle'?1:1.63;
   p.rise=2.5*breath*k;p.lean=-.34*breath*k;p.pitch=-.63*breath*k;
   p.roll=.38*breath;p.shift=1.25*rhythm*h;p.turn=.82*rhythm*h;
   for(const arm of both)put(arm,arm.fk(-.64,0,.43,1.01),breath*k*.77);
   p.energy=.14*h;break;
 }
 case 'idle_study':{
   const a=env(.04,.359,.6,.965);
   const scan=pulse(.261,.516,.79);
   p.look=-12*a+2.2*after-4.4*scan;p.pitch=5.7*late+1.44*scan;p.roll=2.3*h;p.turn=-3.1*late;
   p.lean=.83*h;p.tilt=.65*h;p.rise=2.2*pulse(0,.334,.777);
   put(R,R.fk(1,0,1.3,4.5,0,0,-2,'cup'),a);p.energy=.34*h;break;
 }
 case 'idle_shift':{
   p.shift=-14.5*body;p.drop=3.1*body;p.tilt=-1.5*body;p.turn=3.4*body;
   p.roll=-2.35*late;p.look=-6.7*late;p.pitch=1.55*rhythm*h;p.rise=2*pulse(.18,.55,.939);
   put(L,L.fk(-2.4,0,2.1,4.2,0,0,0,'cup'),late);put(R,R.fk(2.2,0,.9,1.8),h);p.energy=.27*h;break;
 }
 default: throw Error('Unknown Amadeus performance '+id);
 }
 return p;
}


// Keep the coat's original fabric coordinates. A rigid cap supports the upper
// arm as it clears the shoulder. Around the elbow, a sequence of narrow rings
// carries the cross-section along the bend, instead of interpolating the two
// antiparallel rotation matrices through a collapsed sleeve. Armature, hands,
// and sleeve opening retain the same lengths and attachment points.
const fitted=new WeakSet();
export function fitSleeves(root){
 if(fitted.has(root))return;
 const bundles=new Map();
 root.traverse(m=>{
   const b=m.skeleton?.bones;
   if(!m.isSkinnedMesh||b?.length!==4||!/^Shoulder_[RL]$/.test(b[1].name)||!/^Elbow_[RL]$/.test(b[3].name))return;
   if(!bundles.has(m.skeleton))bundles.set(m.skeleton,[]);
   bundles.get(m.skeleton).push(m);
 });
 for(const [source,parts] of bundles){
   const [anchor,shoulder,,elbow]=source.bones;
   const side=shoulder.name.slice(-1),pivot=elbow.position.clone();
   const bones=[],inverses=[],rows=[];
   const add=(y,joint,inverse)=>{rows.push(y);bones.push(joint);inverses.push(inverse.clone())};
   const addDriver=(y,name,parent,offset,inverse,drive)=>{
     const joint=new T.Bone();joint.name='Drape_'+side+'_'+name;
     joint.position.copy(offset);parent.add(joint);
     joint.updateMatrix=function(){drive(this);T.Object3D.prototype.updateMatrix.call(this)};
     add(y,joint,inverse);
   };
   const [,shoulderInv,,elbowInv]=source.boneInverses;
   const angle=()=>2*Math.acos(min(1,abs(shoulder.quaternion.w)));
   const bend=()=>1-elbow.quaternion.w*elbow.quaternion.w;
   addDriver(1.31,'Cap',anchor,shoulder.position,shoulderInv,j=>{
     j.quaternion.slerpQuaternions(I,shoulder.quaternion,.98*step(angle(),.071,1.31));
   });
   add(1.247,shoulder,shoulderInv);
   const shaft=pivot.clone().multiplyScalar(.46);
   addDriver(1.186,'Upper',shoulder,shaft,new T.Matrix4().makeTranslation(-shaft.x,-shaft.y,-shaft.z).multiply(shoulderInv),j=>{
     const raised=step(angle(),.24,1.53);
     j.scale.set(1+.124*raised,1,1+.036*raised);
   });
   add(1.122,shoulder,shoulderInv);
   for(const d of [.047,.036,.025,.016,.008,0,-.008,-.016,-.025,-.036,-.047]){
     const r=step(d,-.054,.054),m=1-r,bias=4*r*m;
     const axis=V(0,d,0),tmp=V(),arc=V();
     addDriver(1.064+d,'Fold'+Math.round(d*1000),shoulder,pivot,elbowInv,j=>{
       const be=bend();
       j.quaternion.slerpQuaternions(I,elbow.quaternion,m);
       j.scale.set(1+.14*bias*be,1,1+.048*bias*be);
       // Set the section centre independently of its normal. The correction
       // rounds the outer elbow and leaves fabric for the compression fold.
       arc.set(0,1,0).applyQuaternion(elbow.quaternion);
       tmp.copy(axis).applyQuaternion(j.quaternion);
       j.position.copy(pivot).sub(tmp).addScaledVector(axis,r).addScaledVector(arc,d*m);
       arc.y-=1;j.position.addScaledVector(arc,-.004*bias*be);
     });
   }
   add(1.006,elbow,elbowInv);
   const palette=new T.Skeleton(bones,inverses);
   const mapped=new Map();
   for(const part of parts){
     const g=part.geometry;
     if(!mapped.has(g)){
       const copy=g.clone(),p=g.attributes.position,idx=copy.attributes.skinIndex,w=copy.attributes.skinWeight,v=V();
       for(let i=0;i<p.count;i++){
         const y=v.fromBufferAttribute(p,i).applyMatrix4(part.bindMatrix).y;
         let a=0;while(a<rows.length-2&&y<rows[a+1])a++;
         const b=a+1,t=sat((rows[a]-y)/(rows[a]-rows[b]));
         idx.setXYZW(i,a,b,0,0);w.setXYZW(i,1-t,t,0,0);
       }
       mapped.set(g,copy);
     }
     part.geometry=mapped.get(g);part.bind(palette,part.bindMatrix);part.frustumCulled=false;
   }
 }
 if(bundles.size)fitted.add(root);
}
// All public clips and idles meet the exact rest pose at both ends. A frame's
// head rotation is absolute in the stage, independent of the upper-body lean.
export function createActing({root,headJoint,spine,legs}){
 fitSleeves(root);
 rigLeft(root);
 rigPalms(root);
 sculptHands(root);
 const R=armRig(root,'R'),L=armRig(root,'L');
 const letter=makeLetter(root,R.wrist);
 const shoes=legs&&['R','L'].map(side=>{
   const ankle=legs.feet[side],cuff=ankle.children.find(o=>o.name==='Boot_cuff');
   const knee=ankle.parent,hip=knee.parent;
   const upper=knee.position.clone(),lower=ankle.position.clone();
   const rest=upper.clone().add(lower).normalize();
   const pole=upper.clone().addScaledVector(rest,-upper.dot(rest));
   const radius=pole.length(),lateral=pole.dot(V(1,0,0).projectOnPlane(rest).normalize());
   // Tiny in-place bends should project the knees forward, not sideways.
   // Use knee flexion rather than displacement from the rest ankle as the
   // pole blend. This also prevents a sidestep from repeatedly switching its
   // knee direction while a foot is already planted.
   const balanceKnee=w=>{
     const foot=hip.quaternion.clone().multiply(knee.quaternion).multiply(ankle.quaternion);
     const line=ankle.position.clone().applyQuaternion(knee.quaternion).add(knee.position).applyQuaternion(hip.quaternion);
     const d=line.length(),u=knee.position.lengthSq(),v=ankle.position.lengthSq();
     const h=(u-v+d*d)/(2*d);line.normalize();
     const flex=sqrt(max(0,u-h*h));
     const outward=(side==='R'?-1:1)*(.018+.034*(w||0));
     const x=flex<radius?lateral*flex/radius:lateral+outward*(flex-radius);
     const lateralAxis=V(1,0,0).projectOnPlane(line).normalize();
     const forward=line.clone().cross(lateralAxis);
     const joint=line.clone().multiplyScalar(h).addScaledVector(lateralAxis,x)
       .addScaledVector(forward,sqrt(max(0,flex*flex-x*x)));
     hip.quaternion.setFromUnitVectors(upper.clone().normalize(),joint.clone().normalize());
     const shin=line.multiplyScalar(d).sub(joint).normalize().applyQuaternion(hip.quaternion.clone().invert());
     knee.quaternion.setFromUnitVectors(lower.clone().normalize(),shin);
     ankle.quaternion.copy(hip.quaternion).multiply(knee.quaternion).invert().multiply(foot);
   };
   return {ankle,cuff,balanceKnee};
 });
 const plant=p=>{
   if(!legs)return;
   const foot=(side,x,z)=>{
     const m=p.feet?.[side]||{};
     return {x:(x+(m.x||0)-p.shift)*.001,y:(74+(m.y||0)+p.drop)*.001,z:(z+(m.z||0)-p.depth)*.001,
             yaw:(m.yaw||0)*rad,pitch:(m.pitch||0)*rad};
   };
   legs.update(p.shift||p.depth||p.drop||p.feet?{R:foot('R',-67,-13),L:foot('L',63,7)}:null);
   for(const {ankle,cuff,balanceKnee} of shoes){
     if(p.shift||p.depth||p.drop||p.feet)balanceKnee(p.step);
     if(cuff)cuff.quaternion.copy(ankle.quaternion).invert().slerp(I,.22);
   }
 };
 function apply({id='idle',t=0}={}){
   if(!Number.isFinite(t))throw Error('Invalid Amadeus time');
   const p=perform(id,sat(t),R,L);
   const {look,pitch,roll,turn,energy}=p;
   root.position.set(p.shift*.001,-p.drop*.001,p.depth*.001);
   spine.position.y=p.rise*.001;
   spine.rotation.set(p.lean*rad,turn*rad,p.tilt*rad,'YXZ');
   headJoint.quaternion.copy(spine.quaternion).invert().multiply(Q().setFromEuler(new T.Euler(pitch*rad,look*rad,roll*rad,'YXZ')));
   R.apply(p.R);L.apply(p.L);plant(p);
   root.updateMatrixWorld(true);
   letter(id,t);
   const palm=V(.016,-.033,-.003).applyMatrix4(R.wrist.matrixWorld).toArray();
   return {look,pitch,roll,turn,lean:p.lean,tilt:p.tilt,energy,palm};
 }
 const reset=()=>apply({id:'idle',t:0});
 return {apply,reset};
}
