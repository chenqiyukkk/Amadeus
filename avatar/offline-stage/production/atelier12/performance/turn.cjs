'use strict';
// Turn studies, 30 Hz. Authored double-support times, facing and phrasing.
// Distances in metres. Heading is unwrapped through 360; no sprite swaps.
const {PI,sin,cos,min,max,sqrt,abs}=Math,D=PI/180;
const sat=u=>min(1,max(0,u)),E=u=>.5-.5*cos(PI*sat(u)),fade=(i,a,b)=>E((i-a)/(b-a));
const mix=(a,b,w)=>a+(b-a)*w;
const sign=s=>s==='R'?-1:1,other=s=>s==='R'?'L':'R';
function v(h,x,z){return {x:x*cos(h)+z*sin(h),z:z*cos(h)-x*sin(h)}}
function start(s,h){return {...v(h,s==='R'?-.067:.063,s==='R'?-.013:.007),heading:h}}
function spline(t,a,x){
 if(x<=t[0])return a[0];if(x>=t.at(-1))return a.at(-1);
 const j=t.findIndex(k=>k>x)-1,d=t[j+1]-t[j],u=(x-t[j])/d;
 const slope=k=>(a[k+1]-a[k])/(t[k+1]-t[k]);
 const m=k=>{if(k===0||k===t.length-1)return 0;const p=slope(k-1),q=slope(k);return p*q>0?2*p*q/(p+q):0};
 return mix(a[j],a[j+1],u*u*(3-2*u))+u*(1-u)*d*((1-u)*m(j)-u*m(j+1));
}
// For each supporting boot the world-space contact point is invariant.
// Ball of foot and heel touch the actual extrema of Boot_sole / Boot_heel.
const toe=.125,heel=-.048;
function rock(a,h,p,pin,lift=0,roll=pin){
 const old=v(a.heading,0,pin),now=v(h,0,pin*cos(p)-.074*sin(p));
 return {x:a.x+old.x-now.x,z:a.z+old.z-now.z,y:.074*cos(p)+roll*sin(p)+lift,
 heading:h,pitch:p,planted:lift<1e-9,pin,lock:[a.x+old.x,a.z+old.z]};
}
function step(a,b,u,sg,inner,arc,height,pass){
 const m=fade(u,.125,.896),s=sin(PI*m),amp=sin(PI*sat((u-.12)/.77))**2;
 const g=spline([0,.16,.38,.54,.73,.85,1],[0,.065,.094+.049*pass,.044+.105*pass,-.009,-.046,0],u);
 const r=rock(a,a.heading,max(0,g),toe),e=rock(b,b.heading,min(0,g),heel);
 const h=mix(a.heading,b.heading,fade(u,.105,.879)),side=v(h,sg*arc*s,(inner?-.012:.019)*s);
 const f=u<.5?r:e;
 return {...f,x:mix(r.x,e.x,m)+side.x,z:mix(r.z,e.z,m)+side.z,heading:h,
 y:.074*cos(g)+(g>=0?toe:heel)*sin(g)+amp*height,pitch:g,planted:u<=.105||u>=.896};
}
const scores={
 a90: [48,[10,23,35],[0,45,90],[0,24,0],[0,21,0]],
 b90: [42,[8,18,29],[0,48,90],[0,25,0],[0,22,0]],
 a180:[72,[11,24,35,46,59],[0,36,91,147,180],[0,22,17,21,0],[0,20,18,21,0]],
 b180:[64,[9,21,30,41,51],[0,39,96,145,180],[0,25,18,22,0],[0,21,18,22,0]],
 a360:[108,[11,27,40,53,65,78,94],[0,43,105,172,244,318,360],[0,26,16,30,16,26,0],[0,24,15,29,15,25,0]],
 b360:[96,[9,21,32,45,55,67,81],[0,44,109,185,248,315,360],[0,27,16,30,16,26,0],[0,24,15,29,15,25,0]]
};
function make(deg,style,dir=-1){
 const [n,t,y,lead,lag]=scores[style+deg],K=t.length-1,stop=t[K],fast=style==='b';
 const h=x=>dir*D*spline(t,y,x),first=dir<0?'R':'L',side=k=>k%2?first:other(first);
 const finish=s=>deg===90?{...v(h(stop),sign(s)*.066,s===first?-.043:.071),heading:h(stop)}:start(s,h(stop));
 const frames=[{R:start('R',0),L:start('L',0)}];
 const pin=s=>s===first?heel:toe;
 for(let k=1;k<=K;k++){
   const s=side(k),q=other(s),a=frames[k-1];
   const support=rock(a[q],(y[k]-lag[k])*dir*D,0,pin(q));
   const land=(y[k]+lead[k])*dir*D,exit=(y[k+1]-lag[k+1])*dir*D;
   const mid=K-1===k?finish(s):{
    ...v((y[k+1]+y[k])*.5*dir*D,sign(s)*(s===first?.095:.099),s===first?-.024:.033),
    heading:(land+exit)*.5
   };
   if(k<K-1){
     const bias=deg===180?.036:k<3?.017:(k===3?.036:.052);
     mid.x+=dir*sign(s)*sign(other(first))*bias;
   }
   const target=k===K?finish(s):rock(mid,land,0,pin(s));
   frames.push({[q]:support,[s]:target});
 }
 const rows=[],floor=[];
 for(let i=0;i<n;i++){
   const k=min(K-1,max(0,t.findLastIndex(j=>j<=i)))+1;
   const a=frames[k-1],b=frames[k],u=sat((i-t[k-1])/(t[k]-t[k-1]));
   const s=side(k),q=other(s),z=pin(q),yaw=h(i),w=sin(PI*u)**2;
   const pivot=rock(a[q],mix(a[q].heading,b[q].heading,fade(u,.09,.92)),w*(z===toe?.052:-.047),z);
   const pass=deg===360&&(k===2||k===5)?.53:k===2?.24:0;
   const flying=step(a[s],b[s],u,sign(s),s===first,.028,(fast?.016:.012)+.002*pass,pass);
   // Bias the fifth passing pose so the rear heel remains visible. Zero
   // displacement and velocity on both ends of the release.
   if(deg===360 && !fast && k===5 && !flying.planted){
     const e=sin(PI*sat((u-.125)/.77))**2;
     flying.x-=dir*.015*e;
     flying.y+=.003*e;
   }
   const pair={[q]:pivot,[s]:flying};
   const active=fade(i,0,t[0])*fade(i,n-1,stop);
   const energy=fade(i,1,t[1])*fade(i,n-1,t[K-1]);
   const wt=[0,...t.slice(1).map((j,k)=>.5*(t[k]+j)-1.45),n-1];
   const support=j=>spline(wt,[0,...t.slice(1).map((_,k)=>sign(side(k))),0],j);
   const weight=support(i)*(.25+.75*active),speed=(h(i+3)-h(i-3))/6;
   const offset=v(yaw,(fast?.032:.039)*weight,.010*energy);
   const x=offset.x+dir*.012*energy,depth=offset.z-.014*energy;
   let low=0;
   for(const r of ['R','L']){
     const hip=v(yaw,r==='R'?-.061:.057,.013),f=pair[r];
     low=max(low,.800-f.y-sqrt(.726**2-(hip.x+x-f.x)**2-(hip.z+depth-f.z)**2));
   }
   floor.push(low);
   const profile=deg===90?fade(i,t[1],stop):0;
   const drop=low+.0026*active+.0024*(1-weight**2)*active;
   const ahead=fast?5.6:6.8;
   const look=(.77*h(i+ahead)+.23*h(i+ahead*1.5))*fade(i,1,10);
   
   const glance=dir*(.75*fade(i,0,5)*fade(i,t[1],9)+.24*energy);
   const twist=.89*(h(i+2.8)-yaw)+.021*support(i-2)*active;
   const lean=.021*energy+.022*fade(i,1,9)*fade(i,24,10);
   const sway=.021*weight+.014*dir*energy;
   const arm=(.055*support(i-3)-.86*speed)*active;
   const breath=sin(i*PI*2/(n-1));
   const carry={ [first]:-.29*energy-.19*fade(i,t[0],t[1])*fade(i,stop,t[K-1]),[other(first)]:-.125*energy+.045*support(i-2.2)*active };
   const curl=fade(i,2,t[1])*fade(i,n-1,stop-1)*(.91+.09*support(i-4));
   const targets={curl,carry,mode:'stance',i,x,depth,...pair,drop,lean,twist,sway,arm,relax:.65*active,spread:.019*energy,breath,active:max(active,profile)};
   const blink=max(...(deg===90?[t[0]-1]:deg===180?[t[1]-7]:[t[0]-1,stop-3]).map(j=>fade(i,j-3,j)*fade(i,j+4,j+1)));
   rows.push({yaw:yaw/D,look:look/D,pitch:.52*breath+1.3*fade(i,1,9)*fade(i,22,10)-1.12*energy,roll:.65*weight-.7*dir*energy,
   blink,glance,phase:0,step:0,targets,flow:[0,0,0,0],swing:[0,0,0,0]});
 }
 const raw=rows.map(p=>p.targets.drop);
 let lag1=0,lag2=0,vel=0;
 rows.forEach((p,i)=>{
   const g=j=>max(0,min(n-1,j));
   const drop=[1,3,6,9,11,9,6,3,1].reduce((a,b,k)=>a+raw[g(i+k-4)]*b/49,0);
   p.targets.drop=max(drop*p.targets.active,(floor[i]+.0019)*p.targets.active);
   const drive=(rows[g(i+1)].look-rows[g(i-1)].look)*D/2;
   lag1+=.36*(drive-lag1);
   vel+=.17*(lag1-lag2)-.37*vel;lag2+=vel;
   const e=fade(i,n-1,n-9);
   p.targets.tie=(-83*lag2+53*vel)*e;
   p.flow=[-37*lag1,-86*lag2,-189*lag2,-22*lag1].map(a=>a*e);
   p.swing=[-.49*lag1,-1.22*lag1,-2.26*lag2,-.57*lag2].map(a=>a*e);
 });
 return rows;
}
module.exports={make,scores};
