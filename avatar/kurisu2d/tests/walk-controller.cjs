'use strict';
const {test}=require('node:test');
const assert=require('node:assert/strict');
const {join}=require('node:path');
const {readFileSync}=require('node:fs');
const {runInNewContext}=require('node:vm');
function controller(){
  const source=['pose-hips','motion','gait','stroll','walk-controller'].map(file=>readFileSync(join(__dirname,'..',file+'.js'),'utf8')).join('\n');
  const events=new EventTarget(),log=[],positions=[];
  const data={art:'full',state:'idle',action:'none',motion:'home',pickup:'clear',hover:'false',reaction:'none'};
  const range={min:-2500,max:2500,unit:.17};
  const window={amadeusLayout:{floor:()=>range,shift:q=>{positions.push(q); return q>=range.min&&q<=range.max?Math.round(q*range.unit):false;}},
    chrome:{webview:{postMessage:v=>log.push(v)}}};
  const view={w:1920,s:.23,pose:'full'},reduced={matches:false};
  let t=5;
  const context={data,view,window,reduced,document:{hidden:false},CustomEvent,URLSearchParams,
    performance:{now:()=>t*1000},Date:{now:()=>1787047595012},
    dispatchEvent:e=>events.dispatchEvent(e),addEventListener:(name,cb)=>events.addEventListener(name,cb)};
  const [c,m]=runInNewContext(source+'\n[makeStrollController(data,reduced,()=>view,()=>false),makeMotion(data,new URLSearchParams(),reduced,()=>{})]',context);
  const frame=()=>{
    const p=m.frame(t+=1/30,1/30);
    return {p,w:c.frame(1/30,p)};
  };
  const advance=ms=>{
    for(let i=0;i<ms;i+=25)c.frame(.025,{art:data.art});
  };
  return {data,range,positions,log,reduced,advance,frame,step:(dt=1/30)=>c.frame(dt,{art:data.art}),api:window.amadeusStroll,
    send:(name,detail)=>events.dispatchEvent(new CustomEvent('amadeus:'+name,{detail}))};
}
test('a directed second leg starts at the planted feet and crosses the saved position',()=>{
  for(const d of [-1,1]){
    const {api,data,positions,log,advance}=controller();
    assert.equal(api.start(d),'started');
    assert.equal(api.advance(-d),'moving');
    for(let i=0;i<240&&data.stroll==='out';i++)advance(25);
    assert.equal(data.stroll,'rest');
    const before=positions.at(-1);
    assert.equal(api.advance(-d),'started');
    advance(25);
    assert.equal(positions.at(-1),before);
    assert.equal(data.direction,String(-d));
    advance(18000);
    assert.equal(data.stroll,'home');
    assert.deepEqual(log,['stride','rest:'+Math.round(1680*.17*d),'stride','rest:'+Math.round(-1680*.17*d),'stride','home']);
  }
});
test('if the card blocks the far side, a turn back to center is still a real second leg',()=>{
  const {api,data,range,log,advance}=controller();
  range.max=0;
  assert.equal(api.start(-1),'started');
  for(let i=0;i<240&&data.stroll==='out';i++)advance(25);
  assert.equal(data.stroll,'rest');
  assert.equal(api.advance(1),'started');
  assert.equal(data.direction,'1');
  advance(6000);
  assert.deepEqual(log,['stride','rest:-286','stride','home']);
  assert.equal(api.advance(1),'unavailable');
});
test('walk out, stop, walk back and release the hit area in both directions',()=>{
  for(const d of [-1,1]){
    const {api,log,positions,data,advance}=controller();
    assert.equal(api.start(d),'started');
    assert.equal(api.start(-d),'moving');
    advance(8500);
    assert.equal(data.walk,'false');
    assert.equal(data.facing,'front');
    assert.equal(positions.at(-1),0);
    assert.equal(log.length,4);
    assert.deepEqual([log[0],log[2],log[3]],['stride','stride','home']);
    assert.match(log[1],/^rest:-?\d+$/);
    assert(positions.every((x,i)=>x*d>=0&&x*d<=2500&&(!i||Math.abs(x-positions[i-1])<70)));
    assert(Math.max(...positions.map(x=>d*x))>1100);
  }
});
test('small desktop, chat card, invalid directions, reduced motion, pause and pickup',()=>{
  const {api,range,positions,log,advance,send,reduced,data}=controller();
  range.max=340;range.min=-420;
  assert.equal(api.start(0),'blocked');
  range.min=-2150;
  assert.equal(api.start(1),'blocked');
  assert.notEqual(api.start(64),'started');
  reduced.matches=true;assert.equal(api.start(-1),'reduced');reduced.matches=false;
  data.pickup='reach';assert.notEqual(api.start(0),'started');data.pickup='clear';
  assert.equal(api.start(0),'started');
  advance(1250);
  assert(positions.at(-1)<-50);
  send('fps',{paused:true,fps:0});
  assert.equal(log.at(-1),'home');assert.equal(positions.at(-1),0);
  advance(3200);
  assert.equal(data.walk,'false');assert.equal(log.length,2);
  send('fps',{paused:false,fps:12});
  assert.equal(api.start(-1),'started');
  advance(1150);
  send('motion','collect');
  assert.equal(data.walk,'false');assert.equal(positions.at(-1),0);
});
test('a conversation or a touch pauses a stroll at a stable stance until idle',()=>{
  const {api,positions,data,advance}=controller();
  assert.equal(api.start(1),'started');
  advance(1150);data.state='speaking';
  advance(600);
  const rest=positions.at(-1);
  assert(rest>100);assert.equal(data.walk,'false');
  advance(5100);assert.equal(positions.at(-1),rest);
  data.state='idle';data.reaction='tap';advance(2800);assert.equal(positions.at(-1),rest);
  data.reaction='none';advance(5800);assert.equal(positions.at(-1),0);
});
test('a mid-stride interruption keeps the planted sole fixed while slowing down',()=>{
  for(const dir of [1,-1])for(const at of [20,26,33,38,42,47,52]){
    const {api,data,step}=controller();
    assert.equal(api.start(dir),'started');
    for(let j=0;j<at;j++)step();
    data.state='speaking';
    let held;
    for(let j=0;j<22;j++){
      const w=step();
      if(!w)break;
      const foot=w.planted==='near'?w.nearX:w.farX;
      const grounded=w.x-dir*foot*(4301/1740);
      if(held===undefined)held=grounded;
      assert(Math.abs(grounded-held)<.01,'planted shoe moved '+(grounded-held)+' units at frame '+at);
    }
    assert.equal(data.walk,'false');
  }
});
test('interrupting a pivot keeps head lead continuous and lets a moving foot land before facing front',()=>{
  for(const dir of [-1,1])for(const at of [3,6,9,13,16,19,28,39,57,67,72,76]){
    const {api,data,step}=controller();
    assert.equal(api.start(dir),'started');
    let w=null;
    for(let j=0;j<at;j++)w=step();
    assert(w);
    data.action='wave';
    const face=p=>p?p.turn+.128*(p.returning?-1:1)*Math.sin(Math.PI*p.turn):0;
    let count=0,largest=0;
    while(w&&count++<25){
      const next=step();
      largest=Math.max(largest,Math.abs(face(next)-face(w)));
      if(next&&next.turn<.04)assert(next.nearUp+next.farUp<2,'turned back while foot still raised');
      w=next;
    }
    assert(largest<.15,'head jumped '+Math.round(largest*90)+' degrees at frame '+at);
    assert.equal(data.walk,'false');
    assert(count<=21,'did not turn back in time');
  }
});
test('a new gesture starts visibly after a stop, never partway through the pose',()=>{
  for(const action of ['shake_head','hands_on_hips','cheer','nod']){
    const {api,data,send,frame}=controller();
    assert.equal(api.start(-1),'started');
    for(let j=0;j<42;j++)frame();
    send('state',{state:'speaking',action,text:'哼，想看我生气的样子？'});
    let sample;
    for(let i=0;i<22;i++){
      sample=frame();
      if(!sample.w)break;
    }
    assert.equal(data.stroll,'rest');
    assert(sample.p.armTime<=1/30+1e-5,'lost '+sample.p.armTime+'s of '+action+' while turning');
    assert(Math.abs(sample.p.yaw)<.01&&sample.p.lift===0,'must face the user before the pose');
    if(action==='hands_on_hips')assert.equal(sample.p.secondLift,0);
    for(let j=0;j<20;j++)sample=frame();
    if(action==='hands_on_hips')assert(sample.p.lift>.63&&sample.p.secondLift>.27);
    if(action==='shake_head')assert(Math.abs(sample.p.yaw)>.10);
  }
});
test('a walk requested during a pose lets the hands retract before the turn',()=>{
  const {api,data,send,frame}=controller();
  send('state',{state:'speaking',action:'hands_on_hips',text:'哼。'});
  for(let j=0;j<42;j++)frame();
  const held=frame().p;
  assert(held.lift>.99&&held.secondLift>.99);
  send('state',{state:'idle',action:'none',text:''});
  assert.equal(api.start(1),'started');
  const early=frame();
  assert(early.p.retracting,'release the previous arm pose');
  assert.equal(early.w,null,'hands disappear the instant the turn begins');
  for(let j=0;j<24;j++){
    const {p,w}=frame();
    if(w)assert(!p.retracting,'two competing arm poses in one frame');
  }
  assert.equal(data.stroll,'out');
  assert.equal(data.walk,'true');
  assert(frame().w.turn>.3);
});
test('the first frame is not charged for time spent waiting on the 12 Hz idle clock',()=>{
  const {api,step}=controller();
  assert.equal(api.start(1),'started');
  let p=step(1/12);
  assert(p.turn<.02,'skipped the start of the head lead');
  let n=0,frames=0,maxAngle=0;
  do{
    const v=step(++n===7?.125:1/30);
    maxAngle=Math.max(maxAngle,v.turn-p.turn);
    p=v;
    frames++;
  }while(p.turn<1&&n<40);
  assert.equal(p.turn,1);
  assert(frames>=15);
  assert(maxAngle<.12,'one late callback moved the skeleton by '+Math.round(90*maxAngle)+' degrees');
});
