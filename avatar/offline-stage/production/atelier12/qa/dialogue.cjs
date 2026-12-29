'use strict';
// Capture the released player's actual transparent actor under a synthetic
// 30 Hz host clock. Only the clock and the scripted messages are simulated.
// The C# fixture measured the final approved cached PCM, never a microphone.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const {run,stage,root,arg}=require('./page.cjs');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const out=path.resolve(arg('out','lines')),folder=path.resolve(arg('clock'));
const timing=JSON.parse(fs.readFileSync(path.join(folder,'timing.json'),'utf8'));
const selections=[
 ['wave','ja-JP','classic','闲时问候','wave'],
 ['companion.hoverlines.08','zh-CN','classic','指针停留','listen'],
 ['companion.lines.01','ja-JP','classic','闲时随想','idea'],
 ['companion.gesture.fix_hair','ja-JP','lab','整理一下刘海','fix_hair'],
 ['companion.gesture.heart','zh-CN','lab','比个心','heart'],
 ['companion.drop.received','ja-JP','lab','接住实验笔记','reach','preview'],
 ['companion.drop.recycled','ja-JP','lab','确认回收','store','store'],
 ['companion.drop.received','zh-CN','classic','接住快捷方式','reach','preview',true],
 ['companion.drop.adminaccepted','zh-CN','classic','请求管理员运行','offer','clear',true,'raise_hand']
];
const full=arg('frames','all')==='all';
const limit=+arg('limit',selections.length);
const F=30,axes=[1232,1172],timeline=[];
const pause=t=>new Promise(r=>setTimeout(r,t));
const target=k=>path.join(out,k+'.png');
async function stamp(env,opening,save){
  const result=await env.page.evaluate(({opening,save,w,h})=>{
    receive({type:'mouth',active:true,open:opening});
    tick(1000/30);
    const d=document.body.dataset,a=document.getElementById('actor');
    const v={lips:+d.lips,pose:d.visibleClip,index:+d.frameIndex,tier:+d.ppu,state:d.state,hand:d.itemVisible,clock:d.audioClock};
    if(save){
       const key=window.cropField||(window.cropField=document.createElement('canvas'));
       if(key.width!==w||key.height!==h){key.width=w;key.height=h}
       const g=key.getContext('2d',{alpha:true,willReadFrequently:true});
       g.clearRect(0,0,w,h);g.drawImage(a,Math.round((w-a.width)/2),0);
       v.image=key.toDataURL('image/png').split(',')[1];
    }
    return v;
  },{opening,save,w:axes[0],h:axes[1]});
  return result;
}
(async()=>{
 if(fs.existsSync(out)&&fs.readdirSync(out).length)throw Error('Choose a fresh capture folder');
 fs.mkdirSync(out,{recursive:true});
 const chrome=await run();let env=null,previous='',seq=0,player;
 try{
   for(const [key,lang,wear,label,id,phase,shortcut,reply] of selections.slice(0,limit)){
      const take=timing.find(q=>q.key===key&&q.lang===lang);
      const pcm=fs.readFileSync(path.join(folder,key+'.'+lang+'.pcm'));
      assert.equal(hash(pcm),take.sha256);
      assert.equal(pcm.length,take.samples*2);
      if(!env||wear!==previous){
        if(env){assert.deepEqual(env.errors,[]);assert.deepEqual(env.unexpected,[]);await env.close()}
        env=await stage(chrome,{manual:true,host:false,width:1616,height:2016,outfit:wear});
        previous=wear;
        player=env.assets.manifest.playerSHA256;
        await env.send({type:'rate',fps:F});
        await env.state();await pause(145);
        await stamp(env,0,false);
      }
      const {page,send,state}=env;
      if(phase)await send({type:'pickup',phase,shortcut:!!shortcut});
      if(!phase||reply){
        if(!phase&&take.tag==='Aside')await send({type:'ambient-caption',text:take.zh});
        await state(reply||id,take.zh,'speaking',lang==='ja-JP'?take.ja:null);
      }
      const rec={key,lang,wear,label,id,phase,reply,shortcut:!!shortcut,zh:take.zh,ja:take.ja,ms:take.ms,samples:take.samples,sha256:take.sha256,from:seq,frames:[]};
      const spoken=take.levels.length;
      const has=new Set();
      let complete=false;
      // Wait for frame zero before the first syllable, as the desktop gallery does.
      for(let k=0;k<175;k++){
        const probe=await stamp(env,0,false);
        if(probe.pose===id){assert.equal(probe.index,0);break}
        if(k===174)throw Error('No entry for '+id+' '+JSON.stringify(probe));
        await pause(28);
      }
      // Read the already clocked entry frame once, without charging another host tick.
      const first=await page.evaluate(([w,h])=>{
          const field=document.createElement('canvas');field.width=w;field.height=h;
          const a=document.getElementById('actor'),g=field.getContext('2d');
          g.drawImage(a,Math.round((w-a.width)/2),0);
          const d=document.body.dataset;
          return {lips:+d.lips,pose:d.visibleClip,index:+d.frameIndex,tier:+d.ppu,state:d.state,hand:d.itemVisible,clock:d.audioClock,image:field.toDataURL().split(',')[1]};
      },axes);
      for(let i=0;i<300;i++){
        const save=full||i===0||i===10||i===24||i===32||i===47||i===56||i===65;
        const value=take.levels[i]||0;
        const frame=i===0?first:await stamp(env,value/10000,save);
        if(save)fs.writeFileSync(target(seq),Buffer.from(frame.image,'base64'));
        delete frame.image;
        assert.equal(frame.lips,take.visemes[i]??0,'PCM level '+key+' at '+i);
        assert.equal(frame.clock,'true');assert.equal(frame.tier,1088);
        has.add(frame.pose);rec.frames.push(frame);
        seq++;
        const finished=id==='reach'?frame.hand==='true':frame.pose.startsWith('idle');
        if(i>=spoken+9&&finished&&(!reply||has.has(reply))){complete=true;break}
        if(!full)await pause(22);
      }
      assert(complete,'Unfinished '+key+' '+JSON.stringify([...has]));
      assert(has.has(id));if(reply)assert(has.has(reply));
      for(const pose of [id,reply].filter(Boolean)){
        const numbers=rec.frames.filter(f=>f.pose===pose).map(q=>q.index);
        const seen=[...new Set(numbers)];
        assert.equal(seen[0],0);assert.equal(seen.length,Math.max(...seen)+1);
        assert(Math.max(...numbers)>12);
      }
      assert(rec.frames.some(q=>q.lips>1));
      rec.count=rec.frames.length;
      console.log(key,lang,id,rec.count,Array.from(has).join(','),rec.frames.filter(f=>f.lips>0).length,'active mouth samples');
      timeline.push(rec);
      await send({type:'mouth',active:false,open:0});
      await state();
   }
   assert.deepEqual(env.errors,[]);assert.deepEqual(env.unexpected,[]);
   fs.writeFileSync(path.join(out,'live.json'),JSON.stringify({player,full,axes,fps:F,frames:seq,clips:timeline}));
   console.log('Verified',timeline.length,'cues,',seq,'draws',player.slice(0,12));
 }finally{
   if(env)await env.close();await chrome.close();
 }
})().catch(e=>{console.error(e.stack);process.exitCode=1});
