const states = ['idle', 'listening', 'thinking', 'speaking'];
const durations = { none: 0, wave: 2.3, raise_hand: 2.45, nod: 1 };
const phases = ['clear', 'preview', 'reach', 'store', 'stored', 'restore', 'return'];
const clamp = v => Math.max(0,Math.min(1,v));
const S = (t,a,b) => { const u=clamp((t-a)/(b-a)); return u*u*(3-2*u); };
const damp = (a,b,dt,k) => b+(a-b)*Math.exp(-dt*k);
const { sin, cos, PI } = Math;

// The native host owns file operations. Animation events communicate only the
// current phase and whether to put a shortcut mark on the anonymous prop.
function pickup(phase, t) {
  let reach=0, carry=0, grasp=0, stored=phase==='stored';
  if (phase==='reach') {
    reach=S(t,0,.62);
    grasp=S(t,.54,.705);
  } else if (phase==='store') {
    reach=1-S(t,0,.855);
    carry=(1-reach)*S(t,1.39,.855);
    grasp=S(t,.885,.745);
    stored=t>=.855;
  } else if (phase==='restore') {
    const transfer=S(t,.305,.94);
    carry=S(t,0,.305)*(1-transfer);
    reach=transfer*S(t,1.41,.95);
    grasp=S(t,.17,.305)*S(t,1,.9);
    stored=t<.305;
  } else if (phase==='return') {
    carry=.31*sin(PI*S(t,0,.695));
    reach=(1-carry)*S(t,1.355,.8);
    grasp=S(t,.855,.68);
  }
  return { reach, carry, grasp, item:!stored && phase!=='clear', failed:phase==='return',
    settled: reach+carry+grasp<.001 && phase!=='reach' && (phase!=='restore'||t>1) };
}

export function motion(captions) {
  const data=document.body.dataset;
  let actionTime=0, voice=0, pickTime=0, phase='clear', shortcut=false;
  let elapsed=0, blinkAt=1.72, listening=0, thinking=0, lift=0;
  let state='idle', action='none', text='', letters=[];
  const caption=document.getElementById('caption');
  function receive({detail:d}) {
    if (!d || typeof d!=='object' || Array.isArray(d) || Object.keys(d).length!==3 ||
        !states.includes(d.state) || typeof d.action!=='string' ||
        !Object.hasOwn(durations,d.action) || typeof d.text!=='string') return;
    const t=performance.now()*.001;
    const content=d.text.slice(0,8192);
    if(state!==d.state||content!==text) {
      text=content;
      letters=Array.from(text.trim());
      voice=t;
    }
    if(action!==d.action) actionTime=t;
    state=data.state=d.state;
    action=data.action=d.action;
    caption.hidden=!captions || state!=='speaking' || !text.trim();
    caption.textContent=caption.hidden?'':text;
  }
  window.addEventListener('amadeus:state',receive);
  window.addEventListener('amadeus:pickup',({detail:d})=>{
    if(!d || !phases.includes(d.phase) || (d.shortcut!==undefined && typeof d.shortcut!=='boolean')) return;
    phase=data.pickup=d.phase;
    shortcut=!!d.shortcut;
    pickTime=performance.now()*.001;
  });

  return (time,dt,reduced) => {
    elapsed+=dt;
    const t=elapsed, a=Math.max(0,time-actionTime);
    const pick=pickup(phase,Math.max(0,time-pickTime));
    data.itemVisible=String(pick.item);
    data.grasp=String(pick.grasp>.85);
    data.settled=String(pick.settled);
    if(action!=='none'&&a>=durations[action]) action=data.action='none';
    const wantsHand=(action==='wave'||action==='raise_hand') && phase==='clear';
    const envelope=wantsHand ? S(a,0,.48)*S(a,durations[action],durations[action]-.55) : 0;
    lift=damp(lift,envelope,dt,21);
    const wave=action==='wave'?sin((a-.44)*10.3)*envelope:0;
    const nod=action==='nod'?S(a,.04,.38)*S(a,.89,.42):0;
    listening=damp(listening,+(state==='listening'),dt,6.5);
    thinking=damp(thinking,+(state==='thinking'),dt,5.4);
    const age=t-blinkAt;
    const blink=Math.max(S(age,0,.106)*S(age,.325,.16),S(nod,.35,.96)*S(a,.605,.45));
    if(age>=.33) blinkAt=t+2.6+Math.random()*2.75;
    let mouth=0,round=0;
    if(state==='speaking') {
      const beat=Math.max(0,time-voice)*4.84;
      const i=Math.floor(beat), ch=letters.length ? letters[i%letters.length] : '啊';
      const n=i+ch.codePointAt(0);
      if(!/[，、。！？；…,.!?:;\s]/u.test(ch)) {
        mouth=(.61+.36*((n*13)%23)/22)*sin(PI*(beat-i))**.72;
        round=/[ouü哦呜]/i.test(ch) ? .98 : (n%9)/10;
      }
      if(!caption.hidden && letters.length>56) {
        const page=56*(Math.floor(i/56)%Math.ceil(letters.length/56));
        const s=letters.slice(page,page+56).join('');
        if(caption.textContent!==s) caption.textContent=s;
      }
    }
    const m=reduced ? .28 : 1, r=pick.reach;
    const shift=S(sin(t*1.3),.82,.98)-S(cos(t*.76),.85,.98);
    return { ...pick, shortcut, blink, mouth, round, listening, thinking, lift, wave:wave*m,
      breath:m*(sin(t*1.62)+.2*sin(t*3.24+.5)),
      smile:clamp(.47+.31*listening+.5*lift-.48*thinking-.45*r+.16*nod),
      sway:m*(.012*sin(t*.82)-.019*lift),
      pitch:.015+m*(.225*nod-.116*thinking+.057*listening+.013*mouth+.088*r+.009*sin(t*1.61)),
      yaw:m*(.017*sin(t*.78)+.135*thinking-.067*listening-.112*r),
      roll:m*(.017*sin(t*.59)-.105*thinking+.099*listening+.038*lift),
      gazeX:.6*thinking-.74*r+shift*.12,
      gazeY:.42*thinking-.6*r-.42*nod,
    };
  };
}

// Demo uses the same event handlers and never calls a service.
export function sample() {
  const cues=[
    [0,'idle','none'], [1,'speaking','wave','你好，我是牧濑红莉栖。'],
    [3.4,'listening','none'], [4.55,'thinking','none'],
    [5.8,'speaking','raise_hand','关于这个假设，我有个想法。'],
    [8.2,'idle','nod'], [9.2,'preview'], [9.9,'reach'], [10.78,'store'],
    [12.35,'restore'], [13.98,'clear'],
  ];
  let previous=null;
  return t=>{
    const cue=cues.findLast(c=>c[0]<=t%14.5);
    if(cue===previous)return;
    previous=cue;
    const [,state,action,text='']=cue;
    window.dispatchEvent(action ? new CustomEvent('amadeus:state',{detail:{state,action,text}}) :
      new CustomEvent('amadeus:pickup',{detail:{phase:state,shortcut:false}}));
  };
}
