// Anonymous direction cues from the host. No mouse tracking, no icon metadata,
// no per-frame messages to the shell. Normalized coordinates refer to the display.
function makeAttention(data,reduced) {
  let current=null,anchors=null,aimX=0,aimY=0,headX=0,headY=0;
  let lastGesture=-10,arrived=0,paused=false,gesture=false;
  let response=0,respondRight=false,touch=null,lastTap=-10,count=0;
  let unitsPerScreen=0;
  const contacts={crown:0,face:0,shoulder:0};
  data.reaction='none';data.taps='0';data.contact='none';
  const inRange=n=>Number.isFinite(n)&&n>=0&&n<=1;
  const enabled=()=>!paused&&!document.hidden&&data.action==='none'&&data.pickup==='clear'&&data.motion==='home';
  const status=value=>{if(data.reaction!==value)data.reaction=value};
  function hover(targetId, normalizedX, normalizedY) {
    if(!enabled()||data.state!=='idle'||typeof targetId!=='string'||!targetId.trim()||targetId.length>128||
      !inRange(normalizedX)||!inRange(normalizedY))return false;
    if(!current||current.id!==targetId) {
      arrived=now();gesture=arrived-lastGesture>=2.5;
    }
    current={id:targetId,x:normalizedX,y:normalizedY};
    return true;
  }
  function leave(){current=null;gesture=false;data.hover='false';if(!touch)status('none')}
  function release(){
    touch=null;
    if(data.contact!=='none')data.contact='none';
  }
  function clear(hard=false){
    release();leave();
    if(hard){response=aimX=aimY=headX=headY=0;lastGesture=lastTap=-10}
  }
  // Only a local expression. The caller owns hit-testing, focus and opening
  // chat. This endpoint does not post a message or emulate a mouse event.
  function tap(normalizedX,normalizedY){
    if(!enabled()||!anchors||!['idle','listening'].includes(data.state))return false;
    if(normalizedX===undefined&&normalizedY===undefined){
      normalizedX=anchors.eyes.x;normalizedY=anchors.eyes.y;
    }
    if(!inRange(normalizedX)||!inRange(normalizedY))return false;
    const t=now();if(t-lastTap<.85)return false;
    lastTap=t;gesture=false;
    // The same physical portrait units work for full length and close-up.
    // Each area alternates independently even after a different one is tapped.
    const offset=(normalizedY-anchors.eyes.y)*unitsPerScreen;
    const zone=offset< -120?'crown':offset>285?'shoulder':'face';
    data.contact=zone;
    touch={x:normalizedX,y:normalizedY,start:t,zone,alternate:contacts[zone]++%2===1};
    data.taps=String(++count);status('tap');
    return true;
  }
  window.amadeusAvatar=Object.freeze({hover,leave,tap,getAnchors:()=>anchors});
  addEventListener('amadeus:hover',({detail:d})=>{if(d)hover(d.targetId,d.normalizedX,d.normalizedY)});
  const depart=({detail})=>{if(!detail?.targetId||detail.targetId===current?.id)leave()};
  addEventListener('amadeus:leave',depart);
  addEventListener('amadeus:orbit',event=>{
    const d=event.detail;
    if(d?.phase==='enter'||d?.phase==='move')hover(d.targetId,d.normalizedX,d.normalizedY);
    if(d?.phase==='leave'&&d.targetId===current?.id)leave();
  });
  addEventListener('amadeus:tap',({detail:d})=>{
    if(d==null)tap();
    else if(typeof d==='object'&&!Array.isArray(d)&&
      (Object.keys(d).length===0||inRange(d.normalizedX)&&inRange(d.normalizedY)))tap(d.normalizedX,d.normalizedY);
  });
  addEventListener('amadeus:state',()=>{
    if(data.action!=='none'||!['idle','listening'].includes(data.state))clear();
    else if(data.state==='listening')leave();
  });
  addEventListener('amadeus:pickup',({detail:d})=>{if(d?.phase!=='clear')clear()});
  addEventListener('amadeus:fps',({detail:d})=>{
    if(typeof d?.paused==='boolean'){paused=d.paused||d.fps===0;if(paused)clear(true)}
  });
  addEventListener('amadeus:motion',({detail})=>{if(['front','close','full','folded','on','off','reset','collect','miss'].includes(detail))clear()});
  addEventListener('visibilitychange',()=>{if(document.hidden)clear(true)});
  function focus(p,t,dt,v){
    const age=t-arrived;
    if(touch&&(!enabled()||t-touch.start>=1.14))release();
    const ok=!!current&&age>=.13&&data.state==='idle'&&enabled();
    const folded=p.art==='folded'&&p.outfit!=='classic';
    const fx=(v.cx+(folded?480:511)*v.s-v.anchor*v.s)/v.w;
    const fy=(v.top+(folded?364:409)*v.s)/v.h;
    const target=touch||(ok?current:null);
    // The native shelf forwards both icon and silhouette samples with
    // a shared id. Measure proximity in portrait units, after layout mapping.
    const near=!!target&&(touch||target.id==='actor'||target.id==='native-orbit'&&
      Math.abs(target.x-fx)*v.w<460*v.s&&target.y*v.h>=v.top&&target.y*v.h<=v.top+v.height*v.s);
    status(touch?'tap':ok?(near?'near':'icon'):'none');
    const x=target?Math.tanh((target.x-fx)*v.w/(v.s*(near?246:570))):0;
    const y=target?Math.tanh((target.y-fy)*v.h/(v.s*(near?470:910))):0;
    aimX=smooth(aimX,x,dt,target?21:10);aimY=smooth(aimY,y,dt,target?19:10);
    headX=smooth(headX,aimX,dt,6.2);headY=smooth(headY,aimY,dt,6.2);
    const weight=Math.max(Math.abs(aimX),Math.abs(aimY));
    const m=reduced.matches?.15:1;
    p.gazeX=p.gazeX*(1-weight)+aimX*m;
    p.gazeY=p.gazeY*(1-weight)+aimY*.88*m;
    p.roll+=m*headX*.061;
    p.dx+=m*headX*10;p.dy+=m*headY*10;
    p.hair-=m*headX*.013;
    p.sway-=m*headX*.007;
    if(ok&&gesture&&age>.2){lastGesture=arrived;respondRight=x>0;gesture=false}
    const wanted=ok&&!touch&&lastGesture===arrived?step(age,.20,.56)*step(age,1.48,.83)*m:0;
    response=smooth(response,wanted,dt,17);
    p.ack=enabled()&&response>.001?response:0;
    p.respondRight=respondRight;
    p.smile+=p.ack*(near?.62:.41);p.dy+=p.ack*4;
    p.listen+=p.ack*(near?.52:.23);
    if(touch){
      const u=Math.max(0,t-touch.start),right=touch.x>=fx;
      const rise=step(u,0,.12)*step(u,.44,.16);
      const dip=step(u,.16,.36)*step(u,.83,.4);
      const settle=step(u,.11,.36)*step(u,1.13,.61);
      const dir=right?1:-1;
      const {zone,alternate}=touch;
      const flinch=arc(u,.115,.205,.238,.36);
      p.listen=clamp(p.listen+.91*rise);
      if(zone==='crown'){
        // A tiny recoil, then an embarrassed smile or a sidelong glance.
        p.blink=Math.max(p.blink,alternate?flinch:arc(u,.085,.25,.47,.69));
        p.shy=clamp(p.shy+settle*(alternate?.96:.55));
        p.smile=clamp(p.smile+(alternate?.17:.83)*settle);
        p.gazeX+=m*dir*(alternate?-.84:-.26)*settle;
        p.dy+=m*(17*dip+6*settle);
        p.roll+=m*dir*(alternate?-.068:.054)*settle;
      }else if(zone==='face'){
        if(alternate){
          p.blink=Math.max(p.blink,flinch);
          p.curious=clamp(p.curious+.92*settle);
        }else{
          p.wink=arc(u,.15,.29,.51,.71);
          p.winkRight=right;
          p.blink*=1-step(p.wink,0,.45);
        }
        p.smile=clamp(p.smile+settle*(alternate?.45:.94));
        p.dy+=m*((alternate?9:11)*dip-6*rise);
        p.roll+=dir*m*((alternate?.072:.069)*settle-.022*rise);
      }else{
        // Follow the tapped shoulder, then return to eye contact.
        p.blink=Math.max(p.blink,flinch);
        p.gazeY+=.74*m*dip;
        p.gazeX+=dir*.63*m*dip;
        p.shoulder+=m*.012*dip;
        p.surprise+=rise*.94;
        p.smile=clamp(p.smile+(alternate?.29:.67)*settle);
        p.dy+=m*((alternate?9:17)*dip-8*rise);
        p.roll+=dir*m*((alternate?-.049:.042)*settle-.022*rise);
      }
      p.dx+=m*dir*(2.8*settle-4.8*rise);
      p.hair+=dir*m*(.009*rise-.016*dip);
      p.sway+=m*dir*(.003*rise-.002*settle);
      p.respondRight=right;p.ack=Math.max(p.ack,settle*m);
    }
    p.roll=Math.max(-.105,Math.min(.105,p.roll));
    p.active ||= !!touch||response>.005||Math.abs(headX-x)+Math.abs(headY-y)>.025;
    if(data.hover!==String(ok))data.hover=String(ok);
  }
  function publish(p,v) {
    const {w,h,top,s,anchor}=v;
    unitsPerScreen=h/s;
    const zoom=p.frontScale||1;
    const at=(x,y)=>Object.freeze({x:clamp((w/2+(p.x+(x-anchor)*zoom)*s)/w),y:clamp((top+y*zoom*s)/h)});
    const folded=p.art==='folded'&&p.outfit!=='classic',full=p.art==='full';
    const b=1+p.breath*.0018+p.bow*.008,vv=1+p.breath*.0032+p.shoulder;
    const neckX=folded?486:517+p.dx,neckY=folded?364:528+p.dy;
    // The eye sockets sit 164 portrait units in front of the turn axis.
    const offset=-6+164*sin(p.yaw||0);
    const x=512+(neckX-512)*b+(neckY-1510)*p.sway+(folded?0:119*sin(p.roll)+offset*cos(p.roll));
    const y=1510+(neckY-1510)*vv+(folded?0:-119*cos(p.roll)+offset*sin(p.roll));
    anchors=Object.freeze({
      version:1,art:p.art,width:w,height:h,facing:'front',direction:0,
      eyes:at(x,y+p.drop),
      feet:full?at(512,4314):null,
      leftFoot:full?at(352+p.feet[0].x,4316-p.feet[0].up):null,
      rightFoot:full?at(674+p.feet[1].x,4304-p.feet[1].up):null,
    });
  }
  return {focus,publish,tap,hover,leave};
}

// Explicit file-only lab. No pointer listeners or controls are installed by
// this helper on the desktop wallpaper or the normal portrait page.
function installInteractionDemo(getView,attention){
  const surface=document.querySelector('main');
  const icons=[
    ['实验记录','M6 3h12v18H6z M9 8h6M9 12h6M9 16h4',.15,.36],
    ['实验室','M9 3h6M10 3v7L4 20q0 1 2 1h12q2 0 2-1l-6-10V3M8 14h8',.85,.36],
  ];
  const group=document.createElement('div');
  group.id='lab';
  const button=(text,fn)=>{
    const el=document.createElement('button');
    el.type='button';el.textContent=text;el.addEventListener('click',fn);group.append(el);
    return el;
  };
  for(const [title,path,x,y] of icons){
    const detail={targetId:title,normalizedX:x,normalizedY:y};
    const enter=()=>fire('orbit',{...detail,phase:'enter'});
    const exit=()=>fire('orbit',{...detail,phase:'leave'});
    const el=button('',enter);
    el.className='labIcon';el.ariaLabel=title;el.title=title;
    el.style.left=x*100+'%';el.style.top=y*100+'%';
    const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');
    svg.setAttribute('viewBox','0 0 24 24');
    const ink=document.createElementNS(svg.namespaceURI,'path');
    ink.setAttribute('d',path);svg.append(ink);el.append(svg);
    for(const ev of ['focus','pointerenter'])el.addEventListener(ev,enter);
    for(const ev of ['blur','pointerleave'])el.addEventListener(ev,exit);
  }
  const scenes=[
    ['待机','idle'],['倾听','listening'],['思考','thinking'],
    ['关心','speaking','别硬撑，休息一下吧。'],['得意','speaking','果然被我猜中了。'],
    ['拒绝','speaking','不行，我不同意。'],['傲娇','speaking','才不是特意在等你呢。'],
    ['挥手','idle','','wave'],['抬手','idle','','raise_hand']
  ];
  for(const [label,state,text='',action='none'] of scenes){
    button(label,()=>fire('state',{state,action,text}));
  }
  document.body.append(group);
  // The demo is deliberately scoped to the page. Hit regions have extra
  // room for proximity but a tighter silhouette for a deliberate click.
  function sample(e,press){
    const v=getView();
    if(!v||!e.isTrusted||e.button>0||(!press&&e.buttons))return;
    const x=e.clientX/innerWidth,y=e.clientY/innerHeight;
    const dx=Math.abs((x-.5)*v.w/v.s),dy=(y*v.h-v.top)/v.s;
    const reach=dy<710?300:446;
    if(dx<=reach+(press?0:180)&&dy>=0&&dy<=v.height){
      if(press)attention.tap(x,y);
      else attention.hover('actor',x,y);
    }else attention.leave();
  }
  surface.addEventListener('pointermove',e=>sample(e,false),{passive:true});
  surface.addEventListener('click',e=>sample(e,true),{passive:true});
  surface.addEventListener('pointerleave',()=>fire('leave',{targetId:'actor'}));
}
