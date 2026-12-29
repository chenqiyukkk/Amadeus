// Hands on the waist. The shoulder line, coat, pelvis and legs keep the
// original standing drawing. Only the hands, arms and expression are keyed.
(() => {
  'use strict';
  const mix=(a,b,t)=>a+(b-a)*t;
  const ease=(t,a=0,b=1)=>{const v=Math.max(0,Math.min(1,(t-a)/(b-a)));return v*v*(3-2*v)};
  const stroke='#322125';
  const path=d=>typeof d==='string'?new Path2D(d):d;
  function shape(g,d,fill,width=0,colour=stroke){
    const s=path(d);
    if(fill){g.fillStyle=fill;g.fill(s)}
    if(width){g.strokeStyle=colour;g.lineWidth=width;g.stroke(s)}
  }
  function shade(g,x,y,u,v,...colours){
    const colour=g.createLinearGradient(x,y,u,v);
    colours.forEach((c,i)=>colour.addColorStop(i/(colours.length-1),c));return colour;
  }
  // Interpolate joint positions to avoid an angle wrap. Both forearms
  // move in front of the body. The far elbow opens less, a fraction later.
  function joints(which,amount,down,p){
    const support=which==='left',classic=p.outfit==='classic';
    const u=amount,arc=Math.sin(Math.PI*u),open=u+.166*arc;
    const press=(p.hipPose?.pressure||0)*u;
    const ex=mix(174,support?-179:-132,open)-10*press;
    const ey=mix(1464,support?1441:1468,open)+arc*23-9*press;
    const close=u-(down?.045:.08)*arc;
    const wx=mix(95,(classic?211:221)+(support?0:14),close)-(down?34:63)*arc+7*press;
    const wy=mix(2045,support?1460:1487,close)-44*arc+8*press;
    const angle=Math.atan2(wx-ex,ey-wy),len=Math.hypot(wx-ex,ey-wy);
    const palmAngle=support?-.075:.007;
    const turn=angle<0?angle+Math.PI*2:angle;
    const twist=mix(-.22,2.36+palmAngle-turn,ease(u,.14,.91));
    return {ex,ey,wx,wy,angle,len,twist,depth:1-.09*arc,progress:ease(u,.1,.88),support,classic};
  }
  const windowed=(a,l,m,n,r)=>ease(a,l,m)*ease(a,r,n);
  function hands(a){
    return [windowed(a,.12,.856,2.63,3.50),windowed(a,.322,1.053,2.45,3.27)];
  }
  function track(){
    let last=null,fade=0;
    let standing={breath:0,sway:0,shoulder:0,hair:0};
    return (p,active,time,dt,small,opening)=>{
      if(active){
        const prepare=windowed(time,.01,.14,.153,.391);
        const lift=windowed(time,.27,.815,.847,1.217);
        const reply=windowed(time,.831,1.335,2.64,3.198);
        const blink=windowed(time,.837,.931,.958,1.107);
        const glance=windowed(time,.03,.234,.468,.857);
        last={show:windowed(time,.01,.59,2.67,3.56),
          framing:windowed(time,.01,.919,2.64,3.56),
          pressure:windowed(time,.724,1.043,1.061,1.326),
          eyes:{
            proud:.84-.45*reply,smile:.622*(1-reply),no:.422*reply,doubt:.19+.455*reply,
            shy:Math.max(.117+.302*reply,p.shy*.86),yaw:0,lockYaw:0,
            roll:0,dx:0,dy:(9*prepare-10-6*lift+8.5*reply+2*opening)*small,
            gazeX:small*(.68*glance-.118*reply),gazeY:(.36-.21*reply)*small,
            blink:Math.max(.87*blink*small,p.blink*(1-.83*reply))
          }};
        fade=1;
      }else{
        fade=Math.max(0,fade-dt/.478);
        if(!last||!fade){
          last=null;
          // Retain the last idle drawing, including its breathing phase.
          // The coat, belt and both legs must remain pixel-aligned while
          // either hand is away from its resting position.
          if(Math.abs(p.sway)<.006&&Math.abs(p.shoulder)<.003)
            standing={breath:p.breath,sway:p.sway,shoulder:p.shoulder,hair:p.hair};
          return null;
        }
      }
      const {show,eyes,framing,pressure}=last,z=ease(fade);
      for(const key in eyes)p[key]=mix(p[key],eyes[key],show*z);
      p.hipPose={pressure:pressure*z};
      Object.assign(p,standing);
      return {scale:1-.135*framing*z};
    };
  }
  // Back of the hand following the side seam. The thumb lies on the
  // occluded back of the waist. The four visible fingers share one soft
  // arc across the knuckles and settle progressively against the fabric.
  // Leave the cuff edge open so only the silhouette is inked at the wrist.
  const palm='M-25 29Q-4 32 13 58Q25 82 43 99Q51 108 60 126Q69 144 80 148Q91 150 87 136L72 103L99 144Q107 154 115 150Q120 146 115 136L104 110L92 95L122 135Q134 150 142 142Q145 139 140 128L126 102L111 83Q130 102 141 117Q151 130 158 124Q163 121 158 111L141 83Q115 49 98 33Q76 13 55 8Q35 3 26 -9Q23 -15 32 -25Q37 -35 37 -44Q34 -51 23 -44Q13 -33 -15 -21';
  function fingers(g,rig,width,amount){
    const k=ease(amount,.61,.97);
    g.save();g.translate(0,-5);g.rotate(rig.twist-2.36);g.scale((rig.support?1.135:1.073)*width,1.139);
    if(k){
      g.save();g.globalAlpha*=k;
      shape(g,'M71 52Q141 46 195 68Q137 54 92 71ZM94 105Q162 128 188 154L153 134L110 131Z',
        rig.classic?'#47333d32':'#5154623e');
      shape(g,'M148 71Q177 65 216 79L164 71Z',rig.classic?'#65515555':'#5c606827');
      g.translate(2,4);g.globalAlpha*=.2;
      shape(g,palm,'#412423');g.translate(2,3);g.globalAlpha*=.28;shape(g,palm,'#412423');g.restore();
    }
    // The thumb wraps round the side seam and disappears behind it. Only
    // the short saddle and compressing fold at its root remain visible.
    g.save();g.clip(path(palm));
    shape(g,palm,shade(g,73,1,21,82,'#f7e6da','#f0d9cb','#daaf9d'));
    shape(g,'M-14 -21Q20 -28 22 -45L46 -51Q34 -29 26 -16L25 -5Q21 -17 17 -22Q4 -21 0 -9Z','#dfb9a7');
    shape(g,'M37 -44Q35 -24 26 -16L22 -12Q27 -20 29 -38Z','#b98070');
    shape(g,'M26 -10Q18 -12 14 -22',null,1.25,'#a67667');
    shape(g,'M-10 -2Q21 22 24 48Q47 72 69 86L92 139L76 115L61 105L68 139L2 95L-32 33Z','#cfa28f');
    shape(g,'M33 27Q64 19 103 49L90 40Q75 28 53 28Z','#fff0e4');
    shape(g,'M43 88Q63 96 80 122L65 103L52 98ZM73 78Q85 89 97 111L80 97ZM91 63Q106 67 120 92L105 76Z','#c99d8a');
    g.restore();
    shape(g,palm,null,2.05,'#482c2b');
    shape(g,'M43 98Q54 111 59 121M72 103Q63 86 47 80M92 95Q79 78 65 71M111 83Q100 68 84 60',null,1.45,'#875547');
    for(const [x,y,r] of [[152,118,-.6],[134,136,-.56],[109,144,-.46],[80,142,-.51]]){
      g.save();g.translate(x,y);g.rotate(r);
      shape(g,'M-3 -10Q1 -13 4 -10L4 -1Q0 5 -3 0Z','#e1b29f',.85,'#ae7565');
      shape(g,'M-2 -8L1 -9L1 -5Z','#fce7da');g.restore();
    }
    g.restore();
  }
  function sleeve(g,len,classic){
    const line=classic?'#3f2b26':'#211b21';
    const upper=classic?'#b79b76':'#f0f0f1',mid=classic?'#a28563':'#e2e4e7';
    const dark=classic?'#73593e':'#a6aab1';
    const s=new Path2D();
    s.moveTo(-68,8);s.quadraticCurveTo(-70,56,-66,99);
    s.bezierCurveTo(-70,len*.47,-89,len*.75,-81,len-18);
    s.quadraticCurveTo(-82,len+61,-33,len+78);
    s.bezierCurveTo(6,len+98,69,len+77,84,len+35);
    s.bezierCurveTo(95,len+8,84,len-29,89,len-70);
    s.quadraticCurveTo(90,len*.58,69,96);s.lineTo(69,3);s.closePath();
    shape(g,s,shade(g,-76,0,89,0,upper,mid,mid),1.9,line);
    g.save();g.clip(s);
    g.translate(0,len);
    shape(g,'M45 98L72 74L-11 46Q52 42 64 7L36 -14L65 -12Q50 -79 58 -124L26 -158L54 -151L76 -202L130 -700V138Z',dark);
    shape(g,'M-92 28Q-46 -46 -78 -89Q-57 -68 -51 -39L-55 -23L-68 58Z',dark);
    shape(g,'M-55 -24L-15 18Q-29 11 -54 3ZM-40 48Q3 86 42 62Q1 94 -40 48Z',dark);
    g.restore();
    shape(g,'M-68 5Q-64 -30 -15 -30Q53 -31 69 4Q27 47 -68 5Z',classic?'#615041':'#878389',2,line);
  }
  window.hipRig=Object.freeze({joints,fingers,sleeve,track,hands});
})();
