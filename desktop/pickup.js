(() => {
  'use strict';
  if (window !== window.top || location.origin !== 'https://amadeus.invalid') return;
  // One-way overlay. Neither the DOM nor any frame callback is a capability to modify a file.
  const phases = new Set(['clear', 'preview', 'reach', 'store', 'stored', 'return', 'restore']);
  let phase = 'clear', start = 0, shortcut = false;
  window.addEventListener('amadeus:pickup', ({detail}) => {
    if (!phases.has(detail?.phase)) return;
    phase = detail.phase;
    shortcut = !!detail.shortcut;
    start = performance.now();
  });
  const clamp = t => Math.min(1, Math.max(0, t));
  const smooth = v => { const t = clamp(v); return t*t*(3-2*t); };
  const mix = (x,y,t) => x + (y-x)*t;
  const path = (g, d, fill, stroke, width = 1.2) => {
    const p = new Path2D(d);
    if (fill) { g.fillStyle = fill; g.fill(p); }
    if (stroke) { g.strokeStyle = stroke; g.lineWidth = width; g.stroke(p); }
  };
  const skin = '#f5dfd1', contour = '#37212b';
  function tile(g,x,y,s,angle,alert,held) {
    g.save();
    g.translate(x,y);
    g.rotate(angle);
    g.scale(s,s);
    const glint = alert ? '#ff977c' : '#79ebfb';
    g.shadowColor = glint;
    g.shadowBlur = held ? 5 : 13;
    const gloss = g.createLinearGradient(-25,-29,15,33);
    gloss.addColorStop(0, alert ? '#833941' : '#1389ab');
    gloss.addColorStop(1, '#0c2344');
    path(g,'M-18 -32 H18 Q32 -32 32 -18 V18 Q32 32 18 32 H-18 Q-32 32 -32 18 V-18 Q-32 -32 -18 -32Z',gloss,glint,1.65);
    g.shadowBlur = 0;
    path(g,'M-15 -18 Q-15 -21 -11 -21 H5 L16 -10 V17 Q16 21 12 21 H-12 Q-15 21 -15 17Z','#f1fbff');
    path(g,'M5 -21 V-10 H16 M-8 -3 H9 V0 H-8Z M-8 5 H6 V8 H-8Z',alert ? '#db746a' : '#2e7996');
    if (shortcut) path(g,'M-27 21 Q-26 9 -15 7 V2 L-5 11 -15 21 V15 Q-21 15 -27 25Z','#fff','#354363',1.6);
    g.restore();
  }
  // The wallpaper can draw the same synthetic tile at a fixed point before contact.
  if (location.pathname === '/wallpaper.html') window.amadeusTile = tile;
  function pocket(g) {
    path(g,'M512 406 L569 402 L573 449 L546 462 L518 454Z','#dce2eb','#5b6273');
    path(g,'M514 410 L570 406 L570 413 L515 417Z','#afbbca');
    path(g,'M510 404 L570 400 L571 409 L511 413Z','#f4f7fa','#4d5869');
    path(g,'M523 427 L561 424 M524 431 L544 430',null,'#b4bfcd');
  }
  function arm(g,rig,lift,carry,grip,inset) {
    // Rotated upper arm, elbow foreshortening and wrist angle in the supplied portrait's coordinates.
    const ex = mix(487,406,lift) + 17*carry, ey = mix(517,443,lift) + 49*carry;
    const a = mix(-3.00,-.325,lift);
    const r = 198 - 81*Math.sin(Math.PI*lift);
    const hx = mix(ex + r*Math.sin(a) + inset*lift, 540, carry);
    const hy = mix(ey - r*Math.cos(a), 418, carry) - 51*Math.sin(Math.PI*carry);
    const roll = Math.atan2(hx-ex, ey-hy);
    const len = Math.hypot(hx-ex,ey-hy);
    g.save(); g.clip(rig.hole); g.clearRect(398,310,135,490); rig.backHair(g); g.restore();
    g.save(); g.translate(495,336); g.rotate(Math.atan2(495-ex,ey-336)-.044);
    g.scale(1,Math.hypot(ex-495,ey-336)/181); g.translate(-495,-336); rig.upperArm(g); g.restore();
    g.save(); g.translate(ex,ey); g.rotate(roll);
    g.save(); g.scale(1.96, (len-46)/69); g.transform(1,0,.145,1,0,0);
    g.translate(-733,-247); rig.forearm(g); g.restore();
    g.translate(0,-len);
    if (grip < .08) {
      g.scale(1.66,1.66); g.translate(-743,-149); rig.palm(g);
    } else {
      // Close the palm behind the tile. The thumb and bent fingertips are drawn in front.
      path(g,'M-18 55 L-19 35 Q-35 8 -33 -23 L-23 -42 Q-14 -51 -4 -45 Q16 -49 27 -24 L31 8 Q30 21 17 35 L17 57 Q-1 61 -18 55Z',skin,contour);
      path(g,'M-18 38 Q-1 48 17 35 L17 55 Q0 59 -18 54Z','#dec5bd');
    }
    g.restore();
    return [hx,hy,roll];
  }

  window.amadeusPickupLayer = (g,p,rig) => {
    const data = document.body.dataset;
    if (phase === 'clear') {
      if (data.pickup && data.pickup !== 'clear') { data.pickup = 'clear'; data.itemVisible = 'false'; }
      return false;
    }
    const ms = performance.now()-start;
    const undo = phase === 'restore', failed = phase === 'return';
    let lift = 0, carry = 0, grip = 0, stored = phase === 'stored';
    if (phase === 'reach') {
      lift = smooth(ms/620);
      grip = smooth((ms-540)/165);
    } else if (phase === 'store') {
      carry = smooth(ms/855);
      lift = 1-smooth((ms-855)/535);
      grip = 1-smooth((ms-745)/140);
      stored = ms >= 855;
    } else if (failed) {
      carry = .31*Math.sin(Math.PI*smooth(ms/695));
      grip = 1-smooth((ms-680)/175);
      lift = 1-smooth((ms-800)/555);
    } else if (undo) {
      lift = smooth(ms/305)*(1-smooth((ms-950)/460));
      grip = smooth((ms-170)/135)*(1-smooth((ms-900)/100));
      carry = 1-smooth((ms-305)/635);
      stored = ms < 305;
    }
    const pocketReach = (undo && ms < 305) || (phase === 'store' && stored);
    // Fold the empty hand down the near side of the coat on release.
    const near = pocketReach ? lift : carry;
    const inset = Math.max(0, 315 - g.canvas.width/(2*Math.abs(g.getTransform().a)));
    g.save(); g.lineJoin = 'round';
    let palm;
    if (lift > .001) {
      palm = arm(g,rig,lift,near,grip,inset);
      p.lookX = -3.1*lift*(1-near); p.lookY = 1.9*lift;
    }
    if (!stored) {
      const travel = near;
      const size = 1-.44*travel;
      const x = mix(343+inset,540,travel), y = 248+188*travel-50*Math.sin(Math.PI*travel);
      g.save();
      if (travel>.64) { g.beginPath(); g.rect(0,0,1300,405); g.clip(); }
      tile(g,x,y,size,-.21*Math.sin(Math.PI*travel),failed,grip>.12);
      g.restore();
      if (palm && grip > .08) {
        g.save(); g.translate(x,y); g.scale(size,size); g.globalAlpha = grip;
        path(g,'M33 16 Q36 -3 24 -7 Q15 -10 16 2 L17 17 Q18 26 27 26',skin,contour);
        for (let j=0;j<3;j++) {
          g.save(); g.translate(-32,-17+j*14);
          path(g,'M0 12 Q-9 8 -3 0 Q3 -4 11 0 Q17 5 10 10 Q6 13 0 12Z',skin,contour);
          g.restore();
        }
        g.restore();
      }
    }
    pocket(g);
    if (phase === 'store' && ms>790 && ms<1360) {
      const t = (ms-790)/570;
      g.globalAlpha = Math.sin(t*Math.PI);
      for (let i=0;i<4;i++) {
        g.save(); g.translate(511+17*i,399-(23+i*7)*t);
        path(g,'M0 -7 L2 -2 L7 0 L2 2 L0 7 L-2 2 L-7 0 L-2 -2Z','#ffe397','#99611b',.65);
        g.restore();
      }
    }
    g.restore();
    data.pickup = phase;
    data.itemVisible = String(!stored);
    data.grasp = String(grip>.85);
    data.settled = String(!lift && !grip && phase !== 'reach' && (!undo || ms > 1000));
    return true;
  };
})();
