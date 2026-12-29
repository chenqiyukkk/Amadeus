function runStage() {
  const q=new URLSearchParams(location.search),data=document.body.dataset;
  const $=id=>document.getElementById(id);
  const field=$('field'),actor=$('actor'),g=actor.getContext('2d');
  const tile=$('tile'), caption=$('caption');
  const reduced=matchMedia('(prefers-reduced-motion: reduce)');
  const cap=Math.min(60,Math.max(8,Number(q.get('fps'))||30));
  const demo=['1','hands','dialogue'].includes(q.get('demo'))?makeDemo(q.get('demo')):null;
  const walkDemo=q.get('demo')==='walk'&&location.protocol==='file:';
  let nextWalk=.65;
  data.outfit=q.get('outfit')==='classic'?'classic':'lab';
  addEventListener('amadeus:outfit',({detail:name})=>{
    if(name==='lab'||name==='classic')data.outfit=name;
  });
  if(q.get('bg')==='transparent'||q.get('transparent')==='1')document.body.style.background='transparent';

  let hideTimer,nextPage=null;
  function say(text){
    if(q.get('captions')==='0')return;
    clearTimeout(hideTimer);nextPage=null;
    if(!text){
      caption.classList.remove('shown');
      if(!caption.hidden)hideTimer=setTimeout(()=>{caption.hidden=true;caption.textContent=''},365);
      return;
    }
    const letters=Array.from(text),size=Math.max(24,Math.min(54,Math.floor(.8*innerWidth/Math.max(15,innerHeight*.029))*2));
    const delay=Math.max(1100,Math.min(4200,14000/Math.ceil(letters.length/size)));
    let offset=0;
    function page(){
      caption.textContent=letters.slice(offset,offset+size).join('');offset+=size;
      nextPage=offset<letters.length?{at:performance.now()+delay,page}:null;
    }
    caption.hidden=false;page();
    void caption.offsetWidth;caption.classList.add('shown');
  }
  const motion=makeMotion(data,q,reduced,say), attention=makeAttention(data,reduced);
  const art={};
  let dims=null,view=null,draw,drawWalk,frames=0,last=0,due=0,begin=0,paused=false,hostRate=0;
  const walking=makeStrollController(data,reduced,()=>view,()=>paused);
  let pending=null;
  function schedule(){
    if(!paused&&!document.hidden&&pending===null&&draw)pending=requestAnimationFrame(frame);
  }
  function sync(){
    last=due=0;
    if(paused||document.hidden){
      if(pending!==null)cancelAnimationFrame(pending);
      pending=null;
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
  if(location.protocol==='file:'&&q.get('demo')==='interaction')installInteractionDemo(()=>view,attention);
  if(q.get('preview')==='1'&&location.origin==='https://amadeus.invalid'&&window===window.top){
    addEventListener('click',e=>{
      if(!e.isTrusted||e.button!==0||!view||paused||document.hidden||e.target?.id==='amadeus-orbit')return;
      const x=e.clientX*view.w/innerWidth,y=e.clientY*view.h/innerHeight;
      if(Math.abs(x-view.cx)<398*view.s&&y>view.top&&y<view.top+view.height*view.s){
        attention.tap(x/view.w,y/view.h);
        window.chrome?.webview?.postMessage('summon');
      }
    });
  }
  function geometry(w,h,pose) {
    const full=pose==='full', close=pose==='close';
    const height=full?4318:close?990:1514;
    const s=Math.min(full?h/4680:h*.946/height,w/(full?1920:close?867:999));
    const top=full?Math.round((h-height*s)/2):Math.round(h-height*s);
    const anchor=pose==='folded'?502:509;
    // Either hand can reach beyond the shoulder. Keep identical clearance
    // on both sides without allocating pixels outside the viewport.
    const cw=Math.min(w,Math.ceil((pose==='folded'?1120:1920)*s)),ch=h;
    const origin=Math.round(cw/2);
    if(field.width!==w||field.height!==h){field.width=w;field.height=h}
    if(actor.width!==cw||actor.height!==ch){actor.width=cw;actor.height=ch}
    Object.assign(actor.style,{left:'0',top:'0',width:cw/w*100+'%',height:'100%',willChange:'transform'});
    g.imageSmoothingQuality=s<.65?'medium':'low';data.viewport=w+'x'+h;data.art=pose;
    const sz=Math.max(12,Math.ceil(180*s));
    tile.width=tile.height=sz;
    const ctx=tile.getContext('2d');ctx.translate(sz/2,sz/2);ctx.scale(s,s);icon(ctx,false);
    Object.assign(tile.style,{top:(top+907*s-sz/2)/h*100+'%',width:sz/w*100+'%',height:sz/h*100+'%'});
    view={w,h,s,top,height,origin,anchor,pose,ratio:devicePixelRatio};
  }
  function icon(ctx,shortcut){
    ctx.save();ctx.lineJoin='round';
    ctx.beginPath();ctx.roundRect(-69,-69,138,138,28);
    ctx.fillStyle='#20394f';ctx.fill();ctx.strokeStyle='#b4daf2';ctx.lineWidth=3;ctx.stroke();
    ctx.fillStyle='#e5f5ff';ctx.fill(new Path2D('M-31 -45H12L33 -24V44H-31Z'));
    ctx.fillStyle='#88adc5';ctx.fill(new Path2D('M12 -45V-24H33ZM-18 -8H20V-2H-18ZM-18 8H20V14H-18ZM-18 24H7V30H-18Z'));
    if(shortcut){
      ctx.fillStyle='#ffc67c';ctx.beginPath();ctx.arc(-43,39,24,0,2*PI);ctx.fill();
      ctx.fillStyle='#163347';ctx.fill(new Path2D('M-57 50Q-57 31 -43 31V24L-28 36L-43 47V40Q-52 39 -57 50Z'));
    }
    ctx.restore();
  }
  function frame(ms) {
    pending=null;
    if(paused||document.hidden)return;
    if(ms+1.5<due){schedule();return}
    try{
      if(nextPage&&ms>=nextPage.at){
        if(caption.hidden)nextPage=null;else nextPage.page();
      }
      const t=ms*.001,dt=last?Math.min(.14,t-last):.001;
      last=t;
      if(!frames)begin=t;
      if(demo)demo(t-begin);
      const w=dims?.w||Math.max(1,Math.round(innerWidth*devicePixelRatio));
      const h=dims?.h||Math.max(1,Math.round(innerHeight*devicePixelRatio));
      const p=motion.frame(t,dt);
      p.outfit=data.outfit;
      if(!view||view.pose!==p.art||view.w!==w||view.h!==h||view.ratio!==devicePixelRatio)geometry(w,h,p.art);
      const {s,origin,top,anchor}=view;
      if(walkDemo&&t-begin>=nextWalk){
        if(data.stroll==='home')window.amadeusStroll.start(0);
        nextWalk=t-begin+8;
      }
      const walk=walking.frame(dt,p);
      // The native layout moves the actor's CSS box in physical monitor
      // coordinates. Standalone previews translate it directly instead.
      p.x=walking.offset();
      const cx=Math.round(w/2)+p.x*s;
      if(view.cx!==cx){view.cx=cx;data.centerX=String(cx);actor.style.transform='translate3d('+(cx-origin)*100/actor.width+'%,0,0)'}
      attention.focus(p,t,dt,view);attention.publish(p,view);
      const blinkCode=p.blink.toFixed(3);
      if(data.blink!==blinkCode)data.blink=blinkCode;
      tile.hidden=true;
      g.clearRect(0,0,actor.width,actor.height);
      g.save();
      // Preserve half-pixel centering on odd physical viewports.
      g.translate(origin+(w/2-Math.round(w/2)),top);g.scale(s,s);g.translate(-anchor,0);
      if(p.art==='full'){
        g.save();g.translate(503,4310);g.scale(490,48);
        const shade=g.createRadialGradient(0,0,0,0,0,1);
        shade.addColorStop(0,'#0b162c77');shade.addColorStop(1,'#0b162c00');
        g.fillStyle=shade;g.fillRect(-1,-1,2,2);g.restore();
      }
      if(walk)drawWalk(g,p,walk,draw);
      else draw(g,p,p.art);
      const visibleHand=p.renderedHand||p.hand;
      if(data.hand!==visibleHand)data.hand=visibleHand;
      if(p.item){
        // The marker rests above the palm. After contact it follows the
        // hand, then travels the remaining distance to the lapel.
        const u=p.carry,arc=Math.sin(Math.PI*u);
        const transfer=step(u,.32,1);
        const x=-182+151*u+359*transfer,right=p.hand==='right';
        g.save();g.translate(right?shoulderSum-x:x,1131+79*u+70*transfer-50*arc);
        const scale=.65*p.shrink;
        g.rotate((right?.095:-.095)*arc);g.scale(scale,scale);icon(g,p.shortcut);g.restore();
      }
      g.restore();
      data.frames=String(++frames);
      if(frames===1)data.ready='true';
      // The WebView bridge has already scheduled this callback. Applying the
      // 30 Hz cap twice can discard legitimate early callbacks on a busy host.
      if(hostRate&&cap>=30)due=0;
      else{
        const hz=hostRate?cap:Math.min(cap,p.active?30:15);
        due=Math.max(due+1000/hz,ms+550/hz);
      }
      schedule();
    } catch(e){fail(e)}
  }
  Promise.all(Object.keys(sourceImages).map(async key=>{
    const img=new Image();img.src=sourceImages[key];await img.decode();art[key]=img;
    delete sourceImages[key];
  })).then(()=>{
    drawWalk=makeStroll(art);
    draw=makeCharacter(art);
    frame(performance.now());
  }).catch(fail);
}
runStage();
