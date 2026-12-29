'use strict';
(()=>{
  const $=s=>document.getElementById(s), clamp=(x,l,h)=>Math.max(l,Math.min(h,x));
  const canvas=$('canvas'),g=canvas.getContext('2d',{alpha:true}), scene=$('scene');
  const pages=new Map(), poses=window.AMA_BODY, palm=window.AMA_PALM.xy;
  const labels={idle:'待机',wave:'挥手',reach:'伸手',walkLeft:'向左走',walkRight:'向右走',
    turnLeft:'向左转',turnRight:'向右转',nod:'点头',shake:'摇头',explain:'讲解',think:'思考',
    bow:'鞠躬',shrug:'耸肩',cheer:'加油',offer:'递出'};
  const motion=new AmaBodyClock(poses,window.AMA_EXTRA,()=>{
    $('menu').hidden=false;
    $('menu').querySelector('button').focus({preventScroll:true});
  });
  const reduced=matchMedia('(prefers-reduced-motion:reduce)').matches;
  let head=true, paused=false, fadeMessage=0, raf=0, timer=0, stamp=0, time=0;
  let angle=24,goal=24,blinkAt=2450,sweep=0,dirty=true,drag=false,displayed=-1,lastDraw='',layout;
  let active=false, sample=0, speaking=false, startSpoken=0, generation=0, lang='ja-JP';
  const audio=new Audio(),expr=window.AMA_EXPR,faceLayer=new Image();
  faceLayer.onload=()=>{dirty=true;wake();};
  faceLayer.src='body/'+expr.src;
  const keys=Object.keys(AMA_LINES);
  try {const stored=localStorage.getItem('amadeus.offlineStudio.lang');
    if(['ja-JP','zh-CN','silent'].includes(stored))lang=stored;}catch{}
  function note(t,duration=1800) {
    $('message').hidden=!t;$('message').textContent=t;clearTimeout(fadeMessage);
    if(t&&duration)fadeMessage=setTimeout(()=>$('message').hidden=true,duration);
  }
  function page(key) {
    let rec=pages.get(key);
    if(!rec){
      const file=key[0]==='@'?'portrait/p'+key.slice(1)+'.webp':'body/'+motion.clips[key].src;
      const image=new Image();
      rec={image,ok:false};pages.set(key,rec);
      image.onload=()=>{rec.ok=true;dirty=true;wake();};
      image.onerror=()=>{rec.error=true;note('图集未加载，请检查 '+file,0);};
      image.src=file;
    }
    if(rec.ok){pages.delete(key);pages.set(key,rec);}
    return rec.ok ? rec.image:null;
  }
  function evict() {
    const current=head?'@'+Math.floor(displayed/7):motion.name;
    const max=head?4:3;
    if(pages.size<=max)return;
    for(const [k,v] of pages){
      if(pages.size<=max)break;
      if(k!==current&&v.ok)pages.delete(k);
    }
  }
  function prepare() {
    const c=motion.pending[0];
    if(typeof c==='number'){
      const dir=c*motion.stride>motion.x?'Right':'Left';
      page('turn'+dir);
    }else if(c)page(c==='catch'?'reach':c);
    if(motion.name.startsWith('turn')&&!motion.reversed)page('walk'+motion.side);
    if(motion.name.startsWith('walk'))page('turn'+motion.side);
    if(!motion.pending.length && motion.name!=='idle'&&(!motion.name.startsWith('walk')))page('idle');
  }
  function stopVoice(){
    ++generation;audio.pause();speaking=false;
    $('caption').hidden=true;$('fullSay').textContent=$('say').textContent='播放台词';dirty=true;
  }
  function refreshVoice() {
    document.querySelectorAll('[data-locale]').forEach(b=>b.setAttribute('aria-pressed',b.dataset.locale===lang));
    $('sample').textContent=AMA_LINES[keys[sample]]['zh-CN'].text;
  }
  function say(){
    if(speaking){stopVoice();return;}
    unpause();
    if(!$('original').hidden)compare(false);
    const entry=AMA_LINES[keys[sample]],line=entry[lang];
    const token=++generation;
    $('zh').textContent=entry['zh-CN'].text;$('ja').textContent=entry['ja-JP'].text;
    $('caption').hidden=false;$('fullSay').textContent=$('say').textContent='停止';
    speaking=true;startSpoken=time;
    if(line) {
      audio.src='sound/'+line.file;
      audio.onended=()=>{if(token===generation)stopVoice();};
      audio.play().catch(()=>{if(token===generation){stopVoice();note('本机音频播放失败，请检查输出设备。');}});
    }
    wake();
  }
  function mouth(){
    if(Number.isFinite(window.amadeusMouth))return clamp(window.amadeusMouth,0,1);
    if(!speaking)return 0;
    if(lang==='silent'){if(time-startSpoken>3100)stopVoice();return 0;}
    const line=AMA_LINES[keys[sample]][lang];
    return audio.paused?0:(line.mouth[Math.floor(audio.currentTime*line.hz)]||0)/100;
  }
  $('fullSay').onclick=()=>{if(!motion.frozen){motion.stopped=false;say();}};
  $('say').onclick=say;
  $('next').onclick=()=>{const was=speaking;stopVoice();sample=(sample+1)%keys.length;refreshVoice();if(was)say();};
  $('locale').onclick=e=>{
    if(!e.target.dataset.locale)return;
    stopVoice();lang=e.target.dataset.locale;refreshVoice();
    try{localStorage.setItem('amadeus.offlineStudio.lang',lang);}catch{}
  };
  refreshVoice();
  function drawFace(dt) {
    if(sweep){
      const p=(time-sweep)/6000;
      if(p>=1){stopSweep();goal=24;}
      else goal=24-24*Math.sin(p*2*Math.PI);
    }
    const delta=goal-angle;
    const next=Math.abs(delta)<.03?goal:angle+Math.sign(delta)*Math.min(Math.abs(delta),Math.min(2,dt*.038));
    const i=clamp(Math.round(next),0,48);
    const sheet=Math.floor(i/7),k=i%7,tex=page('@'+sheet);
    if(!tex)return;
    if(goal>next&&sheet<6&&k>=3)page('@'+(sheet+1));
    else if(goal<next&&sheet>0&&k<=3)page('@'+(sheet-1));
    angle=next;displayed=i;
    const age=time-blinkAt;
    const blink=age>=0&&age<=128;
    if(age>128)blinkAt=reduced?Infinity:time+2700+Math.random()*2400;
    const level=mouth(),v=level>.12?Math.max(1,Math.round(level*4)):0;
    const id='face'+[i,blink,v].join('/');
    if(!dirty&&id===lastDraw)return;
    dirty=false;lastDraw=id;
    g.clearRect(0,0,800,1000);
    g.drawImage(tex,(k%4)*800,Math.floor(k/4)*1000,800,1000,0,0,800,1000);
    const x=2400+k%2*400,y=1000+Math.floor(k/2)*210;
    if(blink)g.drawImage(tex,x,y,400,108,200,250,400,108);
    if(v){
      g.globalAlpha=.46+v*.135;
      g.drawImage(tex,x,y+108,400,102,200,358,400,102);
      g.globalAlpha=1;
    }
    const deg=(i-24)*3;
    $('degrees').value=$('meter').textContent=(deg>0?'+':'')+deg+'°';
    if(!drag&&document.activeElement!==$('yaw'))$('yaw').value=i-24;
    $('readout').textContent='PORTRAIT   '+String(i+1).padStart(2,'0')+' / 49';
    canvas.dataset.frame=i;canvas.dataset.blink=Number(blink);canvas.dataset.mouth=v;
  }
  function bodyLayout() {
    const r=scene.getBoundingClientRect(),dpr=Math.min(2,devicePixelRatio||1);
    const w=canvas.width=Math.round(r.width*dpr), h=canvas.height=Math.round(r.height*dpr);
    const s=Math.min(h*.945/poses.height,w*.983/(motion.stride*2+poses.width*.77));
    layout={w,h,s,floor:h*.503+poses.height*.5*s};
  }
  function drawBody(dt) {
    motion.advance(dt,k=>!!page(k));
    const img=page(motion.name);
    if(!img)return;
    const age=time-blinkAt,blink=age>=0&&age<128;
    if(age>128)blinkAt=reduced?Infinity:time+2700+Math.random()*2400;
    const v=Math.round(4*mouth());
    const id=motion.name+motion.frame+'x'+motion.x+'-'+blink+'-'+v;
    if(id===lastDraw&&!dirty)return;
    lastDraw=id;dirty=false;
    const {w,h,s,floor}=layout,c=motion.current,n=motion.frame;
    const center=w/2+motion.x*s, left=center-poses.width*s/2,top=floor-poses.height*s;
    g.clearRect(0,0,w,h);
    g.save();g.translate(center,floor-(poses.height-782)*s);g.scale(s,s);
    const shadow=g.createRadialGradient(0,0,0,0,0,148);
    shadow.addColorStop(0,'rgba(47,35,32,.25)');shadow.addColorStop(1,'rgba(43,38,34,0)');
    g.fillStyle=shadow;g.scale(1,.115);g.fillRect(-149,-149,298,298);g.restore();
    g.drawImage(img,n%c.cols*poses.width,Math.floor(n/c.cols)*poses.height,poses.width,poses.height,
      left,top,poses.width*s,poses.height*s);
    const part=expr.clips[motion.name]?.[n];
    if(part&&faceLayer.complete&&faceLayer.naturalWidth){
      const {width:b,height:d,cols}=expr,{cell,split,x,y}=part;
      const u=cell%cols*b,r=Math.floor(cell/cols)*d;
      if(blink)g.drawImage(faceLayer,u,r,b,split,left+x*s,top+y*s,b*s,split*s);
      if(v){
        g.globalAlpha=.46+.135*v;
        g.drawImage(faceLayer,u,r+split,b,d-split,left+x*s,top+(y+split)*s,b*s,(d-split)*s);
        g.globalAlpha=1;
      }
    }
    canvas.dataset.mouth=part?v:0;canvas.dataset.blink=Number(!!part&&blink);
    $('badge').hidden=!(motion.name==='reach'&&motion.catching);
    if(!$('badge').hidden) {
      const loc=palm[n];
      $('badge').style.left=(left+loc[0]*s)/w*100+'%';
      $('badge').style.top=(top+loc[1]*s)/h*100+'%';
    }
    $('meter').textContent=motion.reversed?'转回正面':labels[motion.name]||motion.name;
    $('readout').textContent=String(n+1).padStart(2,'0')+' / '+c.count+'    ·    '+poses.fps+' FPS';
    canvas.dataset.frame=n;canvas.dataset.action=motion.name;canvas.dataset.offset=motion.x.toFixed(2);
    prepare();
  }
  function paint(ts){
    raf=0;
    const dt=stamp?Math.min(83,ts-stamp):0;
    stamp=ts;
    if(!paused)time+=dt;
    if(head)drawFace(paused?0:dt);
    else drawBody(paused?0:dt);
    evict();
    if(paused||document.hidden||!$('original').hidden||(!head&&motion.stopped))return;
    const idle=head&&!speaking&&!sweep&&Math.abs(angle-goal)<.05&&!Number.isFinite(window.amadeusMouth);
    if(idle)timer=setTimeout(()=>{raf=requestAnimationFrame(paint);},64);
    else if(head||!motion.frozen)raf=requestAnimationFrame(paint);
  }
  function sleep(){cancelAnimationFrame(raf);clearTimeout(timer);raf=timer=stamp=0;}
  function wake(){
    if(document.hidden||!$('original').hidden)return;
    if(timer){clearTimeout(timer);timer=0;}
    if(!raf)raf=requestAnimationFrame(paint);
  }
  function setPause(v){
    paused=v;
    if(v){audio.pause();sleep();}
    else{if(speaking&&lang!=='silent')audio.play().catch(stopVoice);wake();}
    $('pause').title=v?'继续':'暂停';
    $('pause').setAttribute('aria-label',$('pause').title);
    $('pause').querySelector('path').setAttribute('d',v?'M6 4v16l14-8Z':'M7 5h3v14H7zM14 5h3v14h-3z');
  }
  function unpause(){if(paused)setPause(false);}
  $('pause').onclick=()=>setPause(!paused);
  function compare(v){
    if(!head)return;
    if(v){stopVoice();sleep();}
    $('original').hidden=!v;$('meter').hidden=v;
    $('compare').textContent=v?'返回渲染':'对照原画';
    $('compare').setAttribute('aria-pressed',v);
    if(!v){dirty=true;wake();}
  }
  $('compare').onclick=()=>compare($('original').hidden);
  function stopSweep(){sweep=0;$('sweep').textContent='连续转头';}
  function orient(i,instant=false){
    stopSweep();compare(false);unpause();goal=clamp(i,0,48);
    if(instant||reduced)angle=goal;
    $('yaw').value=goal-24;wake();
  }
  $('yaw').oninput=e=>orient(+e.target.value+24,true);
  $('sweep').onclick=()=>{
    if(sweep){stopSweep();goal=Math.round(angle);return;}
    compare(false);unpause();$('track').checked=false;
    sweep=time||.01;$('sweep').textContent='停在这里';wake();
  };
  $('reset').onclick=()=>{$('track').checked=false;orient(24);};
  $('blink').onclick=()=>{compare(false);unpause();blinkAt=time;wake();};
  function switchView(next){
    if(head===next)return;
    if(head)compare(false);
    stopVoice();stopSweep();unpause();note('');
    head=next;dirty=true;stamp=0;
    document.body.dataset.view=head?'head':'body';
    $('portrait').setAttribute('aria-pressed',head);
    $('full').setAttribute('aria-pressed',!head);
    $('number').textContent=head?'01':'02';
    $('sceneLabel').textContent=head?'PORTRAIT':'MOTION';
    $('headControls').hidden=!head;$('fullControls').hidden=head;
    $('compare').hidden=!head;
    $('tip').textContent=head?'拖动人物或角度条，观察不同角度的眼睛和下颌。':'方向键移动，空格暂停。连续动作会等到脚步落稳后衔接。';
    $('badge').hidden=$('menu').hidden=true;
    if(motion.frozen)motion.release();
    if(head){
      canvas.width=800;canvas.height=1000;
      if(reduced)blinkAt=Infinity;
      delete canvas.dataset.action;delete canvas.dataset.offset;
    }else{
      bodyLayout();
      if(reduced)motion.stopped=true;
    }
    g.imageSmoothingQuality='high';
    wake();
  }
  $('portrait').onclick=()=>switchView(true);$('full').onclick=()=>switchView(false);
  function run(list) {
    switchView(false);unpause();$('menu').hidden=true;
    motion.stopped=false;
    motion.command(list);dirty=true;prepare();wake();
  }
  for(const [k,name] of Object.entries(labels)){
    if(!motion.clips[k]||/^(turn|walk|idle)/.test(k))continue;
    const b=document.createElement('button');
    b.textContent=name;b.dataset.cue=k;b.onclick=()=>run([k]);
    $('moves').appendChild(b);
  }
  document.querySelectorAll('[data-move]').forEach(b=>b.onclick=()=>run([+b.dataset.move]));
  $('home').onclick=()=>run([0]);
  $('sequence').onclick=()=>run([-1,1,0,'wave','nod','explain','offer','cheer','bow'].filter(v=>typeof v==='number'||motion.clips[v]));
  function catchSample(){stopVoice();run([0,'catch']);}
  const parcel=$('parcel');
  parcel.onclick=catchSample;parcel.onkeydown=e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();catchSample();}};
  parcel.ondragstart=e=>{e.dataTransfer.setData('text/plain','sample');e.dataTransfer.effectAllowed='copy';};
  function within(e) {
    if(head||!layout)return false;
    const r=scene.getBoundingClientRect(),{w,h,s,floor}=layout;
    const x=((e.clientX-r.left)*w/r.width-w/2)/s-motion.x;
    const y=((e.clientY-r.top)*h/r.height-floor)/s+poses.height;
    return Math.abs(x)<151 && y>=0 && y<792;
  }
  // A browser demonstration never opens a path or consumes dropped data.
  document.addEventListener('dragover',e=>{
    e.preventDefault();
    const hit=within(e);
    e.dataTransfer.dropEffect=hit?'copy':'none';scene.classList.toggle('over',hit);
  });
  for(const n of ['dragleave','dragend'])document.addEventListener(n,()=>scene.classList.remove('over'));
  document.addEventListener('drop',e=>{
    e.preventDefault();
    scene.classList.remove('over');if(within(e))catchSample();
  });
  function release(which){
    if(!motion.frozen)return;
    $('menu').hidden=$('badge').hidden=true;
    motion.release();
    const action=which==='open'?'explain':which==='bin'?'nod':'offer';
    note(which==='open'?'打开演示 · 未启动程序':which==='bin'?'回收演示 · 未改动文件':'已经还给你了。');
    run([motion.clips[action]?action:'wave']);
  }
  $('menu').onclick=e=>{if(e.target.dataset.op)release(e.target.dataset.op);};
  function follow(e){
    const r=scene.getBoundingClientRect();
    const amt=((e.clientX-r.left)/r.width-.5)*1.87;
    orient(24+Math.round(amt*24),false);
  }
  scene.addEventListener('pointerdown',e=>{
    if(e.target.closest('button')||!head||!$('original').hidden)return;
    drag=true;scene.setPointerCapture(e.pointerId);follow(e);
  });
  scene.addEventListener('pointermove',e=>{
    if(head && (drag||$('track').checked)&&$('original').hidden&&!e.target.closest('button'))follow(e);
  });
  for(const what of ['pointerup','pointercancel','lostpointercapture'])scene.addEventListener(what,()=>drag=false);
  document.addEventListener('keydown',e=>{
    if(e.key==='Escape'){if(!$('original').hidden)compare(false);release('return');stopVoice();return;}
    if(e.target.closest('input,button,[role=button]'))return;
    if(e.key===' '){e.preventDefault();setPause(!paused);}
    const dir=e.key==='ArrowLeft'?-1:e.key==='ArrowRight'?1:0;
    if(dir){e.preventDefault();if(head)orient(goal+dir,true);else run([dir]);}
  });
  new ResizeObserver(()=>{if(!head)bodyLayout();dirty=true;wake();}).observe(scene);
  document.addEventListener('visibilitychange',()=>{
    if(document.hidden){sleep();stopVoice();}
    else{stamp=0;wake();}
  });
  if(reduced)blinkAt=Infinity;
  $('portrait').setAttribute('aria-pressed','true');
  if(location.hash==='#motion'){switchView(false);if(!reduced)run(['wave']);}
  if(location.hash==='#turn'&&!reduced)$('sweep').click();
  document.body.dataset.ready='true';
  wake();
})();
