'use strict';

// Use the private pet's original coordinate system. The sprite atlas shipped
// in that project is only 192×208 per cell; work directly from the master PNGs.
// A local file canvas may be origin-tainted. No pixel readback is needed.
function buildPortrait(art, wave) {
  function cut(source, x, y, w, h, outline, underpaint) {
    const layer = document.createElement('canvas');
    layer.width = w;
    layer.height = h;
    const c = layer.getContext('2d');
    c.translate(-x, -y);
    c.clip(new Path2D(outline));
    if (source) c.drawImage(source, 0, 0);
    if (underpaint) underpaint(c);
    return g => g.drawImage(layer, x, y);
  }
  function paint(g, path, color, stroke, width = .75) {
    const shape = new Path2D(path);
    g.fillStyle = color;
    g.fill(shape);
    if (stroke) {
      g.lineWidth = width;
      g.strokeStyle = stroke;
      g.stroke(shape);
    }
  }
  function pivot(g, x, y, roll) {
    g.translate(x, y);
    g.rotate(roll);
    g.translate(-x, -y);
  }

  // The overlap under the jaw joins the head to the collar during a nod.
  const body = cut(art, 395, 187, 401, 1119,
    'M501 197 L694 197 L704 235 L710 267 L718 309 L732 322 L738 368 ' +
    'L789 490 L786 607 L768 613 L786 697 L771 707 L790 761 L752 810 ' +
    'L795 1062 L690 1306 H500 L396 1064 L452 800 L406 774 L430 704 ' +
    'L411 704 L437 609 L410 609 L416 478 L470 360 L485 313 L493 273Z', c => {
      paint(c, 'M530 192 H659 L657 208 L631 242 L628 250 L584 250 L581 238 L535 216Z', '#391b1d');
      paint(c, 'M582 208 L631 208 L630 258 L608 270 L584 258Z', '#dfc6b9', '#251d25', 1.3);
      paint(c, 'M584 250 L630 229 L629 244 Q606 259 584 257Z', '#e1cabb');
    });
  const head = cut(art, 478, 0, 237, 279,
    'M480 0 H714 L705 252 L691 219 L684 264 L677 217 L662 238 L659 201 ' +
    'Q644 230 612 249 Q607 252 601 249 Q555 230 547 210 L534 213 ' +
    'L531 200 L535 258 L517 210 L513 250 L503 225 L493 265Z');

  // Remove the entire resting sleeve as one piece, preserving the outside
  // silhouette of the coat. The hair behind it becomes visible at high lift.
  const armHole = 'M493 315 Q500 354 512 389 Q509 413 523 476 ' +
    'Q519 524 506 586 L500 604 Q482 644 467 716 L454 794 H401 V619 ' +
    'L444 591 L433 536 L470 455 L471 380 L480 332Z';
  const hole = new Path2D(armHole);
  const backHair = cut(null, 400, 313, 135, 350, armHole, c => {
    paint(c, 'M481 331 C453 415 389 523 429 605 Q410 558 440 490 ' +
      'Q425 595 470 620 L506 595 L524 482 L513 357Z', '#3f1e1f', '#2b1820', 1.1);
    paint(c, 'M481 331 Q445 475 445 596 Q436 547 440 490 Q419 545 423 583 ' +
      'Q395 526 481 331Z', '#69231f');
    paint(c, 'M482 374 Q459 466 465 556 Q450 482 482 374Z', '#552023');
    paint(c, 'M484 313 L499 310 L516 393 L493 412 L479 382Z', '#e4e9ef');
    paint(c, 'M486 367 L512 390 L493 414Z', '#a3b4c0');
  });
  const upperArm = cut(art, 453, 306, 78, 243,
    'M488 312 L494 314 Q501 354 513 390 Q509 411 523 477 L515 526 ' +
    'Q488 557 461 529 L461 525 L470 515 L474 402 L477 350Z');
  const resting = cut(art, 410, 452, 118, 346,
    'M470 514 L496 455 L522 484 L506 586 L499 605 Q481 644 467 716 ' +
    'L454 793 L427 790 L412 745 L431 705 L413 697 L459 546 L460 523Z');
  const sleeve = new Path2D('M730 172 Q743 165 756 174 L759 183 Q751 213 752 239 ' +
    'Q744 262 733 265 Q727 266 723 256 L717 238Z');
  function forearm(g) {
    g.save();
    g.fillStyle = '#e3e8ee';
    g.fill(sleeve);
    g.clip(sleeve);
    paint(g, 'M758 182 L741 235 L752 217 L750 246 L737 264 L762 255Z', '#a3b3bf');
    paint(g, 'M758 183 Q739 196 730 171 L746 163 L759 172Z', '#a5b4bf', '#29202b');
    g.restore();
    g.strokeStyle = '#29202b';
    g.lineWidth = .74;
    g.stroke(sleeve);
  }
  // Trace the small waving frame at source scale for a continuous edge even
  // when the wrist turns. The rightmost finger overlaps the hair in the PNG.
  const handOutline = new Path2D(
    'M734.5 179 L734.5 171 Q731 166 727 147 L719 131 Q718 126 721 129 ' +
    'L730 144 L732 143 L726 120 Q726 115 729 118 L737 140 L739 139 ' +
    'L735.5 114 Q736.5 109.5 739 114 L743.5 138.5 L747 138.2 L746 116 ' +
    'Q747 111 749.5 116 L752 139 L756 149 Q759 148 761.5 140 ' +
    'Q764 134 767 136.5 L759 160 L753 171 L751 186 Q743 185 734.5 179Z');
  function palm(g) {
    g.save();
    g.fillStyle = '#f2ded2';
    g.fill(handOutline);
    g.clip(handOutline);
    g.drawImage(wave, 716, 108, 52, 80, 716, 108, 52, 80);
    g.restore();
    g.strokeStyle = '#321f26';
    g.lineWidth = .78;
    g.stroke(handOutline);
  }

  // Shoulder, elbow flexion in depth and wrist deviation are separate joints.
  // Switch from the resting view to the open palm near maximum foreshortening.
  function gesture(g, p) {
    const lift = p.lift;
    if (lift < .005) return;
    const shoulder = .236 * lift;
    const pitch = lift * Math.PI;
    const armLength = 181 - 20 * lift;
    const elbowX = 495 - 8 * Math.cos(shoulder) - armLength * Math.sin(shoulder);
    const elbowY = 336 - 8 * Math.sin(shoulder) + armLength * Math.cos(shoulder);
    const projection = Math.cos(pitch);
    g.save();
    g.clip(hole);
    g.clearRect(398, 310, 135, 490);
    backHair(g);
    g.restore();

    g.save();
    g.translate(495, 336);
    g.rotate(shoulder);
    g.scale(1, armLength / 181);
    g.translate(-495, -336);
    upperArm(g);
    g.restore();
    g.save();
    g.translate(elbowX, elbowY);
    if (projection > 0) {
      g.rotate(.24 * Math.sin(pitch));
      g.scale(1, .15 + .85 * projection);
      g.translate(-487, -517);
      resting(g);
    } else {
      g.rotate(-.38 + p.wave * .095 - .14 * Math.sin(pitch));
      g.scale(2.18, 2.18 * (.15 - .85 * projection));
      g.translate(-733, -247);
      forearm(g);
      pivot(g, 743, 178, p.wave * .26 - .035);
      palm(g);
    }
    g.restore();
  }

  // Independent eye apertures, with the irises constrained to the sclera.
  const eyes = [
    { x: 561, y: 161.7, angle: -.065, sign: 1, mask: new Path2D('M538 159 Q562 149 578 159 Q573 179 548 171Z') },
    { x: 636.5, y: 153.5, angle: -.075, sign: -1, mask: new Path2D('M618 155 Q627 143 656 146 Q650 170 623 164Z') },
  ];
  const eyeArea = new Path2D('M532 153 Q558 141 579 151 L582 175 L533 179Z ' +
    'M615 145 Q636 133 658 141 L658 170 L614 170Z');
  function drawEyes(g, closed, dx, dy) {
    for (const { x, y, angle, sign, mask } of eyes) {
      if (Math.abs(dx) + Math.abs(dy) > .1 && closed < .96) {
        g.save();
        g.clip(mask);
        g.fillStyle = '#faf9f7';
        g.fillRect(x - 25, y - 13, 51, 30);
        g.beginPath();
        g.ellipse(x + dx, y + dy, 12.4, 12.3, 0, 0, 2 * Math.PI);
        g.clip();
        g.drawImage(art, x - 14, y - 14, 28, 28, x + dx - 14, y + dy - 14, 28, 28);
        g.restore();
      }
      if (closed < .015) continue;
      g.save();
      g.clip(eyeArea);
      g.translate(x, y);
      g.rotate(angle);
      g.scale(sign, 1);
      const skin = g.createLinearGradient(0, -12, 0, 15);
      skin.addColorStop(0, '#edd4c6');
      skin.addColorStop(.62, '#f5dfd2');
      skin.addColorStop(1, '#f7e1d5');
      const o = -5 + 12 * closed, i = 1 + 4 * closed;
      const b = -14 + 30 * closed;
      g.globalAlpha = Math.min(1, closed * 5);
      if (closed > .83) {
        g.globalAlpha = (closed - .83) / .17;
        g.fillStyle = skin;
        g.fillRect(-30, -7, 50, 21);
        g.globalAlpha = 1;
      }
      paint(g, 'M-28 -7 Q-14 -14 7 -12 Q15 -11 21 0 L19 ' + i +
        ' Q0 ' + (b + 7 * closed) + ' -24 ' + o + 'Z', skin);
      paint(g, 'M-29 ' + (o - 2) + ' Q-4 ' + (b - 3.5) + ' 19 ' + i +
        ' Q-1 ' + (b + 1.2) + ' -22 ' + (o + 1.8) + ' L-27 ' + (o + 3) +
        ' L-24 ' + (o + .3) + 'Z', '#17141d');
      g.restore();
    }
  }

  function drawMouth(g, opening, rounding) {
    if (opening < .06) return;
    g.save();
    g.translate(604.5, 216);
    g.rotate(-.082);
    const h = .55 + 10 * opening;
    const w = 12 - rounding * 5;
    const skin = g.createRadialGradient(0, 3, 6, 0, 3, 20);
    skin.addColorStop(0, '#f7e1d4');
    skin.addColorStop(.79, '#f7e1d4');
    skin.addColorStop(1, 'rgba(247,225,212,0)');
    g.fillStyle = skin;
    g.fillRect(-21, -17, 42, 41);
    const mouth = new Path2D('M' + (-w) + ' -1 Q0 ' + (-.6 * h) + ' ' + w +
      ' -1 Q' + (w * .85) + ' ' + h + ' 0 ' + h + ' Q' + (-w * .85) + ' ' + h + ' ' + (-w) + ' -1Z');
    g.fillStyle = '#692f36';
    g.fill(mouth);
    g.strokeStyle = '#45232b';
    g.lineWidth = 1.05;
    g.stroke(mouth);
    g.clip(mouth);
    g.fillStyle = '#cb7770';
    g.beginPath();
    g.ellipse(1, h + 1, w, h * .63, -.08, 0, 2 * Math.PI);
    g.fill();
    if (opening > .34 && rounding < .72) {
      paint(g, 'M-10 -5 H10 L8 0 Q-2 1.6 -9 -.1Z', '#fff6e9');
    }
    g.restore();
  }

  return (g, p) => {
    g.save();
    // Feet are the stationary pivot in the optional full-length view.
    g.translate(605, 1295);
    g.rotate(p.sway);
    g.scale(1, 1 + p.breath / 1000);
    g.translate(-605, -1295);
    body(g);
    if (p.step) p.step(g, body); // Optional walking pose, only supplied by the wallpaper.
    if (!window.amadeusPickupLayer?.(g, p, {hole, backHair, upperArm, forearm, palm})) gesture(g, p);
    g.save();
    // Orthographic projection of pitch around the upper cervical joint.
    g.translate(605 + p.lean, 236 + 57 * Math.sin(p.pitch));
    g.rotate(p.roll);
    g.scale(1, Math.cos(p.pitch));
    g.translate(-605, -236);
    head(g);
    drawEyes(g, p.blink, p.lookX, p.lookY);
    drawMouth(g, p.mouth, p.round);
    g.restore();
    g.restore();
  };
}
