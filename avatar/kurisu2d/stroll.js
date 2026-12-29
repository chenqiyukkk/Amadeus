// Full-length desk walk. The host owns the clock and applies x (design
// units, 4301 from crown to floor) exactly once to the actor's screen origin.
// A planted sole is a fixed point in world space, including short last trips.
const strollLead=.57,strollSettle=.61;
function strollPlan(distance) {
  const length=Math.abs(distance)/profileScale;
  // Avoid a long step just below a rounding boundary. Both the front toe
  // and the back of the swinging sleeve have to fit a 1920-unit canvas.
  const count=Math.max(1,Math.ceil(length/360));
  const stride=length/count;
  const pace=.36+.15*Math.min(1,stride/335);
  return {count,stride,pace,duration:length?strollLead+(count+1)*pace+strollSettle:0};
}
function strollDuration(distance) {return strollPlan(distance).duration}
// Accelerate and brake during the outer sixths. A constant angular velocity
// through the middle prevents both knees and the front foot sweeping across
// the silhouette in the same single frame. Zero angular velocity at rest.
function strollAngle(t){
  if(t<=0)return 0;
  if(t>=1)return 1;
  if(t>.5)return 1-strollAngle(1-t);
  const ramp=.17;
  return (t<ramp?t*t/(2*ramp):t-ramp*.5)/(1-ramp);
}
function strollPose(from,to,elapsed) {
  const {count,stride,pace,duration}=strollPlan(to-from);
  const sec=Math.min(duration,Math.max(0,elapsed));
  const end=duration-strollSettle;
  const phase=Math.max(0,Math.min(count+1,(sec-strollLead)/pace));
  const p=walkPose(from,to,turnSeconds+phase*stepSeconds,count);
  const returning=sec>=end;
  const angle=strollAngle(returning?(duration-sec)/strollSettle:sec/strollLead);
  const energy=Math.min(1,stride/300);
  p.weight*=energy;
  p.bob*=energy;
  p.stride=stride;
  p.turn=angle;
  p.returning=returning;
  p.duration=duration;
  p.done=sec>=duration;
  p.facing=angle<.24?'front':angle<.78?'quarter':'profile';
  if(sec<=strollLead || returning) {
    p.x=returning?to:from;
    p.nearX=p.farX=p.nearUp=p.farUp=p.weight=p.bob=0;
  }
  return p;
}

function makeStroll(art) {
  let rig;
  return function stroll(g,p,w,draw) {
    if(!w?.turn)return draw(g,p,'full');
    // Only a real turn constructs the rig. Parked/idle frames do not need
    // another copy of the portrait, or any of the travel state.
    rig??=makeTurnBody(art);
    rig(g,p,w,draw);
  };
}
