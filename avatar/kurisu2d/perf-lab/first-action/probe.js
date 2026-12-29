(() => {
  'use strict';
  if(location.pathname!=='/wallpaper.html'||window!==top)return;
  const now=()=>performance.now();
  let from=now(),frames=[],events=[],longTasks=[],actionStart=0,previousEnd=null;
  const q=x=>Math.round(x*10)/10;
  const warm=[];
  if (window.OffscreenCanvas) {
    const transfer=OffscreenCanvas.prototype.transferToImageBitmap;
    OffscreenCanvas.prototype.transferToImageBitmap=function(...args){
      const result=transfer.apply(this,args);
      if(this.width===384&&this.height===384)warm.push(q(now()));
      return result;
    };
  }
  const listener=e=>{
    const t=now(),d=e.detail;
    if (d.state!=='idle'||d.action!=='none') actionStart=t;
    const record={t:q(t),state:d.state,action:d.action,text:!!d.text};
    events.push(record);
    queueMicrotask(()=>{record.handlerMs=q(now()-t)});
  };
  addEventListener('amadeus:state',listener,true);
  if(PerformanceObserver.supportedEntryTypes.includes('longtask')){
    new PerformanceObserver(list=>{
      for(const e of list.getEntries())if(e.startTime>=from)longTasks.push([q(e.startTime),q(e.duration)]);
    }).observe({entryTypes:['longtask']});
  }
  // Wrap the bridge's scheduler. Do not add a ticker or touch the actor canvas.
  const schedule=requestAnimationFrame;
  window.requestAnimationFrame=fn=>schedule(ts=>{
    const body=document.body,d=body?.dataset,prev=d?.frames;
    const t=now();
    try{return fn(ts)}finally{
      if(d&&prev!==d.frames){
        const end=now(),w=document.querySelector('#actor')?.__wrist;
        frames.push([q(end),q(end-t),q(t-ts),+d.frames,d.action,w?.frame??-1,q((w?.flex??0)*1000),d.hand]);
      }
    }
  });
  function sample(){
    const d=document.body.dataset,first=frames[0],last=frames.at(-1);
    const gaps=frames.slice(1).map((x,i)=>q(x[0]-frames[i][0]));
    const max=a=>a.length?Math.max(...a):null;
    const sorted=gaps.slice().sort((a,b)=>a-b);
    const info={from:q(from),until:q(now()),total:frames.length,actionStart:q(actionStart),events,longTasks,
      gapIn:first&&previousEnd!==null?q(first[0]-previousEnd):null,
      gapMax:max(gaps),gap95:sorted[Math.ceil(gaps.length*.95)-1]??null,
      slow:gaps.filter(x=>x>125).length,
      fps:frames.length>1?q((frames.length-1)*1000/(last[0]-first[0])):0,
      drawMax:max(frames.map(x=>x[1])),lateMax:max(frames.map(x=>x[2])),
      dataFrames:+d.frames,hidden:document.hidden,art:d.art,walk:d.walk,
      warmed:warm};
    if(events.length||frames.length<160)info.frames=frames;
    else info.largest=gaps.map((g,i)=>[g,...frames[i+1].slice(0,4)]).sort((a,b)=>b[0]-a[0]).slice(0,6);
    if(last)previousEnd=last[0];
    from=now();frames=[];events=[];longTasks=[];actionStart=0;
    return info;
  }
  window.__first=Object.freeze({sample});
})();
