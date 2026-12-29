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
 ...[1,2,3,4,5,6].flatMap(n=>[-1,1].map(d=>['stride_'+(d<0?'l':'r')+n,require('./gait12.cjs').durations[n],30,n*d]))
];
const ids=schedule.map(s=>s[0]);
function stride(steps,t){return require('./gait12.cjs').stride(steps,t,unit,DESIGN,HEIGHT)}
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
 if(id==='spin'){
   // Read the continuous joint/foot locks in the approved full-body take.
   // Leave the turn unwrapped: the last key is -360, not a 360 degree snap.
   const turn=structuredClone(require('./schedule10.json')[1].poses.filter(p=>p.targets?.mode==='stance'));
   if(turn.length!==108||turn.at(-1).yaw-turn[0].yaw!==-360||n!==120)throw Error('Unexpected pivot take');
   const hold={id:'idle',t:0,look:0,yaw:0,pitch:0,roll:0};
   for(let i=0;i<=n;i++){
     const p=turn[i-5];
     poses.push({...p||hold,smile:.41*hull(i,0,14,101,120)});
   }
   return {id,seconds,fps,steps:0,poses};
 }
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
