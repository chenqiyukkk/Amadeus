// One articulated body from the front-facing rest pose through a full
// sagittal stride. Portrait coordinates, leftward in this local space.
// Horizontal cross-sections give the chest, pelvis, sleeves and shoes their
// own depth. Nothing here depends on the diagnostic w.facing labels.
const makeTurnBody=(() => {
  'use strict';
  const pi=Math.PI,s=Math.sin,c=Math.cos,blend=(a,b,t)=>a+(b-a)*t;
  const line='#292025',gray='#a6aab0',cloth='#e9eaeb',edge='#1e171b';
  function shape(g,d,fill,ink=line,width=2.8){
    const path=typeof d==='string'?new Path2D(d):d;
    if(fill){g.fillStyle=fill;g.fill(path)}
    if(ink){g.strokeStyle=ink;g.lineWidth=width;g.stroke(path)}
    return path;
  }
  function paint(g,d,color){shape(g,d,color,null)}
  function ramp(g,x,y,a,b,...colors){
    const grad=g.createLinearGradient(x,y,a,b);
    colors.forEach((color,i)=>grad.addColorStop(i/(colors.length-1),color));
    return grad;
  }
  function ellipse(g,x,y,rx,ry,fill,outline=line,width=2.5){
    if(rx<=0)return;
    const p=new Path2D();p.ellipse(x,y,rx,ry,0,0,pi*2);
    shape(g,p,fill,outline,width);
  }
  // Keep the face ahead of the sternum and turn the pelvis last. The head
  // takes the lead in the opposite direction when looking back at the user.
  function skeleton(w,p){
    const u=w.turn,arc=s(pi*u),lead=w.returning?-arc:arc;
    const faceTurn=u+.128*lead,shoulderTurn=u+.037*lead,hipTurn=u-.059*lead;
    const twist=pi*.5*shoulderTurn,hips=pi*.5*hipTurn;
    const swing=(w.nearX-w.farX)/395*w.weight;
    const beat=4*pi*w.phase;
    const recover=step(u,.35,0);
    // Load the trailing foot, transfer the weight to the other sole, then
    // release the heel. The two knees absorb the vertical change.
    const shift=-25*s(2*pi*u)*arc;
    const rise=profileScale*w.bob+5*arc*arc;
    const lean=(.018+.005*s(beat-.72))*w.weight+.007*arc+(p.sway||0)*recover;
    const lateral=blend(516,509,u);
    return {...w,faceTurn,shoulderTurn,hipTurn,twist,hips,arc,shift,rise,lean,
      swing,beat,lateral,classic:p.outfit==='classic',shoulderS:s(twist),shoulderC:c(twist),
      hipS:s(hips),hipC:c(hips),recover};
  }

  // Shoe outlines follow the projected toe, heel and ankle separately.
  // A turned boot reveals the heel behind the lifted instep. Its cuff stays
  // wrapped around the shin, and the front zipper moves around the instep.
  function boot(g,t,far){
    const a=s(t*pi*.5),b=c(t*pi*.5),f=a*a;
    const toe=-(95*b+329*a),heel=Math.hypot(94*b,111*a);
    const base=blend(50,-130,a),arch=blend(3,109,f);
    const side=far?'#302527':'#34292a';
    const upper='M-69 -445Q-59 -454 69 -446L'+(69+29*a)+' -249C'+(67+44*a)+' -152 '+(heel+5)+' -114 '+heel+' -57'+
      'L'+(heel-2-16*f)+' -18Q'+(heel-6)+' -2 '+(heel-36-56*f)+' -2L'+(heel-36-56*f)+' '+(-arch)+
      'Q'+(base+18)+' '+(-arch+5)+' '+base+' -3L'+(base-6)+' 0H'+(toe+47)+'Q'+(toe-3)+' -5 '+toe+' -27'+
      'Q'+(toe-4)+' -79 '+(toe+8+26*a)+' -103C'+(-73-143*a)+' '+(-148-11*a)+' '+(-69-55*a)+' -159 '+(-69-14*a)+' -243Z';
    const shell=shape(g,upper,ramp(g,toe,-60,heel,-240,side,'#271e20',side,'#1b1518'),edge,4);
    g.save();g.clip(shell);
    paint(g,'M'+(toe-8)+' -36Q'+(base-50)+' -15 '+base+' -35Q'+(base+57)+' '+(-arch-26)+' '+heel+' '+(-arch-23)+'V19H'+(toe-8)+'Z','#191518');
    paint(g,'M'+(toe+26)+' -62Q'+(toe+85)+' -145 '+(67-188*a)+' -106L'+(74-213*a)+' -95Q'+(toe+95)+' -119 '+(toe+26)+' -62Z','#84655c53');
    shape(g,'M'+(toe+4)+' -26Q'+(toe+67)+' -16 '+(base+14)+' -26',null,'#493937',3.2);
    paint(g,'M-61 -217Q-7 -236 80 -267L73 -229Q-32 -194 -61 -217Z','#17131780');
    const zx=-77*a;
    g.save();g.translate(zx,-416);g.transform(Math.max(.56,b),0,-.035*a,1,0,0);
    shape(g,'M-9 0H9V248H-9Z','#221c1e','#140f13',2);
    const teeth=new Path2D();
    for(let y=0;y<247;y+=7){teeth.moveTo(-6,y);teeth.lineTo(6,y-1)}
    shape(g,teeth,null,'#ada6a0',3);
    shape(g,'M-9 0H9L11 38H-10Z','#827975',edge);
    g.restore();g.restore();
    const lip=blend(-11,-98,a);
    const left=blend(-124,-110,f),right=blend(124,136,f);
    shape(g,'M-53 -519Q-80 -516 -85 -485L'+left+' -310Q'+left+' -286 '+(left+20)+' -264L'+(left+56)+' -338L'+lip+' -430Q-39 -469 -53 -519Z','#241e1f');
    shape(g,'M'+(lip+22)+' -432Q'+(lip+35)+' -478 '+(53+52*a)+' -518Q'+(82+29*a)+' -518 '+(85+37*a)+' -485L'+right+' -312Q'+right+' -291 '+(right-21)+' -264L'+(72-128*a)+' -336Z',
      ramp(g,lip,-455,right,-317,'#2b2323','#413434','#281f21'),edge,4);
    shape(g,'M'+(lip+24)+' -429L'+(lip+29)+' -399',null,'#968679',2.5);
    shape(g,'M-58 -516Q-25 -449 '+(lip+26)+' -433Q0 -481 '+(57+35*a)+' -512',null,edge,3);
  }
  function slipper(g,t,far,offset){
    const a=s(t*pi*.5),b=c(t*pi*.5),q=offset*b;
    const x=q-92*b-319*a,h=q+Math.hypot(89*b,126*a);
    const toe=blend(-263,-146,a*a),rim=blend(q*.36,-104,a);
    const green=far?'#3e4e2a':'#415328';
    const top=blend(-302,-61,a*a),heel=Math.max(70,h-27),base=-86+53*a;
    shape(g,'M'+x+' '+base+'Q'+(x-5)+' '+(top+29)+' -52 '+top+'L52 '+top+
      'Q'+heel+' '+(top+7)+' '+h+' '+(-81+46*a)+'Q'+(h+1)+' 0 '+(h-74)+' 0H'+(x+79)+'Q'+x+' -4 '+x+' '+base+'Z',green,edge,4.2);
    const right=rim+90-31*a;
    // The heel remains visible through the open upper of the slipper.
    paint(g,'M-48 '+(top-2)+'H46Q'+(47+31*a)+' '+(top+19)+' '+(54+28*a)+' '+(-224+174*a)+
      'Q'+(31+22*a)+' '+(-165+146*a)+' -60 '+(-167+138*a)+'Z','#292327');
    shape(g,'M'+x+' '+base+'C'+(x+3)+' '+(toe+47)+' '+(rim-83)+' '+(toe-6)+' '+rim+' '+toe+
      'Q'+(rim+82-36*a)+' '+toe+' '+right+' '+(-81+31*a)+'Q'+(right+8)+' -12 '+(right-67)+' -12H'+(x+83)+'Q'+x+' -14 '+x+' '+base+'Z',green,'#171813',4);
    shape(g,'M'+(x+10)+' '+(-37+15*a)+'Q'+(x+19)+' -6 '+(x+96)+' -13',null,'#151810',3);
  }
  // Calf sections measured on the left and right legs of the standing
  // portrait: row, left contour pair, right contour pair, sagittal radius.
  // The lower half of a stocking is not a cone. Its ankle and knee move
  // independently, and the calf bulges toward the back of the leg.
  const tights=[
    [1840,196,486,537,822,167],[2210,211,472,554,811,152],
    [2460,243,453,569,777,134],[2660,268,437,578,749,109],
    [2788,278,434,578,742,92],[2860,273,431,581,752,88],
    [2990,245,414,596,776,98],[3160,228,413,598,791,109],
    [3285,232,412,600,782,106],[3510,263,401,611,753,82],
    [3740,292,398,621,725,63],[3860,294,405,619,729,59],
    [3950,297,408,616,732,58]
  ];
  const shins=[
    [1900,193,440,592,839,134],[2800,211,379,597,768,91],
    [3240,221,373,601,759,82],[3400,225,369,608,754,78],
    [3520,236,359,615,742,68],[3736,267,355,635,714,53],
    [3860,286,360,640,706,46],[3920,278,379,633,718,50],
    [3980,286,375,636,712,46],[4120,282,379,631,720,48],
    [4260,280,380,629,722,50]
  ];
  function leg(g,r,near){
    const u=r.turn,sign=near?1:-1,reflect=r.direction>0;
    const right=near!==reflect,mirror=reflect?-1:1;
    const local=x=>reflect?1032-x:x;
    const toe=near?step(u,.09,.95):step(u,.01,.86);
    const lifted=near?step(u,.29,.97):step(u,0,.29);
    const pickup=(near?68:29)*s(pi*lifted)**2;
    const forward=profileScale*(near?r.nearX:r.farX);
    const up=profileScale*(near?r.nearUp:r.farUp)+pickup;
    const pitch=-Math.max(-1,Math.min(1,forward/465))*(forward>0?.30:.16)*step(up,0,92)+
      (near?.00094:-.00076)*pickup;
    const frontX=local(r.classic?(right?674:352):(right?674:331));
    // The front and trailing ankles follow separate arcs. Keep them apart
    // while their toes pivot. The profile overlaps only once the knees do.
    const pivot=blend(u,near?step(u,.15,.99):step(u,0,.91),.22);
    const foot=blend(frontX,509,pivot)+(near?32:-67)*r.arc*r.arc+forward;
    const planted=4316-(right?11:0)*step(u,.065,0);
    const toeLength=r.classic?329:319,heelLength=r.classic?111:126;
    const sole=planted-up-Math.max(-toeLength*s(pitch),heelLength*s(pitch));
    const anchor=r.classic?3872:4144,offset=4316-anchor;
    const ax=foot+offset*s(pitch),ay=sole-offset*c(pitch);
    const profile=r.classic?tights:shins;
    const hy=profile[0][0],leftIndex=right?3:1;
    const frontHip=local((profile[0][leftIndex]+profile[0][leftIndex+1])*.5);
    const hx=r.lateral+(frontHip-516)*r.hipC-27*r.hipS+r.shift;
    const dx=ax-hx,dy=ay-hy;
    const flex=r.hipS*(9+Math.sqrt(Math.max(0,up-r.rise-pickup)*324)+pickup*1.13);
    const body=[],outer=[];
    for(const row of profile){
      const y=row[0],q=(y-hy)/(anchor-hy),a=row[leftIndex],b=row[leftIndex+1];
      const residual=local((a+b)*.5)-blend(frontHip,frontX,q);
      const knee=Math.max(0,1-Math.abs(q-.47)/.53);
      const bow=16*step(q,.45,.62)*step(q,1,.65)*r.hipS;
      const x=hx+q*dx+residual*r.hipC-flex*knee+bow;
      const v=y+r.rise*(1-q)+(ay-anchor+(right?11:0)*step(u,.065,0))*q+flex*dx/dy*knee;
      const radius=Math.hypot((b-a)*.5*r.hipC,row[5]*r.hipS);
      body.push([x-radius,v]);outer.unshift([x+radius,v]);
    }
    const points=new Path2D();
    function curve(points,pts){
      points.lineTo(...pts[0]);
      for(let i=1;i<pts.length;i++){
        const a=pts[i-1],b=pts[i],before=pts[i-2]||a,after=pts[i+1]||b;
        const h=(b[1]-a[1])/3;
        points.bezierCurveTo(a[0]+(b[0]-before[0])*h/(b[1]-before[1]),a[1]+h,
          b[0]-(after[0]-a[0])*h/(after[1]-a[1]),b[1]-h,...b);
      }
    }
    curve(points,body);curve(points,outer);points.closePath();
    const tones=r.classic?['#211a1b','#423738','#3e3435','#31292a']:['#181516','#302829','#2b2526','#312829'];
    shape(g,points,ramp(g,hx,hy,ax,ay,...tones),edge,3.6);
    g.save();g.clip(points);
    if(!r.classic){
      const left=right?3460:3310,last=right?3310:3460;
      const a=local(right?589:205),b=local(right?775:394);
      paint(g,'M-100 3000H1130V'+(reflect?left:last)+'L'+b+' '+last+'L'+a+' '+left+'H-100Z','#171417');
    }
    if(!near){g.globalAlpha=.42*r.hipS;g.fillStyle='#120f16';g.fillRect(-600,1530,2200,2760)}
    g.restore();
    g.save();g.translate(foot,sole);g.rotate(pitch);
    if(r.classic)boot(g,toe,!near);else slipper(g,toe,!near,mirror*(right?-7:29));
    g.restore();
  }

  // A point printed on the front of an elliptical cross section. At the
  // tangent, pin the hidden portion to the edge rather than letting it fold
  // back over the visible half. The lapels, seams and buttons have separate
  // depths so they turn in perspective without flattening the ribs.
  function surface(x,radius,depth,a){
    const u=radius*c(a),v=depth*s(a),extent=Math.hypot(u,v);
    const tangent=Math.atan2(v,u)-pi*.5;
    return {
      l:x-extent,r:x+extent,
      at(offset){
        const phi=Math.max(tangent,Math.asin(Math.max(-1,Math.min(1,offset/radius))));
        return x+u*s(phi)-v*c(phi);
      }
    };
  }
  function torso(g,r){
    const C=r.lateral,S=r.shoulderS,Y=r.twist;
    const neck=surface(C-21*S,70,78,Y),collar=surface(C-21*S,114,105,Y);
    const upper=surface(C-38*S,345,109,Y);
    const chest=surface(C-60*S,277,204,Y);
    const waist=surface(C-33*S,r.classic?191:241,196,(Y+r.hips)*.5);
    const belt=surface(C-27*S,278,220,r.hips);
    const hip=surface(C-18*S,337,273,r.hips);
    const mirror=r.direction>0?-1:1;
    // Join the shoulder cap to the moving sleeve root on both sides. Its
    // tangent is behind the rib cage at some intermediate viewing angles.
    upper.r=Math.max(upper.r,C+342*r.shoulderC+40*S+13);
    upper.l=Math.min(upper.l,C-342*r.shoulderC-40*S-12);
    const left=neck.l,right=neck.r;
    shape(g,'M'+(left-16*S)+' 435L'+(right-29*S)+' 414L'+right+' 642L'+neck.at(-2)+' 720L'+left+' 657Z','#b7978c');
    paint(g,'M'+(left-16*S)+' 435L'+(right-29*S)+' 414L'+right+' 581L'+neck.at(-33)+' 645L'+left+' 614Z','#83655d');
    const upperPath='M'+left+' 640Q'+(left-14)+' 702 '+(upper.l+83)+' 773Q'+upper.l+' 806 '+upper.l+' 842'+
      'C'+(upper.l-12*S)+' 898 '+(chest.l+14*S)+' 962 '+chest.l+' 1038Q'+(chest.l-13*S)+' 1152 '+waist.l+' 1365'+
      'Q'+(waist.l+5)+' 1435 '+belt.l+' 1571';
    const upperRight='Q'+(waist.r-4)+' 1435 '+waist.r+' 1365Q'+chest.r+' 1152 '+chest.r+' 1009'+
      'Q'+(upper.r+8)+' 922 '+upper.r+' 846Q'+upper.r+' 803 '+(upper.r-83)+' 773Q'+
      (right+16)+' 702 '+right+' 640Q'+neck.at(34)+' 678 '+neck.at(0)+' 700Q'+neck.at(-37)+' 674 '+left+' 640Z';
    let lower;
    if(r.classic){
      lower='L'+belt.l+' 1609Q'+C+' 1651 '+belt.r+' 1609L'+belt.r+' 1571';
    }else{
      const rush=r.weight*(95+121*Math.abs(r.swing)+120*(r.nearUp+r.farUp)/80);
      const hem=surface(C-24*mirror*r.hipC+22*S+24*r.arc,418,354,r.hips-.097*r.arc);
      const hl=hem.l-rush,hr=hem.r+60*r.weight+42*r.arc;
      const pull=(r.nearUp+r.farUp)*.92;
      const start=3160-22*mirror*r.hipC-pull,stop=3160+22*mirror*r.hipC;
      const trim=mirror<0?17*r.hipC:0;
      lower='C'+hip.l+' 1840 '+(hip.l-24+trim)+' 2090 '+(hip.l-47+trim)+' 2290Q'+(hl-9+trim)+' 2765 '+hl+' '+start+
        'C'+(hl+97)+' '+(start+31)+' '+(C-176)+' 3246 '+(C-21)+' 3232Q'+(hr-88)+' 3239 '+hr+' '+stop+
        'C'+(hr-21+trim)+' 2870 '+(hip.r+42+trim)+' 2559 '+(hip.r-1+trim)+' 2150Q'+hip.r+' 1854 '+belt.r+' 1571';
      const coat=shape(g,upperPath+lower+upperRight,cloth);
      g.save();g.clip(coat);
      const seam=hip.at(23*mirror),join=hem.at(27*mirror);
      const pleat=(x,dir)=>{
        paint(g,'M'+(x+dir*37)+' 3247Q'+(x+dir*47)+' 2903 '+(x+dir*63)+' 2461Q'+(x+dir*62)+' 3089 '+(x+dir*87)+' 3265Z',gray);
      };
      pleat(hl,1);pleat(hr,-1);
      // Opening, buttons, pockets and the triangular folds either side of
      // the waist. The hem is allowed to trail the leading knee.
      if(r.hipC>.001){
        shape(g,'M'+chest.at(20*mirror)+' 1205Q'+belt.at(24*mirror)+' 1557 '+seam+' 1960Q'+seam+' 2563 '+join+' 3232',null,'#221d1f',3.75);
        for(const [sec,y] of [[chest,1213],[belt,1570],[hip,2017]]){
          const x=sec.at(-13*mirror);
          paint(g,'M'+(x+14*mirror*r.hipC)+' '+(y+9)+'L'+(x-36*mirror*r.hipC)+' '+(y+82)+'L'+(x-5*mirror*r.hipC)+' '+(y+8)+'Z',gray);
          ellipse(g,x,y,16.5*r.hipC,17.4,'#ecedee',line,3.7);
        }
      }
      for(const sign of [-1,1]){
        const x=belt.at(216*sign),w=belt.at(279*sign);
        if(Math.abs(x-w)>2)shape(g,'M'+x+' 1550L'+w+' 1600L'+w+' 1671L'+x+' 1623Z',cloth);
      }
      g.restore();
    }
    if(r.classic)shape(g,upperPath+lower+upperRight,ramp(g,chest.l,945,chest.r,945,'#dedde5','#f6f5f8','#dddae3'));
    const shirt=new Path2D(upperPath+lower+upperRight);
    g.save();g.clip(shirt);
    for(const side of [-1,1]){
      const a=chest.at(side*257),b=chest.at(side*147),d=waist.at(side*141);
      const e=side<0?waist.l:waist.r;
      if(r.classic){
        const inner=chest.at(28*side),fold=waist.at(58*side);
        paint(g,'M'+a+' 1062Q'+b+' 995 '+inner+' 1084L'+inner+' 1142Q'+fold+' 1255 '+b+' 1277Q'+d+' 1266 '+a+' 1162Z','#aaa8b6');
        paint(g,'M'+inner+' 1116L'+waist.at(80*side)+' 1307L'+waist.at(80*side)+' 1248L'+waist.at(126*side)+' 1283Z','#bbb8c4');
        paint(g,'M'+e+' 1298L'+waist.at(177*side)+' 1385L'+belt.at(207*side)+' 1480Z','#9996a4');
        paint(g,'M'+belt.at(151*side)+' 1514Q'+belt.at(86*side)+' 1541 '+belt.at(0)+' 1542L'+belt.at(0)+' 1599Z','#b3b1c0');
        paint(g,'M'+belt.at(275*side)+' 1554Q'+belt.at(200*side)+' 1584 '+belt.at(104*side)+' 1615L'+belt.at(218*side)+' 1626Z','#aaa8b7');
      }else{
        paint(g,'M'+a+' 1009L'+b+' 1239L'+chest.at(side*66)+' 1204Q'+d+' 1454 '+belt.at(side*237)+' 1543L'+belt.at(side*319)+' 1582L'+a+' 987Z',gray);
      }
    }
    const knot=collar.at(0)+43*S+(r.classic?0:5*mirror*r.shoulderC),lap=chest.at(0)+14*S;
    if(r.classic){
      const a=chest.at(70*mirror),b=chest.at(201*mirror);
      if(Math.abs(b-a)>5){
        shape(g,'M'+a+' 982L'+b+' 986L'+b+' 1101L'+blend(a,b,.54)+' 1141L'+a+' 1102Z','#e6e5ed','#777381',2);
        shape(g,'M'+a+' 1003L'+b+' 1006',null,'#494774',14);
      }
      const tail=belt.at(0)-13*r.weight+10*S;
      shape(g,'M'+(knot-21)+' 840Q'+(lap-42)+' 1030 '+(lap-39)+' 1185L'+(tail-50)+' 1532L'+tail+' 1614L'+(tail+50)+' 1531L'+(lap+39)+' 1185Q'+(lap+40)+' 1030 '+(knot+20)+' 840Z',
        ramp(g,knot,867,tail,1577,'#a32830','#7d1b2a','#551320'));
      paint(g,'M'+(lap-36)+' 1101L'+(tail-36)+' 1525L'+tail+' 1600L'+(tail-48)+' 1532Z','#b13339');
    }else{
      const m=25+14*r.shoulderC;
      shape(g,'M'+(knot-14)+' 777L'+(lap-m)+' 1034L'+lap+' 1131L'+(lap+m)+' 1026L'+(knot+16)+' 779Z',
        ramp(g,knot,784,lap,1110,'#741823','#96222b','#841f27'));
      paint(g,'M'+(knot-6)+' 780L'+knot+' 845L'+(knot+6)+' 780Z','#50151c');
      paint(g,'M'+(lap-m)+' 1034L'+lap+' 1106L'+(lap+m)+' 1026L'+lap+' 1131Z','#4c1015');
    }
    g.restore();
    if(r.classic){
      shape(g,'M'+left+' 635L'+knot+' 661L'+right+' 634L'+right+' 773L'+(knot+33)+' 849H'+(knot-30)+'L'+left+' 763Z',
        ramp(g,left,642,left,824,'#928f9f','#b3b3c0','#777487'));
      if(r.shoulderC>.05){
        shape(g,'M'+(knot-40*r.shoulderC)+' 669h'+(80*r.shoulderC)+'v59h'+(-80*r.shoulderC)+'Z','#454467');
        paint(g,'M'+(knot-29*r.shoulderC)+' 678h'+(58*r.shoulderC)+'v35h'+(-58*r.shoulderC)+'Z','#8e8ca3');
        ellipse(g,knot,697,14*r.shoulderC,14,'#d4c491');
      }
      const v=42*r.shoulderC;
      paint(g,'M'+(knot-v)+' 728L'+knot+' 804L'+(knot+v)+' 728L'+(knot+21)+' 850H'+(knot-21)+'Z','#941f2e');
      shape(g,'M'+(knot-33)+' 844Q'+knot+' 823 '+(knot+33)+' 843L'+(knot+20)+' 907L'+(knot-19)+' 907Z',
        ramp(g,knot-31,829,knot+30,862,'#741824','#be343c','#851523'));
    }else{
      const kw=35*r.shoulderC;
      shape(g,'M'+(knot-kw)+' 725Q'+knot+' 689 '+(knot+kw)+' 725L'+(knot+16)+' 798Q'+knot+' 786 '+(knot-16)+' 798Z',
        ramp(g,knot,706,knot,796,'#491017','#64131c','#882027'));
      paint(g,'M'+(knot-kw*.7)+' 758Q'+knot+' 783 '+(knot+kw*.7)+' 758L'+(knot+12)+' 789H'+(knot-12)+'Z','#96242c');
    }
    for(const side of [-1,1]){
      const base=side<0?left:right;
      const tip=collar.at(side*(r.classic?82:74)),root=collar.at(side*(r.classic?38:23));
      const exposed=step(Math.abs(tip-root),0,39);
      if(exposed<=.001)continue;
      if(!r.classic){
        const outer=upper.at(side*208),notch=upper.at(side*126);
        const fold=chest.at(side*206);
        // The wearer's right lapel overlaps the point of the tie. Align
        // its very end to the same placket as the asymmetric upper button.
        const long=side===-mirror;
        const overlap=chest.at(mirror*(long?19:9));
        const seamY=long?1203:1154;
        shape(g,'M'+base+' 666L'+outer+' 839L'+notch+' 856L'+fold+' 919Q'+chest.at(side*137)+' 1041 '+overlap+' '+seamY+
          'Q'+overlap+' '+(seamY-20)+' '+lap+' 1131Q'+chest.at(side*111)+' 871 '+base+' 666Z',cloth);
      }
      const inner=neck.at(side*(r.classic?22:12)),peak=r.classic?654:705;
      const tipY=blend(745,r.classic?833:804,exposed),rim=collar.at(side*(r.classic?113:93));
      const leaf=shape(g,'M'+base+' 627Q'+base+' 689 '+rim+' 738L'+tip+' '+tipY+'L'+root+' 757L'+inner+' '+peak+'Z',
        ramp(g,base,632,tip,809,'#9494a0','#c8c8cf','#f0f0f2'),line,2.8*exposed);
      if(r.classic){
        g.save();g.clip(leaf);
        shape(g,'M'+rim+' 739L'+tip+' '+(tipY-7)+'L'+root+' 757',null,'#42446a',13*exposed);
        g.restore();
      }
    }
  }

  function shorts(g,r){
    const C=r.lateral,H=r.hips;
    const belt=surface(C-27*r.hipS,288,226,H);
    const waist=surface(C-24*r.hipS,323,244,H);
    const fly=waist.at(0);
    const l=waist.l,h=waist.r;
    shape(g,'M'+belt.l+' 1605Q'+l+' 1714 '+l+' 1949Q'+waist.at(-155)+' 1987 '+fly+' 1968Q'+waist.at(155)+' 1983 '+h+' 1949Q'+h+' 1702 '+belt.r+' 1605Z',
      ramp(g,l,1810,h,1810,'#1a1920','#302e35','#222127','#2c2b30','#19191f'),'#141018',4);
    for(const x of [-245,245]){
      const u=waist.at(x);
      paint(g,'M'+u+' 1808Q'+waist.at(x/2)+' 1857 '+fly+' 1851L'+fly+' 1920L'+waist.at(x*.6)+' 1893L'+waist.at(x*.78)+' 1863Z','#131218');
    }
    shape(g,'M'+l+' 1880Q'+waist.at(-155)+' 1922 '+fly+' 1912Q'+waist.at(155)+' 1924 '+h+' 1881',null,'#151418',5);
    shape(g,'M'+fly+' 1701L'+fly+' 1950',null,'#141218',5);
    shape(g,'M'+belt.l+' 1597Q'+C+' 1626 '+belt.r+' 1597L'+belt.r+' 1685Q'+C+' 1732 '+belt.l+' 1685Z',
      ramp(g,l,1650,h,1650,'#979298','#e5e1dd','#fffcf2','#e2dfdc','#9e999c'));
    for(const x of [-153,153]){
      const u=belt.at(x-14),v=belt.at(x+14);
      if(v-u>2)paint(g,'M'+u+' 1612H'+v+'V1705H'+u+'Z','#18151b');
    }
    const a=belt.at(-59),b=belt.at(59);
    shape(g,'M'+a+' 1621H'+b+'V1707H'+a+'Z',ramp(g,a,1621,b,1707,'#f3e5b3','#ceba81','#d9c78e'),edge,4);
  }
  function jacket(g,r,back){
    const C=r.lateral,S=r.hipS,tug=r.weight*(50+24*s(r.beat-.61))+r.arc*23;
    const left=C-395*r.hipC-153*S,right=C+395*r.hipC+360*S+tug;
    if(back){
      const inner=surface(C,220,114,r.hips);
      const far=blend(left,C+74,.12*r.hipS),border=far+59*r.hipC;
      const liningL=far+18+7*S,liningR=right-58;
      shape(g,'M'+inner.l+' 1250H'+inner.r+'L'+liningR+' 2252Q'+C+' 2238 '+liningL+' 2252Z','#332526');
      g.save();g.lineCap='butt';
      shape(g,'M'+liningL+' 2162Q'+C+' 2150 '+liningR+' 2162L'+liningR+' 2252Q'+C+' 2238 '+liningL+' 2252Z','#aca6a7');
      shape(g,'M'+liningL+' 2203Q'+C+' 2192 '+liningR+' 2204',null,'#292329',29);
      const tip=2252+83*r.hipC;
      const flap=shape(g,'M'+inner.l+' 1051Q'+(far+39)+' 1797 '+(far-38*r.hipC)+' 2155Q'+(far-24*r.hipC)+' '+(tip-13)+' '+border+' '+tip+'Q'+(far+78)+' 1708 '+(inner.l+67)+' 1261Z','#987a5a');
      g.clip(flap);
      shape(g,'M'+(far-50)+' 2149L'+(border+30)+' 2168V2341H'+(far-49)+'Z','#e5dfdb');
      shape(g,'M'+(far-45)+' 2208L'+(border+15)+' 2240',null,'#292329',34);
      g.restore();
      return;
    }
    // Front edges of the hanging jacket. The far lap disappears behind
    // the pelvis; the near lap turns to reveal the long back panel.
    const x=C+40*S+318*r.hipC;
    const y=C+133*S+411*r.hipC;
    const lip=C+78*S+336*r.hipC;
    const outer=right+39*r.hipC;
    const path='M'+x+' 1010L'+y+' 1352Q'+(outer-36)+' 1810 '+outer+' 2220L'+(outer-23)+' 2289Q'+(lip+60)+' 2343 '+lip+' 2327Q'+(lip-27)+' 1975 '+(x-79)+' 1435Z';
    const panel=shape(g,path,ramp(g,x,1444,outer,1498,'#785e47','#ab8b65','#b99c7b','#94775b'));
    g.save();g.clip(panel);
    paint(g,'M'+(x-22)+' 1210Q'+(x+50)+' 1771 '+(outer-81)+' 2051L'+lip+' 1966L'+(x-81)+' 1710Z','#6a5340');
    shape(g,'M'+lip+' 2158Q'+(lip+63)+' 2188 '+outer+' 2104L'+(outer+43)+' 2354L'+(lip-48)+' 2351Z','#e5dfdb');
    shape(g,'M'+(lip-22)+' 2239Q'+(lip+65)+' 2251 '+(outer+11)+' 2173',null,'#292329',33);
    g.restore();
  }

  function arm(g,r,p,draw,near){
    const side=near?1:-1,dir=near?-1:1;
    const shoulder=r.lateral+side*(342*r.shoulderC+38*r.shoulderS);
    const twist=side*(r.swing*.29+.078*r.arc);
    const trail=(r.nearUp-r.farUp)*side*r.weight*.00083;
    const reach=-79*r.shoulderC-33*r.shoulderS*dir;
    g.save();
    g.translate(shoulder,836+side*9*r.arc);g.rotate(twist);
    g.scale(dir,1);g.translate(-174,-836);
    const ex=174,ey=1464;
    const elbow=reach+dir*(trail*578-48*r.weight);
    const wristY=ey+Math.sqrt(586*586-elbow*elbow);
    draw.travel(g,p.outfit,ex,ey,ex+elbow,wristY,-.22*r.shoulderC+.044*r.shoulderS-.04*dir*twist,1);
    g.restore();
  }
  return function makeTurnBody(art){
    const head=makeTurnHead(art);
    return (g,p,w,draw)=>{
      const r=skeleton(w,p);
      g.save();g.lineCap=g.lineJoin='round';
      if(w.direction>0){g.translate(1032-14*w.turn,0);g.scale(-1,1)}
      const trunk=()=>{
        g.save();g.translate(r.shift,r.rise);
        g.transform(1,0,r.lean,1,-1720*r.lean,0);
      };
      trunk();
      if(r.classic)jacket(g,r,true);
      head.back(g,r,p);
      arm(g,r,p,draw,false);
      g.restore();
      leg(g,r,false);leg(g,r,true);
      trunk();
      if(r.classic)shorts(g,r);
      torso(g,r);
      if(r.classic)jacket(g,r,false);
      if(r.turn<.55){
        const edge=302-398*step(r.turn,0,.55);
        g.save();
        g.clip(new Path2D('M-525 819H'+(edge-44)+'L'+edge+' 1043Q'+(edge-7)+' 1490 '+(edge-102)+' 1848L'+(edge-85)+' 2380H-525Z'));
        arm(g,r,p,draw,false);g.restore();
      }
      arm(g,r,p,draw,true);
      head.front(g,r,p);
      g.restore();g.restore();
    };
  };
})();
