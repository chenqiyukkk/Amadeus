const clamp=x=>Math.max(0,Math.min(1,x));
const step=(x,a,b)=>{const u=clamp((x-a)/(b-a));return u*u*(3-2*u)};
const smooth=(a,b,dt,k)=>b+(a-b)*Math.exp(-dt*k);
const {sin,cos,PI}=Math;
const now=()=>performance.now()/1000;
const fire=(event,detail)=>dispatchEvent(new CustomEvent('amadeus:'+event,{detail}));
// The two shoulder seams on front.png are at x=164 and x=868.
const shoulderSum=1032;
const arc=(x,a,b,c,d)=>step(x,a,b)*step(x,d,c);
// Timing belongs to the renderer. A gesture may end before its spoken line.
const durations={none:0,nod:.98,wave:2.3,raise_hand:2.46,explain:2.9,ponder:3,
  shrug:2.7,cheer:2.8,hands_on_hips:3.6,wink:1.65,shake_head:1.7,bow:2.1};
const armTimings={
  // End of ascent, duration of descent, optional second wrist delay.
  wave:[.82,.83], raise_hand:[.93,.94], explain:[.86,.89], ponder:[1.02,.98],
  shrug:[.78,.81,.12], cheer:[.77,.87,.095], hands_on_hips:[.91,.96,.105]
};

// Radians about the vertical neck axis. Each reversal has zero speed at
// the extremum. The smaller rebound takes longer to settle than to arrive.
const shakeYaw=t=>t<.315?.255*step(t,.018,.315):
  t<.735?.255-.49*step(t,.315,.735):
  t<1.107?-.235+.337*step(t,.735,1.107):.102*step(t,1.577,1.107);

// Only the text already destined for this page is consulted. Do this once
// per utterance, never on every paint or on the user's microphone input.
function delivery(text){
  if(/别硬撑|休息一?下|累了|没事吧|没关系|别担心|别着急|照顾好|辛苦了|慢慢来|我陪你|好好睡|無理しない|大丈夫[？?か]|心配しない|お疲れ/.test(text))return 'caring';
  if(/不同意|不可以|我拒绝|我不能|我不会帮|不能答应|办不到|不合适|(?:^|[，。！？\s])不行(?:[，。！？!,.\s]|$)|お断り|できません|ダメです/.test(text))return 'refusal';
  if(/才没(?:有|在)|才不是|谁(?:要|会|想)|别误会|哼[，,。！!]|别自作多情|別に.{0,18}(?:ない|から)|勘違いしない/.test(text))return 'tsundere';
  if(/被我猜中|我就知道|果然没错|我说对了|我早就说|这点小事|不愧是我|怎么样，厉害|私の言った通り|やっぱりね/.test(text))return 'proud';
  if(/晚安|困了|好困|睡意|打哈欠|熬夜|おやすみ|眠い|眠そう/.test(text))return 'sleepy';
  if(/太好了|好耶|太棒了|成功了[！!]|真开心|好开心|哈哈|恭喜|やった[！!]|嬉しい|おめでとう|ふふ[っ、。]/.test(text))return 'joyful';
  if(/不太对|有点可疑|真的假的|确定吗|真的是这样|有证据吗|说不通|怪し[いみ]|本気なの|本当にそう/.test(text))return 'skeptical';
  if(/(?:^|[。！!?\s])(?:诶|欸|咦|什么|えっ|まさか)[？?!！、，]|没想到|居然|竟然|吓了我一跳|びっくり/.test(text))return 'surprised';
  if(/然后呢|为什么|好奇|有意思|[吗呢么][？?]|有什么|假设[了？?]|どうして|なんで|気になる|面白い/.test(text))return 'curious';
  return 'neutral';
}

// A short single-pass cue track for the silent fallback. Real PCM levels
// take precedence. Punctuation gives the mouth and chin time to settle.
function readLine(text){
  let end=0,cursor=0;
  const cues=Array.from(text,(char,i)=>{
    const start=end,n=char.codePointAt(0)+i;
    const pause=/[。！？…!?\.]/u.test(char)?.38:/[、，,：:；;]/u.test(char)?.25:/[\s“”‘’「」]/u.test(char)?.076:0;
    end+=pause||.165+(n%7)*.012;
    const vowel=/[a啊呀は]/i.test(char)?'a':/[i一咦い]/i.test(char)?'i':/[u呜う]/i.test(char)?'u':/[e欸え]/i.test(char)?'e':/[o哦お]/i.test(char)?'o':'aeiou'[n%5];
    return {start,end,pause,vowel,level:.56+(n%11)*.034};
  });
  return sec=>{
    while(cursor<cues.length&&cues[cursor].end<=sec)++cursor;
    const cue=cues[cursor];
    if(!cue)return {open:0,vowel:'a',beat:0};
    const u=clamp((sec-cue.start)/(cue.end-cue.start));
    return {open:cue.pause?0:cue.level*sin(PI*u)**.72,vowel:cue.vowel,
      beat:cue.pause>=.25?sin(PI*u):0};
  };
}

// Independent local timing keeps the arm lottery untouched. Time advances
// only on rendered frames, so an unhidden page never plays catch-up.
function makePresence(data,reduced){
  let seed=Date.now()>>>0;
  const jitter=()=>((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/4294967296);
  const between=(min,max)=>min+(max-min)*jitter();
  let t=0,since=0,breathPhase=between(-1,.7),tempo=between(1.28,1.62);
  let blinkAt=between(1.4,3.1),length=.25,double=false;
  let lookAt=between(1.3,3.4),stay=between(.42,.95),look=.42,vertical=.1;
  let shiftAt=between(2.8,5.6),weight=0,lean=0,answerSide=1;
  let mood=data.mood='neutral',state='idle',releaseAt=-10,linger=1,gestureEnd=0;
  let lookX=0,lookY=0,head=0,tilt=0,chin=0,lock=0;
  let listen=0,think=0,reply=0,care=0,shy=0,proud=0,no=0,smile=0,emphasis=0;
  let joy=0,curious=0,surprise=0,doubt=0,sleep=0;
  let quiet=0,restAt=between(5.2,8.3),restKind=0;
  let implicit=false,yaw=0,lockYaw=0,brace=0,held=null,previous=null;
  function resetTurn(){
    yaw=lockYaw=brace=0;implicit=false;held=previous=null;
  }
  function enter(next,text,action){
    state=next;since=t;
    mood=data.mood=next==='speaking'?delivery(text):'neutral';
    implicit=mood==='refusal'&&action==='none';
    if(next==='thinking'||next==='speaking')answerSide=jitter()<.5?-1:1;
    // A change of conversational turn may prompt a blink, but don't
    // restart one in progress, even for a burst of state messages.
    if(blinkAt>t+1.1&&next==='thinking'&&jitter()<.6)blinkAt=t+between(.2,.48);
  }
  function frame(dt,gesture){
    t+=dt;
    const age=t-since,small=reduced.matches?.15:1;
    const {wave,raise,nod,side,reach,beat,open,a,action,lift}=gesture;
    const explain=action==='explain'?lift:0,ponder=action==='ponder'?lift:0;
    const shrug=action==='shrug'?lift:0,cheer=action==='cheer'?lift:0;
    const hips=action==='hands_on_hips'?lift:0;
    const wink=action==='wink'?arc(a,.17,.32,.67,.89):0;
    const tease=action==='wink'?arc(a,.025,.39,.71,1.33):0;
    const bow=action==='bow'?arc(a,.07,.74,1.05,1.92):0;
    const dissent=action==='shake_head'?arc(a,.03,.21,1.03,1.49):0;
    if(action!=='none')implicit=false;
    const explicit=action==='shake_head';
    const turnTime=explicit?a:implicit?age*1.12:Infinity;
    if(turnTime<1.67){
      const strength=(explicit?1:.53)*small;
      yaw=strength*shakeYaw(turnTime);
      lockYaw=strength*shakeYaw(turnTime-.067);
      brace=arc(turnTime,0,.15,1.31,1.67);
    }else{
      // If a real cue replaces a gesture mid-turn, release without a snap.
      const release=value=>Math.abs(value)<.0007?0:smooth(value,0,dt,12);
      yaw=release(yaw);lockYaw=release(lockYaw);brace=release(brace);
    }
    if(wave>.55){
      if(releaseAt<0||t-releaseAt>1.6){
        linger=between(.86,1.43);gestureEnd=between(.55,1);
      }
      releaseAt=t;
    }
    const released=(t-releaseAt)/linger;
    const warmth=step(released,1,.1)*gestureEnd;
    const after=arc(released,.24,.47,.56,1)*gestureEnd;
    const still=state==='idle'&&action==='none'&&data.pickup==='clear'&&data.reaction!=='tap'&&data.hover!=='true';
    // Occasional quiet reactions occupy existing idle ticks. A real cue
    // cancels the look instead of queuing it behind the next conversation.
    if(!still)quiet=0;
    else quiet+=dt;
    if(quiet>restAt+2.35){
      quiet=0;restAt=between(6.3,12.8);restKind=(restKind+1+(jitter()>.76?1:0))%3;
    }
    const rest=arc(quiet-restAt,0,.46,1.12,2.28)*small;
    const fond=restKind===0?rest:0,inspect=restKind===1?rest:0,relax=restKind===2?rest:0;
    if(t>=shiftAt){
      weight=between(.35,1)*(weight>0?-1:1);
      shiftAt=t+between(4.4,9.1);
    }
    lean=smooth(lean,weight*(still?1:.32),dt,1.22);
    breathPhase+=dt*(tempo+.13*reply-.08*think);
    if(breathPhase>PI*2){breathPhase-=PI*2;tempo=between(1.21,1.63)}
    const breath=small*(sin(breathPhase)+.16*sin(2*breathPhase-.47))*(.96+.09*cos(t*.47)+.09*listen);
    if(t>blinkAt+length){
      const again=!double&&!reduced.matches&&jitter()<.11;
      blinkAt=t+(again?between(.11,.19):between(2.6,5.8));
      length=again?.205:between(.216,.306);double=again;
    }
    const ageBlink=(t-blinkAt)/length;
    const naturalBlink=arc(ageBlink,0,.33,.49,1);
    if(t>lookAt+stay+.32){
      lookAt=t+between(2.8,6.6);stay=between(.36,1.18);
      look=between(.25,.59)*(jitter()<.5?-1:1);vertical=between(-.33,.48);
    }
    const glance=arc(t-lookAt,0,.09,stay,stay+.23)*(still?1:.14);
    listen=smooth(listen,+(state==='listening'),dt,6.3);
    think=smooth(think,Math.max(+(state==='thinking'),ponder),dt,5.5);
    reply=smooth(reply,+(state==='speaking'),dt,6.6);
    care=smooth(care,+(mood==='caring'),dt,5);
    shy=smooth(shy,+(mood==='tsundere'),dt,5);
    proud=smooth(proud,Math.max(+(mood==='proud'),hips*(mood==='neutral'?.74:.28)),dt,5.3);
    no=smooth(no,Math.max(+(mood==='refusal'),.76*dissent),dt,6.1);
    joy=smooth(joy,Math.max(+(mood==='joyful'),cheer),dt,7.8);
    curious=smooth(curious,Math.max(+(mood==='curious'),.57*inspect),dt,6);
    surprise=smooth(surprise,mood==='surprised'?.18+.82*step(age,1.41,.44):0,dt,11.4);
    doubt=smooth(doubt,Math.max(+(mood==='skeptical'),.65*shrug),dt,6.1);
    sleep=smooth(sleep,+(mood==='sleepy'),dt,4.8);
    const laugh=joy*arc(age,.17,.42,.67,.98);
    // A deliberate wink needs the opposite eye open, including when
    // the line would normally provoke a laugh or a sleepy blink.
    const blink=step(tease,.35,.01)*Math.max(naturalBlink,step(nod,.42,.97)*step(a,.64,.43),
      laugh,cheer*arc(a,.78,1.01,1.36,1.64),step(bow,.18,.82),
      step(sleep,.42,.84)*arc(age,.24,.68,1.18,1.75),step(relax,.35,.94));
    // A confident answer lifts the chin on the first phrase.
    const liftChin=proud*(.56+.44*arc(age,.03,.39,.68,1.38));
    // Eye movement leads the head. An initially averted glance finds
    // the listener again before the end of a short line.
    const away=shy*arc(age,.04,.27,1.28,2.34);
    const thinking=think*(.54+.36*arc(age,.04,.36,1.42,2.15));
    const question=curious*arc(age,.03,.36,1.24,2.42);
    const skeptical=doubt*arc(age,.11,.33,1.21,2.03);
    const horizontal=look*glance+answerSide*(.89*away+.92*thinking+.12*liftChin+.6*skeptical)
      -side*(.78*reach+.18*raise+.45*explain*step(a,1.4,.75)+.67*hips*arc(a,.07,.74,.88,1.46))+.45*inspect;
    lookX=smooth(lookX,horizontal,dt,19);
    lookY=smooth(lookY,vertical*glance-.86*thinking+.43*away+.18*care+.28*reach+.3*nod+.24*liftChin
      +.27*sleep+.56*bow-.27*inspect-.12*question,dt,16);
    const assent=listen*arc(age,.19,.53,.6,1.1)+care*arc(age,.35,.72,.79,1.43);
    const start=reply*arc(age,.03,.25,.29,.67);
    emphasis=smooth(emphasis,beat*reply,dt,9);
    const greeting=side*(.023*wave+.021*raise-.017*reach+.058*explain-.083*tease+.069*shrug+.033*cheer)
      -answerSide*.038*hips;
    const delight=cheer*sin((a-.1)*9.2)*arc(a,.5,.79,1.71,2.03);
    tilt=smooth(tilt,.018*lean+.004*sin(t*.78)+.049*listen-.059*think*(1-ponder)+.058*care
      +answerSide*(.045*shy+.023*away-.046*liftChin+.074*question-.061*skeptical+.055*sleep)
      -.071*side*ponder+greeting+.012*after+.017*delight-.009*fond+.008*inspect,dt,5.4);
    head=smooth(head,5.1*lookX-4.7*listen-3.5*care+3*lean-side*(2.7*raise+6.3*ponder+6.7*tease),dt,8.9);
    chin=smooth(chin,7.8*assent+18*nod+3.4*think+5*care-4*shy-3*start
      +4.7*emphasis+3.6*after+2.3*open+2.3*breath-9*liftChin+3*no
      +26*bow+6*tease+10*sleep+6.2*relax-12*surprise+5.6*laugh-6*delight-5*cheer-7*hips,dt,9.2);
    lock=smooth(lock,-.48*tilt+.008*sin(breathPhase-.76)-.009*(wave+raise),dt,4.8);
    smile=smooth(smile,clamp(Math.max(.67*wave,.39*warmth,.87*tease,.99*joy,.39*explain,.56*bow,.53*fond)
      +.19*listen+.21*nod+.18*reply+.45*care-.22*shy+.56*proud-.5*no+.22*curious-.37*doubt-.35*surprise),dt,6);
    const pose={time:t,breath,blink,listen,think,care,shy,proud,no,smile,speak:reply,
      joy,curious,surprise,doubt,sleep,wink,winkRight:side<0,bow:small*bow,
      shoulder:small*(.015*shrug+.009*cheer+.005*delight-.026*bow-.004*relax+.005*surprise-.004*hips),
      yaw,lockYaw,gazeX:small*lookX-2.2*yaw,gazeY:small*lookY,dx:small*head,dy:small*chin,
      roll:small*Math.max(-.094,Math.min(.094,tilt)),hair:small*lock,
      sway:small*(.005*lean+.0013*sin(.8*t)+side*(.003*(wave+raise)-.004*reach+.012*ponder+.012*tease-.009*explain+.016*hips)),
      blinking:ageBlink>-.25&&ageBlink<1};
    // Hold the current stance for the turn. Continue evaluating breathing
    // underneath it so the shoulders ease back to their own phase afterwards.
    if(brace>0){
      held??=previous||{...pose};
      for(const k of ['breath','sway','shoulder','roll','dx','dy'])
        pose[k]+=(held[k]-pose[k])*brace;
    }else held=null;
    previous=pose;
    return pose;
  }
  return {enter,frame,resetTurn};
}

function makeMotion(data,q,reduced,say) {
  let art=['front','close','full','folded'].includes(q.get('view'))?q.get('view'):'full';
  const presence=makePresence(data,reduced);
  let voice=0,spoken='',line=readLine(''),actionAt=0;
  let phase='clear',pickupAt=0,shortcut=false,mode='home',failed=false;
  let fast=false,lastMouth=0,finishAt=0;
  let hipTrack=window.hipRig?.track();
  // These are screen directions. Lock a choice across message refreshes,
  // compositional changes and every phase of a single transfer.
  let previousKind='',previousSide='',previousAt=-100;
  function chooseHand(kind){
    const t=now(),side=Math.random()<.5?'left':'right';
    // Keep random starts. Repeating the same gesture in a short exchange
    // uses the other arm, without changing arms partway through a pickup.
    const swap=kind===previousKind&&t-previousAt<12&&side===previousSide;
    previousKind=kind;previousAt=t;
    return previousSide=swap?(side==='left'?'right':'left'):side;
  }
  let gestureHand='left',pickupHand='left',hand=data.hand='left';
  data.walk='false';data.direction='0';data.facing='front';
  // Moving only requests a temporary animation frame rate. The body stays
  // registered to the screen centre even with legacy host preferences.
  function requestRate(value){
    if(fast!==value){fast=value;fire('moving',value)}
  }
  function setPickup(name,isShortcut=false) {
    if(name!=='clear'&&phase==='clear')pickupHand=chooseHand('palm');
    phase=data.pickup=name;pickupAt=now();shortcut=isShortcut;
  }
  function home(){
    setPickup('clear');mode=data.motion='home';failed=false;
  }
  addEventListener('amadeus:fps',({detail:d})=>{
    if(d?.paused){home();presence.resetTurn();data.action='none';finishAt=0;hipTrack=window.hipRig?.track();requestRate(false)}
  });
  addEventListener('amadeus:motion',({detail:s})=>{
    if(['front','close','folded','full'].includes(s)){art=s;return}
    if(s==='reset')home();
    if((s==='collect'||s==='miss')&&mode==='home'&&phase==='clear'&&data.state==='idle'){
      failed=s==='miss';mode=data.motion='reach';setPickup('reach');
    }
  });
  addEventListener('amadeus:pickup',({detail:d})=>{
    if(!d||!['clear','preview','reach','store','stored','return','restore'].includes(d.phase)||
       (d.shortcut!==undefined&&typeof d.shortcut!=='boolean'))return;
    if(phase!=='clear'&&d.phase==='clear')finishAt=now()+.49;
    if(mode!=='home')home();
    setPickup(d.phase,!!d.shortcut);
  });
  addEventListener('amadeus:state',({detail:d})=>{
    if(!d||typeof d!=='object'||Array.isArray(d)||Object.keys(d).length!==3||
        !['idle','listening','thinking','speaking'].includes(d.state)||typeof d.action!=='string'||
        !Object.hasOwn(durations,d.action)||typeof d.text!=='string')return;
    if(d.state!=='idle'||d.action!=='none'){
      if(mode!=='home')home();
    }
    if(Object.hasOwn(armTimings,data.action)&&d.action!==data.action)finishAt=now()+.49;
    const text=d.text.slice(0,8192).trim();
    if((Object.hasOwn(armTimings,d.action)||d.action==='wink')&&d.action!==data.action){
      gestureHand=d.action==='hands_on_hips'?'left':chooseHand(d.action);
    }
    if(d.state!==data.state||text!==spoken){
      spoken=text;voice=now();line=readLine(d.state==='speaking'?text:'');
      presence.enter(d.state,text,d.action);
    }
    if(data.action!==d.action||d.action==='none')actionAt=now();
    data.state=d.state;data.action=d.action;
    say(d.state==='speaking'?text:'');
  });
  function prop(time) {
    if(mode==='reach'&&time-pickupAt>=.94){
      mode=data.motion=failed?'miss':'store';setPickup(failed?'return':'store');
    }else if((mode==='miss'||mode==='store')&&time-pickupAt>=1.49)home();
    const t=Math.max(0,time-pickupAt);
    let reach=0,carry=0,grasp=0,stored=phase==='stored';
    if(phase==='reach'){reach=step(t,0,.72);grasp=step(t,.58,.74)}
    else if(phase==='store'){
      reach=step(t,.84,0);carry=(1-reach)*step(t,1.46,.81);
      grasp=step(t,.9,.79);stored=t>=.84;
    }else if(phase==='restore'){
      const transfer=step(t,.305,.94);
      carry=step(t,0,.305)*(1-transfer);reach=transfer*step(t,1.38,.95);
      grasp=step(t,.18,.305)*step(t,1,.9);stored=t<.305;
    }else if(phase==='return'){
      carry=.29*sin(PI*step(t,0,.70));reach=(1-carry)*step(t,1.435,.755);grasp=step(t,.85,.69);
    }
    const item=!stored&&phase!=='clear';
    data.itemVisible=String(item);data.grasp=String(grasp>.85);
    data.settled=String(reach+carry+grasp<.001&&phase!=='reach'&&(phase!=='restore'||t>1));
    return {reach,carry,grasp,item,shortcut,failed:phase==='return',shrink:phase==='store'?step(t,.84,.65):phase==='restore'?step(t,.305,.5):1};
  }
  function frame(time,dt) {
    // Speech and lip sync begin immediately. A gesture needs the front
    // armature, so its own clock only starts when both feet have settled.
    if(data.walk==='true'&&data.action!=='none')actionAt=time;
    const pick=prop(time),a=Math.max(0,time-actionAt);
    if(data.action!=='none'&&a>durations[data.action])data.action='none';
    const {action,state}=data;
    const timing=armTimings[action];
    if(phase!=='clear')hand=pickupHand;
    else if(timing||action==='wink')hand=gestureHand;
    const side=hand==='right'?-1:1;
    const length=durations[action];
    const hips=action==='hands_on_hips'&&phase==='clear'&&!!hipTrack;
    let lift=phase==='clear'&&timing?arc(a,.025,timing[0],length-timing[1],length-.015):0;
    const delay=timing?.[2];
    let secondLift=phase==='clear'&&delay?arc(a,.025+delay,timing[0]+delay,length-timing[1]-.085,length-.075):0;
    if(hips)[lift,secondLift]=window.hipRig.hands(a);
    const wave=action==='wave'?lift:0,raise=action==='raise_hand'?lift:0;
    const nod=action==='nod'?step(a,.01,.36)*step(a,.87,.45):0;
    const {open,vowel,beat}=line(Math.max(0,time-voice));
    lastMouth=smooth(lastMouth,open,dt,32);
    // A host can supply the opening for the current played PCM position.
    if(Number.isFinite(window.amadeusMouth)){
      lastMouth=state==='speaking'?clamp(window.amadeusMouth):0;
      data.audioOpening=lastMouth.toFixed(3);
    }else if(data.audioOpening!==undefined) delete data.audioOpening;
    const m=reduced.matches?.15:1;
    const expression=presence.frame(dt,{wave,raise,nod,reach:pick.reach,beat,open:lastMouth,a,side,action,lift});
    const active=state==='speaking'||action!=='none'||phase!=='clear';
    requestRate(time<finishAt||action!=='none'||['reach','store','return','restore'].includes(phase)&&data.settled!=='true');
    const hip=hipTrack?.(expression,hips,a,dt,m,lastMouth);
    const pose=art==='folded'&&(active||hip)?'front':art;
    const frontScale=pose==='front'&&hip?hip.scale:1;
    return {...pick,...expression,hand,art:pose,x:0,drop:0,feet:[{x:0,up:0},{x:0,up:0}],
      arm:timing?action:'none',lift,secondLift,armTime:a,intensity:m,frontScale,
      retracting:action==='none'&&(time<finishAt||!!hip),
      wave,raise,swing:sin((a-.81)*9.3)*step(a,.68,.99)*step(a,1.66,1.3)*m,accent:sin((a-.88)*7)*step(a,.77,.99)*step(a,1.62,1.05)*m,open:lastMouth,vowel,
      active:active||fast||expression.blinking||state!=='idle'
    };
  }
  return {frame,home};
}

function makeDemo(name) {
  const list=name==='dialogue'?
    [[0,'idle','none'],[2.6,'listening','none'],[4.6,'thinking','none'],
     [7.2,'speaking','raise_hand','嗯，先把条件列出来吧。'],[10.3,'speaking','none','累了就休息一下，别硬撑。'],
     [13.2,'speaking','none','才不是特意在等你呢。'],[16.3,'speaking','wave','那就明天见。'],[19.3,'idle','none']]:
    name==='hands'||name==='walk'?
    [[0,'idle','none'],[.6,'idle','raise_hand'],[3.6,'collect'],[6.65,'idle','wave'],[9.45,'miss']]:
    [[0,'idle','none'],[1,'speaking','wave','你好，我是牧濑红莉栖。'],[3.4,'listening','none'],[4.72,'thinking','none'],
     [6,'speaking','raise_hand','先把假设写下来，再做一次实验。'],[8.42,'idle','nod'],[9.55,'folded'],[11.65,'front']];
  let prev=null;
  return t=>{
    const cue=list.findLast(c=>c[0]<=t%(name==='dialogue'?21.9:12.5));
    if(cue===prev)return;
    prev=cue;
    const [,state,action,text='']=cue;
    if(action)fire('state',{state,action,text});else fire('motion',state);
  };
}
