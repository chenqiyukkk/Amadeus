const clamp = (v, lo=0, hi=1) => Math.max(lo,Math.min(v,hi));
const ease = x => {const u=clamp(x); return u*u*(3-2*u);};
const mix = (a,b,t) => a+(b-a)*t;
const { PI, sin, cos } = Math;
const stance = {R:[-.067,-.013,-.061,.7266335], L:[.063,.007,.057,.7262567]};
const at = (side,x) => ({x:x+stance[side][0],y:.074,z:stance[side][1],yaw:0,pitch:0});
function rest(x) {
  return {x, y:0, z:0, yaw:0, stride:0, weight:0, R:at('R',x), L:at('L',x), support:'both'};
}

// Fixed floor contacts in metres. Place one shoe at a time. The pelvis
// travels between successive support midpoints, never by translating a cycle.
export function route(start, end) {
  const dir = Math.sign(end-start), d = Math.abs(end-start);
  const lead = dir>0?'L':'R', other = dir>0?'R':'L';
  const count = d<.20 ? 2 : Math.max(3,Math.ceil(d/.32)+1);
  const heading = dir * 1.48 * ease(d/.46);
  const period = .425 + .078*ease(d/.65);
  const frames = [rest(start)];
  for(let i=0;i<count;i++){
    const side = i%2 ? other : lead;
    const sign = side==='R'?-1:1;
    const pose = {...frames[i]};
    const turn = heading * (i===0?.78:1);
    pose[side] = i>=count-2 ? at(side,end) : {
      x:start+dir*(.135 + Math.max(0,d-.41)*i/Math.max(1,count-3)),
      y:.074,z:-sign*.059*sin(turn), yaw:turn, pitch:0,
    };
    pose.x=i===count-1?end:(pose.L.x+pose.R.x)*.5+.002;
    frames.push(pose);
  }
  // One landing prior to the two final stance steps. Avoid a large last stride.
  if(count===3) {
    frames[1][lead].x=start+dir*Math.min(d*.46,.21);
    frames[1].x=(frames[1].L.x+frames[1].R.x)*.5+.002;
  }
  function sample(seconds) {
    if(seconds<=0)return frames[0];
    if(seconds>=period*count)return rest(end);
    const phase=seconds/period, i=Math.floor(phase), u=phase-i;
    const side = i%2 ? other : lead, planted=side===lead?other:lead;
    const a=frames[i], b=frames[i+1], from=a[side], to=b[side];
    const v=clamp((u-.085)/.825), swing=ease(v);
    const height=sin(PI*v);
    const amount = ease(phase/.915)*ease((count-phase)/.915);
    const weight = ease(phase/1.51)*ease((count-phase)/1.51);
    const yaw=heading*weight;
    const arc=(side==='R'?-1:1)*.021*height*height;
    const shoe={
      x:mix(from.x,to.x,swing)+arc*cos(yaw),
      y:.074+.066*height*height,
      z:mix(from.z,to.z,swing)-arc*sin(yaw),
      pitch:.192*sin(2*PI*v)*height, yaw:mix(from.yaw,to.yaw,swing),
    };
    const stanceSide = (planted==='R'?-1:1)*.018*sin(PI*u)**2;
    const t = i===0 ? u*u*(2-u) : i===count-1 ? u+u*u-u*u*u : u;
    const body={
      x:mix(a.x,b.x,t)+stanceSide*cos(yaw), z:-stanceSide*sin(yaw),
      yaw, weight:amount, [side]:shoe, [planted]:a[planted],
      support:v<=0||v>=1?'both':planted,
    };
    // Convert locked world targets into the turning root's local frame.
    let lower=amount*(.012+.022*cos(PI*u)**2);
    for (const leg of ['R','L']) {
      const f=body[leg], dx=f.x-body.x, dz=f.z-body.z;
      const x=cos(yaw)*dx-sin(yaw)*dz, z=sin(yaw)*dx+cos(yaw)*dz;
      const [, , hip, length]=stance[leg];
      const horizontal=(x-hip)**2+(z-.013)**2;
      const needed=.8-f.y-Math.sqrt(Math.max(.001,length**2-horizontal));
      lower=Math.max(lower,needed+.002*amount);
      body[leg]={x,y:f.y,z,yaw:f.yaw-yaw,pitch:f.pitch};
    }
    body.y=-lower;
    body.R.y+=lower;
    body.L.y+=lower;
    body.stride=clamp((body.R.z-body.L.z+.020)/.32,-1,1)*amount;
    return body;
  }
  return {sample,duration:period*count};
}

// No operating-system action is triggered here. Only the host controls files.
// A change of destination waits for the current step sequence to put both
// shoes down, so an interruption never teleports a planted ankle.
export function walker(free, showFull) {
  const data=document.body.dataset;
  let mode=free?'free':'center', target=.5, x=0, trip=null, tripTime=0;
  let wait=free?1.45:0, side=1, previousPickup='clear';
  let width=0, unit=1, arrived=false, finishWork=false;
  const here=()=>.5+x*unit/Math.max(1,width);
  function request(next, fraction) {
    mode=next;
    target=next==='target'?fraction:.5;
    if(next!=='center')showFull();
    arrived=false;
    wait=0;
    finishWork=false;
  }
  window.addEventListener('amadeus:walk',({detail:d})=>{
    if(!d||!['center','target','free'].includes(d.mode))return;
    if(d.mode==='target' && (!Number.isFinite(d.x)||d.x<0||d.x>1))return;
    request(d.mode,d.x);
  });
  function advance(dt, view, p) {
    width=view.w;
    unit=view.scale;
    const boundary=Math.max(0,width/(2*unit)-.51);
    const phase=data.pickup;
    if(phase!==previousPickup) {
      if(['store','restore','return','clear'].includes(phase))finishWork=true;
      previousPickup=phase;
    }
    if(finishWork && p.settled && mode==='target' && !trip)request('center');
    const active = data.state!=='idle'||data.action!=='none'||phase!=='clear';
    if(!trip) {
      wait-=dt;
      if(mode==='free'&&!active&&wait<=0){
        target=.5+side*.245;
        side*=-1;
        wait=1.7;
      }
      const goal=mode==='free'&&active?0:clamp((target-.5)*width/unit,-boundary,boundary);
      if(Math.abs(goal-x)>.001){
        const path=route(x,goal);
        trip={...path,goal};
        tripTime=0;
        arrived=false;
      } else if(mode==='target')arrived=true;
    }
    let w=null;
    if(trip) {
      tripTime+=Math.min(dt,.085);
      if(tripTime>=trip.duration) {
        x=trip.goal;
        trip=null;
        if(mode==='target')arrived=true;
        if(mode==='free')wait=1.7+1.35*Math.random();
      } else {
        w=trip.sample(tripTime);
        x=w.x;
      }
    }
    data.walkMode=mode;
    data.walk=trip?(trip.goal===0?'returning':'walking'):arrived?'at-target':'idle';
    data.centerX=here().toFixed(5);
    data.support=w?.support||'both';
    return {x, w};
  }
  return advance;
}
