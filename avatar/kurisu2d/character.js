// All upper coordinates are in the supplied front PNG. Full-length mode
// registers T02 at the hips; the camera and skeleton use this same space.

// Orthographic Y rotation of the head. These cross-sections are depths
// measured in portrait units, from the symmetry plane out to the silhouette.
// The cheek recedes behind the nose, the jaw narrows towards the chin, and
// the fringe sits in front of the brow. Hair at the coat is stationary.
function makeHeadTurn(front,head,sideLocks,face) {
  const radius=[0,14,36,56,92,125,146,165,185,198,216,236,258,320];
  const profiles=[
    // y  bridge   brow / eye       cheek       temple   ear    rear hair
    [  0,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0, 0,0],
    [ 18,  8,  8,  7,  7,  5,  3,  1,  0,  0,  0,  0,  0, 0,0],
    [ 67, 86, 86, 80, 72, 49, 23,  9,  2,  0,  0,  0,  0, 0,0],
    [146,153,153,151,147,128,100, 78, 50, 23, 12,  3,  0, 0,0],
    [240,187,187,184,178,167,145,129,106, 77, 56, 27,  9, 0,0],
    [339,198,197,191,184,167,148,134,121,108, 88, 38, 15, 0,0],
    [408,198,197,191,184,164,146,132,119,107, 91, 33, 15, 0,0],
    [450,200,198,188,181,161,141,118,111, 99, 82, 34, 15, 0,0],
    [465,199,195,183,177,156,133,111,102, 90, 70, 35, 15, 0,0],
    [495,222,205,182,173,151,120, 98, 91, 77, 56, 31, 14, 0,0],
    [519,202,192,181,171,141,102, 86, 80, 65, 46, 26, 13, 0,0],
    [552,187,185,177,162,122, 76, 65, 61, 50, 36, 21, 11, 0,0],
    [584,178,176,164,139, 87, 48, 41, 39, 32, 24, 15,  8, 0,0],
    [610,169,166,149,115, 57, 26, 22, 20, 16, 12,  8,  5, 0,0],
    [636,154,152,127, 91, 33, 12, 10,  9,  8,  6,  4,  3, 0,0],
    [648,130,125, 94, 62, 19,  6,  5,  4,  4,  3,  2,  1, 0,0],
    [686,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0,  0, 0,0]
  ];
  const x0=192,w=640,h=686;
  const buffer=(width,height)=>{
    const layer=document.createElement('canvas');layer.width=width;layer.height=height;
    return layer.getContext('2d',{willReadFrequently:true});
  };
  const work=buffer(w,h);
  work.translate(-x0,0);
  sideLocks(work,{roll:0,dx:0,dy:0});head(work);
  const src=new Uint32Array(work.getImageData(0,0,w,h).data.buffer);
  const frame=work.createImageData(w,h),out=new Uint32Array(frame.data.buffer);
  // Only the face tile is refreshed. The presentation canvas, its alpha,
  // and its frame clock are never read back by the renderer.
  const fx=342,fy=350,fw=338,fh=244,live=buffer(fw,fh);
  live.translate(-fx,-fy);
  const columns=radius.map((r,i)=>({r,i}));
  const grid=columns.slice(1).reverse().map(({r,i})=>({r:-r,i})).concat(columns);
  const n=grid.length;
  const xs=grid.map(p=>p.r+320);
  const lockBase=grid.map(({r})=>step(Math.abs(r),78,129)*step(Math.abs(r),320,272));
  const depth=new Float32Array(n*h),bend=new Float32Array(n*h),lag=new Float32Array(n*h);
  const ear=new Path2D('M714 379Q728 371 729 411Q728 444 708 465L710 457Q714 403 714 379Z');
  const clipEar=new Path2D('M0 375Q-1 430 6 469H-52V375Z');
  for(let y=0,j=1;y<h;y++){
    while(profiles[j][0]<y)j++;
    const a=profiles[j-1],b=profiles[j],u=(y-a[0])/(b[0]-a[0]);
    const prev=profiles[Math.max(j-2,0)],next=profiles[Math.min(j+1,profiles.length-1)];
    let l=0,rim=w-1;
    while(l<rim&&src[y*w+l]>>>24<143)l++;
    while(rim>l&&src[y*w+rim]>>>24<143)rim--;
    for(let k=0;k<n;k++){
      const {r,i}=grid[k],t=y*n+k;
      // Cubic interpolation keeps the contour of the cranium and curved
      // bangs smooth even where adjacent sections differ in width.
      const slopeA=(b[i+1]-prev[i+1])/(b[0]-prev[0])*(b[0]-a[0]);
      const slopeB=(next[i+1]-a[i+1])/(next[0]-a[0])*(b[0]-a[0]);
      const z=a[i+1]+(b[i+1]-a[i+1])*u*u*(3-2*u)+u*(1-u)*((1-u)*slopeA-u*slopeB);
      const shell=step(Math.min(xs[k]-l,rim-xs[k]),0,68);
      // A few strands at the temple lag behind the skull during a reversal.
      // Blend at the roots to keep the outer outline and jaw independent.
      const lock=step(Math.abs(r),140,185)*step(Math.abs(r),228,195)*step(y,114,407);
      const fringe=step(Math.abs(r),64,14)*step(y,225,390)*step(y,470,445);
      depth[t]=z*shell;
      lag[t]=depth[t]*(.52*lock+.26*fringe);
      bend[t]=shell*r*step(Math.abs(r),258,196)*step(y,680,626)*step(z,0,30);
    }
  }
  return function turn(g,p) {
    const s=sin(p.yaw),c=cos(p.yaw)-1,drag=sin(p.lockYaw)-s;
    live.drawImage(front,fx,fy,fw,fh,fx,fy,fw,fh);
    face(live,p);
    const pixels=new Uint32Array(live.getImageData(0,0,fw,fh).data.buffer);
    for(let j=0;j<fh;j++){
      const pad=j>124?113:0;
      src.set(pixels.subarray(j*fw+pad,(j+1)*fw-pad),(j+fy)*w+fx-x0+pad);
    }
    // Rotate (x,z) about Y. Every row remains horizontal, so adjacent
    // projected spans can share the same endpoints with no triangle seams.
    for(let y=0;y<h;y++){
      const i=y*n,row=y*w;
      // The temple moves with a turning or walking head, but the end of
      // each lock must meet its unshifted coat layer even while leaning.
      const anchor=(p.dx-(y-528)*(sin(p.roll)+p.sway))*step(y,502,681);
      let left=0;
      for(let k=1;k<n;k++){
        const t=i+k;
        const right=xs[k]+s*depth[t]+c*bend[t]+drag*lag[t]-anchor*lockBase[k];
        const rate=(xs[k]-xs[k-1])/(right-left);
        const a=Math.ceil(left),b=Math.ceil(right);
        let u=xs[k-1]+(a-left)*rate;
        for(let x=a;x<b;x++,u+=rate){
          const q=u|0,r=((u-q)*256)|0;
          const v=src[row+q],v1=src[row+q+1];
          // Bilinear sampling on a horizontal span, two components at a time.
          const rb=(v&0xff00ff)*(256-r)+(v1&0xff00ff)*r;
          const ga=(v>>>8&0xff00ff)*(256-r)+(v1>>>8&0xff00ff)*r;
          out[row+x]=(rb>>>8&0xff00ff)|(ga&0xff00ff00);
        }
        left=right;
      }
    }
    work.putImageData(frame,0,0);
    g.drawImage(work.canvas,x0,0);
    // The front lock hides the other ear completely when facing forward.
    // Reveal its helix from behind the sweeping hair with the painted ear.
    if(s>.01){
      const edge=298+131*s+36*drag;
      g.save();g.translate(edge,0);g.clip(clipEar);
      g.translate(298+32*s-edge+729*1.24,1);g.scale(-1.24,1);
      g.clip(ear);g.drawImage(front,707,375,24,92,707,375,24,92);g.restore();
    }
  };
}

function makeCharacter(artwork) {
  const {front,folded,uniform,mouth,hands}=artwork;
  const classic=window.makeWardrobe?.(artwork)||null;
  const face=window.makeFace(front,mouth),hand=window.makeHands(hands,artwork,classic);
  const S=2.5, X=512-499*S, Y=-356.5;
  const pivot=(c,x,y,a)=>{c.translate(x,y);c.rotate(a);c.translate(-x,-y)};
  function fill(c,d,color){
    c.fillStyle=color;c.fill(new Path2D(d));
  }
  function patch(image,x,y,w,h,path,retouch,requireCenter=false) {
    const layer=document.createElement('canvas');
    layer.width=w;layer.height=h;
    // Build these one-time cutouts in CPU memory. In a recreated WebView
    // a deferred destination-out pass could leave the coat layer empty.
    // The main animation canvas still uses its usual accelerated context.
    const c=layer.getContext('2d',{willReadFrequently:true});
    c.translate(-x,-y);
    if(path)c.clip(new Path2D(path));
    c.drawImage(image,0,0);
    retouch?.(c);
    if (requireCenter && c.getImageData(w>>1,h>>1,1,1).data[3]<200)
      throw Error('Incomplete 2D coat layer');
    return g=>g.drawImage(layer,x,y);
  }
  // The folded illustration is a separate pose with local eyelid animation.
  // During speech or hand gestures the front rig takes over.
  function foldedPose(g,p) {
    g.save();g.drawImage(folded,0,0);
    if(p.blink>.07) {
      for(const [x,y,angle] of [[397,381,-.04],[564,348,-.29]]) {
        g.save();g.translate(x,y);g.rotate(angle);
        const v=p.blink;
        const line=-14+32*v;
        const right=x>450;
        fill(g,(right?'M-49 -9Q0 -23 58 -13L49 0L40 ':'M-49 -14Q4 -24 38 -14L42 0L43 ')+line+' Q-5 '+(line+8*v)+' -47 '+(line-3)+'Z','#f2d9ca');
        if(right)g.scale(-1,1);
        fill(g,'M-51 '+(line-7)+' Q0 '+(line-8+13*v)+' 43 '+(line-2)+' Q8 '+(line+1+12*v)+' -46 '+(line-1)+'Z','#1c1112');
        g.restore();
      }
    }
    g.restore();
  }
  // The back hair continues beneath the moving cheeks. A small band of
  // painted neck covers the part normally hidden by the chin.
  const torso=patch(front,0,455,1024,1081,null,c=>{
    c.clearRect(0,455,376,228);c.clearRect(648,455,376,228);
    fill(c,'M354 475H669L669 646L588 637L585 600L520 635L446 598L449 638L354 640Z','#321813');
    // Sample the same under-hair on both sides so a tilted chin uncovers
    // continuing strands, with no flat block of brown under the jaw.
    c.drawImage(front,404,604,44,38,373,502,78,137);
    c.drawImage(front,595,599,36,40,588,497,61,142);
    // Static neck only. Its shadow is cast by the moving jaw below.
    fill(c,'M446 542H592Q584 616 584 646H455Q453 595 446 542Z','#241411');
    fill(c,'M448 542H590Q583 616 583 648H457Q455 595 448 542Z','#b7978c');
    // Soft underpaint just inside the outline of the front lock.
    fill(c,'M679 814L724 801Q719 874 683 939L679 990Q679 1027 694 1092L673 1148Q642 1195 662 1239Q609 1210 663 1114Q664 1071 621 1014Q581 984 638 897Z','#e9eaeb');
  });
  const hair=patch(front,572,651,177,601,
    'M682 656L741 649C742 776 730 846 690 902C641 979 716 1054 696 1121Q688 1144 673 1165Q643 1236 681 1248C640 1246 617 1205 645 1148Q673 1101 626 1042C558 968 618 912 649 819Z');
  const head=patch(front,203,0,617,647,
    'M203 0H820V466H661L652 516Q618 577 579 598Q548 623 528 634Q520 639 510 634Q473 614 444 592Q397 554 380 520L354 466H201Z');
  const neck=new Path2D('M448 542H590Q583 616 583 648Q555 672 520 699Q481 674 457 648Q455 595 448 542Z');
  function jawShadow(g,p){
    const s=sin(p.yaw||0);
    g.save();g.clip(neck);
    g.translate(517+p.dx,540+p.dy);g.rotate(p.roll);g.translate(-517,-528);
    g.beginPath();g.moveTo(360,466);g.lineTo(669,466);
    g.quadraticCurveTo(655+84*s,551,579+120*s,598);
    g.quadraticCurveTo(548+138*s,623,528+153*s,633);
    g.quadraticCurveTo(520+154*s,638,510+153*s,633);
    g.quadraticCurveTo(473+138*s,614,444+120*s,592);
    g.quadraticCurveTo(392+84*s,550,360,466);
    g.fillStyle='rgba(70,31,22,.37)';g.fill();g.restore();
  }
  let turnHead;
  // Each side lock has two joints. The roots follow the head rigidly, then
  // weights fall off down the strand to meet the stationary coat at y=684.
  function sideLocks(g,p) {
    for(const [x,w] of [[188,190],[646,207]]) {
      const middle=x+w/2;
      const map=(y)=>{
        const weight=step(y,684,460),a=p.roll*weight;
        const c=Math.cos(a),s=Math.sin(a);
        return {x:517+p.dx*weight+(middle-517)*c-(y-528)*s,
          y:528+p.dy*weight+(middle-517)*s+(y-528)*c,a};
      };
      let start=map(456);
      for(let y=456;y<684;y+=12) {
        const end=map(y+12),a=(start.a+end.a)/2;
        // Widen at the lower lock, where both painted tips cross the
        // vertical temple cut before meeting the unmodified coat.
        const extra=36*step(y,526,632),offset=x===188?0:-extra;
        g.save();
        g.transform(Math.cos(a),Math.sin(a),(end.x-start.x)/12,(end.y-start.y)/12,start.x,start.y);
        g.drawImage(front,x+offset,y-2,w+extra,16,-w/2+offset,-2,w+extra,16);
        g.restore();start=end;
      }
    }
  }
  // Prepare the reference lower half once. Map the pale green coat to the
  // grey-white of the upper study without recoloring the hands, legs or shoes.
  const under=document.createElement('canvas');
  under.width=uniform.width;under.height=uniform.height;
  const ink=under.getContext('2d',{willReadFrequently:true});ink.drawImage(uniform,0,0);
  const src=ink.getImageData(290,700,419,750), u=src.data;
  for(let i=0;i<u.length;i+=4) {
    if (u[i+1]<=u[i] || u[i]<60 || !u[i+3])continue;
    const light=Math.max(0,Math.min(1,(u[i]-164)/74));
    u[i]+=2-7*light;u[i+1]-=5+4*light;u[i+2]+=4-8*light;
  }
  ink.putImageData(src,290,700);
  const leftArm='M288 708H395Q364 862 356 952L348 1050H289Z';
  // The opposite arm and fingertips are printed onto the original coat.
  // Remove them along the outer pocket edge, retaining the asymmetric hem.
  const rightArm='M597 708H707V1066H642L628 937Q620 804 597 708Z';
  const coat=patch(under,287,708,420,736,null,c=>{
    c.globalCompositeOperation='destination-out';c.fill(new Path2D(leftArm));
    c.fill(new Path2D(rightArm));
    c.fillRect(367,1437,248,9);
    // Hide tights below the uneven hem; they are reinserted as two layers.
    c.fill(new Path2D('M380 1422Q405 1441 445 1437L446 1450H380ZM532 1435Q574 1428 603 1427V1447H532Z'));
    c.globalCompositeOperation='destination-over';
    fill(c,'M391 736Q368 878 357 948L349 1044L384 1051L421 867V736Z','#a6aab0');
    fill(c,'M398 737L375 856L354 1023L361 1078H421V735Z','#e9eaeb');
    fill(c,'M599 735Q623 820 631 948L641 1066L610 1067L578 800V735Z','#a6aab0');
    fill(c,'M594 735Q620 844 636 1042L635 1078H574V735Z','#e9eaeb');
  },true);
  const shins=[
    patch(under,373,1402,108,478,'M381 1415L443 1426L480 1878H373Z'),
    patch(under,520,1402,94,478,'M534 1426L601 1422L610 1877H520Z')
  ];
  // The fixed stance is baked once. No limb or upper-body movement can
  // change the position of either sole.
  const bottom=patch(under,287,708,420,1172,null,c=>{
    c.clearRect(287,708,420,1172);
    shins.forEach(layer=>layer(c));coat(c);
  });
  function lower(g) {
    g.save();g.translate(X,Y);g.scale(S,S);
    g.imageSmoothingQuality='low';bottom(g);g.restore();
  }
  // The half-length camera opens just enough to show both elbows. Carry
  // the original pocket seams and placket down past the bottom of front.png.
  function waist(g){
    const cloth='M235 1533H778Q818 1680 838 1860L857 2032H152L174 1860Q192 1710 235 1533Z';
    fill(g,cloth,'#e9eaeb');
    fill(g,'M235 1534L280 1534L220 1566L225 1604L198 1732Z M778 1534H735L789 1562L796 1630L814 1688Z','#a6aab0');
    fill(g,'M503 1641L456 1729L482 1659Z M528 1656L560 1706L535 1644Z','#adb0b6');
    g.strokeStyle='#201d21';g.lineWidth=2.1;
    g.stroke(new Path2D('M235 1534Q192 1710 174 1860L152 2032M778 1534Q818 1680 838 1860L857 2032M281 1534L228 1560M736 1534L785 1559M537 1533L542 2032'));
    g.beginPath();g.ellipse(510,1648,16.5,18,-.14,0,2*PI);g.fillStyle='#eeeef0';g.fill();g.stroke();
  }
  function labTorso(g,full){
      // Clip out both original sleeves, following each shoulder separately.
      // The lapels, long front lock, face and buttons stay in their own space.
      g.save();
      g.beginPath();g.moveTo(0,0);g.lineTo(1024,0);g.lineTo(1024,795);
      g.lineTo(888,815);g.lineTo(868,836);g.quadraticCurveTo(849,930,790,1020);
      g.bezierCurveTo(796,1083,775,1187,758,1251);
      g.lineTo(744,1376);g.lineTo(760,1435);g.lineTo(786,1580);
      g.lineTo(228,1580);g.lineTo(252,1435);g.lineTo(272,1376);g.lineTo(263,1240);
      g.bezierCurveTo(255,1170,227,1095,239,1004);
      g.quadraticCurveTo(183,929,164,836);g.lineTo(144,815);g.lineTo(0,795);g.closePath();g.clip();
      if(full) {
        g.save();
        // Use the reference's pair of pockets below the seam.
        g.beginPath();g.rect(0,0,1024,1435);
        g.clip();torso(g);g.restore();
        g.save();
        fill(g,'M299 1419L394 1347L365 1437L338 1488L294 1488Z','#a6aab0');
        fill(g,'M616 1345L718 1425L722 1480L701 1480L661 1436Z','#a6aab0');
        g.restore();
      }else torso(g);
      g.restore();
  }
  function character(g,p,art) {
    const zoom=art==='front'?(p.frontScale||1):1;
    const full=art==='full',isClassic=p.outfit==='classic'&&classic;
    g.save();g.translate(0,p.drop);
    if(zoom<1){g.translate(509,0);g.scale(zoom,zoom);g.translate(-509,0)}
    if(isClassic&&(full||zoom<1))classic.lower(g,p);
    else if(full)lower(g);
    // Breathing expands the upper ribcage around a fixed waist.
    const b=1+p.breath*.0018+p.bow*.008,v=1+p.breath*.0032+p.shoulder;
    g.translate(512,1510);g.transform(b,0,p.sway,v,0,0);g.translate(-512,-1510);
    if(art==='folded'&&!isClassic)foldedPose(g,p);
    else {
      if(isClassic)classic.torso(g,p);
      else {if(zoom<1)waist(g);labTorso(g,full)}
      const turning=Math.abs(p.yaw)+Math.abs(p.lockYaw)>.0001;
      jawShadow(g,p);
      if(!turning)sideLocks(g,p);
      g.save();pivot(g,700,706,p.hair);hair(g);g.restore();
      g.save();
      // Let the neck anchor travel with the shoulders, but undo their
      // local stretch and shear before painting the face and eye layers.
      g.translate(517+p.dx,528+p.dy);
      g.transform(1/b,0,-p.sway/(b*v),1/v,0,0);
      g.rotate(p.roll);g.translate(-517,-528);
      if(turning){
        turnHead??=makeHeadTurn(front,head,sideLocks,face);
        turnHead(g,p);
      }else {head(g);face(g,p)}
      g.restore();
      if(art==='folded'&&isClassic)classic.folded(g,p);
      else hand(g,p);
    }
    g.restore();
  }
  Object.defineProperty(character,'travel',{value:hand.travel});
  return character;
}
