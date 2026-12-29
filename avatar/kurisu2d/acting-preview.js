// Only acting.html loads these controls. The wallpaper has no such script.
(() => {
  'use strict';
  if(location.protocol!=='file:')return;
  const get=id=>document.getElementById(id);
  const host=document.querySelector('main'),play=get('play'),rest=get('rest');
  const scene=get('scene'),data=document.body.dataset;
  const emit=(type,detail)=>dispatchEvent(new CustomEvent('amadeus:'+type,{detail}));
  const state=(action='none',text='')=>emit('state',{state:text?'speaking':'idle',action,text});
  const gestures={
    wave:'挥手',nod:'点头',raise_hand:'抬手',explain:'讲解',ponder:'思索',
    shrug:'耸肩',cheer:'欢呼',wink:'眨眼',shake_head:'摇头',hands_on_hips:'叉腰',bow:'致意'
  };
  const tones={
    neutral:['平静','这是今天的实验记录。'],
    caring:['关心','累了就休息一下，别硬撑。'],
    proud:['得意','果然被我猜中了。'],
    refusal:['拒绝','不行，我不同意。'],
    tsundere:['害羞','才不是特意在等你呢。'],
    joyful:['开心','哈哈，太好了！实验成功了！'],
    curious:['好奇','然后呢？再说说你的想法。'],
    surprised:['惊讶','诶？居然这么快就解出来了！'],
    sleepy:['困倦','晚安。剩下的实验明天再做。'],
    skeptical:['怀疑','这不太对吧。再检查一次？']
  };
  const cycle=[
    ['wink','嗨，我在这儿。'],['ponder','为什么会这样呢？'],
    ['explain','换个角度想想。'],['shrug',tones.skeptical[1]],
    ['shake_head',tones.refusal[1]],['hands_on_hips','哼，你再仔细看看。'],
    ['raise_hand','等一下，我有个假设。'],
    ['cheer',tones.joyful[1]],['nod',tones.proud[1]],
    ['wave',tones.tsundere[1]],['bow',tones.caring[1]]
  ];
  let timer=0,auto=false,camera='front',walking=false,pending=0,actingWhileOut=false;
  const actions=new Map(),moods=new Map();
  const group=key=>new Map(Array.from(document.querySelectorAll('button[data-'+key+']'),el=>[el.dataset[key],el]));
  const outfits=group('outfit'),cameras=group('camera');
  const walk=document.createElement('button');
  walk.id='walk';walk.type='button';walk.textContent='走动';walk.setAttribute('aria-pressed','false');
  function select(items,selected){
    for(const [id,button] of items)button.setAttribute('aria-pressed',String(id===selected));
  }
  function show(action='none',text=''){
    state(action,text);
    select(actions,action);select(moods,text?data.mood:'');
    const labels=[gestures[action],text&&tones[data.mood]?.[0]].filter(Boolean);
    scene.textContent=labels.join(' · ')||'待机';
  }
  function control(active){
    clearTimeout(timer);
    auto=active;
    play.setAttribute('aria-pressed',String(active));
    play.querySelector('span').textContent=active?'停止演示':'自动演示';
  }
  function setCamera(value){
    camera=value;select(cameras,value);emit('motion',value);
  }
  function stopWalk(){
    if(pending)cancelAnimationFrame(pending);
    pending=0;walking=false;actingWhileOut=false;
    window.amadeusStroll?.stop();
    walk.setAttribute('aria-pressed','false');walk.textContent='走动';
  }
  function stop(){stopWalk();control(false);show()}
  function stroll(){
    const cancel=walking;
    stop();
    if(cancel)return;
    setCamera('full');leave();
    walking=true;
    walk.setAttribute('aria-pressed','true');walk.textContent='停步';
    scene.textContent='准备走动';
    let started=false;
    function follow(){
      pending=0;
      if(!walking)return;
      // Geometry is committed by the stage on its next draw.
      if(!started&&data.art==='full'){
        const result=window.amadeusStroll?.start(0);
        if(result!=='started'){
          stopWalk();
          scene.textContent=result==='reduced'?'已开启减少动态效果':result==='blocked'?'请加宽预览窗口':'暂时无法走动';
          return;
        }
        started=true;
      }
      if(started){
        if(data.stroll==='home'){
          const playing=actingWhileOut;
          stopWalk();if(!playing)show();return;
        }
        const label=({out:'散步',rest:'停留',return:'走回来'})[data.stroll];
        if(!actingWhileOut&&label&&scene.textContent!==label)scene.textContent=label;
      }
      pending=requestAnimationFrame(follow);
    }
    pending=requestAnimationFrame(follow);
  }
  for(const [key,button] of outfits)button.addEventListener('click',()=>{
    select(outfits,key);emit('outfit',key);
  });
  for(const [key,button] of cameras)button.addEventListener('click',()=>{
    stop();setCamera(key);
    if(key==='folded')scene.textContent='抱臂';
  });
  function advance(index=0){
    const [action,text]=cycle[index];
    show(action,text);
    timer=setTimeout(()=>advance((index+1)%cycle.length),Math.max(action==='hands_on_hips'?4080:3250,text.length*245+560));
  }
  function start(){
    if(document.hidden||data.ready!=='true')return;
    stopWalk();if(camera==='folded')setCamera('front');
    control(true);advance();
  }
  function manual(action,text=''){
    // A cue can arrive mid-stride. The walk controller plants a foot and
    // turns to face the viewer before starting the arm movement. Keep its
    // excursion alive until the idle cue releases the return trip.
    const outside=walking&&data.stroll!=='home';
    const brake=outside&&data.walk==='true'?620:0;
    if(outside){control(false);actingWhileOut=true}
    else stop();
    if(camera==='folded')setCamera('front');
    show(action,text);
    const release=()=>{actingWhileOut=false;show()};
    const duration=action==='hands_on_hips'?3800:text?Math.max(3050,text.length*255):3200;
    timer=setTimeout(release,duration+brake);
  }
  function add(group,buttons,key,name,label,fn){
    const button=document.createElement('button');
    button.type='button';button.textContent=label;button.dataset[key]=name;
    button.addEventListener('click',fn);
    button.setAttribute('aria-pressed','false');
    buttons.set(name,button);get(group).append(button);
  }
  for(const [name,label] of Object.entries(gestures))
    add('gestures',actions,'gesture',name,label,()=>manual(name));
  get('gestures').append(walk);
  walk.addEventListener('click',stroll);
  for(const [name,[label,text]] of Object.entries(tones))
    add('tones',moods,'tone',name,label,()=>manual('none',text));
  rest.addEventListener('click',stop);
  play.addEventListener('click',()=>auto?stop():start());
  addEventListener('keydown',e=>{if(e.key==='Escape')stop()});
  document.addEventListener('visibilitychange',()=>{if(document.hidden)stop()});

  // The actor normally owns the full viewport. Match the physical size of
  // this page's preview area instead, keeping its eye coordinates in sync.
  emit('motion','front');
  const resize=()=>{
    const rect=host.getBoundingClientRect();
    emit('viewport',{w:Math.round(rect.width*devicePixelRatio),h:Math.round(rect.height*devicePixelRatio)});
  };
  resize();new ResizeObserver(resize).observe(host);addEventListener('resize',resize);
  function point(event){
    const anchors=window.amadeusAvatar?.getAnchors();
    if(walking||!anchors||!event.isTrusted||event.button>0)return null;
    const rect=host.getBoundingClientRect(),x=(event.clientX-rect.x)/rect.width,y=(event.clientY-rect.y)/rect.height;
    const units=camera==='full'?4680:1514/.946;
    const dx=(x-anchors.eyes.x)*rect.width/rect.height*units,dy=(y-anchors.eyes.y)*units;
    return Math.abs(dx)<(dy<300?275:425)&&dy> -405?[x,y]:null;
  }
  function leave(){host.dataset.near='false';window.amadeusAvatar?.leave()}
  host.addEventListener('pointermove',e=>{
    const xy=point(e);
    if(!xy){leave();return}
    host.dataset.near='true';window.amadeusAvatar.hover('actor',...xy);
  });
  host.addEventListener('pointerleave',leave);
  host.addEventListener('click',event=>{
    const xy=point(event);if(!xy)return;
    stop();
    if(!window.amadeusAvatar.tap(...xy))return;
    scene.textContent={crown:'轻触头发',face:'轻点脸颊',shoulder:'轻拍肩膀'}[data.contact];
    timer=setTimeout(stop,1200);
  });
  function ready(){
    if(!data.ready){requestAnimationFrame(ready);return}
    if(data.ready!=='true'){scene.textContent='未载入';return}
    play.disabled=false;
    select(outfits,data.outfit||'lab');
    if(matchMedia('(prefers-reduced-motion: reduce)').matches)stop();else start();
  }
  ready();
})();
