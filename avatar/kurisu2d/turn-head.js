// The desk walk uses one skull from standstill to profile. Construction
// lines follow the portrait, the supplied three-view head study and the
// quarter pose, all in portrait units. The caller mirrors the entire body.
// Back and front straddle the animated neck, collar, shoulders and sleeves.
function makeTurnHead(art) {
  const ink='#230e0b', umber='#321512', dark='#1d0b08';
  // Project a material for the fringe and temples only. The nine longitudinal
  // strips are anchored to the part, the brow arches, and the temple contour.
  // Eyes, mouth, skin, ear, silhouette and flowing lengths remain independent.
  // In profile the far temple leaves view behind the upper fringe.
  function makeFringePaint(){
    const start=186,top=24,width=602,height=451,sourceX=248,sourceW=522;
    const layer=document.createElement('canvas');layer.width=width;layer.height=height;
    const g=layer.getContext('2d',{willReadFrequently:true});
    g.save();g.translate(-sourceX,-top);
    const hair=new Path2D('M247 0H774V364L727 376L713 373L698 468L666 468L663 393'+
      'Q645 380 614 314Q630 368 648 393Q610 350 590 272'+
      'Q583 346 553 399Q544 425 529 447L522 466L513 455L484 413L491 441'+
      'Q462 398 439 329Q446 378 471 419Q436 382 407 266'+
      'Q379 363 366 389L380 329L359 397L356 471H247Z');
    g.clip(hair);g.drawImage(art.front,0,0);g.restore();
    const paint=g.getImageData(0,0,sourceW,height),rgba=paint.data;
    for(let y=0,p=0;y<height;y++) for(let x=0;x<sourceW;x++,p+=4){
      const warm=rgba[p]-rgba[p+1],blue=rgba[p+2];
      // Remove the small traces of skin between fine, separated strands.
      if(warm<9||blue>88||rgba[p+1]>100||rgba[p+3]<240)rgba[p+3]=0;
      else {
        const taper= Math.abs(x-261)>181?1-ramp(282,421,y):1;
        rgba[p+3]*=taper*Math.min(1,y/30,(height-y)/17,x/29,(sourceW-x)/31);
      }
    }
    const src=new Uint32Array(rgba.buffer);
    const image=g.createImageData(width,height),dst=new Uint32Array(image.data.buffer);
    const left=[250,295,353,406,522,588,664,713,764];
    const right=[254,305,354,430,496,612,665,723,768];
    const offset=Float32Array.from({length:height},(_,y)=>Math.sqrt(1-unit((279-y-top)/263)**2));
    const row=new Float32Array(9);
    let prior=-1,facing=false;
    return (ctx,z,path,o)=>{
      const {t,opposite,left:l,right:j,crown:h,ear:e}=z;
      if(t!==prior || opposite!==facing){
        const {r,arch:a,farArch:b,fy,line}=o;
        const srcX=opposite?right:left,axis=opposite?502:516;
        const temple=Math.min(line,b-8);
        const dstX=[l,mix(l,temple,.448),temple,b,z.fringe,a,r,e,Math.min(j,e+65)];
        const round=(j-l)/515;
        dst.fill(0);
        for(let y=0;y<height;y++){
          const station=offset[y];
          const outY=y*width;
          const sy=Math.min(height-1,Math.round(y+(460-fy)*ramp(265,458,y+top)))*sourceW;
          for(let n=0;n<9;n++)row[n]=mix(h+(srcX[n]-axis)*round,dstX[n],station);
          for(let n=1;n<9;n++){
            const x0=row[n-1],x1=row[n],a=Math.ceil(x0),b=Math.ceil(x1);
            const rate=(srcX[n]-srcX[n-1])/(x1-x0)*(opposite?-1:1);
            let u=(opposite?1018-srcX[n-1]:srcX[n-1])-sourceX+(a-x0)*rate;
            for(let x=a;x<b;x++,u+=rate){
              const q=u|0,p=sy+q,r=(u-q)*256|0;
              const v=src[p],v1=src[p+1];
              const rb=(v&0xff00ff)*(256-r)+(v1&0xff00ff)*r;
              const ga=(v>>>8&0xff00ff)*(256-r)+(v1>>>8&0xff00ff)*r;
              dst[outY+x-start]=(rb>>>8&0xff00ff)|(ga&0xff00ff00);
            }
          }
        }
        g.putImageData(image,0,0);prior=t;facing=opposite;
      }
      ctx.save();ctx.clip(path);ctx.drawImage(layer,start,top);ctx.restore();
    };
  }
  const unit=x=>Math.max(0,Math.min(1,x||0));
  const mix=(a,b,u)=>a+(b-a)*u;
  const paintFringe=makeFringePaint();
  // Separate the actual shoulder curl along the portrait's paint boundary.
  // Its upper joint meets the temple lock, while the tip trails the torso.
  const curl=document.createElement('canvas');curl.width=166;curl.height=780;
  {
    const g=curl.getContext('2d',{willReadFrequently:true});
    g.translate(-586,-471);
    g.clip(new Path2D('M706 471L741 471L741 649C742 776 730 846 690 902C641 979 716 1054 696 1121Q688 1144 673 1165Q643 1236 681 1248C640 1246 617 1205 645 1148Q673 1101 626 1042C558 968 618 912 649 819L682 656Q703 554 706 471Z'));
    g.drawImage(art.front,0,0);
    const paint=g.getImageData(0,0,166,780),rgba=paint.data;
    for(let i=0;i<rgba.length;i+=4){
      if(rgba[i+2]>94||rgba[i]>186)rgba[i+3]=0;
      else rgba[i+3]*=ramp(0,156,Math.floor(i/664));
    }
    g.putImageData(paint,0,0);
  }
  function ramp(a,b,x) { const u=unit((x-a)/(b-a)); return u*u*(3-2*u); }
  function brush(g,d,color,width=0,stroke=ink) {
    const path=typeof d==='string'?new Path2D(d):d;
    if(color){g.fillStyle=color;g.fill(path);}
    if(width){g.strokeStyle=stroke;g.lineWidth=width;g.stroke(path);}
    return path;
  }
  function grad(g,x1,y1,x2,y2,...colors) {
    const f=g.createLinearGradient(x1,y1,x2,y2);
    colors.forEach((color,i)=>f.addColorStop(i/(colors.length-1),color));
    return f;
  }
  // Cubic station curves govern outline landmarks that cannot be rotated
  // as fixed points, e.g. the tangent of the cheek and the exposed ear.
  function pose(g,w,p) {
    const t=unit(w.faceTurn),theta=t*Math.PI*.5,s=Math.sin(theta),c=Math.cos(theta);
    const opposite=w.direction===1;
    const keep=1-ramp(0,.62,t),mirror=opposite?keep:0;
    const station=t*4,i=Math.min(3,Math.floor(station)),u=station-i;
    function k(a,b,c,d,e) {
      const f=i===0?a:i===1?b:i===2?c:d;
      const q=i===0?b:i===1?c:i===2?d:e;
      const before=i===0?2*a-b:i===1?a:i===2?b:c,after=i===0?c:i===1?d:i===2?e:2*e-d;
      return mix(f,q,u*u*(3-2*u))+.5*u*(1-u)*((q-before)*(1-u)-(after-f)*u);
    }
    const dir=opposite?-1:1;
    const swing=(p.hair||0)*dir*keep+(w.weight||0)*Math.sin((w.phase||0)*Math.PI-.6)*9;
    const sway=8*Math.sin(Math.PI*t)*(w.returning?-1:1)+swing;
    g.save();
    g.lineJoin='round';g.lineCap='round';
    const counter=opposite?2*((w.lateral||509)-509):0;
    g.translate(509+counter+dir*(p.dx||0)*keep,528+(p.dy||0)*keep);
    g.rotate(dir*(p.roll||0)*keep);
    g.translate(-509,-528);
    return {t,s,c,mirror,k,sway,opposite,
      // The bridge, the iris plane and the lower jaw are at different depths.
      chin:k(519,449,384,323,287)-20*mirror,chinY:k(635,635,631,625,619),
      ear:k(712,669,608,539,483),rim:k(665,613,545,466,406),
      crown:k(516,504,489,479,477)-14*mirror,
      left:k(250,241,221,205,195),right:k(765,772,780,782,781),
      fringe:k(522,428,343,278,249)-26*mirror};
  }
  function back(g,w,p) {
    const {k,left:l,right:r,crown:h,sway:v}=pose(g,w,p);
    const a=k(260,246,246,303,343),width=k(821,851,891,911,906);
    const x=k(205,215,247,300,349)+v,tail=k(756,807,842,851,844)+v;
    const edge=brush(g,`M${l} 343 C${l} 168 ${h-164} 20 ${h} 20
      C${h+195} 20 ${r-1} 165 ${r-1} 345
      C${r+1} 574 ${width-68} 655 ${width} 852
      C${width+47} 998 ${tail-85} 1237 ${tail+2} 1540
      Q${tail+24} 1653 ${tail-25} 1712
      C${tail+4} 1580 ${tail-116} 1380 ${tail-87} 1131
      Q${tail-124} 1395 ${tail-66} 1522
      C${tail-120} 1457 ${tail-172} 1328 ${tail-191} 1166
      L${x+72} 1000 Q${x+104} 1186 ${x+37} 1295
      C${x+92} 1117 ${x-50} 1025 ${x+2} 829
      C${a+2} 651 ${a+13} 592 ${a} 496 Q${l} 414 ${l} 343Z`,
      grad(g,l,460,r+77,420,'#622d21','#341915','#24110e','#341712','#6b3025'),1.9,dark);
    g.save();g.clip(edge);
    brush(g,`M${l+29} 330 Q${a+56} 703 ${x} 856
      Q${x+34} 818 ${x+57} 769 Q${x+17} 1020 ${x+91} 1322
      L${tail-30} 1467 Q${tail-144} 1288 ${width-98} 907
      Q${r-39} 640 ${r-105} 441 L${r-93} 330Z`,
      grad(g,0,400,0,1230,'#20100d','#371913','#49231c'));
    for(let j=0;j<5;j++) {
      const y=820+j*31,b=width-18-j*21;
      brush(g,`M${r-18-j*32} 350 Q${r-29-j*26} 629 ${b} ${y}
        C${b+51} 1040 ${tail-114-j*21+v} 1256 ${tail-j*26} 1656
        C${tail-102-j*21+v} 1262 ${b+64} 997 ${b+13} ${y}Z`,
        j===1?'#7d392c':'#2a120e',1);
    }
    brush(g,`M${l+21} 303 Q${a+39} 691 ${x+7} 862
      Q${a+24} 606 ${l+21} 303 M${l+41} 402 Q${a+89} 820 ${x+13} 985
      Q${a+60} 691 ${l+41} 402`,umber,1.3);
    // Continuous lengths of hair behind the ear. Their roots disappear
    // under the crown and their ends pass behind the moving shoulders.
    const root=k(725,700,661,598,545);
    brush(g,`M${root} 310 Q${root+4} 615 ${width-119} 880
      Q${tail-64} 1135 ${tail-81} 1499 C${tail-44} 1300 ${width-40} 1118 ${width+4} 862
      Q${r+9} 504 ${r+10} 305Z`,
      grad(g,0,411,0,1235,'#5d281e','#67291e','#4b2017','#34150e'));
    rearFlow(g,k,r,width);
    g.restore();g.restore();
  }
  function rearFlow(g,k,r,width) {
    const root=k(725,700,661,598,545);
    for(let j=0;j<4;j++){
      const start=mix(root,r-22,j/3);
      const end=mix(Math.max(root+9,width-160),width-20,j/3);
      const mid=mix(start,end,.41)-17,thickness=k(1.3,7,15,21,26);
      brush(g,`M${start} 226 C${start+16} 453 ${mid} 662 ${end} 908
        C${mid+thickness} 662 ${start+16+thickness*.18} 453 ${start} 226Z`,
        j===1?'#7a3527':'#411811',.8);
      brush(g,`M${start+5} 372 Q${start+17} 715 ${end-11} 904
        Q${start+22} 723 ${start+5} 372Z`,'#2e130f');
    }
  }

  // Eyelash strokes wrap the orbital plane. Only the iris texture comes
  // from the portrait. Both lids meet along the same curve during a blink.
  function eye(g,z,p,near) {
    const {k,t,s,c,mirror}=z;
    const wrap=ramp(.46,.83,t);
    const cx=near?509+94*c-175*s-19*s*s-4*mirror
      :509-90*c-177*s-30*s*s-90*wrap-4*mirror;
    const cy=near?408-11*s*s:409+4*s;
    const dir=near?1:-1;
    const width=near?k(1,1,.97,.88,.77):k(1,.88,.64,.5,.5);
    const blink=unit(p.blink),shut=ramp(0,1,blink);
    const sel=near!==z.opposite;
    const tilt=near?-.17*s:.08*s;
    const brow=8*(p.listen||0)+11*(p.surprise||0)+4*(p.curious||0);
    if(!near&&t>.84)return;
    g.save();g.translate(cx,cy);
    g.transform(dir*width,tilt,0,1,0,0);
    brush(g,`M-65 ${-24-brow} Q-37 ${-46-brow} 72 ${-46-brow}
      Q-18 ${-43-brow} -65 ${-24-brow}Z`,'#48251d',1);
    brush(g,'M-48 -6 Q-22 -33 53 -23 Q-20 -29 -48 -6Z','#986961');
    const gap=1-shut;
    const outer=mix(-10,1,shut),inner=mix(8,7,shut);
    const u1=mix(-14,14,shut),u2=mix(-12,16,shut);
    const top=`M-46 ${inner} C-25 ${u1} 28 ${u2} 49 ${outer}`;
    if(gap>.015){
      const white=top+` C34 ${mix(26,16,shut)} -10 ${mix(29,14,shut)} -46 ${inner}Z`;
      const socket=brush(g,white,grad(g,0,-15,0,18,'#a8a2a3','#ede9e8','#fffdfb'),.85,'#743a364b');
      g.save();g.clip(socket);
      const gaze=unit((p.gazeX||0)*.5+.5)*2-1;
      const pupilX=(sel?.4:-1.5)*(1-s)+(near?-18*s*s-8*s+gaze*7.4*(1-t)*(z.opposite?-1:1)
        :5*s-gaze*7.4*(1-t)*(z.opposite?-1:1));
      const radius=near?28.6-16*s**4:29.4;
      g.translate(pupilX,(p.gazeY||0)*3.8*(1-t));
      g.scale(dir*(z.opposite?-1:1),1);
      const limbus=new Path2D();
      limbus.ellipse(0,-8,radius,29.75,0,0,Math.PI*2);
      brush(g,limbus,grad(g,0,-16,0,22,'#130f18','#45446f','#c6c3ef'),1.5,'#141128');
      g.clip(limbus);
      g.drawImage(art.front,sel?574:390,sel?396:398,sel?59:61,33,-radius-1,sel?-12:-11,radius*2+2,33);
      g.restore();
      brush(g,`M23 ${mix(17,12,shut)}l3 2 M32 ${mix(12,9,shut)}l4 2`,null,1.1,'#4c2422');
    }
    brush(g,top+` Q43 ${outer+16*gap} 37 ${outer+23*gap} Q46 ${outer+17*gap} 55 ${outer+gap}
      L72 ${outer-7} L53 ${outer-8} Q57 ${outer-10} 59 ${outer-13}
      L46 ${outer-8} Q39 ${outer-10} 35 ${outer-13} L38 ${outer-8}
      L16 ${u2-7} L20 ${u2-11} L11 ${u2-7}
      C-13 ${u2-7} -30 ${u1-9} -46 ${inner}Z`,'#0c080a',1.5,'#0c080a');
    g.restore();
  }

  function features(g,z,p) {
    const {k,t,s,chin:q,chinY:y,rim:r,ear:e,mirror:m,crown:h,fringe:f}=z;
    const silhouette=ramp(.56,.94,t);
    const a=k(357,290,254,245,251)+3*m;
    const n=k(368,294,254,233,213);
    const lip=k(398,320,276,252,246),base=k(385,301,265,245,241);
    const nose=k(513,420,337,254,216)-8*m;
    const outer=k(654,601,552,491,446)-3*m;
    const brow=k(342,278,247,241,242);
    const arch=k(588,506,428,352,306)+24*m;
    const farArch=k(406,332,271,231,217)+24*m;
    const fy=k(460,455,443,427,417);
    const ay=k(271,268,267,263,256);
    const tipY=496-20*silhouette;
    const skin=g.createRadialGradient(q,462,35,q,462,260);
    skin.addColorStop(0,'#f5e1d6');skin.addColorStop(.76,'#f2dcd0');skin.addColorStop(1,'#e7c8bb');
    const j=k(418,339,293,270,261)-m;
    const face=brush(g,`M${brow} 293 Q${a-5} 381 ${a} 425
      C${a+1} 448 ${n-4+19*silhouette} ${tipY-23} ${n} ${tipY-8}
      C${n+4-8*silhouette} ${tipY+7} ${base-7+3*silhouette} 510 ${base} 524
      C${base+4} 532 ${lip-5} 536 ${lip} 543
      C${lip+5} 550 ${j-14+8*silhouette} 552 ${j-10+4*silhouette} 556
      Q${j-5-1*silhouette} 562 ${j} 567
      C${j+19-11*silhouette} 586 ${q-24+9*silhouette} ${y-11+9*silhouette} ${q-7} ${y-2}
      Q${q} ${y+2} ${q+9} ${y-3+2*silhouette}
      C${q+55} ${y-30+23*silhouette} ${outer-32+26*silhouette} ${y-73+34*silhouette} ${outer} 499
      Q${outer+12} 460 ${e+9} 442 L${e+17} 283 L${h} 110Z`,skin,1.9,dark);
    g.save();g.clip(face);
    // Narrow triangular shadows at the hairline follow the bangs.
    brush(g,`M${brow-18} 421 L${farArch} ${k(297,303,323,346,358)}
      Q${f-46} 397 ${f} ${fy+9}
      Q${arch-17} 378 ${arch+3} ${ay+31} L${r+9} 424 L${e+82} 206
      L${h} 79 L${brow-41} 198Z`,'#78504460');
    brush(g,`M${q+7} ${y-2} Q${outer+8} ${y-81+50*silhouette} ${outer+1} 413 L${e+9} 415 L${e} 553 L${q} ${y+20}Z`,'#bc8c764a');
    eye(g,z,p,false);eye(g,z,p,true);
    const ridge=1-ramp(.51,.8,t);
    if(ridge>0){
      g.save();g.translate(nose,493-18*silhouette);g.rotate(.55*s);
      brush(g,`M-2 ${-42*ridge} Q-5 ${-32*ridge} ${-11*ridge} ${-9*ridge}
        Q-10 ${3*ridge} -3 ${11*ridge} Q0 ${5*ridge} -2 ${-42*ridge}Z`,'#875d5180');
      brush(g,`M-2 ${-37*ridge} Q2 ${-15*ridge} -1 ${10*ridge}Z`,'#492921');
      brush(g,`M0 ${14*ridge} Q${-3+13*s} ${22*ridge} ${-1+17*s} ${29*ridge}
        Q${2+10*s} ${21*ridge} 0 ${14*ridge}Z`,'#5f3831');
      brush(g,`M1 ${3*ridge} L3 ${13*ridge} L4 ${8*ridge}Z`,'#fffafa');
      g.restore();
    }
    const mx=k(519,437,369,299,274)-20*m;
    g.save();g.translate(mx,558-8*s*s);
    const open=unit(p.open),smile=unit(p.smile);
    const arc=3+8*smile-2*silhouette;
    const span=26-13*s**3;
    if(open>.04) {
      const mouth=brush(g,`M${-span} ${-arc} Q-3 ${-11*open} ${span} ${-arc}
        Q2 ${open*33} ${-span} ${-arc}Z`,'#743538',1.3);
      g.save();g.clip(mouth);
      brush(g,`M-17 ${open*11} Q0 ${open*5} 16 ${open*12} L15 29 H-17Z`,'#e6978d');
      g.restore();
    }else{
      brush(g,`M${-span} ${-arc} Q-12 0 -2 0 Q-13 2 ${-span} ${-arc-1.4}Z
        M2 0 Q11 0 ${span} ${-arc-1} Q12 2 2 0Z`,'#482322',.6);
      brush(g,'M-7 6 Q0 3 8 5 Q1 7 -7 6Z','#fff9f2');
    }
    g.restore();
    g.restore();

    // The helix emerges from behind the near side lock as the head turns.
    g.save();g.translate(e,423);g.scale(.4+.65*s,1+.23*s);
    brush(g,'M-28 -22 C-5 -68 38 -60 40 -16 C41 16 7 51 -17 51 Q-32 51 -31 41Z',
      grad(g,-16,-29,18,11,'#dcb6a6','#f6e4da','#f2d8ca'),1.8);
    brush(g,'M-22 -9 C-8 -42 21 -45 26 -11 Q16 -24 5 -22 Q21 -5 2 12 Q-17 20 -18 31 Q-20 13 -11 7 Q-5 -1 -22 -9Z',
      '#bd907e');
    brush(g,'M-22 -9 C-8 -42 21 -45 26 -11 M-17 29 Q-12 16 2 12 Q21 -4 5 -22 Q-3 -27 -14 -11 Q0 -4 -11 7',null,1.5,'#673f33');
    g.restore();
    return {h,f,r,arch,ay,farArch,fy,brow,face};
  }

  // Same two locks for both directions. Let the far curl slip behind the
  // cheek and shoulder. Expose the near curl from behind the ear. A changing
  // outline preserves the part in the portrait even when the body is mirrored.
  function locks(g,z,face) {
    const {k,t,opposite,sway:v,rim:r,ear:e,left:l}=z;
    for(const far of [true,false]){
      g.save();
      if(far){
        const matte=new Path2D(face);matte.rect(0,0,1018,1800);g.clip(matte,'evenodd');
        g.translate(1018,0);g.scale(-1,1);
      }
      const tuck=far?ramp(.27,.86,t):0;
      const depth=far?k(663,729,753,737,715):r;
      const side=far?k(714,749,764,754,731):e;
      const coef=opposite?ramp(0,.79,t):1;
      const fall=far?1-coef:coef;
      const tx=far?k(591,666,690,700,704)-v*.43:k(591,520,453,401,361)+v*.43;
      const ty=far?mix(839,412,tuck):k(855,862,874,872,859);
      const below=ty-369;
      const cut=far?side+2:side-5+21*z.mirror;
      const edge=brush(g,`M${depth} 307 C${depth+7} ${369+.36*below} ${depth-8} ${369+.68*below} ${tx} ${ty}
        Q${side-12} ${369+.58*below} ${cut} 378 Q${side-28} 229 ${depth-9} 202Z`,
        grad(g,depth,397,cut,404,'#5b261b','#692e23','#60261c','#411a13'),1.75);
      g.save();g.clip(edge);
      brush(g,`M${depth+17} 386 Q${depth+19} ${369+.42*below} ${tx} ${ty}
        Q${depth+10} ${369+.43*below} ${depth+17} 386Z`,'#451c15');
      g.restore();
      const root=far?side+1:k(726,689,627,578,536)-13*z.mirror;
      const broad=mix(root,far?Math.min(1018-l-6,root+29):root+k(22,31,43,55,59),fall);
      const wave=far?k(633,701,735,743,740)-v:k(633,606,535,455,378)+v;
      const end=ty+393*fall*(1-tuck);
      const tip=mix(tx,wave+42,fall);
      const mid=mix(tx+30,far?k(711,751,776,761,724):k(711,682,609,534,481),fall);
      const join=398+(end-398)*.3045;
      const half=25*fall,slope=half*(root-mid)/(join-344);
      const upper=brush(g,`M${root} 344 Q${root+2-21*fall} ${mix(344,join,.69)} ${mid-half} ${join+2}
        L${mid+half} ${join+2} Q${broad+2+13*fall} ${mix(344,join,.69)} ${broad} ${344-40*fall}Z`,
        grad(g,mid-half,join-slope,mid+half+1,join+slope,'#491d15','#682d21','#63291e','#421a12'),1.7*fall);
      g.save();g.clip(upper);
      brush(g,`M${root+14*fall} 380 Q${root+8*fall} 552 ${mid+5*fall} ${join+14}
        Q${root+16*fall} 527 ${root+14*fall} 380Z`,'#3a1510');
      g.restore();
      if(fall>0){
        // The strand itself is articulated at the shoulder, a separate joint
        // from the skull. Its far-side width is lost to occlusion behind it.
        const silhouette=new Path2D(upper);
        silhouette.rect(1018,join,-1018,1300-join);
        g.clip(silhouette);
        const skew=(tip-mid+35*fall)/592;
        g.translate(mid,join);g.transform(fall,0,skew,(end-join)/592,0,0);
        g.drawImage(curl,586-711,471-656);
      }
      g.restore();
    }
  }

  function fringe(g,z,points) {
    const {k,s,left:l,right:j,ear:e}=z;
    const {h,f,r,arch:a,ay,farArch:b,fy,brow}=points;
    const line=k(351,279,243,221,224),tip=k(406,411,418,421,410);
    const out=k(742,718,676,634,593);
    const end=k(345,272,234,217,219);
    const outer=`M${l} 369
      C${l-6} 129 ${h-149} 16 ${h} 16
      C${h+179} 16 ${j+1} 168 ${j} 352
      Q${j+1} 411 ${j-3} 474`;
    const edge=`Q${a+34} 344 ${a} ${ay}
      Q${a-9} 367 ${f} ${fy}
      Q${f-58+47*s} 369 ${b} ${ay+2+66*s}
      Q${b-28+15*s} 353 ${line} ${tip}`;
    const browLine=`M${r} 392`+edge;
    const path=brush(g,outer+`
      Q${out+19} 503 ${out} 410
      C${out-5} 362 ${e+27} 337 ${e-7} 382
      Q${r+12} 393 ${r} 392`+edge+`
      Q${line-7} ${k(498,483,447,412,406)} ${end} ${k(529,512,458,427,418)}
      Q${l+9} ${k(481,463,442,414,398)} ${l} 369Z`,
      grad(g,l,242,j,180,'#532219','#672d22','#61291f','#642b21','#5c281e'));
    brush(g,outer+browLine,null,1.8,dark);
    g.save();g.clip(path);
    brush(g,`M${h-6} 42 Q${h-36} 19 ${h-95} 74 Q${h-43} 32 ${h-6} 42
      M${h+4} 41 Q${h+23} 29 ${h+51} 52 Q${h+23} 37 ${h+4} 41
      M${h-27} 60 Q${h-94} 75 ${b-13} 171 Q${h-87} 83 ${h-27} 60
      M${h+3} 72 Q${h+29} 77 ${h+45} 125 Q${h+27} 91 ${h+3} 72
      M${h+12} 59 Q${r-28} 96 ${r+1} 309 Q${r-16} 98 ${h+12} 59Z`,'#341510');
    brush(g,`M${b-1} ${ay-90} Q${b-12} 288 ${line-1} ${tip+2}
      L${line-2} 441 L${b+22} ${ay+26}Z
      M${b+7} ${ay-41} Q${b+11} 338 ${f} ${fy}
      L${f-27} ${fy} Q${b+4} 328 ${b+7} ${ay-41}
      M${f-57+41*s} 303 Q${f-34+30*s} 380 ${f-8} ${fy-20}
      L${f-10} 315 L${f+2} ${fy-25}
      Q${a-3} 340 ${a-8} 191 Q${a+13} 329 ${f} ${fy+19}Z
      M${a-6} ${ay-86} Q${a+8} 341 ${r} 387
      L${r} 432 L${a-6} ${ay+31}Z`,'#331410');
    brush(g,`M${line+38} 171 Q${line-6} 196 ${line} 399
      Q${line+2} 234 ${line+38} 171
      M${r-27} 191 Q${r+10} 304 ${r} 424
      Q${r-6} 275 ${r-27} 191
      M${j-93} 142 Q${j-49} 200 ${j-42} 379
      Q${j-43} 253 ${j-93} 142Z`,umber);
    brush(g,`M${l+47} 229 Q${l+27} 316 ${l+61} 532
      Q${l+23} 357 ${l+47} 229 M${j-52} 222 Q${j-5} 372 ${j-39} 586
      Q${j-11} 393 ${j-52} 222`,'#321712',1.4);
    paintFringe(g,z,path,{...points,line});
    rearFlow(g,k,j,k(821,851,891,911,906));
    g.restore();
    // Tapered foreground wisps cast short shadows across each eyebrow.
    const farWidth=ramp(.8,.03,z.t),slip=1-farWidth;
    const farEnd=mix(f-53+28*z.mirror,b,slip);
    if(farWidth>.01){
      brush(g,`M${b+6} ${ay+5} Q${b+20} 360 ${farEnd-6} 424
        Q${b+16} 366 ${b+6} ${ay+5}Z`,'#91675650');
      brush(g,`M${b+3} ${ay-7} Q${b+24*farWidth} 350 ${farEnd} 420
        Q${b+14*farWidth} 361 ${b+3} ${ay-7}Z`,umber,1.3*farWidth,dark);
      brush(g,`M${line+30*farWidth} 291 Q${line+19*farWidth} 343 ${line+12*farWidth} 399
        Q${line+24*farWidth} 366 ${line+30*farWidth} 291Z`,'#482019',1.3*farWidth,dark);
    }
    const second=mix(a+52-19*z.mirror,a+72,s);
    brush(g,`M${a+12} 264 Q${a+25} 353 ${second} 393 Q${a+21} 355 ${a+12} 264Z`,
      '#482019',1.45,dark);
    brush(g,`M${a-17} ${ay-2} Q${a-21} 355 ${f+20} ${fy-17}
      Q${a-14} 352 ${a-17} ${ay-2}Z`,umber,1.2,dark);
    brush(g,`M${f-35+18*s} 360 Q${f-17+8*s} 425 ${f+2} ${fy+6}
      Q${f-19+8*s} 416 ${f-35+18*s} 360Z`,'#321511',1.05,dark);
    // At the mirrored starting pose the visible sliver of the original
    // ear still sits at screen right. It disappears behind the far lock.
    if(z.opposite&&z.t<.23){
      const peek=1-ramp(.01,.23,z.t);
      g.save();g.translate(line-53+14*(1-peek),-1);g.scale(-1,1);
      g.beginPath();g.rect(0,370,21*peek,102);g.clip();
      g.translate(-710,0);
      g.clip(new Path2D('M714 379Q728 371 729 411Q728 444 708 465L710 457Q714 403 714 379Z'));
      g.drawImage(art.front,707,375,24,92,707,375,24,92);g.restore();
    }
  }
  function front(g,w,p) {
    const z=pose(g,w,p);
    const points=features(g,z,p);
    locks(g,z,points.face);
    fringe(g,z,points);
    g.restore();
  }
  return {back,front};
}
