// The source profile measures 1740 pixels from crown to floor. The upper
// portrait uses a different design scale. All screen displacement is in the latter.
const profileScale=4301/1740;
const turnSeconds=.265;
const stepSeconds=.5;
const strideLength=360*profileScale;
function tripCount(distance){return Math.max(1,Math.round(Math.abs(distance)/strideLength))}
function tripDuration(distance){return (tripCount(distance)+1)*stepSeconds+turnSeconds*2}

// Walking to the left is canonical. The stage mirrors the entire joint pose
// for rightward travel. Stance targets are fixed in ground coordinates. The
// pelvis accelerates over the launching step, then travels at constant speed,
// then decelerates while the trailing shoe comes up beside the planted foot.
function walkPose(from,to,elapsed,count=tripCount(to-from)) {
  const distance=Math.abs(to-from),direction=to<from?-1:1;
  const duration=(count+1)*stepSeconds+turnSeconds*2;
  const turn=step(elapsed,0,turnSeconds)*step(elapsed,duration,duration-turnSeconds);
  const phase=Math.min(count+1,Math.max(0,(elapsed-turnSeconds)/stepSeconds));
  const i=Math.min(count,Math.floor(phase)),u=phase-i;
  const length=distance/count/profileScale;
  const hip=length*(i===0?u*u*.5:i===count?count-(1-u)**2*.5:i-.5+u);
  const swing=step(u,.045,.948);
  const arc=sin(PI*swing);
  const weight=step(phase,0,.72)*step(phase,count+1,count+.29);
  const back=Math.max(0,i-1)*length;
  const forward=Math.min(count,i+1)*length;
  const moving=hip-(back+(forward-back)*swing);
  const support=hip-length*i;
  const up=arc*Math.min(1,length/255)*(i===0||i===count?58:81)*(1.13-.26*swing);
  const near=i%2===0;
  const walk={phase:phase*.5%1,weight,turn,direction,
    nearX:near?moving:support, farX:near?support:moving,
    nearUp:near?up:0,farUp:near?0:up,
    bob:weight*(10*cos(2*PI*(u-.08))-4),
    step:i, progress:u, planted:near?'far':'near',
    x:from+direction*profileScale*hip,
    facing:turn<.10?'front':turn<.84?'quarter':'profile'
  };
  if(phase===count+1)walk.x=to;
  return walk;
}

