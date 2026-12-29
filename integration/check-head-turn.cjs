'use strict';
// Inspect the rendered pixels. A flat slide or roll can have a large nose path
// but still have very little displacement relative to the skull at nose height.
const assert = require('node:assert/strict');
const {mkdirSync, writeFileSync, readFileSync} = require('node:fs');
const {createHash} = require('node:crypto');
const {join} = require('node:path');
const fixture=require('./companion-page.cjs');
const run=require('../avatar/tests/chromium.cjs');
const baseline=process.argv.includes('--baseline'), fallback=process.argv.includes('--fallback');
const script=join(__dirname,baseline?'../desktop/.cache/companion-motion-20261227.10/actor-baked.js':
  fallback?'../avatar/kurisu2d/bundle.js':'../desktop/actor-baked.js');
const out=join(__dirname,'test-output/head-turn');
mkdirSync(out,{recursive:true});
const name=baseline?'before':fallback?'source':'desktop';
function observe(){
  const actor=document.getElementById('actor'), ctx=actor.getContext('2d',{willReadFrequently:true});
  const s=Math.min(.946*actor.height/1514,innerWidth/999);
  const ax=Math.round(actor.width/2)-509*s,ay=Math.round(actor.height-1514*s);
  const sheet=document.createElement('canvas'), pen=sheet.getContext('2d');
  sheet.width=1400;sheet.height=884;
  const round=v=>Math.round(v*10)/10;
  const lowX=Math.round(ax+105*s),lowY=Math.round(ay+266*s);
  const width=Math.floor(816*s),height=Math.floor(608*s);
  window.sample=(time,i)=>{
    const px=ctx.getImageData(lowX,lowY,width,height).data;
    const center=(l,t,r,b,test)=>{
      let sum=0,ys=0,n=0;
      for(let y=Math.round(ay+t*s)-lowY;y<ay+b*s-lowY;y++)
        for(let x=Math.round(ax+l*s)-lowX;x<ax+r*s-lowX;x++){
          const k=4*(y*width+x);
          if(px[k+3]>155&&test(px[k],px[k+1],px[k+2])){
            n++;sum+=x;ys+=y;
          }
        }
      return n?{x:round((sum/n+lowX-ax)/s),y:round((ys/n+lowY-ay)/s),n}:null;
    };
    const outline=y=>{
      const k=Math.round(ay+y*s)-lowY;
      const visible=x=>px[4*(k*width+x)+3]>165;
      let l=0,r=width-1;
      while(l<r&&!visible(l))l++;
      while(r>l&&!visible(r))r--;
      return round(((l+r)/2+lowX-ax)/s);
    };
    const iris=(r,g,b)=>b-r>11&&g>15&&b>33;
    const l=center(311,357,505,463,iris),r=center(523,357,714,463,iris);
    const bridge=center(427,475,599,514,(r,g,b)=>g<165&&r<207&&b<162);
    const tie=center(445,714,596,805,(r,g,b)=>r>g*1.8&&b>g*1.13&&g<90);
    const hair=outline(487);
    if(i>=0){
      const x=i%4*350,y=Math.floor(i/4)*442;
      const gradient=pen.createLinearGradient(x,y,x+350,y+400);
      gradient.addColorStop(0,'#c5d6ed');gradient.addColorStop(1,'#91bacc');
      pen.fillStyle=gradient;pen.fillRect(x,y,350,442);
      pen.drawImage(actor,ax+157*s,ay-22*s,704*s,812*s,x,y,350,404);
      pen.fillStyle='#162841';pen.fillRect(x,y+404,350,38);
      pen.fillStyle='#d6f5ff';pen.font='16px "Segoe UI"';pen.textAlign='center';pen.fillText((time/1000).toFixed(2)+' s',x+175,y+429);
    }
    return {time,frame:+document.body.dataset.frames,bridge,tie,hair,crown:outline(289),
      offset:bridge?round(bridge.x-hair):null,slope:l&&r&&l.n>40&&r.n>40?round(r.y-l.y):null,eyes:[l,r]};
  };
  window.sheetPng=()=>sheet.toDataURL().split(',')[1];
}
const range=arr=>+(Math.max(...arr)-Math.min(...arr)).toFixed(1);
run(async browser=>{
  const hash=createHash('sha256').update(readFileSync(script)).digest('hex');
  const result={hash,browser:browser.version()};
  for(const [label,action,text] of [['command','shake_head','不行，结论可没那么好下。'],['speech','none','不行，我不同意。']]){
    const {page,tick,cue,close}=await fixture(browser,{script,view:'front',width:1728,height:1440});
    await page.evaluate(observe);
    const times=[0,160,320,520,720,920,1120,1680], rows=[];
    for(let t=0;t<=1800;t+=40){
      if(t)await tick(40);
      rows.push(await page.evaluate(([t,i])=>sample(t,i),[t,times.indexOf(t)]));
      if(!t)await cue(action,text);
    }
    writeFileSync(join(out,name+'-'+label+'.png'),Buffer.from(await page.evaluate(()=>sheetPng()),'base64'));
    const valid=rows.filter(r=>r.offset!==null&&r.tie);
    const stats={noseWithinHead:range(valid.map(r=>r.offset)),crown:range(valid.map(r=>r.crown)),
      collar:range(valid.map(r=>r.tie.x)),eyeSlope:range(valid.filter(r=>r.slope!==null).map(r=>r.slope)),
      samples:valid.length};
    result[label]={stats,rows};
    console.log(name,label,JSON.stringify(stats));
    await close();
  }
  writeFileSync(join(out,name+'.json'),JSON.stringify(result,null,2));
  if(baseline)return;
  for(const label of ['command','speech']){
    const {stats,rows}=result[label];
    const directional=label==='command'?18:9;
    assert(stats.samples>=43,'facial landmarks lost');
    assert(stats.noseWithinHead>2*directional,'nose does not turn with respect to the head');
    assert(stats.crown<stats.noseWithinHead*.46,'lateral head swing');
    assert(stats.collar<9,'unstable collar');
    assert(stats.eyeSlope<11,'excessive head roll');
    const start=rows[0].offset;
    assert(rows.some(r=>r.time<=480&&r.offset-start>directional));
    assert(rows.some(r=>r.time>480&&r.time<=920&&r.offset-start<-directional));
    assert(Math.abs(rows.at(-1).offset-start)<6,'did not return to centre');
  }
}).catch(e=>{console.error(e);process.exitCode=1});
