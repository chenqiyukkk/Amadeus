'use strict';
// Local, silent performance captured directly from the portrait canvas.
// Each line is original and exists only in this offline demonstration.
const assert=require('node:assert/strict');
const {runClip}=require('./dialogue.cjs');
const plan=[
  [750,'none',''],
  [2190,'wink','有个问题，想听听你的意见。'],
  [3620,'ponder','为什么咖啡总在我想到答案前变凉？','curious'],
  [3270,'explain','假设，是因为我想得太久……'],
  [2540,'shake_head','不行。这个结论我不同意。','refusal'],
  [3190,'shrug','还是说，这个杯子有点可疑？','skeptical'],
  [4040,'hands_on_hips','我就知道，问题出在杯盖上。','proud'],
  [3300,'cheer','太好了！这次还热着。','joyful'],
  [2900,'bow','今天也辛苦了。一起休息一下吧。','caring'],
  [1300,'none','']
].map(([durationMs,action,text,mood='neutral'])=>({durationMs,state:text?'speaking':'idle',action,text,mood}));
function overlay(){
  document.body.style.backgroundColor='#b4c6df';
  // Keep the subtitle below both resting hands in this half-length shot.
  Object.assign(document.getElementById('caption').style,{bottom:'.65%',padding:'.15em 1.18em .24em',
    fontSize:'2.1vmin',lineHeight:'1.22'});
  // Observe instead of drawing an animation overlay.
  return {columns:['leftArm','rightArm'],paint(){
    const wrists=document.getElementById('actor').__wrists;
    return [+wrists.left.flex.toFixed(3),+wrists.right.flex.toFixed(3)];
  }};
}
function check({cues,frames,columns}){
  assert.equal(cues.length,plan.length);
  for(const [i,cue] of cues.entries()){
    const rows=frames.filter(f=>f[2]===i);
    assert.deepEqual(cue.moods,[cue.mood]);
    const both=rows.map(f=>[f[columns.indexOf('leftArm')],f[columns.indexOf('rightArm')]]);
    assert.deepEqual(both.at(-1),[0,0]);
    if(['cheer','shrug','hands_on_hips'].includes(cue.action))assert(both.some(([l,r])=>l===1&&r===1));
    if(['ponder','explain'].includes(cue.action))assert(both.some(([l,r])=>l+r===1));
    if(['cheer','bow'].includes(cue.action))assert(rows.some(f=>f[8]>.98));
  }
}
runClip({plan,name:'Acting',overlay,check}).catch(error=>{console.error(error);process.exitCode=1});
