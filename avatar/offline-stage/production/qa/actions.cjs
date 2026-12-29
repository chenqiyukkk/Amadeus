'use strict';
// 16 triptychs, no skipped time and no generated intermediate poses.
// The start time of the shorter performance is staggered so every frame
// from first through last is visible at the native rate.
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const {close,encoder,canvas,take,frame,actor,folder,val,actions,HEIGHT,raw}=require('./review.cjs');
const program=[["初次见面","wave","bow","salute"],
 ["眼神","nod","wink","shake_head"],
 ["认真听讲","listen","tilt_head","ponder"],
 ["课堂时间","raise_hand","explain","idea"],
 ["小动作","fix_hair","adjust_tie","check_time"],
 ["左顾右盼","look_left","shush","look_right"],
 ["指给你看","point_left","point_up","point_right"],
 ["这边请","beckon","point_down","present"],
 ["有点为难","shrug","sigh","facepalm"],
 ["稍等一下","hands_on_hips","stop_palm","cross_arms"],
 ["回应","surprised","apologize","blush"],
 ["休息一下","yawn","stretch","rub_eye"],
 ["做得好","thumbs_up","clap","high_five"],
 ["小小庆祝","cheer","victory","peace"],
 ["活动一下","balance","dance","laugh"],
 ["下次见","welcome","heart","farewell"]];
const shots=program.flatMap(row=>row.slice(1));
assert.deepEqual(shots.slice().sort(),actions.map(a=>a.id).sort());
const W=1920,H=1080,F=30,C=640,top=104,base=931,foot=960;
const full=val('still','0')!=='1',compact=val('tier')==='compact';
const {layer,c,text,fill,still}=canvas(W,H);
const accent='#9b4137',type='#242529',mute='#67686c',tau='#e9e8e4',paper='#fcfbf8';
const pad=n=>('0'+n).slice(-2);
const fits={1:1825,2:1690,4:1490,5:1630,8:1370,9:1280,10:1450,12:1220,15:1030};
function makeEntry(id,j,k){
 const wear=(j+k)%2?'lab':'classic';
 const take0=take(wear,id,compact);
 const {clip,n,ppu}=take0,seconds=clip.seconds;
 const f=Math.round(seconds*F);
 assert.equal(n,f);
 const label=actions.find(a=>a.id===id).label;
 const rects=clip.frames?.map(cell=>cell.rect);
 const left=rects?Math.min(...rects.map(s=>s[4])):-560;
 const right=rects?Math.max(...rects.map(s=>s[4]+s[2])):560;
 const a=rects?Math.max(...rects.map(s=>-s[5])):1810;
 const scale=HEIGHT*ppu;
 return {wear,id,label,n,f,seconds,left:left/scale,right:right/scale,top:a/scale};
}
const cuts=program.map(([title,...ids],j)=>{
 const cast=ids.map((id,k)=>makeEntry(id,j,k));
 const tallest=Math.max(...cast.map(s=>s.top));
 const limit=Math.floor(Math.min(...cast.map(o=>Math.min((C-38)/(o.right-o.left),(C/2+72)/Math.max(-o.left,o.right)))));
 let size=Math.min(fits[j]||777,limit);
 if(size<965)size=Math.min(777,size,Math.floor((base-top-22)/tallest));
 const ground=size<=805?base:Math.floor(top+22+size*tallest);
 for(const o of cast){
    const min=19-C/2-o.left*size,max=C/2-19-o.right*size;
    o.size=size;o.ground=ground;o.pan=Math.round(Math.max(min,Math.min(0,max)));
    assert(o.pan+o.left*size>=-C/2+18&&o.pan+o.right*size<=C/2-18&&ground-o.top*size>=top+19);
    delete o.left;delete o.right;delete o.top;
 }
 const count=Math.max(...cast.map(o=>o.f))+11;
 for(const s of cast)s.start=Math.floor((count-s.f-1)*.37);
 return {title,cast,count};
});
const total=cuts.reduce((a,b)=>a+b.count,0);
async function paint(j,i,t){
 const {title,cast,count}=cuts[j];
 fill(0,0,W,H,paper);
 fill(0,top,W,foot-top,tau);
 fill(48,36,5,32,accent);
 text('动作图鉴',75,51,31,type,'YaHeiB');
 text(pad(j+1)+'   /   16',286,51,24,accent,'Consolas');
 text(title,490,52,27,type,'YaHeiB');
 text('经典常服    ·    白大褂',W-298,52,23,mute,'YaHei','right');
 text('1.00×    /    30 fps',W-48,52,22,type,'Consolas','right');
 for(const [k,o] of cast.entries()){
   const at=Math.max(0,Math.min(o.f,i-o.start)),x=k*C;
   const f=await frame(o.wear,o.id,at,compact);
   if(k)fill(x-1,top,2,foot-top,'#fff');
   c.save();c.beginPath();c.rect(x+1,top,C-2,foot-top);c.clip();
   if(o.ground===base)fill(x,base,C,1,'#dad8d4');
   actor(c,f,x+C/2+o.pan,o.ground,o.size,o.ground===base);c.restore();
   fill(x+37,foot+41,3,23,accent);
   text(pad(j*3+k+1),x+55,foot+53,23,accent,'Consolas');
   text(o.label,x+114,foot+54,30,type,'YaHeiB');
   text(o.seconds.toFixed(2)+' s',x+C-42,foot+55,21,mute,'Consolas','right');
   if(k)fill(x-1,foot+30,1,51,'#e1ded9');
 }
 fill(0,H-5,W,5,'#e9e5df');fill(0,H-5,W*(t+1)/total,5,accent);
}
(async()=>{
 const vid=full?encoder('Amadeus-Actions.mp4',W,H,F):null;
 let t=0;
 try{
  for(const [j,cut] of cuts.entries()){
   const mid=Math.floor(cut.count*.45);
   for(let i=0;i<cut.count;i++,t++){
     if(!full&&i!==mid)continue;
     await paint(j,i,t);
     if(i===mid)still('trio-'+pad(1+j));
     if(vid)await vid.write(layer);
   }
   console.log('Part',j+1,'/',cuts.length,t);
  }
 }finally{if(vid)await vid.end();close()}
 assert.equal(total,t);
 fs.writeFileSync(path.join(folder,'action-timing.json'),JSON.stringify({width:W,height:H,fps:F,frames:t,seconds:t/F,raw:!!raw,compact,cuts},null,2));
 console.log('OK',t,'frames,',shots.length,'actions');
})().catch(e=>{console.error(e.stack);process.exitCode=1});
