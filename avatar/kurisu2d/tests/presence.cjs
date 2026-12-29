'use strict';
// Deterministic motion-only coverage. The browser and the real-time
// capture have separate tests; no injected clock touches those recordings.
const fs=require('node:fs'),{join}=require('node:path'),vm=require('node:vm');
const assert=require('node:assert/strict');
const src=fs.readFileSync(join(__dirname,'../motion.js'),'utf8');
function instance(reduced=false) {
  const data={state:'idle',action:'none',motion:'home',pickup:'clear'};
  let clock=0;
  const bus=new EventTarget(), page={};
  const motion=vm.runInNewContext(src+'\nmakeMotion(data,new URLSearchParams(),{matches:reduced},()=>{})',{
    data,reduced,window:page,URLSearchParams,CustomEvent,Date:{now:()=>1768293127454},
    addEventListener:bus.addEventListener.bind(bus),dispatchEvent:bus.dispatchEvent.bind(bus),
    performance:{now:()=>clock*1000}
  });
  function frames(n,dt=1/30){
    return Array.from({length:n},()=>motion.frame(clock+=dt,dt));
  }
  function send(state,text='',action='none'){
    bus.dispatchEvent(new CustomEvent('amadeus:state',{detail:{state,action,text}}));
  }
  return {data,frames,send,page};
}
const {data,frames,send,page}=instance();
const rest=frames(12*120,1/12);
const blinks=rest.filter((p,i)=>p.blink>.36&&!(rest[i-1]?.blink>.36)).map(p=>Math.round(100*p.time)/100);
const bounds=(list,key)=>Math.max(...list.map(p=>Math.abs(p[key])));
const span=(list,key)=>Math.max(...list.map(p=>p[key]))-Math.min(...list.map(p=>p[key]));
assert(blinks.length>=12&&blinks.length<=48);
assert(new Set(blinks.slice(1).map((v,i)=>(v-blinks[i]).toFixed(1))).size>7);
assert(rest.every(p=>!p.x&&!p.drop&&!p.wave&&!p.raise&&!p.open&&p.feet.every(f=>!f.up&&!f.x)));
assert(span(rest,'gazeX')>.52&&span(rest,'roll')>.016&&bounds(rest,'roll')<.03);
const quiet=instance(true).frames(rest.length,1/12);
for(const k of ['roll','dy','sway','breath']){
  assert(bounds(quiet,k)<bounds(rest,k)*.25,k+' should reduce');
}
const samples=[],responses=[];
for(const [state,text,mood] of [
  ['listening','','neutral'],['thinking','','neutral'],['speaking','嗯，先把条件列出来吧。','neutral'],
  ['speaking','累了就休息一下，别硬撑。','caring'],['speaking','才不是特意在等你呢。','tsundere'],
  ['idle','','neutral']]){
  send(state,text);
  const seq=frames(100);samples.push(...seq);
  assert.equal(data.mood,mood);
  const p=seq[35];
  responses.push({state,mood,roll:p.roll,gazeX:p.gazeX,smile:p.smile});
  if(state==='speaking'){
    assert(bounds(seq,'open')>.45);
    send(state,text);assert(bounds(frames(18),'open')<.002,'Repeated text restarted lips');
  }
  assert(seq.at(-1).open<.002);
}
const jumps={};
for(const k of ['dx','dy','roll','gazeX','gazeY','smile','hair']){
  jumps[k]=Math.max(...samples.slice(1).map((p,i)=>Math.abs(p[k]-samples[i][k])));
}
assert(jumps.roll<.018&&jumps.dx<2&&jumps.dy<3&&jumps.smile<.18);
send('speaking','你好');page.amadeusMouth=.71;assert.equal(frames(1)[0].open,.71);
page.amadeusMouth=null;
send('idle','','wave');const wave=frames(128);
assert(wave[70].smile>.03&&wave.at(-1).smile<.01,'Wave should settle gradually');
console.log(JSON.stringify({pass:true,scope:'Motion logic only, synthetic time',idleSeconds:120,blinks,jumps,responses},null,2));
