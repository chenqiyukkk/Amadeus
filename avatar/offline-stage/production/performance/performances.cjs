'use strict';
// Key poses are in world space. Screen-space distance is quantized only at a
// full rest, so the contact foot never moves in a held phase of a turn.
const {PI,abs,max,min,sign,sin,cos,sqrt,round}=Math,rad=PI/180;
const clamp=x=>max(0,min(1,x)),E=x=>clamp(x)**2*(3-2*clamp(x)),ease=(x,a,b)=>E((x-a)/(b-a));
const lerp=(a,b,u)=>a+(b-a)*u;
const hull=(x,a,b,c,d)=>ease(x,a,b)*ease(x,d,c);
const HEIGHT=1.60024, DESIGN=4301, quantum=560;
const unit=HEIGHT*quantum/DESIGN;
const schedule=[
 ...require('../planning/actions.json').map(a=>[a.id,a.seconds,30]),
 ['idle',4,12],['idle_breathe',3.5,12],['idle_shift',4.75,12],['idle_study',4.25,12],
 ['reach',.78,30],['store',1.32,30],['offer',1.45,30],['return_file',1.35,30],
 ...[1,2,3,4,5,6].flatMap(n=>[-1,1].map(d=>['stride_'+(d<0?'l':'r')+n,[0,1.52,2.48,2.58,3.20,3.38,4.04][n],30,n*d]))
];
const ids=schedule.map(s=>s[0]);
function hermite(keys,t){
 const f=clamp(t)*(keys.length-1),i=min(keys.length-2,Math.floor(f)),x=f-i;
 const a=keys[i],b=keys[i+1],p=keys[max(i-1,0)],q=keys[min(i+2,keys.length-1)];
 return a+(b-a)*E(x)+(i?(b-p)*.5:0)*x*(x-1)**2+(i+2===keys.length?0:(q-a)*.5)*(x-1)*x*x;
}
function stride(steps,t){
 const d=sign(steps),count=abs(steps),L=unit*count;
 const N=[0,3,5,5,7,7,9][count],q=t*N;
 const i=min(N-1,Math.floor(q)),p=q-i;
 const feet=x=>({R:{x:x-.067,z:-.013,yaw:0},L:{x:x+.063,z:.007,yaw:0}});
 const world=feet(0),finish=feet(d*L),first=d>0?'L':'R',second=first==='L'?'R':'L';
 const support=i%2?first:second,heading=d*(count===1?44:90);
 const track=[
   [],[.80],[.287,.58,1.019],[.219,.536,.998],[.149,.349,.572,.79,1.007],
   [.138,.342,.573,.79,1.006],[.095,.244,.403,.566,.733,.882,1.003]
 ][count];
 const keys=[
   [],[0,.186,.766,1],[0,.094,.409,.732,.885,1],[0,.097,.355,.685,.90,1],
   [0,.048,.24,.461,.682,.86,.948,1],[0,.056,.242,.459,.682,.859,.947,1],
   [0,.04,.173,.322,.486,.65,.802,.905,.963,1]
 ][count];
 for(let j=0;j<=i;j++){
   const key=j%2?second:first,a=world[key],sgn=key==='L'?1:-1;
   const land=j>=N-2?finish[key]:{x:d*track[j]*L,yaw:heading*(j===0?.74:j===N-3?.76:1),z:-sgn*d*.056};
   const u=j===i?clamp((p-.056)/.865):1,h=sin(PI*u),length=abs(land.x-a.x);
   world[key]={x:lerp(a.x,land.x,E(u)),z:lerp(a.z,land.z,E(u))-sgn*d*.009*h*h,
     yaw:lerp(a.yaw,land.yaw,E(u)),
     // The longer slipper projects 15 cm ahead of the ankle. A gentler
     // toe roll maintains positive clearance as the heel begins to lift.
     lift:(.029+.048*length)*h*h,pitch:.093*sin(2*PI*u)*h};
 }
 const xp=d*hermite(keys,t)*L;
 const depth=.011*sin(PI*q)**2*(i%2?-1:1);
 const turn=(a,b)=>ease(q,a,b)*ease(N-q,a,b);
 const yaw=heading*turn(.035,count===1?1.29:1.64),r=yaw*rad;
 const power=count===1?.56:1,step=turn(.06,count===1?1.09:1.45)*power;
 const look=d*(count===1?56:82.8)*ease(q,0,count===1?1.04:1.26)*ease(N-q,.26,count===1?1.33:1.86);
 const targets={depth};
 let drop=.0082*sin(PI*q)**2;
 for(const key of ['L','R']){
   const ft=world[key],xx=ft.x-xp,zz=ft.z-depth;
   const fx=cos(r)*xx-sin(r)*zz,fz=sin(r)*xx+cos(r)*zz;
   targets[key]={x:fx,z:fz,y:.074+(ft.lift||0),pitch:ft.pitch||0,yaw:(ft.yaw-yaw)*rad};
   const span=(fx-(key==='R'?-.061:.057))**2+(fz-.013)**2;
   drop=max(drop,.726-(ft.lift||0)-sqrt(max(.1,.726**2-span)));
 }
 targets.drop=drop+.0023*step;
 targets.arm=max(-1,min(1,(targets.R.z-targets.L.z+.020)/.29))*step;
 const drag=(ease(q,0,1.45)-ease(q,.32,1.87)-ease(q,N-1.96,N-.56)+ease(q,N-1.55,N-.12))*d*1.35;
 // The very last pose is a neutral stance, including the head. No hair
 // teleports or partially flexed ankle is inherited by the next clip.
 // The body wraps its own gait. Keep the hair clock continuous for the slower locks.
 return {yaw,look,phase:q*.5,step,targets,travel:xp,drag,pitch:step*(-1.23)+.48*sin(2*PI*q),
   roll:-1.34*d*sin(PI*q)*step,glance:d*ease(q,0,.43)*ease(N-q,.22,1.89),support,world,
   distance:xp*DESIGN/HEIGHT,x:0};
}
function expression(id,t,energy){
 const k=clamp(energy),pulse=(a,b,c,d)=>hull(t,a,b,c,d);
 let smile=0,blink=0,wink=0,brow=0,open=0,glance=0,down=0,squint=0,surprise=0,blush=0;
 switch(id){
 case 'wave': smile=.72;squint=.21;break;
 case 'wink': wink=pulse(.17,.29,.62,.82);smile=.78;blush=.46;brow=.20;break;
 case 'nod': smile=.31;blink=pulse(.17,.32,.39,.57);down=.64;break;
 case 'raise_hand': brow=.32;smile=.3;glance=-.28;break;
 case 'bow': case 'apologize': blink=pulse(.13,.28,.62,.83);smile=id==='bow'?.2:-.52;brow=.37;break;
 case 'explain': case 'present': brow=.26;smile=.35;glance=(id==='present'?.07:-.71)*pulse(.04,.33,.42,.75);break;
 case 'ponder':glance=.9;down=-.9;smile=-.45;brow=-.32;break;
 case 'shake_head':brow=-.52;smile=-.66;blink=.9*pulse(.14,.25,.36,.49);break;
 case 'shrug':brow=.47;smile=-.18;blink=pulse(.24,.35,.48,.67);break;
 case 'hands_on_hips':brow=-.73;smile=-.39;glance=-.42;break;
 case 'cheer':smile=.87;brow=-.28;open=.42;break;
 case 'salute':brow=-.15;smile=.22;break;
 case 'peace':smile=.96;wink=-pulse(.35,.42,.61,.77);blush=.34;break;
 case 'thumbs_up':smile=.57;brow=-.28;break;
 case 'heart':smile=.82;blush=.81;blink=pulse(.37,.47,.55,.72);break;
 case 'clap':smile=.77;squint=.48;break;
 case 'high_five':smile=.81;surprise=.23;glance=-.18;break;
 case 'shush':brow=-.29;open=.20;smile=-.14;break;
 case 'facepalm':blink=pulse(.18,.31,.70,.86);smile=-.57;brow=.36;break;
 case 'cross_arms':brow=-.47;smile=-.27;glance=.34;break;
 case 'stretch':squint=.53;smile=.17;blink=pulse(.25,.37,.70,.8);open=.36;break;
 case 'yawn':blink=pulse(.16,.29,.72,.9);open=.99*pulse(.095,.43,.53,.8);smile=-.39;blush=.54;break;
 case 'rub_eye':wink=pulse(.18,.28,.69,.84);blink=.59*pulse(.21,.30,.63,.76);brow=.28;smile=-.23;break;
 case 'fix_hair':glance=-.68;down=-.5;smile=.28;break;
 case 'adjust_tie':down=.87;smile=-.11;break;
 case 'check_time':glance=-.69;down=1;brow=-.26;break;
 case 'look_left':case 'look_right':glance=id==='look_left'?-1:1;brow=.27;break;
 case 'listen':brow=.5;surprise=.16;smile=.22;break;
 case 'tilt_head':brow=.56;smile=.26;glance=.22;break;
 case 'point_left':case 'point_right':glance=(id==='point_left'?-1:1)*pulse(.04,.25,.56,.86);smile=.49;break;
 case 'point_up':case 'point_down':down=(id==='point_up'?-1:1)*pulse(.04,.25,.54,.85);smile=.22;break;
 case 'idea':brow=.51;surprise=.61;smile=.79;open=.42*pulse(.18,.32,.48,.65);break;
 case 'beckon':smile=.65;glance=-.15;break;
 case 'stop_palm':brow=-.83;smile=-.66;break;
 case 'surprised':surprise=1;brow=.67;smile=-.48;open=.93*pulse(.10,.22,.64,.82);break;
 case 'laugh':smile=.95;blush=.60;squint=.9;blink=pulse(.17,.30,.57,.79);open=.56+.29*sin(t*PI*8);break;
 case 'blush':blush=1;glance=.9;down=.5;smile=.47;brow=.36;break;
 case 'sigh':blink=pulse(.16,.29,.57,.77);smile=-.64;open=.4*pulse(.31,.50,.65,.86);brow=.38;break;
 case 'victory':smile=1;open=.78;blink=pulse(.27,.34,.65,.79);blush=.3;break;
 case 'balance':glance=sin(t*PI*2);brow=.17;smile=.20;break;
 case 'dance':smile=.86;glance=sin(t*PI*3);wink=-pulse(.55,.63,.73,.81);blush=.34;break;
 case 'welcome':smile=.78;open=.38;break;
 case 'farewell':smile=.52;blink=pulse(.59,.67,.74,.82);break;
 case 'idle_study':glance=.81;down=-.26;break;
 case 'idle_shift':glance=-.57;down=.28;break;
 case 'idle_breathe':smile=.23;break;
 case 'reach':case 'store':case 'offer':case 'return_file':down=.58;glance=-.29;smile=.21;break;
 }
 return {smile:smile*k,open:open*k,brow:brow*k,blink,wink,glance:glance*k,down:down*k,blush:blush*k,surprise:surprise*k,squint:squint*k};
}
// Simulate the hair at 240 Hz. Interpolation occurs at the inputs of the
// oscillators, not by warping a picture. Pre-roll and pinned grip endpoints
// leave both handoff and reverse direction frames in the same neutral state.
function settle(list,fps) {
 const sub=240/fps,dt=1/240;
 const seed=list[0], spring=(x,hz,z)=>({x,v:0,w:hz*2*PI,z});
 const a=spring(seed.look*rad,3.59,.64),b=spring(seed.look*rad,2.76,.57);
 const c=spring(seed.look*rad,2.09,.58),d=spring(seed.travel||0,2.0,.62);
 const x=spring(seed.roll*rad,2.64,.6),y=spring(seed.pitch*rad,2.42,.56);
 // Inertial translation stays in the travel frame. Three coupled, damped
 // rails follow the nape, the back of the shoulders and the free lengths.
 // Distances are integrated in metres at the same rate as the rotation.
 const start=seed.travel||0;
 const nape=spring(start,2.79,.62),shoulder=spring(start,2.09,.47);
 const tail=spring(start,1.48,.435),rise=spring(seed.targets?.drop||0,2.12,.392);
 function step(o,r){o.v+=dt*(o.w*o.w*(r-o.x)-2*o.w*o.z*o.v);o.x+=dt*o.v;}
 const curve=(v,m)=>m*Math.tanh(v/m);
 list.forEach((p,i)=>{
   const q=list[max(0,i-1)],r=p.look*rad,old=q.look*rad;
   for(let k=1;k<=sub;k++){
     const t=k/sub,h=lerp(old,r,t);
     step(a,h);step(b,h);step(c,.67*b.x+.33*h);
     const travel=lerp(q.travel||0,p.travel||0,t);
     step(d,travel);step(nape,travel);
     step(shoulder,.64*travel+.36*nape.x);
     step(tail,.53*travel+.47*shoulder.x);
     step(rise,lerp(q.targets?.drop||0,p.targets?.drop||0,t));
     step(x,lerp(q.roll,p.roll,t)*rad);step(y,lerp(q.pitch,p.pitch,t)*rad);
   }
   const pin=ease(min(i,list.length-1-i)/fps,0,.18);
   p.swing=[curve(1.45*(a.x-r),.51),curve(.58*(b.x-r),.23),curve(.70*(c.x-r),.34),curve(8.7*(d.x-(p.travel||0)),.44)].map(v=>pin*v);
   const position=p.travel||0;
   const free=ease(min(i,list.length-1-i)/fps,0,.293);
   p.flow=[curve((nape.x-position)*.68,.018),
      curve((shoulder.x-position)*.72,.035),
      curve((tail.x-position)*.77,.057),
      curve(rise.x-(p.targets?.drop||0),.011)].map(v=>v*free/.00036);
   p.sway=pin*curve((x.x-p.roll*rad)*2.48,.32);
   p.weight=pin*curve((y.x-p.pitch*rad)*2.24,.31);
 });
}
async function create(page,id){
 const spec=schedule.find(a=>a[0]===id);
 if(!spec)throw Error('Unregistered performance: '+id);
 const [,seconds,fps,travel]=spec,n=round(seconds*fps),poses=[];
 if(travel){
    for(let i=0;i<=n;i++)poses.push(stride(travel,i/n));
 }else{
   const cues=await page.evaluate(([id,n])=>Array.from({length:n+1},(_,i)=>prepareCue(id,i/n)),[id,n]);
   for(let i=0;i<=n;i++){
     const t=i/n,c=cues[i],{look,pitch,roll,turn}=c;
     const weight=id==='reach'?ease(t,0,.75):['offer','store','return_file'].includes(id)?ease(t,1,.26):c.energy;
     const ex=expression(id,t,weight);
     poses.push({id,t,look,pitch,roll,yaw:turn,...ex});
   }
 }
 settle(poses,fps);
 return {id,seconds,fps,steps:travel||0,poses};
}
module.exports={schedule,ids,stride,expression,settle,create,unit,HEIGHT,DESIGN,quantum};
