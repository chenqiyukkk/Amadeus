// A shot advances only after its requested page has decoded. The same clock
// positions the silhouette, contact foot, pupils, mouth and held object.
function timeline(data,reduced,getView,isPaused,store){
  const has=(id)=>Object.hasOwn(active,id);
  let outfit=book.wardrobe[data.outfit]?data.outfit:Object.keys(book.wardrobe)[0];
  let edition=null,active=book.wardrobe[outfit],badLarge=false,badSmall=false;
  let current=null,last=null,move=null,at=0,rest=0,preference=-1;
  let pending='',reaction='',grab=null,waitingGrip=null,fold=false,returning=false,fast=false;
  let orderNumber=0,boundary=true,frameLock=false;
  let seenTap='0',cycle=0,quiet=0,listening=false,thinking=false;
  const order=['idle','idle_breathe','idle','idle_shift','idle','idle_breathe','idle_study','idle'];
  const pace=moving=>{
    if(fast!==moving){fast=moving;data.performing=String(fast);fire('moving',fast)}
  };
  function shot(id,kind){
    if(!has(id))return;
    current={id,kind,t:0,i:0,done:false,first:true,hold:false,orderNumber};
    data.clip=id;data.clipType=kind;
  }
  const base=()=>{shot('idle','idle');cycle=1};
  data.outfit=outfit;data.visibleAction='none';data.stroll='home';data.performing='false';data.gestureCount=String(Object.keys(durations).length-1);
  base();
  function message(s){
    if(window.amadeusLayout)window.chrome?.webview?.postMessage?.(s);
  }
  function floor(){
    if(window.amadeusLayout)return window.amadeusLayout.floor();
    const v=getView();if(!v)return null;
    const limit=Math.max(0,v.w*.47/v.s-1910);
    return {min:-limit,max:limit,unit:v.s};
  }
  function place(x){
    if(window.amadeusLayout)return window.amadeusLayout.shift(x);
    return Math.round(x*(getView()?.s||0));
  }
  function front(){data.walk='false';data.facing='front';data.direction='0'}
  function stop(){
    if(!move&&!at&&!rest)return;
    if(current?.kind==='walk')base();
    move=null;at=rest=0;place(0);front();data.stroll='home';message('home');
  }
  function trip(to){
    const count=Math.round((to-at)/book.quantum);
    const id='stride_'+(count<0?'l':'r')+Math.abs(count);
    if(!count||!has(id))return 'blocked';
    store.cue(active[id]);move={id,source:at,to,count};rest=0;preference=-Math.sign(count);
    data.stroll=to?'out':'return';data.walk='true';data.direction=String(Math.sign(count));
    pace(true);message('stride');return 'started';
  }
  function walk(dir,ambient,follow){
    if(![-1,0,1].includes(dir)||isPaused()||document.hidden||data.art!=='full'||
       data.pickup!=='clear'||data.motion!=='home'||grab)return 'unavailable';
    if(reduced.matches)return 'reduced';
    if(move||(!follow&&rest>0))return 'moving';
    if(follow&&!rest)return 'unavailable';
    if(ambient&&(data.state!=='idle'||data.action!=='none'||data.hover==='true'))return 'unavailable';
    const r=floor();if(!r)return 'unavailable';
    const space=d=>Math.max(0,Math.floor((d>0?r.max:-r.min)/book.quantum));
    const want=3,best=space(preference)>=want||space(preference)>=space(-preference)?preference:-preference;
    if(follow&&!dir)return trip(0);
    const side=dir||best;
    // Endpoints sit on a fixed distance grid. A second command may either
    // cross the screen or continue in the same direction before returning.
    const extent=Math.min(6,space(side)),here=side*Math.round(at/book.quantum);
    const goal=Math.min(extent,want+Math.max(here,0));
    if(goal<=here)return 'blocked';
    return trip(at+side*Math.min(6,goal-here)*book.quantum);
  }
  window.amadeusStroll=Object.freeze({
    start:(direction=0,ambient=false)=>walk(direction,ambient,false),advance:(direction=0)=>walk(direction,false,true),stop
  });
  function capture(phase,shortcut,auto=false){
    const incoming=phase==='preview'||phase==='reach'||phase==='restore';
    const outgoing=phase==='store'||phase==='stored'||phase==='return';
    if(!incoming&&!outgoing&&phase!=='clear')return;
    const fresh=()=>({part:'begin',next:'',shortcut:!!shortcut,auto});
    // The menu can close before the arms finish returning. A new drag
    // gets its own held item. Coalesce stale queued previews, never change
    // the file badge on a reach or return already being painted.
    if((phase==='preview'||auto)&&grab?.next)waitingGrip=fresh();
    if(!grab&&(incoming||outgoing))grab=fresh();
    const target=waitingGrip||grab;
    if(!target)return;
    if(incoming){
      if(shortcut&&target.part!=='exit')target.shortcut=true;
    }else if(phase==='clear'){
      if(!target.next)target.next='offer';
    }else if(target.part!=='exit'){
      target.next=phase==='return'?'return_file':'store';
    }
    store.cue(active[grab.next||'reach']);pace(true);
    return target;
  }
  function reset(){
    pending=reaction='';boundary=true;orderNumber++;data.visibleAction='none';listening=thinking=false;grab=waitingGrip=null;fold=false;returning=false;
    stop();data.action='none';base();pace(false);
    data.itemVisible=data.grasp='false';data.settled='true';
  }
  addEventListener('amadeus:pickup',({detail:d})=>{
    if(!d||typeof d!=='object'||(d.shortcut!==undefined&&typeof d.shortcut!=='boolean'))return;
    capture(d.phase,d.shortcut);
  });
  addEventListener('amadeus:state',({detail:d})=>{
    if(!d||typeof d!=='object'||Object.keys(d).length!==3||data.state!==d.state||
       typeof d.text!=='string'||typeof d.action!=='string'||!Object.hasOwn(durations,d.action))return;
    if(d.action!=='none'&&has(d.action)){
      if(boundary||current?.kind!=='action'||current.id!==d.action||current.done||current.cancel){
        store.cue(active[d.action]);pending=d.action;data.visibleAction='none';orderNumber++;
      }
      boundary=false;
      reaction='';pace(true);
    }else if(d.action==='none'&&d.state==='idle'){
      boundary=true;
      if(current?.kind==='action'&&!current.done&&!current.cancel)data.action=current.id;
    }
    if(d.state!=='listening')listening=false;
    if(d.state!=='thinking')thinking=false;
  });
  addEventListener('amadeus:motion',({detail:s})=>{
    if(s==='reset')reset();
    if(s==='cancel-gesture'){
      pending=reaction='';boundary=true;orderNumber++;data.action=data.visibleAction='none';
      if(current?.kind==='reaction'||current?.kind==='action'){
        current.cancel=current.t<active[current.id].seconds*.37?-1:1;
        current.hold=false;
      }
    }
    if((s==='collect'||s==='miss')&&data.motion==='reach'){
      const item=capture('reach',false,true);
      item.next=s==='collect'?'store':'return_file';
    }
    if(['front','close','folded'].includes(s))stop();
  });
  addEventListener('amadeus:fps',({detail:d})=>{
    frameLock=d?.fps===30||d?.fps===12;
    if(d?.paused||d?.fps===0){reset();last=null;store.clean()}
  });
  addEventListener('visibilitychange',()=>{if(document.hidden){reset();last=null;store.clean()}});
  function idleAfter(){
    const key=order[cycle%order.length];
    return !reduced.matches&&has(key)?key:'idle';
  }
  function nextIdle(){
    const key=idleAfter();if(!reduced.matches)cycle++;return key;
  }
  function responsive(p,dt){
    if(data.taps!==seenTap){
      seenTap=data.taps;
      const options={face:['wink','blush'],shoulder:['nod','tilt_head'],crown:['tilt_head','fix_hair']};
      const id=(options[data.contact]||options.face)[(+seenTap-1)%2];
      if(!reduced.matches&&has(id)&&!move&&!grab&&!pending)reaction=id;
    }
    if(reduced.matches||pending||reaction||move||grab||current.kind==='action')return;
    if(data.state==='listening'&&!listening&&has('listen')){listening=true;reaction='listen'}
    else if(data.state==='thinking'&&!thinking&&has('ponder')){thinking=true;reaction='ponder'}
    quiet=data.state==='idle'?quiet+dt:0;
  }
  function finish(){
    if(current.kind==='action'&&data.action===current.id&&!pending)data.action='none';
    if(current.kind==='walk'&&move){
      at=move.to;move=null;front();
      if(at){
        rest=1.8;data.stroll='rest';const px=place(at);
        if(px!==false)message('rest:'+px);else stop();
      }else{place(0);data.stroll='home';message('home')}
    }
    if(current.kind==='pickup'&&grab){
      if(current.id==='reach'){
        grab.part='held';
        if(!grab.next){current.hold=true;return}
      }else{grab=waitingGrip;waitingGrip=null;}
    }
    if(current.kind==='folded'){fold=false;returning=false}
    current=null;
  }
  function choose(p){
    if(move){shot(move.id,'walk');return}
    if(grab){
      if(grab.part==='begin'){grab.part='enter';shot('reach','pickup');return}
      if(grab.part==='held'&&grab.next){grab.part='exit';shot(grab.next,'pickup');return}
    }
    if(pending){const id=pending;pending='';data.action=id;shot(id,'action');return}
    if(reaction){const id=reaction;reaction='';shot(id,'reaction');return}
    if(p.art==='folded'&&has('cross_arms')){
      fold=true;shot('cross_arms','folded');return;
    }
    shot(nextIdle(),'idle');
  }
  function advance(p,dt){
    // Each size is a complete sequential take of the same rig. Never
    // change clocks or scale an old page as if it were a new one.
    const view=getView();
    const small=book.compact&&!badSmall&&(badLarge||(p.art==='full'&&view&&
      view.s*book.design<=book.compact.ppu*book.height*.952));
    const next=small?book.compact:book;
    const wear=next.wardrobe[data.outfit]?data.outfit:outfit;
    if(edition!==next||wear!==outfit){
      edition=next;outfit=wear;active=edition.wardrobe[outfit];store.pin(active.idle,!!small);
      if(!has(current.id))reset();
    }
    if(move||rest){
      const r=floor();
      if(!r||p.art!=='full'||at<r.min||at>r.max||move&&(move.to<r.min||move.to>r.max)||reduced.matches)stop();
      if(rest>0){
        if(data.state!=='idle'||data.action!=='none'||data.hover==='true'||data.reaction==='tap'||grab||pending)rest=Math.max(.94,rest);
        else {rest-=dt;if(rest<=0&&trip(0)!=='started')stop()}
      }
    }
    responsive(p,dt);
    if(current.kind==='pickup'&&current.hold&&grab?.next){current.hold=false;current.done=true}
    if(current.done&&!current.hold)finish();
    const requested=!!(pending||reaction||grab||move||p.art==='folded'&&has('cross_arms'));
    // Return along the actual body track for a larger idle weight shift.
    // The two tiny breathing motions have less than four pixels of excursion.
    if(current?.kind==='idle'&&requested){
      if(!['idle_study','idle_shift'].includes(current.id)||current.t<.08)current=null;
      else if(!current.exit)current.exit=current.t<active[current.id].seconds/2?-1:1;
    }
    if(!current)choose(p);
    if(!pending&&!move&&!grab)store.cue(null);
    if(fold&&(p.art!=='folded'||pending||reaction||grab||move)){returning=true;current.hold=false}
    const {id,kind}=current,clip=active[id],end=clip.frames.length-1;
    const live=kind!=='idle'||requested;
    // A quick menu reply should never skip the wrist arc. Finish ordinary
    // actions at their own cadence. Only trim a very long interruption to
    // leave headroom for the native 3-second start watchdog.
    if(!current.handoff&&(kind==='action'||kind==='reaction')&&(move||grab||pending)&&clip.seconds-current.t>2.5)
      current.handoff=(clip.seconds-current.t)/2.5;
    const speed=current.cancel?current.cancel*2.24:current.exit?current.exit*5:current.handoff||1;
    const paused=current.hold||kind==='idle'&&reduced.matches;
    let t=current.first||paused?current.t:Math.min(clip.seconds,Math.max(0,current.t+speed*Math.min(dt,live?.058:.125)));
    // A 30 fps clip does not divide evenly into a 60/120/144 Hz display.
    // An early vsync followed by a late one can repeat a frame, then skip
    // over a weight transfer. Limit phase lead in normal motion, preserving
    // low-rate previews and explicit fast returns.
    if(kind!=='idle'&&speed===1&&!current.first&&!paused&&(frameLock||dt<.056))
      t=Math.min(t,(current.i+1.36)*clip.seconds/end);
    if(fold&&!returning&&t>=clip.seconds*.5){t=clip.seconds*.5;current.hold=true}
    const i=Math.min(end,Math.round(t/clip.seconds*end)),cell=clip.frames[i];
    const follow=kind==='pickup'&&grab?.part==='exit'&&waitingGrip?active.reach:
      kind==='pickup'&&id==='reach'&&grab?.next?active[grab.next]:move&&kind!=='walk'?active[move.id]:active[pending||reaction]||active[idleAfter()];
    const image=store.demand(clip,i,follow,last?.cell.page,(current.exit||current.cancel)===-1);
    if(!image){
      if(store.failed(cell.page)){
        if(book.compact&&!(badSmall||badLarge)){
          if(edition===book)badLarge=true;else badSmall=true;
          data.backupArt=badLarge?'compact':'large';
          return last;
        }
        if(id==='idle'&&i===0)throw Error('Neutral artwork unavailable');
        reset();
      }
      return last;
    }
    current.t=t;current.i=i;current.first=false;
    current.done=(current.exit||current.cancel)===-1?t<=0:t>=clip.seconds;
    if(kind==='walk'&&move){
       const [distance,look,yaw,support]=cell.walk;
       at=move.source+distance;data.planted=support;
       data.facing=Math.abs(look)>70?'profile':Math.abs(look)>8?'quarter':'front';
       data.yaw=String(yaw);data.look=String(look);
       if(place(at)===false){stop();return last}
    }else{data.look=data.yaw='0'}
    const u=t/clip.seconds;
    const hand=kind==='pickup'&&cell.hand,exit=id!=='reach';
    const scale=!hand?0:id==='reach'?step(u,.02,.23):id==='store'?1-step(u,.4,.64):1-step(u,.47,.79);
    data.itemVisible=String(scale>.01);data.grasp=String(!!hand&&(exit?scale>.55:u>.68));
    data.settled=String(!hand||current.hold||u>.97);
    data.frameIndex=String(i);data.wardrobe=outfit;data.ppu=String(edition.ppu);
    data.travel=String(Math.round(at*100)/100);
    pace(!!(live&&!current.hold));
    return last={cell,image,id,kind,u,scale,ppu:edition.ppu,shortcut:grab?.shortcut||false,at,outfit,orderNumber:current.orderNumber};
  }
  return {advance,base,reset,latest:packet=>packet.orderNumber===orderNumber};
}
