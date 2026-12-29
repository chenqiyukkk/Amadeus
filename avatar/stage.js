'use strict';

// The background is static between resizes. Coordinates below are in units
// of the dial radius so that the etched rings stay circular on wide monitors.
function paintField(canvas) {
  const w = canvas.width, h = canvas.height;
  const g = canvas.getContext('2d');
  const r = Math.min(h * .418, w * .56);
  const x = w / 2, y = h * .49;
  const tau = Math.PI * 2;
  let seed = 741;
  const random = () => ((seed = Math.imul(seed, 1664525) + 1013904223 >>> 0) / 4294967296);
  function light(px, py, size, color) {
    const gradient = g.createRadialGradient(px, py, 0, px, py, size);
    gradient.addColorStop(0, color);
    gradient.addColorStop(1, 'rgba(57,155,227,0)');
    g.fillStyle = gradient;
    g.fillRect(px - size, py - size, size * 2, size * 2);
  }
  function stroke(color, width = 1) {
    g.lineWidth = width;
    g.strokeStyle = color;
    g.stroke();
  }
  function arc(radius, start, end, color, width = 1) {
    g.beginPath();
    g.arc(x, y, r * radius, tau * start, tau * end);
    stroke(color, width);
  }

  light(x, y, r * 1.4, '#357ab842');
  // Fine grid of pinpoints and instrument registration marks.
  const gap = Math.max(9, h / 50);
  for (let i = -Math.floor(w / (gap * 2)); i <= w / (gap * 2); i++) {
    for (let j = -Math.ceil(h / gap); j <= h / gap; j++) {
      const px = x + i * gap, py = y + j * gap;
      g.fillStyle = '#89ceff1c';
      g.fillRect(px, py, 1.2, 1.2);
      if (!(i % 9 || j % 9)) {
        g.fillStyle = '#779ef84d';
        g.fillRect(px - 3, py, 7, 1);
        g.fillRect(px, py - 3, 1, 7);
      }
    }
  }
  // Interlacing traces pass behind the portrait on the same optical axis.
  g.globalCompositeOperation = 'lighter';
  for (let j = 0; j < 29; j++) {
    g.beginPath();
    for (let px = 0; px <= w + 4; px += 4) {
      const u = (px - x) / r, v = j / 28;
      const py = y + r * (.2 + .23 * Math.sin(3.3 * u - v * 2) +
        .24 * Math.cos(u * 1.9 + v) + .065 * Math.sin(u * 6.2 + v * 3));
      g.lineTo(px, py);
    }
    stroke(j % 7 ? '#4694ca0c' : '#74dcff26', Math.max(.6, h / 1500));
  }
  for (const size of [.64, .79, .82, .967, 1, 1.13, 1.47]) {
    arc(size, 0, 1, size === 1 ? '#7dc5ef55' : '#71c8ff1d');
  }
  for (let i = 0; i < 360; i++) {
    const a = tau * i / 360;
    const tick = i % 15 === 0 ? .04 : i % 5 === 0 ? .022 : .009;
    g.beginPath();
    for (const s of [1.015, 1.015 + tick]) {
      g.lineTo(x + Math.cos(a) * r * s, y + Math.sin(a) * r * s);
    }
    stroke(i % 5 === 0 ? '#8be6ff55' : '#59daff47', Math.max(.8, r * .002));
  }
  for (let i = 0; i < 12; i++) {
    const a = i / 12;
    arc(.969, a + .004, a + .052, '#589ac54a', r * .006);
    arc(1.13, a, a + .004, '#7bd4ff8a', r * .005);
    arc(.826, a + .025, a + .075, '#7cc3dc1d', r * .015);
  }
  for (const a of [.045, .427, .619, .881]) {
    const px = x + r * Math.cos(a * tau), py = y + r * Math.sin(a * tau);
    light(px, py, r * .12, '#18a7f98e');
    light(px, py, r * .02, '#9edffa');
    arc(1, a - .002, a + .002, '#c7f6ff', 2);
  }
  for (let i = 0; i < 116; i++) {
    const px = random() * w, py = random() * h;
    const size = Math.max(.5, r * .008 * random() ** 2);
    if (i % 6 === 0) {
      light(px, py, size * 11, '#30a2ff55');
      continue;
    }
    g.fillStyle = 'rgba(74,193,255,' + (.12 + random() * .58) + ')';
    g.beginPath();
    g.arc(px, py, size, 0, tau);
    g.fill();
  }
  g.globalCompositeOperation = 'source-over';
}

// A tiny state indicator, not a microphone or sound-level monitor.
function statusIndicator() {
  const label = document.getElementById('label');
  const scope = document.querySelector('.status svg');
  const names = { idle: '待机', listening: '聆听中', thinking: '思考中', speaking: '说话中' };
  const bars = Array.from({ length: 7 }, (_, i) => {
    const line = document.createElementNS(scope.namespaceURI, 'line');
    line.setAttribute('x1', 3 + 5 * i);
    line.setAttribute('x2', 3 + 5 * i);
    scope.append(line);
    return line;
  });
  let previous;
  return (state, t, mouth) => {
    if (state === previous && state === 'idle') return;
    if (state !== previous) label.textContent = names[state];
    previous = state;
    bars.forEach((bar, i) => {
      const envelope = 1 - Math.abs(3 - i) * .22;
      let d = [1, 2, 4, 6, 4, 2, 1][i];
      if (state === 'listening') d = 1 + envelope * (5 + 3 * Math.sin(5 * t + i));
      if (state === 'thinking') d = 1 + 6 * Math.max(0, Math.cos(4 * t - .85 * i)) ** 4;
      if (state === 'speaking') d = 1 + mouth * envelope * (6 + 3 * Math.cos(21 * t + i));
      bar.setAttribute('y1', (11 - d).toFixed(1));
      bar.setAttribute('y2', (11 + d).toFixed(1));
    });
  };
}
