'use strict';
// Check that an unchanged cell is reused while the host clock keeps ticking.
// Compare actual canvas samples across eyes, mouth, outfit and context restore.
const {stage,run}=require('./page.cjs');
const assert=require('assert/strict');
(async()=>{
 const browser=await run();
 let env;
 try {
   env=await stage(browser,{width:1600,height:1000,manual:true});
   const {page}=env;
   const report=await page.evaluate(async()=>{
      const d=document.body.dataset,a=document.getElementById('actor');
      const g=a.getContext('2d'),orig=g.clearRect.bind(g);
      const later=ms=>new Promise(r=>setTimeout(r,ms));
      let clears=0;
      g.clearRect=(...args)=>{clears++;return orig(...args)};
      receive({type:'rate',fps:30});
      const advance=async(fn,ttl=500)=>{
        for(let i=0;i<ttl;i++){
           tick(1000/30);if(fn())return;
           await later(11);
        }
        throw Error(JSON.stringify({...d}));
      };
      const sample=()=>{
         const bytes=g.getImageData(0,0,a.width,a.height).data;
         let h=1;
         for(let i=0;i<bytes.length;i++)h=(Math.imul(31,h)+bytes[i])|0;
         return [h,d.eyeLayer,d.lips,d.visibleClip,d.wardrobe,d.frameIndex];
      };
      const steady=(n)=>{
         const start=+d.frames,first=clears;
         let changed=0,last=[d.eyeLayer,d.lips,d.frameIndex,d.visibleClip].join('/');
         for(let i=0;i<n;i++){
             tick(1000/30);
             const key=[d.eyeLayer,d.lips,d.frameIndex,d.visibleClip].join('/');
             if(key!==last)changed++;
             last=key;
         }
         return {n,advanced:+d.frames-start,painted:clears-first,changed};
      };
      await advance(()=>d.ready==='true');
      receive({type:'motion',mode:'folded'});
      await advance(()=>d.visibleClip==='cross_arms'&&d.frameIndex==='34');
      tick(34);
      const held=steady(120);
      await advance(()=>d.eyeLayer==='-1');
      const quiet=sample();
      receive({type:'mouth',active:true,open:.97});
      await advance(()=>d.lips==='3'&&d.eyeLayer==='-1');
      const speaking=sample();
      const lips=steady(60);
      receive({type:'mouth',active:false,open:0});
      await advance(()=>d.lips==='-1'&&d.eyeLayer==='-1');
      const after=sample();
      const c=clears; orig(0,0,a.width,a.height);
      a.dispatchEvent(new Event('contextrestored'));
      tick(34);const redraw=clears-c;
      await advance(()=>d.eyeLayer==='-1');
      const restored=sample();
      receive({type:'outfit',name:'lab'});
      await advance(()=>d.wardrobe==='lab'&&d.eyeLayer==='-1');
      const coat=sample();
      receive({type:'motion',mode:'full'});
      await advance(()=>d.visibleClip.startsWith('idle')&&d.art==='full');
      receive({type:'pickup',phase:'preview',shortcut:true});
      await advance(()=>d.visibleClip==='reach'&&d.grasp==='true'&&d.performing==='false');
      const item=steady(90);
      receive({type:'pickup',phase:'return',shortcut:true});
      await advance(()=>d.visibleClip==='return_file');
      await advance(()=>d.itemVisible==='false'&&d.clipType==='idle');
      return {held,lips,item,redraw,quiet,speaking,after,restored,coat,clock:d.frames};
   });
   console.log(JSON.stringify(report));
   assert.deepEqual(env.errors,[]);assert.deepEqual(env.unexpected,[]);
   assert.notEqual(report.quiet[0],report.speaking[0]);assert.notEqual(report.quiet[0],report.coat[0]);
   assert.deepEqual(report.after,report.quiet);
   assert.equal(report.redraw,1);assert.deepEqual(report.restored,report.after);
   for(const k of ['held','lips','item']){
      const s=report[k];assert.equal(s.n,s.advanced,k);
      assert(s.painted<=s.changed+1,k+' extra draws '+JSON.stringify(s));
   }
   console.log('PASS held frames, actual lips, screen refresh, outfit and file release');
 }finally{if(env)await env.close();await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
