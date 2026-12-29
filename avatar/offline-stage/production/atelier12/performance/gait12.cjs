'use strict';
// Contact-space walks. The host's distance quantum describes the final
// destination, not how far a boot should travel in a single swing.
const {PI,cos,sin,abs,sign,min,max,hypot,round,sqrt}=Math;
const rad=PI/180,clamp=x=>max(0,min(1,x)),mix=(a,b,t)=>a+(b-a)*t;
const rise=(x,a=0,b=1)=>{const s=clamp((x-a)/(b-a));return s*s*(3-2*s)};
const bell=(t,s)=>Math.exp(-(t*t)/(s*s));
const dir=k=>k==='R'?-1:1;
const opposite=k=>k==='R'?'L':'R';
const neutral=(key,x=0)=>({x:x+(key==='L'?.063:-.067),z:key==='L'?.007:-.013,yaw:0,pitch:0,lift:0});
const count=[0,2,4,4,4,6,6],body=[0,14,26,76,82,84,86],eyes=[0,37,49,81,84,84,85];
const durations=[0,45,68,66,72,83,89].map(n=>n/30);
const locations=[null,[],[.636,.365],[.294,.673],[.254,.641],[.174,.369,.581,.801],[.153,.356,.572,.793]];
const plans=new Map();
function travel(xs,q){
 q=max(0,min(xs.length-1,q));
 const j=min(xs.length-2,Math.floor(q)),u=q-j;
 const slope=i=>{
   if(!i||i>=xs.length-1)return 0;
   const a=xs[i]-xs[i-1],b=xs[i+1]-xs[i];
   return a*b>0?2*a*b/(a+b):0;
 };
 return xs[j]+rise(u)*(xs[j+1]-xs[j])+u*(1-u)*((1-u)*slope(j)-u*slope(j+1));
}
function swing(a,b,u,far,first,last,n){
 if(u<=0)return a;
 if(u>=1)return b;
 const x=rise(u,.046,.952),wave=sin(PI*u)**2;
 const reach=clamp(hypot(b.x-a.x,b.z-a.z)/.54);
 const weight=.36+.64*reach;
 // Roll off the toe and lead into the next heel. A separate foot
 // clearance arc leaves the long front of the boot above the floor.
 const pitch=weight*wave*(.18*cos(PI*(u-.09))+.058);
 const pin=pitch>=0?.151:-.057;
 const lift=.074*(cos(pitch)-1)+pin*sin(pitch)+(.014+.019*reach)*wave;
 const roll=pin*(1-cos(pitch))+.074*sin(pitch);
 // Turn the trailing foot early, the outer toe only after it passes.
 const yaw=mix(a.yaw,b.yaw,!b.yaw&&far?rise(u,.30,.97):rise(u,.012,.853));
 const wrap=(n<=2?.012:far?.030:.028)+(first||last?0:.005);
 return {x:mix(a.x,b.x,x)+roll*sin(yaw*rad),z:mix(a.z,b.z,x)+(far?-1:1)*wrap*wave+roll*cos(yaw*rad),pitch,yaw,lift};
}
function choreograph(steps,unit,design,height){
 const d=sign(steps),n=abs(steps),L=n*unit,N=count[n],end=d*L,m=round(30*durations[n]);
 const first=d===1?'L':'R',other=opposite(first);
 const keys=[{L:neutral('L'),R:neutral('R')}],centre=[0];
 for(let i=0;i<N;i++){
   const k=i%2?other:first;
   const f=i>=N-2?neutral(k,end):{
      x:end*locations[n][i],z:n===2?(k===first?-.022:.026):k===first?-.056:.058,
      yaw:d*(n===2?19:i===0?64:i===N-3?63:87),pitch:0,lift:0
   };
   const pos={...keys[i],[k]:f};
   keys.push(pos);
   centre.push((pos.L.x+pos.R.x)*.5+.002);
 }
 const begin=.33,tail=.31,finish=N+begin+tail;
 const turn=q=>rise(q,-.17,min(1.98,N*.49))*rise(N-q,.16,min(2.07,N*.50));
 const look=q=>rise(q,-.31,min(1.12,N*.40))*rise(N-q,.39,min(2.31,N*.61));
 const low=[],poses=[];
 for(let i=0;i<=m;i++){
   const u=i/m,q=u*finish-begin;
   const j=min(N-1,max(0,Math.floor(q))),f=q-j;
   const k=j%2?other:first,support=opposite(k);
   const world={...keys[j],[k]:swing(keys[j][k],keys[j+1][k],(f-.032)/.914,k===first,j===0,j===N-1,n)};
   const stride=n===1?.53:n===2?.76:1;
   const active=rise(q,-.30,.69)*rise(N-q,-.30,.61);
   const drive=stride*active,beat=sin(PI*(q+.084)),yaw=d*body[n]*turn(q),h=yaw*rad;
   const xp=travel(centre,(q+.074)*(N/(N+.015)));
   const depth=active*(.023*beat*sin(abs(h))-.008*cos(h)-.004);
   let lowest=0;
   const local={};
   for(const side of ['R','L']){
     const w=world[side],x=w.x-xp,z=w.z-depth;
     const px=cos(h)*x-sin(h)*z,pz=sin(h)*x+cos(h)*z;
     const span=(px-(side==='L'?.057:-.061))**2+(pz-.013)**2;
     lowest=max(lowest,.804-w.lift-sqrt(max(.1,.804**2-span)));
     local[side]={x,y:.074+w.lift,z:w.z,pitch:w.pitch,heading:w.yaw*rad};
   }
   low.push(lowest);
   const opposing=Math.tanh(((world.R.x-world.L.x)*sin(h)+(world.R.z-world.L.z)*cos(h)+.020)/.267);
   const swingArm=-.301*drive*opposing+.037*d*beat*drive;
   const turnRate=d*body[n]*(turn(q+.155)-turn(q-.155))*rad;
   const weight=-d*beat*active;
   const targets={mode:'stance',i,x:0,depth,...local,drop:0,active,arm:swingArm,
     twist:.38*turnRate-.077*drive*opposing,
     lean:.030*drive+.021*stride*bell(q-.32,.52)*active,sway:-.018*weight-.005*drive*d,
     relax:.76*active,spread:.014*drive,breath:.57*active*sin(2*PI*u),
     bias:-.082*drive,carry:{R:drive*(-.163+.057*opposing),L:drive*(-.141-.054*opposing)},curl:.85*active,
     tie:drive*(5.6*d+3.8*opposing)-14*turnRate};
   poses.push({yaw,look:d*eyes[n]*look(q),targets,phase:(q+begin)*.5,step:drive,
     travel:xp,distance:xp*design/height,support,world,x:0,
     drag:d*1.08*(turn(q)-turn(q-.46)),roll:.69*weight-.48*drive*d,
     glance:d*(.26*drive+.73*rise(q,-.33,.06)*rise(q,1.42,.20)),
     pitch:-.81*drive+.39*active*sin(PI*2*(q-.10))+.93*active*bell(q-.31,.44),
     smile:active*.27,blink:.96*bell(q-(N-.54),.138)*active});
 }
 for(let i=0;i<=m;i++){
   const p=poses[i],q=i/m*(N+begin+tail)-begin;
   const at=j=>low[min(m,max(0,j))];
   // A smooth upper envelope prevents a single-frame knee snap when
   // the two reach limits cross. Both femurs keep their original length.
   let floor=low[i],avg=0;
   for(let j=-4;j<=4;j++){
      floor=max(floor,at(i+j)-.00081*j*j);
      avg+=at(i+j)*[1,4,9,16,20,16,9,4,1][j+4]/80;
   }
   const settle=.0012+.0024*cos(PI*(q-.07))**2;
   p.targets.drop=max(floor,avg)+settle*p.targets.active;
   if(!i||i===m){p.targets.drop=0;p.targets.active=0;p.phase=0;p.yaw=p.look=p.pitch=p.roll=p.glance=p.drag=p.step=p.blink=0;}
 }
 return poses;
}
function stride(steps,t,unit,design,height){
 const key=[steps,unit,design,height].join(':');
 if(!plans.has(key))plans.set(key,choreograph(steps,unit,design,height));
 const poses=plans.get(key);
 return structuredClone(poses[round(clamp(t)*(poses.length-1))]);
}
module.exports={durations,stride};
