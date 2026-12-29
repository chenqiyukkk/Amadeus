'use strict';
// Motion and attention, with only the frame clock supplied by this test.
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { runInNewContext } = require('node:vm');
const { test } = require('node:test');
const assert = require('node:assert/strict');
const source = ['pose-hips.js','motion.js', 'attention.js'].map(name => readFileSync(join(__dirname, '..', name), 'utf8')).join('\n');
function stage(matches = false) {
  const data = {state:'idle',action:'none',motion:'home',pickup:'clear'};
  const bus = new EventTarget(), window = {}, rates = [];
  let t = 0;
  const emit = (type, detail) => bus.dispatchEvent(new CustomEvent('amadeus:' + type, {detail}));
  const send = (action, text = '', state = text ? 'speaking' : 'idle') => emit('state', {action, state, text});
  bus.addEventListener('amadeus:moving', e => rates.push(e.detail));
  const {motion, attention} = runInNewContext(source + '\n({motion:makeMotion(data,new URLSearchParams(),reduced,()=>{}),attention:makeAttention(data,reduced)})', {
    data, window, document:{hidden:false}, reduced:{matches}, URLSearchParams, CustomEvent,
    addEventListener:bus.addEventListener.bind(bus), dispatchEvent:bus.dispatchEvent.bind(bus),
    performance:{now:()=>t*1000}, Date:{now:()=>1787047595012}
  });
  const view = {cx:960,w:1920,h:1080,s:1080/4680,anchor:509,height:4318,top:42};
  const advance = (frames, dt = 1/30) => Array.from({length:frames}, () => {
    const p = motion.frame(t+=dt, dt);
    attention.focus(p,t,dt,view);
    attention.publish(p,view);
    return p;
  });
  advance(6);
  return {data,send,emit,advance,window,rates,view};
}
const peak = (frames, key) => Math.max(...frames.map(p=>Math.abs(p[key])));
const gestures = {explain:2.9,ponder:3,shrug:2.7,cheer:2.8,hands_on_hips:3.6,wink:1.65,shake_head:1.7,bow:2.1};
for (const [action,duration] of Object.entries(gestures)) {
  test(action + ' finishes once, preserves both feet and survives a state refresh', () => {
    const {send,advance,data,rates,window} = stage();
    const base = window.amadeusAvatar.getAnchors();
    send(action);
    assert.equal(data.action, action);
    const frames = advance(12);
    send(action);
    frames.push(...advance(Math.floor(duration*30)-13));
    assert.equal(data.action, action);
    assert.deepEqual(rates, [true]);
    assert.equal(data.pickup,'clear');
    assert(frames.every(p=>!p.item && !p.x && !p.drop && p.feet.every(f=>!f.x && !f.up)));
    for (const k of ['dx','dy','sway','roll','hair','blink','gazeX','gazeY','smile'])
      assert.ok(Number.isFinite(peak(frames,k)), k);
    if (['explain','ponder','shrug','cheer','hands_on_hips'].includes(action)) {
      assert(peak(frames,'lift')>.995 && frames.at(-1).lift<.03);
      const jumps = frames.slice(1).map((p,i)=>Math.abs(p.lift-frames[i].lift));
      assert(Math.max(...jumps)<.09, 'single-frame wrist jump');
      if (['cheer','shrug','hands_on_hips'].includes(action)) {
        assert(peak(frames,'secondLift')>.995);
        assert(frames.some(p=>p.lift-p.secondLift>.08),'both hands moved in lockstep');
      } else assert.equal(peak(frames,'secondLift'),0);
      if (action==='ponder') assert(peak(frames,'think')>.72 && peak(frames,'gazeY')>.38);
      if (action==='hands_on_hips') {
        const hold=frames.filter(f=>f.lift>.999&&f.secondLift>.999);
        assert(hold.length>=36,'not enough time to settle at the waist');
        assert(peak(hold,'proud')>.56&&peak(hold,'dy')>3);
        assert(peak(frames,'gazeX')>.34&&peak(hold.slice(-12),'gazeX')<.18);
        assert(peak(hold,'roll')===0&&peak(hold,'dx')===0&&peak(hold,'yaw')===0);
      }
    }
    if (action==='wink') {
      assert(frames.filter(p=>p.wink>.96&&p.blink<.02).length>=6);
      assert(peak(frames,'roll')>.055 && peak(frames,'smile')>.7);
    }
    if (action==='shake_head') {
      assert(frames.some(p=>p.yaw>.22) && frames.some(p=>p.yaw<-.20),'missing yaw reversal');
      assert(peak(frames,'dx')<2 && peak(frames,'roll')<.006,'shake translated or rolled the neck');
      assert(Math.abs(frames.at(-1).yaw)<.005,'failed to return to centre');
    }
    if (action==='bow') assert(frames.filter(p=>p.dy>19&&p.blink>.95).length>=6 && peak(frames,'bow')>.99);
    advance(4);
    assert.equal(data.action,'none');
    assert.deepEqual(rates,[true,false]);
    const settled = advance(24).at(-1);
    assert.equal(settled.lift + settled.secondLift + settled.wink + settled.bow,0);
    const end = window.amadeusAvatar.getAnchors();
    for (const k of ['feet','leftFoot','rightFoot']) assert.deepEqual(base[k],end[k]);
  });
}
test('the resting torso stays fixed while the hands settle and release in sequence',()=>{
  for(const text of ['','我就知道。','哼，不信你看。']){
    const {send,advance,window}=stage(),rest=advance(1)[0];
    send('hands_on_hips',text);
    const frames=advance(61);
    for(const p of frames){
      assert(p.hipPose&&!('chest' in p.hipPose)&&!('hipX' in p.hipPose));
      for(const key of ['x','drop','sway','breath','shoulder','hair','bow','frontScale'])assert.equal(p[key],rest[key],key);
    }
    assert(frames.some(p=>p.lift>.98&&p.secondLift<.86),'wrist landing times');
    assert(frames.some(p=>p.smile>.54)&&frames.at(-1).doubt>.45,'expression arc');
    for(const hand of ['left','right']){
      const points=frames.map(p=>window.hipRig.joints(hand,hand===p.hand?p.lift:p.secondLift,false,p));
      const end=points.at(-1);
      assert(points.every(j=>j.len>220&&j.len<650),hand+' forearm outside projected reach');
      assert(Math.abs(end.twist)<.99&&end.len>320,hand+' wrist not resting on waist');
      assert(end.ey<end.wy&&end.wy-end.ey<=30,'elbow must be slightly above the wrist');
    }
    send('wave');
    const exiting=advance(19);
    assert.equal(exiting[0].sway,rest.sway);
    assert(!exiting.at(-1).hipPose,'failed to return to idle stance');
  }
});
for (const [mood, key, chinese, japanese] of [
  ['joyful','joy','太好了，成功了！','やった！'],
  ['curious','curious','然后呢？','どうして？'],
  ['surprised','surprise','诶？居然是你！','えっ、本当？'],
  ['sleepy','sleep','晚安。','おやすみ。'],
  ['skeptical','doubt','这不太对吧。','怪しいね。'],
]) test(mood + ' recognizes both languages and makes a visible expression', () => {
  for (const text of [chinese,japanese]) {
    const {send,advance,data} = stage();
    send('none',text);
    const frames = advance(42);
    assert.equal(data.mood,mood);
    assert(peak(frames,key)>.7);
    if(mood==='sleepy'||mood==='joyful') assert(peak(frames,'blink')>.94);
    if(mood==='curious') assert(peak(frames,'roll')>.045);
    if(mood==='surprised') assert(peak(frames,'dy')>5);
    if(mood==='skeptical') assert(peak(frames,'gazeX')>.32);
    send('none');
    assert.equal(data.mood,'neutral');
    assert(advance(30).at(-1)[key]<.03);
  }
});
test('tap zones accept only deliberate input, respond differently and clear on a real action',()=>{
  const {window,data,advance,view,send} = stage();
  const actor = window.amadeusAvatar;
  for (const [zone,dy] of [['crown',-220],['face',10],['shoulder',440]]) {
    const {eyes} = actor.getAnchors();
    assert(actor.tap(eyes.x,eyes.y+dy*view.s/view.h));
    assert(!actor.tap(.5,.5));
    const frames=advance(23);
    assert.equal(data.contact,zone);
    assert.equal(data.reaction,'tap');
    if(zone==='crown') assert(peak(frames,'shy')>.4);
    if(zone==='face') assert(peak(frames,'wink')>.85 || peak(frames,'curious')>.6);
    if(zone==='shoulder') assert(peak(frames,'gazeY')>.55);
    advance(14);
    assert.equal(data.contact,'none');
    assert.equal(data.reaction,'none');
  }
  assert(actor.tap());
  advance(3);
  assert.equal(data.contact,'face');
  send('shrug');
  assert.equal(data.contact,'none');
  assert(!actor.tap());
  send('none','你好');
  assert(!actor.tap());
  assert.equal(data.taps,'4');
});
test('idle gets brief quiet looks without issuing gestures, timers or frame-rate requests',()=>{
  const {advance,rates,data} = stage();
  const samples = advance(90*12,1/12);
  assert(peak(samples,'smile')>.31 && samples.filter(p=>p.smile>.1).length<samples.length*.3);
  assert.equal(data.action,'none');
  assert.deepEqual(rates,[]);
  assert(samples.every(p=>p.lift===0&&p.secondLift===0&&p.open===0));
});
test('only three-field known states are accepted, pause cancels pending actions',()=>{
  const {window,advance,send,emit,data,rates}=stage();
  send('constructor'); send('run_script'); send('__proto__');
  emit('state',{state:'idle',action:'cheer',text:'',hand:'left'});
  assert.equal(data.action,'none');
  send('cheer');
  advance(32);
  assert.equal(data.action,'cheer');
  emit('fps',{fps:0,paused:true});
  assert(!window.amadeusAvatar.tap());
  emit('fps',{fps:12,paused:false});
  assert.equal(data.action,'none');
  const frames = advance(24);
  assert.equal(peak(frames,'lift')+peak(frames,'secondLift'),0);
  assert.deepEqual(rates,[true,false]);
});
test('reduced motion softens head turns while the expression stays readable',()=>{
  const normal=stage(),reduced=stage(true);
  for(const actor of [normal,reduced]) actor.send('wink');
  const a=normal.advance(40),b=reduced.advance(40);
  assert(peak(b,'wink')>.85);
  assert(peak(b,'roll')<peak(a,'roll')*.25);
});
test('a happy line does not close both eyes during a wink',()=>{
  const {send,advance}=stage();
  send('wink','太好了，成功了！');
  const hold=advance(35).filter(p=>p.wink>.96);
  assert(hold.length>=6 && hold.every(p=>p.blink<.02));
});
test('yaw is time based, holds the shoulders and leaves eyes, speech and expressions live',()=>{
  for(const hz of [15,30,60]){
    const {send,advance,window}=stage();
    window.amadeusMouth=.6;
    send('shake_head','不行。这个结论我不同意。');
    const frames=advance(Math.floor(1.7*hz),1/hz);
    const core=frames.filter(p=>p.armTime>.16&&p.armTime<1.30);
    for(const k of ['dx','dy','sway','breath','roll','shoulder']){
      const values=core.map(p=>p[k]);
      assert(Math.max(...values)-Math.min(...values)<.001,'unstable '+k);
    }
    assert(core.some(p=>p.no>.95)&&core.every(p=>p.open===.6));
    assert(core.some(p=>p.yaw>.22)&&core.some(p=>p.yaw<-.20));
    assert(core.some(p=>Math.abs(p.yaw-p.lockYaw)>.04),'locks should trail the turn');
    const deltas=frames.slice(1).map((p,i)=>Math.abs(p.yaw-frames[i].yaw)*hz);
    assert(Math.max(...deltas)<1.95);
    assert(Math.abs(frames.at(-1).yaw)<.001&&Math.abs(frames.at(-1).lockYaw)<.001);
  }
});
test('a shake softens for reduced motion and settles on cancellation',()=>{
  const gentle=stage(true);
  gentle.send('shake_head');
  assert(peak(gentle.advance(50),'yaw')<.045);
  const actor=stage();
  actor.send('shake_head');const peakTurn=actor.advance(9).at(-1).yaw;
  actor.send('nod');const exit=actor.advance(22);
  assert(exit[0].yaw>peakTurn*.5&&Math.abs(exit.at(-1).yaw)<.001);
  assert(exit.some(p=>p.dy>9));
  actor.send('shake_head');actor.advance(8);
  actor.emit('fps',{fps:0,paused:true});actor.emit('fps',{fps:12,paused:false});
  assert.equal(actor.advance(1)[0].yaw,0);
});
test('a refusal without an explicit action uses a smaller yaw, never a lateral neck swing',()=>{
  const {send,advance}=stage();
  send('none','我不同意。');
  const refusal=advance(55);
  assert(refusal.some(p=>p.yaw>.08)&&refusal.some(p=>p.yaw<-.07));
  assert(peak(refusal,'yaw')<.17&&peak(refusal,'dx')<2&&peak(refusal,'roll')<.006);
  send('wave','我不同意这个。');
  assert.equal(peak(advance(65),'yaw'),0);
});
