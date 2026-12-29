(() => {
  'use strict';

  // Paths follow the three skin silhouettes on the supplied 1536×1024 board.
  // Keep the white backing, reference sleeves and phone out of the composite.
  // Vector masks also work when opaque file:// origins forbid pixel readback.
  const poses = {
    wave: {
      wrist: [378, 382], scale: .625, a: [323, 386], b: [433, 379],
      edge: `M323 386 C300 354 297 315 280 258
        C273 237 212 169 203 140 C198 124 211 124 222 134
        C245 154 258 182 299 222 Q309 231 316 216
        C312 187 274 95 269 66 C265 45 277 42 286 51
        C306 70 327 158 347 194 Q358 203 358 187
        C355 145 347 88 340 50 C330 -3 358 4 366 37
        C376 64 386 150 394 183 Q400 191 408 181
        C415 140 419 102 423 61 C429 13 450 19 452 52
        C454 83 443 162 445 192 L451 230 Q458 252 464 261
        C476 267 496 235 503 221 C520 189 563 177 574 191
        Q576 195 566 202 C532 231 515 268 501 298
        L472 340 Q456 365 433 379`,
    },
    raise: {
      wrist: [1086, 376], scale: .68, a: [1033, 382], b: [1140, 370],
      edge: `M1033 382 C1021 351 1015 315 1006 282
        C1002 262 1021 250 1020 235 Q1021 219 1040 210
        C1046 206 1042 185 1061 182 L1087 175
        C1097 169 1105 134 1115 113 C1130 81 1131 48 1145 20
        C1152 6 1163 17 1164 39 C1166 81 1139 152 1135 181
        L1144 199 C1166 215 1200 202 1195 236 L1191 284
        Q1166 356 1140 370`,
    },
    palm: {
      wrist: [1196, 784], scale: .59, a: [1156, 845], b: [1236, 724],
      edge: `M1156 845 Q1118 850 1073 860
        Q1064 863 1037 853 L949 837 Q931 832 916 815
        C891 806 883 801 872 792 L802 746
        C792 740 807 723 846 733 L817 717
        C804 708 827 690 872 706 L947 730 L1004 735 L1051 723
        L1096 702 Q1105 692 1062 679 C1010 680 982 627 1005 628
        C1020 623 1064 641 1075 641 C1124 659 1162 655 1191 677
        Q1210 689 1236 724`,
    },
  };

  // Bake local wrist-centred sprites once, matching the portrait's cooler skin.
  function cut(image, pose) {
    const layer = document.createElement('canvas');
    layer.width = layer.height = 640;
    const g = layer.getContext('2d');
    const [x, y] = pose.wrist;
    const ox = pose === poses.palm ? 480 : 280;
    const oy = pose === poses.palm ? 305 : 450;
    g.translate(ox - x, oy - y);
    const path = new Path2D(pose.edge);
    g.save();
    g.clip(path);
    g.drawImage(image, 0, 0, 1536, 1024);
    g.fillStyle = 'rgba(181,196,222,.18)';
    g.fill(path);
    g.restore();
    g.lineJoin = 'round';
    g.lineWidth = 2.15;
    g.strokeStyle = '#382322';
    g.stroke(path);
    const local = ([u, v]) => [(u - x) * pose.scale, (v - y) * pose.scale];
    return { layer, ox, oy, scale: pose.scale, a: local(pose.a), b: local(pose.b) };
  }

  const ink = '#231c20';
  function patch(g, d, color, width = 0) {
    const path = new Path2D(d);
    g.fillStyle = color;
    g.fill(path);
    if (width) {
      g.strokeStyle = ink;
      g.lineWidth = width;
      g.stroke(path);
    }
  }

  // The sleeve is sewn to the same two points as the near shoulder seam
  // on front.png. The elbow and cuff are projected separately, so a flex
  // toward the viewer foreshortens the sleeve without moving its shoulder.
  function upper(g,x,y,flex,atLeftSeam=false) {
    const side=x-83, inside=x+80;
    const cloth=g.createLinearGradient(side,1330,inside,1330);
    cloth.addColorStop(0,'#e6e8ea');cloth.addColorStop(.48,'#ecedef');cloth.addColorStop(1,'#dee0e3');
    const flare=ease((80-x)/242);
    const anchor=atLeftSeam?'159 830':'164 836';
    if(atLeftSeam)patch(g,'M159 830L170 831L186 904L150 855Z','#e9eaeb');
    const outer='M'+anchor+' C'+(127-30*flare)+' '+(874+51*flare)+' '+(side+22+39*flare)+' '+(y-208)+' '+side+' '+(y-75)+
      ' Q'+(side-7)+' '+(y-44)+' '+(side-2)+' '+(y-29)+' Q'+(side-12)+' '+(y+12)+' '+(x-73)+' '+(y+25);
    const bottom=' Q'+x+' '+(y+93)+' '+(inside+2)+' '+(y+15);
    const inner=' C'+(inside+11)+' '+(y-34)+' '+(inside+7+18*flare)+' '+(y-74)+' '+(inside+9+40*flare)+' '+(y-110)+
      ' C'+(inside+5+104*flare)+' '+(y-235)+' '+(229-85*flare)+' 1115 240 1005 Q190 926 '+anchor;
    const shape=new Path2D(outer+bottom+inner);
    g.fillStyle=cloth;g.fill(shape);
    g.save();g.clip(shape);
    g.save();g.globalAlpha=1-flare;
    patch(g,'M166 855Q207 956 235 991L225 912L252 953L315 1240L'+(inside+22)+' '+(y+49)+
      ' L'+(side+25)+' '+(y+43)+' L'+(side+45)+' '+(y-135)+' L'+(x+40)+' '+(y-57)+
      ' Q'+(x+24)+' '+(y-209)+' '+(x-13)+' '+(y-312)+' L'+(x+32)+' '+(y-192)+
      ' Q'+(x+25)+' '+(y-321)+' 185 962 L223 1047Z','#a6aab0');
    g.restore();
    if(flare){
      g.save();g.globalAlpha=flare;
      g.translate(174,836);g.transform(1,0,(x-174)/628,(y-836)/628,0,0);
      patch(g,'M-5 7L32 103L68 158L11 137L74 225L51 201L32 382L16 321L28 510L-36 435L8 558L-62 617L-28 699H201L212 126Z','#a6aab0');
      patch(g,'M-88 390L-37 479L-68 453L-84 542Z','#c0c3c9');
      g.restore();
    }
    patch(g,'M'+(side-8)+' '+(y-84)+'l45 -64 -36 117 2 37 -32 -20Z','#c1c4c8');
    g.restore();
    g.strokeStyle=ink;g.lineWidth=1.8;g.stroke(new Path2D(outer+' M'+(inside+2)+' '+(y+15)+inner));
    g.save();g.globalAlpha=flex;
    g.stroke(new Path2D('M'+(x-73)+' '+(y+25)+bottom));g.restore();
  }

  function forearm(g,length,fold,angle){
    // Cuff at the origin. A continuous outer silhouette wraps the elbow
    // once the forearm comes in front of the upper arm.
    const side=Math.cos(angle),cap=568/length;
    const cloth=g.createLinearGradient(-80,0,80,0);
    cloth.addColorStop(0,'#e3e5e8');cloth.addColorStop(.48,'#ecedef');cloth.addColorStop(1,'#e6e8eb');
    g.save();
    g.scale(1,length/568);
    const a='M-69 1 Q-80 81 -77 143 C-80 264 -99 418 -88 500 Q-97 541 -85 578';
    const b='C-82 '+(568+54*cap)+' -44 '+(568+81*cap)+' -3 '+(568+83*cap)+' Q61 '+(568+85*cap)+' 82 592';
    const c='Q94 564 87 533 Q94 501 86 466 C98 401 76 214 73 86 Q76 23 68 1';
    const shell=new Path2D(a+' '+b+' '+c+'Z');
    g.fillStyle=cloth;g.fill(shell);
    g.save();g.clip(shell);
    // A plain continuation while hanging. The darker fold develops only
    // as the bent sleeve begins to overlap the upper arm.
    g.save();g.globalAlpha=fold*.85;g.fillStyle='#aaadb4';
    g.fillRect(-110,593,220,100*cap);g.restore();
    // Shift the key shadow gradually as the forearm turns past horizontal.
    const turn=ease((side+.5));
    for(const direction of [-1,1]){
      const alpha=direction===1?turn:1-turn;
      if(!alpha)continue;
      g.save();g.scale(direction,1);g.globalAlpha=alpha;
      patch(g,'M0 2L103 2L124 705L-9 703L14 607L36 575L51 482Q47 389 28 280L-10 236L42 266Q38 203 -35 94L49 159L31 89Z','#a6aab0');
      g.globalAlpha=alpha*fold;
      patch(g,'M-52 578Q-4 611 39 591L-28 486L50 542L60 674L-15 663Z','#a6aab0');
      g.globalAlpha=alpha*fold;
      patch(g,'M-90 501L-59 461Q-74 517 -56 552L-94 536Z M38 540L7 422L76 514Z','#b3b7bd');
      g.restore();
    }
    patch(g,'M-79 56Q0 89 72 51L72 107L40 122L-73 77Z','#babdc2');
    g.restore();
    g.strokeStyle=ink;g.lineWidth=1.8;
    g.stroke(new Path2D(a+' M82 592 '+c));
    g.save();g.globalAlpha=fold;g.stroke(new Path2D('M-85 578 '+b));g.restore();
    g.restore();
    patch(g,'M-69 6 C-67 -35 -18 -42 37 -23 Q69 -15 69 9 Q13 55 -69 6Z','#797780',1.65);
  }

  function cuff(g){
    patch(g,'M-69 4 Q-43 32 -4 26 Q42 21 68 -1 L74 58 Q26 94 -76 65Z','#f5f5f7',1.65);
    patch(g,'M-68 9 Q-49 32 6 27 Q-24 50 -73 60Z','#ced0d6');
    patch(g,'M67 3L72 56L38 69L46 43Z','#aaaeb7');
    patch(g,'M-76 66Q18 91 74 58L74 72Q0 100 -76 66Z','#afb1b9');
    patch(g,'M39 48a5 5 0 1 1 0 .01','#e7e8ec',1.2);
  }

  function relaxed(g){
    // Profile of the hanging hand, following the resting T02 silhouette.
    patch(g,'M-42 34L-38 -45Q-44 -92 -32 -131L-20 -174Q-13 -193 -6 -185L-2 -193Q5 -208 11 -199Q19 -210 23 -196L27 -185Q36 -192 39 -167L42 -98Q44 -67 34 -27L34 33Z','#ecd8ca',1.9);
    patch(g,'M-35 25L-35 -50L-24 -92Q-14 -62 17 -33L34 -15L34 24Z','#c39e90');
    patch(g,'M-36 -71Q-42 -115 -28 -138L-8 -176Q2 -182 1 -165L-10 -128L9 -104Q-9 -121 -18 -134L-15 -108Z','#d7b5a6');
    g.lineWidth=1.65;g.strokeStyle='#5a3734';
    g.stroke(new Path2D('M-35 -119L-12 -161Q-2 -174 1 -161L-7 -128L8 -104M-6 -185L5 -153L8 -135M11 -199L19 -157M27 -185L31 -154'));
  }

  function fingers(g,art,rotation,spread,depth){
    const {layer,ox,oy,scale}=art;
    const c=Math.cos(rotation),s=Math.sin(rotation);
    const toWrist=([x,y])=>[(x*c-y*s)*spread,(x*s+y*c)*depth-27];
    const [ax,ay]=toWrist(art.a),[bx,by]=toWrist(art.b);
    const skin=g.createLinearGradient(-39,0,42,0);
    skin.addColorStop(0,'#e8cbb9');skin.addColorStop(.35,'#efd9ca');skin.addColorStop(.82,'#ecd6c8');skin.addColorStop(1,'#cb9f8c');
    patch(g,'M-41 38Q-41 6 '+ax+' '+ay+' L'+(.5*(ax+bx))+' '+(.5*(ay+by)-8)+' L'+bx+' '+by+' Q38 1 40 35Z',skin);
    g.strokeStyle=ink;g.lineWidth=1.7;
    g.stroke(new Path2D('M-41 38 Q-41 6 '+ax+' '+ay+' M'+bx+' '+by+' Q38 1 40 35'));
    g.save();g.translate(0,-27);g.scale(spread,depth);g.rotate(rotation);
    g.scale(scale,scale);g.drawImage(layer,-ox,-oy);g.restore();
  }

  const unit=x=>Math.max(0,Math.min(1,x||0));
  const ease=x=>{x=unit(x);return x*x*(3-2*x)};
  const mix=(a,b,t)=>a+(b-a)*t;
  // Report the wrist in backing-store pixels so offline checks can locate
  // the visible hand without estimating its position from the body centre.
  function marker(g,x,y,angle,flex,kind,frame) {
    const m=g.getTransform();
    const dx=Math.sin(angle),dy=-Math.cos(angle);
    g.canvas.__wrist={x:m.a*x+m.c*y+m.e,y:m.b*x+m.d*y+m.f,
      angle:Math.atan2(m.a*dx+m.c*dy,-(m.b*dx+m.d*dy)),flex,kind,frame};
  }

  // Invert the eased reach curve so a short, fast part of the wrist arc
  // cannot consume all finger drawings in one or two frames.
  const clock=x=>.5-Math.sin(Math.asin(1-2*unit(x))/3);

  function limb(p,kind,lift,carry,down,pulse,second){
    const cheering=kind==='cheer',holding=kind==='ponder',explaining=kind==='explain',shrugging=kind==='shrug';
    const wave=kind==='wave'||cheering,palm=kind==='palm'||explaining||shrugging;
    const roll=wave?pulse:0;
    const accent=kind==='raise'?pulse*lift:0;
    const arch=Math.sin(Math.PI*lift);
    const shoulder=unit(lift+.135*arch);
    const acknowledge=second?0:p.ack*(1-lift);
    // Elbow leads, then follows a narrower path back toward the rib cage.
    const elbowX=holding?22:cheering?-85:shrugging?-61:explaining?-31:palm?-51:-71;
    const elbowY=holding?-100:cheering?-117:shrugging?-60:explaining?-28:palm?39:-59;
    // Bring the elbows slightly toward the ribs at mid-sweep so neither
    // outstretched hand hits the edge of the narrow full-body backing store.
    const inward=cheering||shrugging?18:0;
    const ex=174+elbowX*shoulder+(inward+(down?15:-13))*arch+carry*47-15*acknowledge;
    const ey=1464+elbowY*shoulder+(down?18:3)*arch+carry*8-8*acknowledge;
    let goalX=palm?-44+151*carry:wave?-20+26*roll:15+9*accent;
    let goalY=palm?1212+79*carry-50*Math.sin(Math.PI*carry):wave?875-6*roll:873-15*accent;
    // All four start from the same wrist and elbow. The hand stays a
    // rigid cel as its target changes; no resampling of individual fingers.
    if(holding){
      goalX=343+6*pulse;goalY=811+5*pulse;
    }else if(explaining){
      goalX=-72-36*pulse;goalY=1070-33*pulse;
    }else if(shrugging){
      goalX=(second?-69:-61)-12*pulse;goalY=(second?1040:995)-24*pulse;
    }else if(cheering){
      goalX=(second?-13:-4)+33*roll;goalY=(second?825:793)-31*roll;
    }
    const restX=-79-12*acknowledge,restY=-581+5*acknowledge;
    const aimX=goalX-ex,aimY=ey-goalY;
    const start=Math.atan2(restX,restY),end=Math.atan2(aimX,aimY);
    const angle=mix(start,end,lift);
    const startLength=Math.hypot(restX,restY),endLength=Math.hypot(aimX,aimY);
    const radius=mix(startLength,endLength,lift);
    // Projection toward the viewer brings the wrist in front of the elbow.
    // Its angular velocity is independent of the length of that projection.
    const near=palm?.44:down?.345:.365;
    const len=radius*mix(1,near,Math.pow(arch,1.65));
    const wx=ex+Math.sin(angle)*len,wy=ey-Math.cos(angle)*len;
    const counter=(down?.21:-.19)*arch;
    const tilt=holding?.276-angle+.024*pulse:cheering?-.046+.22*roll:
      explaining?-1.405-angle+.085*pulse:shrugging?-1.325-angle+.092*pulse:
      wave?-.04+.155*roll:palm?-1.47-angle:.018-.05*accent;
    const twist=mix(-.22,tilt,palm?ease((lift-.21)/.79):lift)+counter;
    const time=clock(lift);
    const progress=unit(down?(time-.035)/.94:(time-.07)/.89);
    return {ex,ey,angle,len,wx,wy,twist,progress,
      depth:1-(palm?.085:.15)*arch,arch};
  }
  function prepareHandCels(art){
    // Older orbit fixtures only package the single original pose sheet.
    if(typeof handCels==='undefined'||!art)return null;
    const sets={raise:'point',palm:'offer',wave:'wave'};
    // Decode each cell once before the first idle frame. Group cells on
    // pages with transparent gutters to keep the GPU upload count bounded.
    // Neither holding a pose nor changing fingers needs to decode a PNG.
    const sprites=new Map(),pages=[];
    for(const clip of Object.values(handCels))for(const {name} of clip){
      if(sprites.has(name))continue;
      const i=sprites.size%16;
      if(i===0){
        const page=document.createElement('canvas');
        page.width=4*518;page.height=4*440;
        pages.push(page.getContext('2d'));
      }
      const ctx=pages.at(-1),x=i%4*518+3,y=Math.floor(i/4)*440+3;
      ctx.drawImage(art[name],0,0,512,434,x,y,512,434);
      sprites.set(name,{layer:ctx.canvas,x,y});
      delete art[name];
    }
    // Validate the wrist anchor on every sheet before publishing ready=true.
    for(const ctx of pages)if(!ctx.getImageData(259,423,1,1).data[3])
      throw Error('Incomplete wrist atlas');
    return (type,down,t)=>{
      const key=sets[type]+(down?'_down':'_up');
      const frames=handCels[key];
      const clock=down?1-t:t;
      let i=0;
      while(i<frames.length-1&&clock>=frames[i].end)++i;
      return {...sprites.get(frames[i].name),index:down?frames.length-1-i:i};
    };
  }

  function celHand(g,img,angle,depth,lift){
    // The new drawings include the wrist. Preserve their native ink up to
    // the seam and extend the concealed part underneath the narrow cuff.
    const size=.632,face=.91+.09*lift;
    const cs=Math.cos(angle),sn=Math.sin(angle);
    const joint=x=>[cs*x*face-5*sn,sn*x*face+5*cs-7];
    const [a,b]=joint(-37),[c,d]=joint(37);
    patch(g,'M-40 38 Q-40 18 '+a+' '+b+' L'+c+' '+d+' Q38 23 40 38Z','#edd5c5');
    g.strokeStyle='#402c2e';g.lineWidth=1.75;
    g.stroke(new Path2D('M-40 38Q-40 18 '+a+' '+b+' M'+c+' '+d+' Q38 23 40 38'));
    g.save();
    g.translate(0,-7);g.rotate(angle);g.scale(size*face,size*depth);
    // Trim empty source margins, leaving room for mipmap filtering to
    // sample transparency instead of the neighbouring sprite's wrist.
    g.drawImage(img.layer,img.x+12,img.y+18,488,416,-244,-402,488,416);
    g.restore();
  }

  window.makeHands=(image,art,classic)=>{
    const cels=prepareHandCels(art);
    const lab={upper,forearm,cuff};
    const layers=cels?null:{wave:cut(image,poses.wave),raise:cut(image,poses.raise),palm:cut(image,poses.palm)};
    const track=()=>({amount:0,kind:'raise',time:0,carry:0,down:false,pulse:0});
    const arms={left:track(),right:track()};
    let side='left';
    function pulse(p,kind,second){
      if(kind==='wave')return p.swing;
      if(kind==='raise')return p.accent;
      const t=p.armTime-(second?.115:0);
      if(kind==='cheer')return Math.sin((t-.69)*10.1)*ease((t-.54)/.35)*ease((2.17-t)/.4)*p.intensity;
      if(kind==='shrug')return Math.sin((t-.72)*6.1)*ease((t-.52)/.4)*ease((2.08-t)/.58)*p.intensity;
      if(kind==='explain')return Math.sin((t-.75)*5.76)*ease((t-.58)/.4)*ease((2.21-t)/.48)*p.intensity;
      if(kind==='ponder')return Math.sin((t-.96)*4.17)*ease((t-.78)/.4)*ease((2.31-t)/.6)*p.intensity;
      return 0;
    }
    function drawHands(g,p,arm,kind,request,carry,second) {
      const dt=Math.min(.14,Math.max(0,p.time-arm.time));arm.time=p.time;
      // For an interrupted gesture, put the current hand away before starting
      // the next one. All sequences share the same relaxed wrist at frame 0.
      if(arm.amount>.015&&(kind!==arm.kind||request===0)){
        kind=arm.kind;request=carry=0;
      }
      const limit=dt*(request===0?2.15:3.45);
      const amount=Math.min(arm.amount+limit,Math.max(arm.amount-limit,request));
      if(amount!==arm.amount)arm.down=amount<arm.amount;
      if(!amount)arm.down=false;
      arm.amount=amount;arm.kind=kind;
      arm.pulse=request?pulse(p,kind,second):arm.pulse*Math.exp(-9*dt);
      arm.carry=Math.min(arm.carry+dt*3.45,Math.max(arm.carry-dt*3.45,carry));
      const type=kind==='ponder'?'raise':kind==='cheer'?'wave':
        kind==='shrug'||kind==='explain'?'palm':kind;
      const stance=kind==='hands_on_hips'&&window.hipRig;
      const rig=stance?stance.joints(arm===arms.right?'right':'left',amount,arm.down,p):
        limb(p,kind,amount,arm.carry,arm.down,arm.pulse,second);
      const {ex,ey,wx,wy,angle,len,twist,progress,depth}=rig;
      g.save();g.lineJoin=g.lineCap='round';
      const fabric=p.outfit==='classic'&&classic||lab;
      fabric.upper(g,ex,ey,ease((amount-.10)*2.4),!!stance&&arm===arms.left&&fabric===lab);
      g.translate(wx,wy);g.rotate(angle);
      if(!stance||amount<.28)fabric.forearm(g,len,ease((amount-.12)*2.9),angle);
      if(stance&&amount>.015){
        g.save();g.globalAlpha*=ease((amount-.015)/.265);
        window.hipRig.sleeve(g,len,fabric===classic);g.restore();
      }
      const hip=type==='hands_on_hips';
      const selected=cels?.(hip?'raise':type,hip?false:arm.down,hip?0:progress);
      if(hip){
        const turn=ease((amount-.12)/.57);
        const back=ease((turn-.31)/.34),width=.55+.45*Math.abs(2*turn-1);
        if(back<1){
          g.save();g.globalAlpha*=1-back;g.scale(width,1);
          if(selected)celHand(g,selected,twist,depth,amount);else relaxed(g);
          g.restore();
        }
        if(stance&&back>0){
          g.save();g.globalAlpha*=back;
          patch(g,'M-35 35Q-31 4 -25 -12L21 -21Q36 1 36 35Z','#e7c8b7');
          window.hipRig.fingers(g,rig,width,amount);
          g.restore();
        }
        // A turned hand has one transition between the resting cel and the
        // back of the illustrated hand. Report the actual visible state.
        marker(g,0,-7,twist,amount,type,back===0?0:back===1?2:1);
      }else if(selected){
        celHand(g,selected,twist,depth,amount);
        marker(g,0,-7,twist,amount,type,selected.index);
      }else{
        const turn=ease((amount-.19)/.59);
        if(turn<.20){
          g.save();g.rotate(twist);g.scale(1,1.075-turn*.78);relaxed(g);g.restore();
        }else{
          const width=ease((turn-.16)/.82);
          const rotation=type==='palm'?mix(.98,-angle+.025,width):twist;
          fingers(g,layers[type],rotation,mix(type==='palm'?.55:type==='wave'?.42:.68,1,width),.69+.31*width);
        }
        marker(g,0,-27,twist,amount,type,turn<.2?0:1);
      }
      fabric.cuff(g);g.restore();
    }

    // Cache the neutral limb at high resolution. Breathing and lean are
    // inherited from the torso transform, including on low-power idle ticks.
    function restLimb(outfit){
      const layer=document.createElement('canvas');
      const left=outfit==='classic'?-56:0,top=outfit==='classic'?772:812;
      const width=320-left,height=2300-top;
      layer.width=width*2;layer.height=height*2;
      const c=layer.getContext('2d');
      c.scale(2,2);c.translate(-left,-top);
      drawHands(c,{time:0,ack:0,outfit},track(),'raise',0,0,false);
      return g=>g.drawImage(layer,left,top,width,height);
    }
    const rest=restLimb('lab');
    let classicRest;
    // Reflect just the local sleeve and wrist around the two shoulder
    // seams. Both arms share one rest cache and the same finger atlas.
    function place(g,screenSide){
      if(screenSide==='right'){g.translate(shoulderSum,0);g.scale(-1,1)}
    }
    function render(g,p,which,kind,amount,carry,second){
      const arm=arms[which];
      g.save();place(g,which);
      if(arm.amount||arm.carry||amount||(!second&&p.ack>.0001))drawHands(g,p,arm,kind,amount,carry,second);
      else{
        arm.time=p.time;
        const a=Math.atan2(-79,-581);
        const inset=cels?7:27;
        marker(g,95+inset*Math.sin(a),2045-inset*Math.cos(a),a-.22,0,'raise',0);
        if(p.outfit==='classic'&&classic)(classicRest??=restLimb('classic'))(g);
        else rest(g);
      }
      g.restore();
      return g.canvas.__wrist;
    }
    function drawArms(g,p){
      const pickup=unit(p.reach+p.carry);
      const wanted=p.ack>0&&!p.lift&&!p.item&&!pickup?(p.respondRight?'right':'left'):p.hand;
      // Each wrist owns its own release trajectory. Switching the lead
      // while either is in flight would mirror an elbow across the torso.
      if(!arms.left.amount&&!arms.right.amount&&!arms.left.carry&&!arms.right.carry)side=wanted;
      p.renderedHand=side;
      const other=side==='left'?'right':'left';
      const kind=pickup?'palm':p.arm==='raise_hand'||p.arm==='none'?'raise':p.arm;
      const accept=side===wanted,wrists={};
      wrists[other]=render(g,p,other,kind,accept?p.secondLift:0,0,true);
      wrists[side]=render(g,p,side,kind,accept?Math.max(pickup,p.lift):0,accept?unit(p.carry):0,false);
      // The original __wrist remains the lead hand for existing observers.
      g.canvas.__wrists=wrists;
    }
    // The walking rig supplies joint positions, but uses the same sleeve,
    // resting wrist and cuff. No hand state is advanced by this path.
    Object.defineProperty(drawArms,'travel',{value(g,outfit,ex,ey,wx,wy,twist=-.22,depth=1){
      const fabric=outfit==='classic'&&classic||lab;
      const len=Math.hypot(wx-ex,ey-wy),angle=Math.atan2(wx-ex,ey-wy);
      const fold=ease((1-Math.min(1,len/586))*1.45);
      g.save();g.lineJoin=g.lineCap='round';
      fabric.upper(g,ex,ey,fold);
      g.translate(wx,wy);g.rotate(angle);fabric.forearm(g,len,fold,angle);
      if(cels)celHand(g,cels('raise',false,0),twist,depth,0);else relaxed(g);
      fabric.cuff(g);g.restore();
    }});
    return drawArms;
  };
})();
