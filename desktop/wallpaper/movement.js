'use strict';

// Coordinates are private portrait units. Movement never controls the shell or the mouse.
function createMotion() {
  const data = document.body.dataset;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const clamp=x=>Math.max(0,Math.min(1,x));
  const smooth=u=>clamp(u)**2*(3-2*clamp(u));
  const opening = new Path2D('M528 760L679 760L689 854L698 947L705 1020L706 1077L800 1080V1360H400V1080L506 1077L508 993L516 898Z');
  const legs = [
    new Path2D('M527 759L595 759Q586 891 584 913Q574 943 578 978L580 1033L573 1094L574 1152L585 1156L595 1310H516L528 1156L535 1150L520 1040L519 983L532 903L524 851Z'),
    new Path2D('M608 759L680 759L685 811L673 895L687 982L683 1032L665 1150L674 1158L679 1310H603L619 1152L627 1149L624 1076L622 996L624 927L615 862Z')
  ];
  // Reuse the supplied tights and boots. The coat masks the thigh edges.
  // Foot displacement is relative to the moving pelvis. The support foot stays planted.
  function gait(g,body,feet,heights,drop) {
    g.save();
    g.clip(opening);
    g.clearRect(390,750,420,630);
    g.fillStyle='#9eb0bd';g.strokeStyle='#292529';g.lineWidth=2;
    const lining=new Path2D('M480 750H730V1025Q603 1006 480 1025Z');
    g.fill(lining);g.stroke(lining);
    for(let leg=0;leg<2;leg++) {
      const dx=feet[leg], bend=heights[leg], knee=dx*.45+(leg===0?-1:1)*bend*.38;
      const joint=[ [760,0,0], [946,knee,-drop*.45-bend*.32], [1154,dx,-drop-bend], [1310,dx,-drop-bend] ];
      for(let j=1;j<joint.length;j++){
        const [y0,x0,d0]=joint[j-1], [y1,x1,d1]=joint[j];
        const k=(x1-x0)/(y1-y0), l=(d1-d0)/(y1-y0);
        g.save();
        g.transform(1,0,k,1+l,x0-y0*k,d0-y0*l);
        g.beginPath();g.rect(480,y0-.7,246,y1-y0+1.4);g.clip();
        g.clip(legs[leg]);body(g);g.restore();
      }
    }
    g.restore();
  }

  let phase='home', since=0, x=0, walk=false, failed=false, pending=null;
  let limit=0, target=0, route=null, next=0, side=1, fast=false;
  function enter(name) {
    phase=name;
    since=performance.now();
    data.motion=phase;
    const moving=!['home','rest'].includes(phase);
    if (moving!==fast) {
      fast=moving;
      dispatchEvent(new CustomEvent('amadeus:moving',{detail:fast}));
    }
  }
  function pickup(name) {
    dispatchEvent(new CustomEvent('amadeus:pickup',{detail:{phase:name,shortcut:false}}));
  }
  function home() {
    route=null;x=0;pending=null;
    pickup('clear');enter('home');next=since+5200;
  }
  function layout(width) {
    limit=Math.max(0,width/2-350);
    target=-Math.min(limit,Math.round(width*.16),448);
    home();
  }
  function move(destination,name) {
    const distance=destination-x;
    const strides=Math.max(1,Math.ceil(Math.abs(distance)/115));
    route={from:x,to:destination,strides,leading:distance<0 ? 0 : 1,duration:strides*564};
    enter(name);
  }
  function retreat() {
    pickup('clear');
    if(Math.abs(x)>.5 && !reduced.matches) move(0,'returning');
    else home();
  }
  function beginDemo(miss) {
    pending=null;
    failed=miss;
    if (reduced.matches) { target=0; enter('reach'); pickup('reach'); }
    else move(target,'approach');
  }

  addEventListener('amadeus:motion',({detail})=>{
    if(detail==='on'||detail==='off'){
      walk=detail==='on';data.walk=String(walk);next=0;
      if(!walk && ['rest','roam'].includes(phase)) retreat();
    } else if (detail==='reset') retreat();
    else if ((detail==='collect'||detail==='miss') && window.amadeusTile &&
             window.amadeusPickupLayer && data.state==='idle') {
      if (phase==='home') beginDemo(detail==='miss');
      else if(['returning','rest','roam'].includes(phase)) pending=detail;
    }
  });
  // A hidden surface never advances a handoff while suspended.
  addEventListener('amadeus:fps',({detail})=>{ if(detail.paused) home(); });
  reduced.addEventListener('change',()=>dispatchEvent(new Event('resize')));
  addEventListener('amadeus:state',({detail})=>{
    if (detail.state!=='idle') {
      pending=null;
      if (!['home','returning'].includes(phase)) retreat();
      next=performance.now()+5200;
    }
  });
  function frame(p) {
    const now=performance.now();
    let drop=0;
    if (pending && ['home','rest','returning','roam'].includes(phase)) {
      const request=pending;
      if (phase==='home') beginDemo(request==='miss');
      else if(phase!=='returning') retreat();
    }
    if (phase==='home' && walk && !reduced.matches && limit>24 && data.state==='idle' && now>=next) {
      move(side*Math.min(340,limit), 'roam');
      side=-side;
    }
    const age=now-since;
    if (['roam','approach','returning'].includes(phase)) {
      const {from,to,leading,strides,duration}=route;
      const cycles=clamp(age/duration)*strides;
      const pair=Math.floor(cycles), part=cycles-pair;
      const stride=(to-from)/strides;
      // Two alternating side steps. At 0 and 1 both feet are under the hips.
      const start=from+pair*stride;
      const lead=smooth(part*2), trail=smooth(part*2-1);
      x=start+(lead+trail)*.5*stride;
      if(age>=duration){
        x=to;route=null;
        if (phase==='approach') { enter('reach');pickup('reach'); }
        else if(phase==='roam') enter('rest');
        else {
          const request=pending;
          home();
          if(request) beginDemo(request==='miss');
        }
      } else {
        const feet=[], heights=[];
        feet[leading]=start+lead*stride-x; feet[1-leading]=start+trail*stride-x;
        heights[leading]=29*Math.sin(Math.PI*lead); heights[1-leading]=29*Math.sin(Math.PI*trail);
        drop=(heights[0]+heights[1])*.18;
        p.step=(g,body)=>gait(g,body,feet,heights,drop);
        p.roll+=Math.sign(stride)*.018*Math.sin(Math.PI*part);
        p.lookX=3.1*Math.sign(stride);
        p.sway-=Math.sign(stride)*.007*Math.sin(Math.PI*part);
      }
    } else if (phase==='rest' && age>=1300) retreat();
    else if (phase==='reach' && age>=780) {
      enter(failed?'miss':'store');pickup(failed?'return':'store');
    } else if (['store','miss'].includes(phase) && age>=1490) retreat();
    const tileX=(phase==='approach'||(failed && phase==='returning' && data.demo==='miss'))?target-256:null;
    if (phase==='home') data.demo='';
    if (phase==='miss'||phase==='store') data.demo=phase;
    return {x,drop,tileX};
  }
  return {layout,frame};
}
