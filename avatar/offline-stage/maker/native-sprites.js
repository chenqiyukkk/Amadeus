// Optional pinned sprite set, restricted to the lab coat in the full-length view.
// The ordinary stage still owns captions, its frame budget, hover/tap signals,
// layout limits, the host audio clock, and every non-lab or close-up pose.
function makeSpriteStudy(data, reduced, icon) {
  const {clips,images,palm,expressions}=offlineAssets;
  const px=4301/758, stepSize=Math.round(clips.walkRight.stridePx*px);
  const cache=new Map(), speech=new Image();
  let failure=false,elapsed=0,lastAction='',wait=0,display=null,previousPick='',gripFrame=0;
  let activeGesture=null;
  if(expressions)speech.src=images.expression;
  const actions={wave:'wave',nod:'nod',shake_head:'shake',raise_hand:'explain',
    explain:'explain',ponder:'think',bow:'bow',shrug:'shrug',cheer:'cheer',
    hands_on_hips:'think',wink:'nod'};
  const enabled=()=>!failure&&data.outfit==='lab'&&data.art==='full';
  const onError=()=>{failure=true;data.offline='unavailable';};
  function request(name){
    let page=cache.get(name);
    if(!page){
      page=new Image();page.decoding='async';page.onerror=onError;page.src=images[name];
    } else cache.delete(name);
    cache.set(name,page);
    // Keep the neutral pose resident for all action endpoints.
    if(cache.size>4)for(const k of cache.keys()){
      if(cache.size<=4)break;
      if(k!=='idle' && k!==display?.name && k!==name)cache.delete(k);
    }
    return page.complete&&page.naturalWidth?page:null;
  }
  request('idle');
  const ready=cache.get('idle').decode().catch(onError);
  function begin(from,to){
    const dir=Math.sign(to-from),side=dir<0?'Left':'Right';
    request('turn'+side);request('walk'+side);
    return {dir,side,frame:0,origin:from,target:to,cycles:Math.round(Math.abs(to-from)/stepSize)};
  }
  function sample(trip,dt,busy){
    const a=trip.study;
    // Distances are quantized to a full gait cycle and the sprite and
    // horizontal axis advance on the same 24 Hz step, including a reversal.
    if(busy&&a.cycles>1){
      a.cycles=Math.min(a.cycles,Math.max(1,Math.ceil((a.frame-20)/24)));
      trip.to=a.target=a.origin+a.dir*stepSize*a.cycles;
    }
    const n=24*a.cycles;
    if(request('turn'+a.side)&&request('walk'+a.side)){
      a.frame+=24*Math.min(.08,dt);
      trip.time+=dt;
    }
    const f=Math.min(40+n,Math.floor(a.frame+1e-5)),end=f>=20+n;
    const turning=f<20||end;
    const idx=end?40+n-f:f<20?f:(f-20)%24;
    const x=a.origin+a.dir*stepSize*Math.max(0,Math.min(1,(f-20)/n))*a.cycles;
    const angle=turning?idx/20:1;
    return {x,turn:angle,facing:angle<.22?'front':angle<.78?'quarter':'profile',
      direction:a.dir,done:f>=40+n,sheet:(turning?'turn':'walk')+a.side,idx};
  }
  function expressionsAt(g,p,name,n,x,y){
    const part=expressions?.clips[name]?.[n];
    if(!part||!speech.complete||!speech.naturalWidth)return;
    const {width:w,height:h,cols}=expressions,{cell,split}=part;
    const u=cell%cols*w,v=Math.floor(cell/cols)*h;
    if(p.blink>.47)g.drawImage(speech,u,v,w,split,x+part.x*px,y+part.y*px,w*px,split*px);
    if(p.open>.09){
      g.save();g.globalAlpha=.56+.44*Math.min(1,p.open);
      g.drawImage(speech,u,v+split,w,h-split,x+part.x*px,y+(part.y+split)*px,w*px,(h-split)*px);g.restore();
    }
  }
  function draw(g,p,w,dt){
    if(!enabled()){
      data.offline=failure?'unavailable':'original';display=null;activeGesture=null;gripFrame=0;return false;
    }
    const phase=data.pickup;
    const receiving=phase!=='clear'&&phase!=='stored';
    const delta=Math.max(0,Math.min(.08,dt))*24;
    let name='idle',n=0;
    if(w?.sheet){
      name=w.sheet;n=w.idx;elapsed=0;activeGesture=null;gripFrame=0;lastAction='';
    } else if(receiving||gripFrame>0){
      name='reach';elapsed=0;activeGesture=null;lastAction='';
      if(phase!==previousPick)wait=0;
      if(request(name))wait+=delta;
      const hold=phase==='reach'||phase==='preview'||phase==='restore'&&wait<19;
      if(hold){
        if(gripFrame>19)gripFrame=39-gripFrame;
        gripFrame=Math.min(19,gripFrame+(reduced.matches?20:delta));
      }else if(request(name)){
        if(gripFrame>0&&gripFrame<19)gripFrame=39-gripFrame;
        gripFrame=gripFrame>=39?0:gripFrame+delta;
      }
      n=Math.min(39,Math.floor(gripFrame));
    } else {
      const action=data.action!=='none'?data.action:
        data.state==='thinking'?'ponder':data.reaction==='tap'?'nod':data.hover==='true'?'wave':'';
      if(action&&action!==lastAction&&actions[action]&&!activeGesture&&!reduced.matches){
        activeGesture={name:actions[action],frame:0};
      }
      lastAction=action;
      if(activeGesture){
        const gesture=activeGesture;
        name=gesture.name;
        if(request(name))gesture.frame+=delta;
        n=Math.min(clips[name].count-1,Math.floor(gesture.frame));
        if(n>=clips[name].count-1){activeGesture=null;elapsed=0;}
      }else{
        elapsed=(elapsed+delta)%clips.idle.count;
        n=reduced.matches?0:Math.floor(elapsed);
      }
    }
    previousPick=phase;
    let img=request(name);
    if(!img){
      if(display){name=display.name;n=display.n;img=display.img;}
      else{name='idle';n=0;img=request(name);if(!img)return false;}
    }
    display={name,n,img};
    const c=clips[name],x=509-240*px,y=4310-783*px;
    g.save();
    g.imageSmoothingQuality='high';
    g.drawImage(img,(n%c.cols)*480,Math.floor(n/c.cols)*800,480,800,x,y,480*px,800*px);
    expressionsAt(g,p,name,n,x,y);
    if(p.item){
      const hand=palm[name==='reach'?n:0];
      g.translate(x+hand[0]*px,y+hand[1]*px);
      g.scale(1.33*p.shrink,1.33*p.shrink);
      icon(g,p.shortcut);
    }
    g.restore();
    if(data.offline!==name)data.offline=name;
    data.offlineFrame=String(n);
    return true;
  }
  return {enabled,stepSize,begin,sample,draw,ready};
}
