// A walk is a bounded excursion from the saved position. All deltas
// are design units, never absolute desktop positions.
function makeStrollController(data,reduced,getView,isPaused) {
  let trip=null, preference=-1;
  const api=()=>window.amadeusLayout;
  const floor=()=>{
    if(api())return api().floor();
    const v=getView();
    if(!v)return null;
    const limit=Math.max(0,(v.w*.47/v.s)-960);
    return {min:-limit,max:limit,unit:v.s};
  };
  function notify(message){
    // No per-frame messages and no pointer or conversation data leave the page.
    if(api())window.chrome?.webview?.postMessage?.(message);
  }
  function place(x){
    if(api())return api().shift(x);
    return Math.round(x*(getView()?.s||0));
  }
  function pose(w){
    const facing=w?.facing||'front',dir=String(w?.direction||0);
    if(data.direction!==dir)data.direction=dir;
    if(data.facing!==facing)data.facing=facing;
    data.walk=String(!!w);
  }
  function stop(){
    if(!trip)return;
    trip=null;place(0);pose(null);data.stroll='home';
    notify('home');
  }
  function stride(from,to,home){
    trip={from,to,x:from,time:0,rest:0,home};
    data.stroll=home?'return':'out';
    pose(strollPose(from,to,0));
    notify('stride');
  }
  function start(direction=0,ambient=false){
    if(![-1,0,1].includes(direction)||isPaused()||document.hidden||data.art!=='full'||
        data.pickup!=='clear'||data.motion!=='home')return 'unavailable';
    if(reduced.matches)return 'reduced';
    if(trip)return 'moving';
    if(ambient && (data.state!=='idle'||data.action!=='none'||data.hover==='true'))return 'unavailable';
    const r=floor();
    if(!r)return 'unavailable';
    const space=d=>d<0?-r.min:r.max;
    const min=510, normal=ambient?1440:1680;
    const best=space(preference)>=normal||space(preference)>=space(-preference)?preference:-preference;
    const side=direction||best, room=space(side);
    if(!Number.isFinite(room)||room<min)return 'blocked';
    preference=-side;
    stride(0,side*Math.min(normal,room),false);
    return 'started';
  }
  function rest(seconds){
    const pixels=place(trip.x);
    if(pixels===false || Math.abs(trip.x)<1){stop();return;}
    trip.rest=seconds;trip.brake=0;
    data.stroll='rest';pose(null);
    notify('rest:'+pixels);
  }
  // An explicit follow-up may replace the automatic trip home only once
  // the turn has finished. Start from the planted feet, never from x=0.
  function advance(direction){
    if(!trip || ![-1,0,1].includes(direction) || isPaused() || document.hidden ||
        data.art!=='full'||data.pickup!=='clear'||data.motion!=='home')return 'unavailable';
    if(!trip.rest)return 'moving';
    if(reduced.matches)return 'reduced';
    const r=floor(),x=trip.x;
    if(!r||x<r.min||x>r.max)return 'unavailable';
    const d=direction||-Math.sign(x), limit=d<0?r.min:r.max;
    if((limit-x)*d<510)return 'blocked';
    const room=limit*d;
    const goal=x*d<0?(room<510?0:Math.min(1680,room)):Math.min(room,x*d+1680);
    preference=-d;
    stride(x,d*goal,goal===0);
    return 'started';
  }
  function frame(dt,p){
    if(!trip)return null;
    const r=floor();
    if(!r || p.art!=='full'||data.pickup!=='clear'||data.motion!=='home'||reduced.matches||
        trip.x<r.min||trip.x>r.max||(!trip.rest&&(trip.to<r.min||trip.to>r.max))) {
      stop();return null;
    }
    const busy=data.state!=='idle'||data.action!=='none'||data.reaction==='tap';
    if(trip.rest>0) {
      if(busy||data.hover==='true')trip.rest=Math.max(.75,trip.rest);
      else trip.rest-=dt;
      if(trip.rest>0)return null;
      stride(trip.x,0,true);
    }
    // A walk may follow a gesture immediately, for example from the input
    // window. Keep drawing the actual arm descent before the pivot starts.
    if(!trip.time&&!busy&&p.retracting){p.active=true;return null;}
    // A stride can start between two low-rate idle callbacks, or right when
    // the system is busy decoding a frame. Do not charge the turn for that
    // idle time or skip the intermediate view during one late callback.
    dt=Math.min(dt,trip.time?1/20:1/30);
    trip.time+=dt;
    let w=strollPose(trip.from,trip.to,trip.time);
    // Let a planted foot take the weight when an utterance interrupts
    // the walk. Ease to a frontal stance without snapping to the origin.
    if(busy&&!trip.brake)trip.brake={age:0,w};
    if(trip.brake){
      const b=trip.brake;b.age+=dt;
      const settle=step(b.age,0,.32);
      w={...b.w};
      const dir=w.direction<0?1:-1;
      const foot=w.planted==='near'?w.nearX:w.farX;
      // Use the same easing on the original root and the leg's local
      // displacement. Their sum is the planted sole's world coordinate.
      w.x=b.w.x+foot*profileScale*dir*settle;
      // Reverse the current pivot along the same curve. Changing the lead
      // half-way would instantly swap the head and pelvis rotation offsets.
      w.returning=b.w.returning||b.w.turn===1;
      w.x=Math.max(Math.min(trip.from,trip.to),Math.min(Math.max(trip.from,trip.to),w.x));
      for(const key of ['nearX','farX','nearUp','farUp','weight','bob'])w[key]*=1-settle;
      const stopTime=.52;
      w.turn*=1-strollAngle((b.age-.075)/(stopTime-.075));
      w.facing=w.turn<.24?'front':w.turn<.78?'quarter':'profile';
      if(b.age>=stopTime){trip.x=w.x;rest(.95);return null;}
    }
    trip.x=w.x;
    if(w.done){
      if(trip.home)stop();
      else rest(1.35);
      return null;
    }
    if(place(w.x)===false){stop();return null;}
    pose(w);
    p.active=true;
    return w;
  }
  data.stroll='home';
  addEventListener('amadeus:fps',e=>{if(e.detail?.paused)stop()});
  addEventListener('amadeus:motion',e=>{if(['collect','miss','reset','front','folded','close'].includes(e.detail))stop()});
  addEventListener('amadeus:pickup',e=>{if(e.detail?.phase!=='clear')stop()});
  addEventListener('amadeus:viewport',stop);
  addEventListener('resize',stop);
  addEventListener('visibilitychange',()=>{if(document.hidden)stop()});
  window.amadeusStroll=Object.freeze({start,advance,stop});
  return {frame,offset:()=>api()?0:trip?.x||0};
}
