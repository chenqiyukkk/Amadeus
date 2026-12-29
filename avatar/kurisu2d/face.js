// The portrait is a single painting. All landmarks below are in its native
// 1024 x 1536 space. No readback, image decoding or animation clock per frame.
(function () {
  'use strict';
  const unit = x => Math.max(0, Math.min(1, x || 0));
  const mix = (a, b, t) => a + (b - a) * t;
  const ease = x => { const t = unit(x); return t * t * (3 - 2 * t); };
  const ink = '#0b080b';
  const fill = (c, color, d) => {
    c.fillStyle = color;
    c.fill(typeof d === 'string' ? new Path2D(d) : d);
  };
  const fade = (c, x, y, u, v, colors) => {
    const g = c.createLinearGradient(x, y, u, v);
    colors.forEach((color, i) => g.addColorStop(i / (colors.length - 1), color));
    return g;
  };

  // Mirror only the lid coordinates. The actual irises and glints on the
  // two sides come from different parts of the source, in their own orientation.
  function reflect(c) {
    c.translate(1022, -1.65);
    c.scale(-1, 1);
  }

  function cubic(points, t) {
    const a = 1 - t;
    const at = i => a*a*a*points[i] + 3*a*a*t*points[i+2] +
      3*a*t*t*points[i+4] + t*t*t*points[i+6];
    return [at(0), at(1)];
  }

  function lidInk(c, upper, lower, blink) {
    // Follow the lid with a tapered brush, then add the outer wing and
    // small individual lash tips. None of these strokes scale the pupil.
    const [x, y] = upper;
    const brush = new Path2D();
    brush.moveTo(x - 17 + blink*6, y - 7 + blink*4);
    for (let i = 0; i <= 24; i++) {
      const t = i / 24;
      const [u, v] = cubic(upper, t);
      const width = (8.7 - 2.4*blink) * (1 - t ** 5) * (1 - .34*blink*(1 - t));
      brush.lineTo(u, v - width * (1 - blink*.38));
    }
    brush.bezierCurveTo(upper[4], upper[5]+blink*3, upper[2], upper[3]+blink*2, x, y);
    const [u, v] = cubic(lower, .24);
    brush.quadraticCurveTo(x+6, y+15*(1-blink), u, v);
    brush.quadraticCurveTo(x-5, y+2, x-17+blink*6, y-7+blink*4);
    brush.closePath();
    fill(c, fade(c, x, y-4, x, y+22, ['#040305', ink, '#532629']), brush);
    for (const [t, length] of [[.08, 13], [.23, 10], [.44, 7]]) {
      const [tx, ty] = cubic(upper, t);
      const y0 = ty - 6.4 + blink * 4.8;
      c.beginPath();
      c.moveTo(tx-2, y0+1);
      c.quadraticCurveTo(tx-4, y0-1, tx-length, y0-5);
      c.quadraticCurveTo(tx-4, y0-2, tx+7, y0);
      c.fillStyle = ink;
      c.fill();
    }
    const [a, b] = cubic(upper, .75);
    c.beginPath();
    c.moveTo(a, b-4);
    c.quadraticCurveTo(upper[6]-12, b-5, upper[6]+2, upper[7]-7);
    c.quadraticCurveTo(upper[6]-9, b-5, a, b+1);
    c.fillStyle = 'rgba(19,14,17,' + (1 - .8*blink) + ')';
    c.fill();
    c.save();
    c.globalAlpha *= .69 * (1-blink);
    for (const t of [.16, .24, .34]) {
      const [lx, ly] = cubic(lower, t);
      c.beginPath();
      c.moveTo(lx+1, ly-.4);
      c.quadraticCurveTo(lx-1, ly, lx-4, ly+2.7);
      c.lineTo(lx-1, ly-.8);
      c.fillStyle = '#613839';
      c.fill();
    }
    c.restore();
  }

  function eyebrows(c, mirror, listen, think, smile, care, shy, proud, no, p) {
    const lift = 8.4 * listen + 3.2 * smile + (mirror ? 7 : -3.1) * think + 1.6*care - 2.2*shy
      +(mirror?-2.3:6.4)*proud-1.9*no+16*p.surprise+(mirror?13:3)*p.curious
      +(mirror?-4:12)*p.doubt-1.8*p.sleep;
    const angle = (mirror ? -3.5 : 6) * think - listen * 2.4 - 6*care + 4.3*shy+6.6*no
      +(mirror?7:-5)*p.doubt-4.5*p.sleep-5*p.surprise;
    if (Math.abs(lift) + Math.abs(angle) < .02) return;
    // Leave the fine bridge through the bangs intact at either end.
    const mask = mirror ?
      'M399 363 Q422 363 449 367 L450 377 Q428 372 396 369Z' :
      'M378 364 Q401 363 430 366 L432 374 Q401 370 377 368Z';
    fill(c, fade(c, 400, 361, 400, 377, ['#f1dcd0', '#f2ddd2', '#f0dace']), mask);
    const tail = mirror ? 397 : 377;
    const end = mirror ? 451 : 433;
    const y = (mirror ? 373.8 : 372) - 6.3*care + 3.5*shy+4.2*no-7*p.surprise
      +(mirror?4:-4)*p.doubt-3.5*p.curious;
    c.beginPath();
    c.moveTo(tail, 366);
    c.bezierCurveTo(tail+14, 365-lift, end-14, y-6-lift+angle, end, y-3);
    c.lineTo(end, y+1);
    c.bezierCurveTo(end-14, y-2-lift+angle, tail+14, 367.5-lift, tail, 367.2);
    c.closePath();
    c.fillStyle = fade(c, 389, 362, 389, 372, ['#2e1812', '#522c21', '#170807']);
    c.fill();
  }

  function paintIris(c, front, mirrored, opening, shift, dy, shadow) {
    c.save();
    c.clip(opening);
    c.fillStyle = fade(c, 413, shadow, 412, shadow+11, ['#99969c', '#aeabb0', '#f0eeee']);
    c.fillRect(361, 374, 110, 63);
    const iris = mirrored ? 418.6 : 420.5;
    c.translate(shift, dy);
    c.beginPath();
    c.ellipse(iris, 400, mirrored ? 28.2 : 29.4, 29.75, 0, 0, Math.PI*2);
    c.clip();
    c.fillStyle = '#171526';
    c.fillRect(385, 374, 72, 61);
    if (mirrored) {
      c.translate(1022, 1.65);
      c.scale(-1, 1);
      c.drawImage(front, 574, 396, 59, 33, 574, 396, 59, 33);
    } else {
      c.drawImage(front, 390, 398, 61, 33, 390, 398, 61, 33);
    }
    c.restore();
  }

  // At rest a glance should move only the irises. Preserve the original
  // individual lash hairs and the ambient shadow under the fringe exactly.
  const restingEye = new Path2D('M371 399 C391 397 444 395 463 415 Q455 431 419 431 C396 431 377 423 371 399Z');
  function glance(c, front, gx, gy) {
    c.save();
    paintIris(c, front, false, restingEye, 7.4*gx, 3.8*gy, 398);
    reflect(c);
    paintIris(c, front, true, restingEye, -7.4*gx, 3.8*gy, 398);
    c.restore();
  }

  function eye(c, front, mirrored, blink, lookX, lookY, listen, think, smile, care, shy, proud, no, p) {
    c.save();
    if (mirrored) reflect(c);
    eyebrows(c, mirrored, listen, think, smile, care, shy, proud, no, p);
    const shift = (mirrored ? -lookX : lookX) * 7.4;
    const narrow = Math.max(-17,Math.min(16,4.8*think - 5.6*listen + smile*1.6 + 2.1*care + 7.2*shy
      +4*no+(mirrored?5.8:3.9)*proud-16*p.surprise+(mirrored?10:-1.5)*p.doubt
      -(mirrored?9.5:5)*p.curious+11*p.sleep+1.8*p.joy));
    const lidSmile=smile*(1-.86*p.bow);
    const start = mix(399-3*p.surprise, 407 + lidSmile * 11, blink);
    const end = mix(416-2*p.surprise, 414 - lidSmile * 6, blink);
    const closed = [366, start, 384, 428-lidSmile*34, 438, 430-lidSmile*38, 466, end];
    const upper = [366, start, 389, 396+narrow+3.4*care-2*shy, 448, 393+narrow-3.2*care+3.2*shy, 466, end];
    const lower = [366, start, 379, 435-smile*4+3*p.surprise, 427, 437-smile*4+3*p.surprise, 466, end];
    for (const i of [2, 3, 4, 5]) {
      upper[i] = mix(upper[i], closed[i], blink);
      lower[i] = mix(lower[i], closed[i], blink);
    }

    // Clear the painted eye only, using an unmarked patch of the same cheek.
    // Restore the tapered foreground locks after drawing the moving lid.
    c.save();
    c.clip(new Path2D('M358 387 Q370 387 386 386 L433 385 L451 389 L463 395 L472 419 L456 431 L391 433 Q374 428 362 409Z'));
    c.drawImage(front, 379, 435, 79, 51, 356, 383, 120, 52);
    fill(c, fade(c, 410, 386, 410, 413, ['#f8eae083', '#e2bcb12b', '#eccbb100']),
      'M354 382H480V436H354Z');
    c.restore();
    // Repaint the tiny tuft on the temple that was behind the open lash.
    if (mirrored) {
      fill(c, fade(c, 355, 398, 365, 402, ['#351813','#be9b8e','#f1dcd0']),
        'M360 387L369 387L363 416L357 411Z');
      fill(c, '#27100e', 'M354 386L365.4 386L358 405L356.7 415L354 397Z');
      fill(c, '#5c2a21', 'M349 389L354 388L355 396L351 396Z');
      fill(c, '#55271e', 'M358 383L365 383L357 402Z');
    } else {
      fill(c, fade(c, 357, 400, 364, 401, ['#391e18','#ae9083','#f1dcd0']),
        'M357 385L364 385L364 415L356 410Z');
      fill(c, '#321810', 'M346 388L357 388L357 406L354 398L346 395Z');
      fill(c, '#602c23', 'M345 389L351 389L351 395L346 395Z');
    }
    const opening = new Path2D();
    opening.moveTo(upper[0], upper[1]);
    opening.bezierCurveTo(...upper.slice(2));
    opening.bezierCurveTo(lower[4], lower[5], lower[2], lower[3], lower[0], lower[1]);
    opening.closePath();

    if (blink < .974) {
      paintIris(c, front, mirrored, opening, shift, lookY*3.8, cubic(upper, .52)[1]);
    }
    lidInk(c, upper, lower, blink);
    // The foreground hairs cross both brow and lash. Restore their painted
    // texture in the last pass, keeping all old sclera pixels outside the clip.
    c.save();
    if (mirrored) {
      c.clip(new Path2D('M397 355 L405 355 L383 390 L380 390Z M444 355 L458 355 Q460 390 478 432 Q459 396 444 355Z'));
      c.translate(1022, 1.65);
      c.scale(-1, 1);
      c.drawImage(front, 538, 350, 110, 86, 538, 350, 110, 86);
    } else {
      c.clip(new Path2D('M374 358 L380 358 L365 397Z M420 352 L431 352 L449 413 Q429 379 420 352Z'));
      c.drawImage(front, 358, 350, 98, 75, 358, 350, 98, 75);
    }
    c.restore();
    if (mirrored) {
      fill(c, '#25110e', 'M382 385L385 385L377 398Z');
    } else {
      fill(c, '#25110e', 'M432 383L438 384L449 413Z');
      fill(c, '#59261e', 'M433 383L437 383L446 406Z');
      fill(c, '#29110d', 'M367 382L371 382L365 398Z');
    }
    c.restore();
  }

  // The mouth study is a 3 x 2 sheet. Use the painted tongue, lip border
  // and teeth from each vowel, with a different opening range for each.
  const vowels = {
    a: [714, 161, 112, 162, 51, 48],
    i: [1199, 213, 148, 22, 62, 10],
    u: [257, 685, 30, 33, 18, 17],
    e: [696, 670, 155, 97, 66, 38],
    o: [1241, 651, 67, 116, 32, 43],
  };
  function mouth(c, front, sheet, p, smile, think) {
    const open = unit(p.open);
    const shy=unit(p.shy), care=unit(p.care);
    const proud=unit(p.proud),no=unit(p.no);
    const amount = ease(Math.max(open * 14, smile * 3, think * 3, shy*3, care*3,no*3,p.surprise*3,p.doubt*3));
    if (amount<.002) return;
    c.save();
    c.globalAlpha *= amount;
    c.drawImage(front, 471, 571, 93, 21, 471, 548, 93, 21);
    const arch = smile * 8.6 - think * 5.5 - shy * 5.2 - no*6.5 - 6.3*p.doubt - 3*p.surprise + 2.4*p.joy;
    if (open < .065) {
      c.translate(519+4*p.doubt, 557);
      c.rotate(shy*.064-proud*.093+.126*p.doubt-.042*p.wink);
      c.scale(1 + .29*smile - .18*think - .27*shy-.31*p.surprise-.17*p.doubt, 1);
      const edge = -2 - arch;
      c.beginPath();
      c.moveTo(-27, edge);
      c.quadraticCurveTo(-16, .85, -1, 1);
      c.quadraticCurveTo(-16, 2.35, -27, edge + 1.25);
      c.moveTo(27, edge - .5);
      c.quadraticCurveTo(16, .85, 1, 1);
      c.quadraticCurveTo(16, 2.35, 27, edge + .9);
      c.fillStyle = '#2c1514';
      c.fill();
      c.fillStyle = '#fff4e8';
      c.fillRect(-4, 5, 8, 1.1);
    } else {
      const [x, y, w, h, width, height] = Object.hasOwn(vowels, p.vowel) ? vowels[p.vowel] : vowels.a;
      const dw = mix(p.vowel === 'u' ? 25 : 48, width, ease(open * 1.65)) * (1 + smile * .09+.16*p.joy-.1*p.sleep);
      const dh = 2 + (height - 2) * Math.pow(open, .86)*(1-.17*care-.12*shy);
      c.drawImage(sheet, x, y, w, h, 519 - dw/2, 557 - dh*.38 - arch*.28, dw, dh);
      c.fillStyle = '#fff3e7';
      c.fillRect(515, 561 + dh*.62, 8, 1.05);
    }
    c.restore();
  }

  window.makeFace = function makeFace(frontImage, mouthImage) {
    // Compose both lids at double resolution, then blend once over the
    // untouched portrait so a near-zero blink never leaves a second lash.
    const tile = document.createElement('canvas');
    tile.width = 676;
    tile.height = 184;
    const c = tile.getContext('2d');
    c.setTransform(2, 0, 0, 2, -684, -700);
    // A soft flush below each eye, clipped to the exposed cheek. Reuse
    // one feathered patch; no image readback or per-frame gradient here.
    const tint=document.createElement('canvas');
    tint.width=240;tint.height=88;
    const wash=tint.getContext('2d'),pink=wash.createRadialGradient(120,120,0,120,120,120);
    pink.addColorStop(0,'rgba(225,92,79,.44)');pink.addColorStop(1,'rgba(224,105,82,0)');
    wash.scale(1,88/240);wash.fillStyle=pink;wash.fillRect(0,0,240,240);
    return function drawFace(ctx, p) {
      const smile = unit(p.smile), think = unit(p.think), listen = unit(p.listen);
      const care=unit(p.care),shy=unit(p.shy),proud=unit(p.proud),no=unit(p.no);
      if(shy+care+p.joy+p.wink>.008){
        ctx.save();ctx.globalAlpha*=unit(shy*.92+care*.25+p.joy*.39+p.wink*.35);
        ctx.drawImage(tint,365,435,108,42);ctx.drawImage(tint,558,432,108,42);ctx.restore();
      }
      const blink = unit(p.blink);
      const gx = Math.max(-1, Math.min(1, p.gazeX || 0));
      const gy = Math.max(-1, Math.min(1, p.gazeY || 0));
      const opacity = ease(Math.max(blink*16, listen*4, think*4, smile*4, care*4, shy*4,no*4,
        p.wink*16,p.curious*4,p.doubt*4,p.surprise*4,p.sleep*4));
      if (opacity < 1 && Math.max(Math.abs(gx),Math.abs(gy))>.002) {
        ctx.save();
        ctx.globalAlpha *= ease(Math.max(Math.abs(gx), Math.abs(gy))*9);
        glance(ctx, frontImage, gx, gy);
        ctx.restore();
      }
      if (opacity>.002) {
        c.clearRect(342, 350, 338, 92);
        c.drawImage(frontImage, 342, 350, 338, 92, 342, 350, 338, 92);
        eye(c, frontImage, false, p.winkRight?blink:Math.max(blink,p.wink), gx, gy, listen, think, smile, care, shy, proud, no,p);
        eye(c, frontImage, true, p.winkRight?Math.max(blink,p.wink):blink, gx, gy, listen, think, smile, care, shy, proud, no,p);
        ctx.save();
        ctx.globalAlpha *= opacity;
        ctx.drawImage(tile, 0, 0, 268, 184, 342, 350, 134, 92);
        ctx.drawImage(tile, 404, 0, 272, 184, 544, 350, 136, 92);
        ctx.restore();
      }
      mouth(ctx, frontImage, mouthImage, p, smile, think);
    };
  };
})();
