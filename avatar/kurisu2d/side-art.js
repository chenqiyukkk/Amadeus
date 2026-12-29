// T03, original 997 x 1937 transparent profile. All landmarks are in source
// pixels. The host owns displacement, time and the final left/right mirror.
(function () {
  'use strict';
  const line = '#060605';
  const limit = (x, lo, hi) => Math.min(hi, Math.max(lo, x));
  const ease = f => { const t = limit(f, 0, 1); return t*t*(3-2*t); };

  function shape(g, path, color, width = 0) {
    const p = new Path2D(path);
    if (color) { g.fillStyle = color; g.fill(p); }
    if (width) {
      g.strokeStyle = line;
      g.lineJoin = 'round';
      g.lineWidth = width;
      g.stroke(p);
    }
  }

  // The support is the lowest point of the rotated *sole*, not the ankle.
  // These samples trace the lower envelope of the original green slipper.
  const sole = [[390,1861],[394,1867],[402,1869],[414,1871],[442,1872],
    [450,1872],[506,1871],[534,1869],[558,1866],[566,1863],[570,1861]];
  function leg(x, up, bob, weight) {
    const roll = -limit(x / 205, -1, 1) * (x > 0 ? .44 : .22) * ease(up / 45) * weight;
    const sin = Math.sin(roll), cos = Math.cos(roll);
    let depth = 0;
    for (const [u,v] of sole) depth = Math.max(depth, (u-513)*sin + (v-1773)*cos);
    const ax = 519 + x, ay = 1871 - up - depth;
    const hx = 519, hy = 914 + bob;
    // The hidden thigh and shin meet at a forward-facing knee. The reference
    // is drawn with a straight leg. Ease in knee flexion as the heel lifts.
    const dx = ax - hx, dy = ay - hy;
    const span = Math.hypot(dx, dy);
    const length = Math.max(span, 858 + 25 * weight);
    const bend = Math.sqrt(Math.max(0, length*length - span*span)) * .5 *
      (.23 + .77*ease(up / 54));
    // Let part of the flexion go into depth. A perfectly planar leg would
    // push the knee all the way through the front panel at mid-swing.
    const kx = Math.max(342 + .18*Math.min(0, dx), hx + dx*.5 - bend*dy/span);
    const ky = hy + dy*.5 + bend*dx/span;
    return { ax, ay, kx, ky, roll, up };
  }

  window.makeSideArt = function makeSideArt(image, portraitColors = false) {
    const cloth = portraitColors ? '#e9eaeb' : '#eef3ef';
    const shade = portraitColors ? '#a6aab0' : '#a4afac';
    // Crop once. In particular, never draw the original arm a second time
    // under its moving cutout. Only the normally occluded cloth is filled in.
    function layer(x, y, width, height, paint) {
      const canvas = document.createElement('canvas');
      canvas.width = width; canvas.height = height;
      const c = canvas.getContext('2d');
      c.translate(-x, -y);
      const copy = path => {
        c.save();
        c.clip(new Path2D(path));
        c.drawImage(image, x, y, width, height, x, y, width, height);
        c.restore();
      };
      paint(c, copy);
      return { canvas, x, y, width, height };
    }
    function shadowed(part, alpha) {
      return layer(part.x, part.y, part.width, part.height, c => {
        c.drawImage(part.canvas, part.x, part.y);
        c.globalCompositeOperation = 'source-atop';
        c.fillStyle = 'rgba(23,17,23,' + alpha + ')';
        c.fillRect(part.x, part.y, part.width, part.height);
      });
    }
    function place(g, part, y = part.y, bottom = part.y + part.height) {
      g.drawImage(part.canvas, 0, y-part.y, part.width, bottom-y, part.x, y, part.width, bottom-y);
    }

    const hair = layer(484, 314, 202, 521, (c, copy) => {
      shape(c, 'M522 332Q568 407 603 460Q652 677 591 801Q605 734 531 633L499 396Z', '#2d130d');
      copy('M521 315H685V834H593Q589 664 584 461Q570 425 558 417Q533 393 521 315Z');
    });
    const body = layer(354, 114, 274, 967, (c, copy) => {
      // Back seam, armhole and reverse of the hip pocket hidden by T03's sleeve.
      shape(c, 'M491 420Q540 379 566 432Q591 471 579 556Q566 671 590 822L625 1069H423L424 603Z', cloth, 2);
      shape(c, 'M474 491Q552 583 564 529Q573 750 594 863Q603 937 616 999L603 1037Q568 956 535 887L490 789L455 675Z', shade);
      shape(c, 'M472 495Q504 549 500 579L457 642L443 581Z', cloth);
      shape(c, 'M443 793Q480 817 546 844L546 878Q491 857 440 823Z', cloth, 2);
      shape(c, 'M501 826L545 844V876L519 864Z', shade);
      copy('M354 117H606V342H528Q535 391 558 419L536 428L504 460L474 477Q488 522 500 544L505 580L513 682L511 826L511 868L508 895L511 938L522 970L525 994L541 1034L555 1066H615L615 1042L622 1030V1080H354Z');
      // Preserve the outer silhouette below the cuff, leaving no finger shadow.
      shape(c, 'M540 1020L585 1066L617 1017L624 1074H539Z', cloth);
      shape(c, 'M543 926L605 937L617 1011L595 1043Z', shade);
      shape(c, 'M575 554Q571 666 588 822Q608 937 625 1078', null, 2);
    });
    const skirt = layer(366, 1062, 313, 427, (c, copy) => {
      copy('M366 1062H679V1471H580L556 1476Q514 1481 469 1474L428 1467H366Z');
      shape(c, 'M493 1476Q536 1481.5 571 1473', null, 1.85);
    });

    // The near sleeve and its hand are a single continuous drawing. The far
    // sleeve is occluded in T03, so reuse the same cutout in the coat's shadow.
    const arm = layer(481, 426, 124, 640, (c, copy) => {
      copy('M498 514Q510 458 529 450L539 438L550 437Q575 443 584 466L590 687L588 809L588 925L582 929L581 935L580 938Q591 982 591 1023L587 1027L586 1047L583 1048L582 1058L575 1059L563 1023L565 1053L559 1053L546 1026L542 1028L538 1007Q517 976 532 937L527 935L525 929L512 927Q517 842 516 758L519 694Q514 612 503 543Z');
      shape(c, 'M528 451Q505 477 498 514L506 561', null, 1.7);
    });
    const farArm = shadowed(arm, .18);
    const shin = layer(451, 1290, 107, 505, (c, copy) => {
      // Continue the stocking under the coat so its top cannot be exposed
      // when the hem lifts. The visible calf remains the original painting.
      shape(c, 'M467 1297L547 1297Q539 1434 542 1513L535 1589L488 1572L476 1473Z', '#1b1716', 2);
      copy('M466 1484H542L542 1514L536 1598L531 1660L531 1739L530 1773C530 1795 493 1795 492 1773L470 1735Z');
    });
    const shoe = layer(382, 1749, 198, 130, (c, copy) => {
      copy('M492 1774Q513 1753 530 1774Q534 1797 541 1818L543 1843Q562 1846 574 1852L577 1878H385V1840L416 1830Q447 1811 481 1807L487 1806Z');
    });
    const farShin = shadowed(shin, .52), farShoe = shadowed(shoe, .37);

    function drawLeg(c, foot, near) {
      const { ax, ay, kx, ky, roll } = foot;
      c.save();
      c.translate(ax, ay);
      c.rotate(Math.atan2(kx-ax, ay-ky));
      c.scale(1, Math.hypot(ax-kx, ay-ky)/428);
      c.translate(-513, -1773);
      place(c, near ? shin : farShin);
      c.restore();
      c.save();
      c.translate(ax, ay);
      c.rotate(roll);
      c.translate(-513, -1773);
      place(c, near ? shoe : farShoe);
      c.restore();
    }

    function drawArm(c, near, swing, trail, w) {
      const part = near ? arm : farArm;
      const a = (near ? swing : -swing);
      c.save();
      c.translate(near ? 536 : 502, near ? 468 : 463);
      c.rotate(.311*a);
      c.translate(-536, -468);
      place(c, part, 426, 702);
      // Shear about an invariant elbow row. This keeps the original outline
      // continuous across the elbow even when the wrist trails the upper arm.
      const k = -.072*w - .146*Math.max(0, a) + (near ? trail : -trail)*.046;
      const sy = Math.sqrt(1 - k*k);
      c.transform(1, 0, k, sy, -700*k, 700*(1-sy));
      place(c, part, 699);
      c.restore();
    }

    // Separate front and rear fabric panels along a plain part of the coat.
    // Their roots remain locked together. Span the opening with a curved hem.
    function drawSkirt(c, front, back, lift, billow) {
      const top = 1065, cut = 519, h = 412;
      const a = cut + front, b = cut + back;
      c.beginPath();
      c.moveTo(cut-7, top);
      c.lineTo(a-6, top+h-lift);
      c.quadraticCurveTo((a+b)*.5, top+h+billow, b+6, top+h-billow*.25);
      c.lineTo(cut+7, top);
      c.closePath();
      c.fillStyle = cloth;
      c.fill();
      c.beginPath();
      c.moveTo(a-5, top+h+1-lift);
      c.quadraticCurveTo((a+b)*.5, top+h+billow, b+5, top+h+1-billow*.25);
      c.strokeStyle = line; c.lineWidth = 2; c.stroke();
      for (const left of [true, false]) {
        const dx = left ? front : back, dy = left ? -lift : -billow*.25;
        const x = left ? skirt.x : cut, width = left ? cut-x : skirt.x+skirt.width-x;
        c.save();
        c.translate(0, top);
        c.transform(1, 0, dx/h, 1+dy/h, 0, 0);
        c.drawImage(skirt.canvas, x-skirt.x, 0, width, skirt.height,
          x, skirt.y-top, width, skirt.height);
        c.restore();
      }
    }

    return function drawSide(ctx, p = {}) {
      const w = limit(p.weight ?? 1, 0, 1);
      const bob = p.bob || 0, phase = Math.PI*2*(p.phase || 0);
      const near = leg(p.nearX || 0, p.nearUp || 0, bob, w);
      const far = leg(p.farX || 0, p.farUp || 0, bob, w);
      const split = limit((near.ax-far.ax)/410, -1, 1);
      const swing = split * w;
      const trail = limit((near.up-far.up)/80, -1, 1) * w;
      const rise = Math.max(near.up, far.up)/80;
      const width = Math.abs(split);
      const lift = (8 + 21*width + 35*rise)*w;
      const panelScale = portraitColors ? .912 : 1;
      const cutY = 1065 + (1439 - lift - 1065)*panelScale;
      // Both concealed ends remain inside the *moving* fabric, including
      // when both feet cross, and when the leading ankle descends early.
      const frontOf = f => f.ax + (f.kx-f.ax)*(f.ay-bob-cutY)/(f.ay-f.ky) - 52;
      const clearance = (Math.min(frontOf(near), frontOf(far))-388)*412*panelScale/(cutY-1065);
      const front = Math.min(-(33 + 62*width + 68*rise)*w, clearance);
      const back = (21 + 45*width + 13*Math.sin(phase*2))*w;
      ctx.save();
      ctx.save();
      ctx.beginPath();
      ctx.rect(0, cutY+bob, 997, 600);
      ctx.clip();
      drawLeg(ctx, far, false);
      drawLeg(ctx, near, true);
      ctx.restore();
      ctx.translate(0, bob);
      // Pitch the ribcage slightly over the leading step. The lower coat
      // meets this shear at its fixed seam, leaving the stance unchanged.
      ctx.save();
      ctx.translate(0,1065);ctx.scale(1,panelScale);ctx.translate(0,-1065);
      drawSkirt(ctx, front, back, lift, (4+6*rise)*w);
      ctx.restore();
      const lean = (.011 + .004*Math.sin(phase*2-.55))*w;
      ctx.transform(1, 0, lean, 1, -lean*1065, 0);
      drawArm(ctx, false, swing, trail, w);
      ctx.save();
      const lag = (.063 + .032*Math.sin(phase*2-.9) + .017*split)*w;
      ctx.transform(1, 0, lag, 1, -lag*342, 0);
      place(ctx, hair);
      ctx.restore();
      place(ctx, body, 114, 1067);
      drawArm(ctx, true, swing, trail, w);
      ctx.restore();
    };
  };
})();

// Original reference layers, retained for isolated gait comparisons only.
function makeWalkLayers(art) {
  if(!art.profile||typeof makeSideArt!=='function')return null;
  const profile=makeSideArt(art.profile);
  const quarter=art.quarter;
  return (g,p)=>{
    g.save();g.translate(509,0);
    if(p.direction>0)g.scale(-1,1);
    g.translate(-509,0);
    if(p.facing==='quarter'&&quarter){
      const scale=4301/928;
      g.translate(509,4316);g.scale(scale,scale);
      g.drawImage(quarter,-320,-976);
    }
    else{
      g.translate(509,4316);g.scale(profileScale,profileScale);g.translate(-519,-1871);
      profile(g,p);
    }
    g.restore();
    return {x:-108,y:984};
  };
}
