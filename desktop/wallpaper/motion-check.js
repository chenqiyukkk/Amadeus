// Isolated acceptance only. Time completed renders, not animation requests.
// No display capture, synthetic clock, input, audio or microphone.
(() => {
  const $=id=>document.getElementById(id);
  const body=document.body, data=body.dataset, actor=$('actor'), field=$('field');
  const w=field.width, h=field.height;
  const home=()=>data.motion==='home' && data.state==='idle' && data.action==='none' &&
    data.itemVisible==='false' && data.grasp==='false';
  const ready=()=>data.ready==='true' && data.walk==='false' && data.facing==='front' &&
    data.art==='full' && +data.centerX===w/2 && field.width===w && field.height===h && home();
  if(location.origin!=='https://amadeus.invalid'||w!==3840||h!==2160||!ready()||$('amadeus-orbit')) return false;

  // Keep the original first nine columns. Append action, state, walk, settled.
  // With silent gestures, both the hand actions and the pickup use idle state.
  function phase(s) {
    if(s[10]!=='idle') return 'unexpected';
    if(s[2]==='home') return s[9]==='none'?'':s[9];
    return s[9]==='none'?s[2]:'unexpected';
  }
  function statistics(samples,codes,include) {
    let frames=0,previous=false;
    const intervals=[];
    for(let i=0;i<samples.length;i++) {
      const active=include(codes[i],samples[i]);
      if(active) {
        frames++;
        // Do not count the idle time between two gestures as a dropped frame.
        if(previous && samples[i][1]===samples[i-1][1]+1)
          intervals.push(+(samples[i][0]-samples[i-1][0]).toFixed(3));
      }
      previous=active;
    }
    intervals.sort((a,b)=>a-b);
    const ms=intervals.reduce((sum,n)=>sum+n,0);
    const pct=p=>intervals[Math.ceil(p*intervals.length)-1]||0;
    return {frames,intervals:intervals.length,seconds:+(ms/1000).toFixed(3),
      fps:ms?+(1000*intervals.length/ms).toFixed(2):0,
      medianMs:pct(.5),p95Ms:pct(.95),p99Ms:pct(.99),maxMs:pct(1),
      over50ms:intervals.filter(v=>v>50.5).length};
  }
  const start=record=>{
    if(!ready()||window.trace4k) return false;
    const samples=[], parts=[], leadInMs=record?3000:0;
    const state=window.trace4k={done:false,collected:false,samples};
    let recorder, track, ctx, sawStore=false, sawWave=false, continuous=true;
    if(record) {
      const canvas=document.createElement('canvas');
      canvas.width=w;canvas.height=h;
      ctx=canvas.getContext('2d',{alpha:false});
      ctx.fillStyle=getComputedStyle(body).backgroundColor;
      const stream=canvas.captureStream(0);
      track=stream.getVideoTracks()[0];
      const mimeType=['video/webm;codecs=h264','video/webm;codecs=vp8','video/webm'].find(t=>MediaRecorder.isTypeSupported(t));
      recorder=new MediaRecorder(stream,{mimeType,videoBitsPerSecond:18000000});
      recorder.ondataavailable=e=>{if(e.data.size) parts.push(e.data);};
      recorder.onerror=e=>{state.error=e.error?.name||'recording failed';};
      recorder.onstop=()=>{
        track.stop();
        const file=new Blob(parts,{type:'video/webm'});
        if(state.error||file.size<5000||file.size>48*1024*1024) {
          state.error=state.error||'bad stream size';state.done=true;return;
        }
        const reader=new FileReader();
        reader.onerror=()=>{state.error='stream read failed';state.done=true;};
        reader.onload=()=>{state.bytes=reader.result.split(',')[1];state.done=true;};
        reader.readAsDataURL(file);
      };
      recorder.start();
    }
    const t0=performance.now(), initialFrame=+data.frames;
    const observer=new MutationObserver(records=>{
      const t=performance.now()-t0;
      const sample=[+t.toFixed(3),+data.frames,data.motion,+data.centerX,data.grasp==='true',
        data.itemVisible==='true',data.art,data.facing,+data.direction,data.action,data.state,
        data.walk==='false'?false:data.walk==='true'?true:null,data.settled==='true'];
      samples.push(sample);
      if(records.length!==1 || sample[1]!==initialFrame+samples.length ||
          field.width!==w || field.height!==h || data.ready!=='true') continuous=false;
      const code=phase(sample);
      if(code==='store') sawStore=true;
      if(sawStore && home()) state.collected=true;
      if(code==='wave') sawWave=true;
      if(record) {
        // In the centered renderer the hand and its prop share the actor canvas.
        track.requestFrame();
        ctx.fillRect(0,0,w,h);
        const shift=actor.style.transform.match(/^translate3d\(([-.\d]+)%/);
        const x=shift?Number(shift[1])*actor.width/100:actor.getBoundingClientRect().left*w/innerWidth;
        ctx.drawImage(actor,Math.round(x),0);
      }
      const finished=t>=leadInMs+10200 && state.collected && sawWave && home();
      if(!finished && t<leadInMs+15000) return;
      observer.disconnect();
      const phases={}, codes=samples.map(phase), sequence=[];
      for(const s of samples) phases[s[2]]=(phases[s[2]]||0)+1;
      codes.forEach((c,i)=>{if(c && c!==codes[i-1]) sequence.push(c);});
      const metrics={};
      for(const name of ['raise_hand','reach','store','wave'])
        metrics[name]=statistics(samples,codes,c=>c===name);
      const pickup=c=>c==='reach'||c==='store';
      metrics.collect=statistics(samples,codes,pickup);
      // Also isolate active motion from the brief hold at the end of store.
      metrics.collectMoving=statistics(samples,codes,(c,s)=>pickup(c)&&!s[12]);
      const active=statistics(samples,codes,Boolean);
      state.result={capture:record?recorder.mimeType:'off',leadInMs,size:[w,h],phases,sequence,
        metrics,activeFrames:active.frames,activeSeconds:active.seconds,activeFps:active.fps,
        medianMs:active.medianMs,p95Ms:active.p95Ms,p99Ms:active.p99Ms,maxMs:active.maxMs,
        over50ms:active.over50ms,continuous,finished,
        tookItem:samples.some(s=>s[2]==='reach'&&s[4]&&s[5]),
        stowed:samples.some(s=>s[2]==='store'&&!s[5]),
        centered:samples.every(s=>s[3]===w/2),
        frontOnly:samples.every(s=>s[6]==='full'&&s[7]==='front'),
        noWalking:samples.every(s=>s[11]===false&&s[8]===0&&['home','reach','store'].includes(s[2]))};
      if(recorder && recorder.state!=='inactive') recorder.stop();
      else if(!recorder) state.done=true;
    });
    observer.observe(body,{attributes:true,attributeFilter:['data-frames']});
    return true;
  };
  Object.defineProperty(window,'checkFrames',{get:()=>+data.frames});
  window.measure4k=start;
  return true;
})();
