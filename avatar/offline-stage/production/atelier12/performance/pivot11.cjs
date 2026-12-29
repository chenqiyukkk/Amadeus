'use strict';
// Contact-space revision for the existing six steps. Keep all 12 authored toe
// and heel pivots. Lifted feet pass the opposite shoe before the body reaches
// its first profile and after it reaches the second, exposing the rear heel.
const {sin,cos,sqrt,PI,min,max,hypot}=Math;
const sat=x=>min(1,max(0,x)),fade=x=>sat(x)**2*(3-2*sat(x));
const bell=(i,a,b)=>sin(PI*sat((i-a)/(b-a)))**2;
function revise(input){
 const poses=structuredClone(input);
 const stages=poses.filter(p=>p.targets?.mode==='stance');
 if(stages.length!==108)throw Error('Expected one full rotation at 30 fps.');
 const at=i=>stages[max(0,min(107,i))].targets;
 // We warp only the free side of the step. Time at lift and touchdown
 // stays fixed, as do the pitched sole and both endpoints of every lock.
 for(const [start,end,side,lead] of [[28,38,'L',1.34],[66,77,'R',-1.735]]){
   const src=stages.map(p=>({...p.targets[side]}));
   for(let i=start+1;i<end;i++){
     const f=at(i)[side]; if(f.planted)continue;
     const b=bell(i,start,end),time=i+b*lead,j=Math.floor(time),u=time-j;
     const interp=k=>{
       const [a,c,d,e]=[j-1,j,j+1,j+2].map(n=>src[n][k]);
       return c+(d-c)*fade(u)+.5*u*(1-u)*((1-u)*(d-a)-u*(e-c));
     };
     f.x=interp('x');f.z=.68*f.z+.32*interp('z');
     f.heading+=b*(side==='L'?.139:-.202);
     const reach=ang=>.074*cos(ang)+(ang>0?.125:-.048)*sin(ang);
     const heel=f.y-reach(f.pitch);
     f.pitch*=1-.28*b;
     f.pitch+=side==='L'?.039*bell(i,28,36):.071*bell(i,70,77);
     f.y=reach(f.pitch)+heel*(1-.20*b);
   }
 }
 // Support follows a continuous pelvis trajectory, including at double
 // support. Fit a smooth upper envelope to both legs' extension limits.
 const low=[];
 for(const p of stages){
   const t=p.targets,h=p.yaw*PI/180,S=sin(h),C=cos(h);
   let minimum=0;
   for(const side of ['R','L']){
     const f=t[side],hx=side==='L'?.057:-.061;
     const x=C*hx+S*.013+t.x,z=C*.013-S*hx+t.depth;
     const d=hypot(x-f.x,z-f.z);
     minimum=max(minimum,.878-f.y-sqrt(.804**2-d*d));
   }
   low.push(minimum);
 }
 const pad=i=>low[min(107,max(0,i))];
 for(const [i,p] of stages.entries()){
   const t=p.targets;
   const a=t.active;
   let soft=0;
   for(let j=-3;j<=3;j++)soft+=pad(i+j)*[1,4,8,10,8,4,1][j+3]/36;
   const support=max(0,...[-3,-2,-1,0,1,2,3].map(k=>pad(i+k)-.00094*k*k));
   const settle=bell(i,10,27)+bell(i,27,40)+bell(i,40,53)+bell(i,53,65)+bell(i,65,78)+bell(i,78,94);
   const height=max(support,soft+.0002*a)+(.00137+.0011*(1-settle))*a;
   t.drop=max(low[i],height);
   t.sway+=.0051*a*sin((i-9)*PI/13);
   t.spread+=.0047*a;
 }
 return poses;
}
module.exports={revise};
