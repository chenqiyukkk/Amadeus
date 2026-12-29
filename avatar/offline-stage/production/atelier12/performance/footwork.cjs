'use strict';
// Metres for distances, radians for target rotations. Only yaw, look, pitch
// and roll passed to render() are in degrees. 30 Hz, fixed world camera.
const {sin,cos,PI,sqrt,min,max,abs}=Math,rad=PI/180;
const clamp=t=>max(0,min(1,t));
const E=t=>.5-.5*cos(PI*clamp(t));
const ease=(x,a,b)=>E((x-a)/(b-a));
const mix=(a,b,t)=>a+(b-a)*t;
const sign=s=>s==='R'?-1:1;
const other=s=>s==='R'?'L':'R';
function at(s,heading,cx=0,cz=0,advance=0){
 const x=s==='R'?-.067:.063,z=(s==='R'?-.013:.007)+advance;
 return {heading,x:cx+x*cos(heading)+z*sin(heading),z:cz-x*sin(heading)+z*cos(heading)};
}
function plan(direction=-1,start=11){
 if(![-1,1].includes(direction))throw new Error('Expected direction ±1');
 const steps=[],last={R:at('R',0),L:at('L',0)};
 let clock=start;
 function swing(side,to,period=13,rise=.033,arc=.032,drive=.024){
   const from=last[side];
   const step={side,start:clock,end:clock+period-2,period,rise,arc,drive,from,to};
   step.mid=(step.start+step.end)/2;
   steps.push(step);last[side]=to;clock+=period;
 }
 function turn(delta,pairs,cx=0,cz=0,period=13){
   const lead=delta<0?'R':'L',start=last[lead].heading;
   for(let j=1;j<=pairs;j++){
     const h=start+delta*(j/pairs);
     swing(lead,at(lead,h,cx,cz),period,.033,.036,.034);
     swing(other(lead),at(other(lead),h,cx,cz),period,.030,.024,.019);
   }
 }
 function pause(n){clock+=n}
 function walk(s,count,spacing,x=0,z=0,period=14){
   const h=last[s].heading;
   for(let n=1;n<=count+1;n++){
     swing(s,at(s,h,x,z,min(n,count)*spacing),period,.030,.009,.001);s=other(s);
   }
 }
 return {steps,turn,walk,pause,get tick(){return clock}};
}
function foot(steps,s,t){
 let a=at(s,0);
 for(const b of steps){
   if(b.side!==s)continue;
   if(t<=b.start)break;
   if(t>=b.end){a=b.to;continue}
   const u=(t-b.start)/(b.end-b.start),v=E(u),arc=sin(PI*u)**2;
   const heading=mix(a.heading,b.to.heading,v);
   const x=arc*b.arc*sign(s), z=b.drive*arc;
   const pitch=arc*(.162*cos(PI*u)+.018);
   const height=.074*cos(pitch)+(pitch>0?.128:-.049)*sin(pitch)+b.rise*arc;
   return {heading,pitch,x:mix(a.x,b.to.x,v)+cos(heading)*x+sin(heading)*z,
           z:mix(a.z,b.to.z,v)-sin(heading)*x+cos(heading)*z,y:height,planted:false};
 }
 return {...a,y:.074,pitch:0,planted:true};
}
function animate(steps,n,dir,loop){
 const sum=(fn)=>steps.reduce((v,b)=>v+fn(b),0);
 // Mean of both shoe tracks, with overlapping ease curves anticipating
 // touchdown and sharing weight through two-support.
 function centre(t,k){
   return sum(b=>(b.to[k]-b.from[k])*.5*ease(t,b.start-8.5,b.end+8.5));
 }
 function heading(t){
   return sum(b=>(b.to.heading-b.from.heading)*.5*ease(t,b.start-7.5,b.end+7.5));
 }
 function support(t){
   let i=steps.findIndex(b=>b.mid>=t);
   if(i===0)return -sign(steps[0].side)*ease(t,steps[0].start-9,steps[0].mid);
   if(i<0)return -sign(steps.at(-1).side)*ease(t,steps.at(-1).end+10,steps.at(-1).mid);
   const a=steps[i-1],b=steps[i];
   if(b.mid-a.mid>17)return -sign(a.side)*ease(t,a.mid+10,a.mid)-sign(b.side)*ease(t,b.mid-10,b.mid);
   return mix(-sign(a.side),-sign(b.side),ease(t,a.mid,b.mid));
 }
 const out=[],floor=[];
 for(let i=0;i<n;i++){
   const t=i,weight=support(t),omega=(heading(t+2)-heading(t-2))/4;
   const edge=ease(t,0,13)*ease(t,n-1,n-17);
   const engaged=max(0,...steps.map(b=>ease(t,b.start-10,b.start+1)*ease(t,b.end+10,b.end-1)));
   const yaw=heading(t);
   const R=foot(steps,'R',t),L=foot(steps,'L',t);
   const lateral=.036*weight;
   const fore=.004*engaged;
   const x=centre(t,'x')+lateral*cos(yaw)+fore*sin(yaw);
   const depth=centre(t,'z')-lateral*sin(yaw)+fore*cos(yaw);
   let minimum=0;
   for(const [s,f] of [['R',R],['L',L]]){
     const dx=f.x-x,dz=f.z-depth;
     const reach=(dx*cos(yaw)-dz*sin(yaw)-(s==='R'?-.061:.057))**2+(dz*cos(yaw)+dx*sin(yaw)-.013)**2;
     minimum=max(minimum,.800-f.y-sqrt(.726**2-reach));
   }
   const down=.0041+.0081*(1-weight*weight);
   const drop=max(0,minimum)+down*(.23+.77*engaged);
   floor.push(minimum);
   const chest=heading(t+3)-yaw;
   const stride=sin(yaw)*(L.x-R.x)+cos(yaw)*(L.z-R.z)-.02;
   const transit=ease(Math.hypot(centre(t+3,'x')-centre(t-3,'x'),centre(t+3,'z')-centre(t-3,'z')),.026,.071);
   const twist=.72*chest+mix(.050*support(t-2),.25*stride,transit);
   const glance=ease(t,0,6)*(clamp((heading(t+15)-heading(t+7))*1.7+.5)-.5);
   const look=heading(t+7.4)*ease(t,0,8)+.027*edge*sin(t*.211)*Math.min(1,abs(omega)*25);
   const breath=sin(PI*2*i/n);
   const lean=engaged*.021+.011*edge*weight**2;
   const sway=-.016*weight;
   const relax=.45+.55*engaged;
   const arm=mix(.110*support(t-3),.69*stride,transit)-omega*.66;
   const blink=max(0,...[8,n-14].map(j=>ease(t,j-3,j)*ease(t,j+4,j+1)));
   const targets={active:ease(t,0,9)*ease(t,n-1,n-10),mode:'stance',i,x,depth,drop,R,L,lean,twist,sway,arm,relax,spread:abs(omega)*.72,breath};
   const hair=omega*edge;
   out.push({yaw:yaw/rad,look:look/rad,pitch:.53*breath+.65*engaged-.50*weight**2,roll:weight*.94-chest*3.0,
             glance,blink,phase:.47*sin(PI*2*i/n),step:0,targets,
             flow:[-32*hair,-65*hair,-139*hair,-19*hair],
             swing:[-.52*hair,-.91*hair,-1.83*hair-.015*weight,-.57*hair]});
 }
 // Decouple the pelvis from the instant the trailing foot leaves the
 // floor. Smooth only free channels, never the planted boot coordinates.
 for(const [key,taps] of [['drop',[.04,.10,.21,.30,.21,.10,.04]],['arm',[.09,.24,.34,.24,.09]],['twist',[.09,.24,.34,.24,.09]]]){
   const raw=out.map(row=>row.targets[key]);
   out.forEach((row,j)=>{
     const v=taps.reduce((v,w,i)=>v+w*raw[max(0,min(n-1,j+i-(taps.length>>1)))],0);
     row.targets[key]=key==='drop'?max(v,floor[j]+.0023):v;
   });
 }
 // Settle smoothly into exactly the pre-existing authored standing
 // pose. Only the body's free channels ramp. Contact remains world locked.
 for(const row of out){
   const t=row.targets;
   for(const k of ['drop','relax','twist','lean','sway','arm','spread'])t[k]*=t.active;
 }
 return out;
}
function turnaround(direction=-1){
 const p=plan(direction);
 p.turn(direction*PI*2,6);
 return animate(p.steps,180,direction,true);
}
// Turn out of the frontal stance, walk four short strides and close.
// With return=true, continue through a step-around and retrace the route.
// Clear 0.36 m either side of the root path, shift camera by -0.42*direction.
function crossing(direction,back){
 const p=plan(direction);
 const side=direction<0?'R':'L',h=direction*PI/2,D=.84*direction;
 p.turn(h,2,0,0,11);
 p.walk(side,4,.21);
 if(back){
   p.turn(-2*h,4,D,0,13);
   p.walk(other(side),4,.21,D);
   p.turn(h,2,0,0,11);
 }else{
   p.turn(-h,2,D,0,11);
 }
 return animate(p.steps,p.tick+11,direction,back);
}
function walkout(direction=-1){return crossing(direction,false)}
function roundtrip(direction=-1){return crossing(direction,true)}
module.exports={turnaround,walkout,roundtrip};
