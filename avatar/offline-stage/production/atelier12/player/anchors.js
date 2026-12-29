  // Head and foot coordinates use the same registration point as the painted
  // frame. The native layout handles the horizontal translation separately.
  function publish(p,v) {
    const {w,h,top,s}=v,full=p.art==='full';
    unitsPerScreen=h/s;
    const at=(x,y)=>Object.freeze({x:clamp((v.cx+x*s)/w),y:clamp((top+y*s)/h)});
    const [x,y]=p.cell.eyes;
    const left=p.cell.feet?.slice(0,2)||[-157,4314],right=p.cell.feet?.slice(2)||[165,4304];
    anchors=Object.freeze({
      version:1,art:p.art,width:w,height:h,facing:data.facing,direction:+data.direction,
      eyes:at(x*p.factor,4310+y*p.factor),
      feet:full?at(0,4314):null,
      leftFoot:full?at(...left):null,rightFoot:full?at(...right):null,
    });
  }
  return {focus,publish,tap,hover,leave};
}
