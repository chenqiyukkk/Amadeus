// Runtime only draws RGBA cells. No mesh, shader compiler or live GPU rig.
function runStage() {
  const q=new URLSearchParams(location.search),data=document.body.dataset;
  const $=id=>document.getElementById(id);
  const field=$('field'),actor=$('actor'),g=actor.getContext('2d',{alpha:true,willReadFrequently:true});
  const tile=$('tile'),caption=$('caption');
  const reduced=matchMedia('(prefers-reduced-motion: reduce)');
  const cap=Math.min(60,Math.max(8,Number(q.get('fps'))||30));
  data.outfit=q.get('outfit')==='classic'?'classic':'lab';
  data.version='ensemble.2';data.ready='loading';
  addEventListener('amadeus:outfit',({detail:name})=>{
    if(Object.hasOwn(book.wardrobe,name))data.outfit=name;
  });
  if(q.get('bg')==='transparent'||q.get('transparent')==='1')document.body.style.background='transparent';
  // CAPTION_RENDERER
  // FILE_ICON
  let dims=null,view=null,frames=0,last=0,due=0,paused=false,hostRate=0,pending=null;
  const motion=makeMotion(data,q,reduced,say),attention=makeAttention(data,reduced);
  const cache=sheets(data),sequence=timeline(data,reduced,()=>view,()=>paused,cache);
  let lastFilter=-1,painted=null;
  function invalidate(){painted=null;lastFilter=-1}
  actor.addEventListener('contextrestored',invalidate);
  actor.addEventListener('contextlost',invalidate);
  function schedule(){if(!paused&&!document.hidden&&pending===null)pending=requestAnimationFrame(frame)}
  function sync(){
    invalidate();last=due=0;
    if(paused||document.hidden){
      if(pending!==null)cancelAnimationFrame(pending);pending=null;
    }else schedule();
  }
  function fail(e){
    console.error(e);data.ready='false';window.__amadeusStageFault=true;$('error').hidden=false;
  }
  addEventListener('amadeus:fps',({detail:d})=>{
    if(!d||![0,12,15,30].includes(d.fps)||typeof d.paused!=='boolean')return;
    hostRate=d.fps;paused=d.paused||d.fps===0;sync();
  });
  addEventListener('amadeus:viewport',({detail:d})=>{
    if(!d||![d.w,d.h].every(x=>Number.isInteger(x)&&x>0&&x<=16384))return;
    if(dims?.w===d.w&&dims?.h===d.h)return;
    dims={w:d.w,h:d.h};view=null;due=0;
  });
  addEventListener('resize',()=>{view=null;due=0});
  addEventListener('visibilitychange',sync);
  function geometry(w,h,pose) {
    const full=pose==='full',close=pose==='close';
    const height=full?4318:close?990:1514;
    // Keep the same eye and ground anchors through wardrobe and gesture
    // changes. Clearance even covers the joined hands above the crown.
    const s=Math.min(full?h/5000:h*.946/height,w/(full?3940:close?867:999));
    const top=full?Math.round(568*s):Math.round(h-height*s);
    const cw=Math.min(w,Math.ceil(3940*s)),origin=Math.round(cw/2);
    if(field.width!==w||field.height!==h){field.width=w;field.height=h}
    if(actor.width!==cw||actor.height!==h){actor.width=cw;actor.height=h}
    Object.assign(actor.style,{left:'0',top:'0',width:cw/w*100+'%',height:'100%',willChange:'transform'});
    g.imageSmoothingEnabled=true;invalidate();
    data.viewport=w+'x'+h;data.art=pose;tile.hidden=true;
    view={w,h,s,top,height,origin,anchor:509,pose,ratio:devicePixelRatio};
  }
  function paint(packet,p){
    const {s,origin,top,w}=view,{cell,image,id,scale,u}=packet;
    const factor=p.factor;
    if(lastFilter!==factor){
       g.imageSmoothingQuality=s*factor<.82?'high':'low';
       lastFilter=factor;
    }
    const [sx,sy,width,height,dx,dy]=cell.rect;
    const blink=clamp(Math.max(cell.blink||0,p.blink));
    const gaze=(data.hover==='true'||data.reaction==='tap'||data.state==='listening')&&blink<.25;
    const x=p.gazeX,y=p.gazeY;
    const eye=blink>.72?4:blink>.29?5:gaze&&Math.max(Math.abs(x),Math.abs(y))>.29?
      Math.abs(y)>Math.abs(x)?y<0?8:9:x<0?6:7:-1;
    // Click, walk and file cues keep the host in its underlying state.
    // An explicit PCM clock always wins, even when the actor is at rest.
    const sounding=data.audioClock==='true'&&Number.isFinite(window.amadeusMouth);
    const open=sounding||(data.state==='speaking'&&data.audioClock!=='false')?p.open:0;
    const lip=!sounding&&data.state!=='speaking'?-1:open>.79?3:open>.45?2:open>.094?1:0;
    data.blink=blink.toFixed(3);data.lips=String(lip);data.eyeLayer=String(eye);
    // Folded arms, a held file, a repeated body sample during speech and
    // page waits keep ticking. Repaint only if the visible layers changed.
    const prop=scale>.01&&cell.hand,angle=prop?u:0,badge=prop&&packet.shortcut;
    if(painted&&painted.cell===cell&&painted.eye===eye&&painted.lip===lip&&
       painted.angle===angle&&painted.scale===scale&&painted.badge===badge)return;
    painted={cell,eye,lip,angle,scale,badge};
    g.clearRect(0,0,actor.width,actor.height);g.save();
    g.translate(origin+(w/2-Math.round(w/2)),top);g.scale(s,s);
    if(p.art==='full'){
      g.save();g.translate(0,4310);g.scale(473,43);
      const shade=g.createRadialGradient(0,0,0,0,0,1);
      shade.addColorStop(0,'#170c2550');shade.addColorStop(.63,'#160d231c');shade.addColorStop(1,'#0b162c00');
      g.fillStyle=shade;g.fillRect(-1,-1,2,2);g.restore();
    }
    g.save();g.translate(0,4310);g.scale(factor,factor);
    g.drawImage(image,sx,sy,width,height,dx,dy,width,height);
    for(const [key,x0,y0,r,h,u0,v0] of cell.patches){
      if(key!==lip&&key!==eye)continue;
      g.drawImage(image,x0,y0,r,h,dx+u0,dy+v0,r,h);
    }
    g.restore();
    if(scale>.01&&cell.hand){
       // The icon is symbolic. Neither its name nor pixels are fetched
       // from the dropped file. The tracked wrist remains part of the rig.
       const [x,y]=cell.hand;
       g.save();g.translate(x*factor,4310+y*factor-102*scale);
       g.rotate((id==='return_file'?-.14:.08)*Math.sin(PI*u));g.scale(scale,scale);
       icon(g,packet.shortcut);g.restore();
    }
    g.restore();
  }
  function frame(ms){
    pending=null;
    if(paused||document.hidden)return;
    if(ms+1.5<due){schedule();return}
    try{
      if(nextPage&&ms>=nextPage.at){if(caption.hidden)nextPage=null;else nextPage.page()}
      const t=ms*.001,dt=last?Math.max(0,Math.min(.14,t-last)):.001;last=t;
      const w=dims?.w||Math.max(1,Math.round(innerWidth*devicePixelRatio));
      const h=dims?.h||Math.max(1,Math.round(innerHeight*devicePixelRatio));
      const p=motion.frame(t,dt);p.outfit=data.outfit;
      if(!view||view.pose!==p.art||view.w!==w||view.h!==h||view.ratio!==devicePixelRatio)geometry(w,h,p.art);
      const packet=sequence.advance(p,dt);if(!packet){schedule();return}
      p.x=window.amadeusLayout?0:packet.at;p.cell=packet.cell;p.factor=book.design/(packet.ppu*book.height);
      const cx=Math.round(w/2)+p.x*view.s;
      if(view.cx!==cx){
        view.cx=cx;data.centerX=String(cx);
        actor.style.transform='translate3d('+(cx-view.origin)*100/actor.width+'%,0,0)';
      }
      attention.focus(p,t,dt,view);attention.publish(p,view);
      paint(packet,p);
      data.visibleAction=packet.kind==='action'&&packet.id===data.action&&sequence.latest(packet)?packet.id:'none';
      data.visibleClip=packet.id;data.frames=String(++frames);
      if(frames===1)data.ready='true';
      if(hostRate&&cap>=30)due=0;
      else{
        const hz=hostRate?cap:Math.min(cap,p.active||data.performing==='true'?30:12);
        due=Math.max(due+1000/hz,ms+550/hz);
      }
      schedule();
    }catch(e){fail(e)}
  }
  schedule();
}
