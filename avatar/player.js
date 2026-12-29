'use strict';

(() => {
  const query = new URLSearchParams(location.search);
  const transparent = query.get('bg') === 'transparent' || query.get('transparent') === '1';
  const full = query.get('view') === 'full';
  const subtitles = query.get('captions') !== '0';
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const fps = Math.max(8, Math.min(60, Number(query.get('fps')) || 30));
  const stage = document.getElementById('screen');
  const field = document.getElementById('field');
  const actor = document.getElementById('actor');
  const caption = document.getElementById('caption');
  const g = actor.getContext('2d');
  const scene = window.amadeusWallpaper;
  const indicate = scene ? null : statusIndicator();
  const data = document.body.dataset;
  const states = ['idle', 'listening', 'thinking', 'speaking'];
  const durations = { none: 0, wave: 2.18, raise_hand: 2.35, nod: .96 };
  const { sin, cos, PI } = Math;
  const clamp = u => Math.min(1, Math.max(0, u));
  const smooth = u => clamp(u) ** 2 * (3 - 2 * clamp(u));
  const between = (t, start, end) => smooth((t - start) / (end - start));
  const ease = (a, b, time, speed) => b + (a - b) * Math.exp(-time * speed);
  stage.hidden = transparent;

  let draw, frame = null, due = 0, last = 0, unit = 1, resizeNeeded = true;
  let state = 'idle', action = 'none', text = '', actionAt = 0, voiceAt = 0;
  let listening = 0, thinking = 0, lift = 0, swinging = 0;
  let blinkAt = 1.7, elapsed = 0;
  let beats = [];
  const demo = query.get('demo') === '1';
  const cues = [
    [0, 'idle', 'none', ''],
    [1, 'speaking', 'wave', '你好，我是牧濑红莉栖。'],
    [3.4, 'listening', 'none', ''],
    [4.95, 'thinking', 'none', ''],
    [6.6, 'speaking', 'raise_hand', '我们先把这个假设写下来。'],
    [9.1, 'idle', 'nod', ''],
  ];
  let lastCue = null;
  function playSample(t) {
    const cue = cues.findLast(row => row[0] <= t % 10.5);
    if (cue === lastCue) return;
    lastCue = cue;
    const [, state, action, text] = cue;
    window.dispatchEvent(new CustomEvent('amadeus:state', { detail: { state, action, text } }));
  }

  // Cues are text only. No tags, markup, URLs or inline motion commands.
  function receive({ detail }) {
    if (!detail || typeof detail !== 'object' || Array.isArray(detail) ||
        Object.keys(detail).length !== 3 ||
        !states.includes(detail.state) || typeof detail.action !== 'string' ||
        !Object.hasOwn(durations, detail.action) || typeof detail.text !== 'string') return;
    const now = performance.now() * .001;
    const next = detail.text.slice(0, 8192);
    if (state !== detail.state || next !== text) {
      voiceAt = now;
      beats = Array.from(next.trim());
    }
    state = data.state = detail.state;
    if (action !== detail.action || action === 'none') actionAt = now;
    action = data.action = detail.action;
    text = next;
    if (scene) scene.caption(subtitles && state === 'speaking' ? text : '');
    else {
      caption.textContent = subtitles ? text : '';
      caption.hidden = !subtitles || !text.trim();
    }
    due = 0;
  }
  window.addEventListener('amadeus:state', receive);

  function articulation(time) {
    if (state !== 'speaking') return [0, 0];
    const beat = Math.max(0, time - voiceAt) * 5.05;
    const i = Math.floor(beat);
    const ch = beats.length ? beats[i % beats.length] : '啊';
    if (/[，、。！？；…,.!?:;\s]/u.test(ch)) return [0, 0];
    const seed = ch.codePointAt(0) + i;
    const peak = .53 + .46 * ((seed * 13) % 23) / 22;
    const opening = .04 + peak * sin((beat - i) * PI) ** .78;
    return [Math.min(1, opening), /[ouü哦呜]/i.test(ch) ? .95 : (seed % 7) / 10];
  }

  function pose(time, dt) {
    const t = elapsed;
    const small = reduced.matches;
    const a = Math.max(0, time - actionAt);
    if (a >= durations[action] && action !== 'none') action = data.action = 'none';
    listening = ease(listening, +(state === 'listening'), dt, 6);
    thinking = ease(thinking, +(state === 'thinking'), dt, 5);
    const hand = action === 'wave' || action === 'raise_hand';
    const reach = hand ? between(a, 0, .39) * between(a, durations[action], durations[action] - .48) : 0;
    lift = ease(lift, reach, dt, 26);
    swinging = ease(swinging, +(action === 'wave'), dt, 11);
    const wave = swinging * reach * sin(10.9 * (a - .4)) * (small ? .3 : 1);
    const nod = action === 'nod' ? between(a, .04, .33) * between(a, .87, .4) : 0;
    const blinkAge = t - blinkAt;
    const automatic = between(blinkAge, 0, .094) * between(blinkAge, .268, .137);
    if (blinkAge >= .27) blinkAt = t + 2.35 + 3.3 * Math.random();
    const blink = Math.max(automatic, between(nod, .45, .98) * between(a, .52, .33));
    const [mouth, round] = articulation(time);
    const motion = small ? .25 : 1;
    const breath = motion * (1.82 * sin(t * 1.65) + .4 * sin(t * 3.3 + .7));
    const glance = between(sin(t * .92), .78, .96) - between(cos(t * 1.34), .9, .99);
    return {
      sway: motion * (.0021 * sin(t * .8) + .006 * lift),
      breath, lift, wave, blink, mouth, round,
      pitch: motion * (.014 * sin(t * 1.65 - .65) + .165 * nod - .07 * thinking + .035 * listening + mouth * .013),
      roll: motion * (.009 * sin(t * .92) + .042 * listening - .055 * thinking + .027 * lift + .012 * nod),
      lean: motion * (.9 * sin(t * 1.2) + 1.5 * listening - 2 * thinking),
      lookX: thinking * 4.2 + (1 - listening) * glance * 1.2,
      lookY: -thinking * 2.8 + nod * 1.1,
    };
  }

  function resize() {
    if (scene) {
      scene.resize();
      resizeNeeded = false;
      return;
    }
    const w = Math.max(1, innerWidth), h = Math.max(1, innerHeight);
    // Bound both the backing surface and amount of clearing at desktop sizes.
    const density = Math.min(devicePixelRatio || 1, Math.sqrt(2200000 / (w * h)), 4096 / Math.max(w, h));
    actor.width = Math.max(1, Math.round(w * density));
    actor.height = Math.max(1, Math.round(h * density));
    unit = full
      ? Math.min(actor.height / 1416, actor.width / 510)
      : Math.min(actor.height / 548, actor.width / 468);
    if (!transparent) {
      field.width = actor.width;
      field.height = actor.height;
      paintField(field);
    }
    resizeNeeded = false;
  }

  function tick(ms) {
    frame = null;
    if (document.hidden) return;
    frame = requestAnimationFrame(tick);
    if (ms + 1 < due && !resizeNeeded) return;
    const interval = 1000 / (reduced.matches ? Math.min(12, fps) : fps);
    due = Math.max(due + interval, ms + interval * .6);
    const dt = Math.max(.001, Math.min(.12, (ms - last) / 1000));
    last = ms;
    elapsed += dt;
    if (resizeNeeded) resize();
    if (demo) playSample(elapsed);
    const p = pose(ms * .001, dt);
    if (scene) {
      scene.frame(g, draw, p, elapsed);
      if (!data.ready) data.ready = 'true';
      return;
    }
    const w = actor.width, h = actor.height;
    g.clearRect(0, 0, w, h);
    g.save();
    // Keep the fingertips in frame on a portrait monitor. A small lateral
    // camera move during the reach avoids reserving empty space at rest.
    const narrow = smooth((684 - w / unit) / 160);
    const size = unit + p.lift * (Math.min(unit, w / 538) - unit);
    const centered = (h - size * 1306) / 2;
    const top = full ? centered : Math.max(centered, Math.min(h - size * 513, h * .155));
    g.translate(w / 2 + narrow * p.lift * size * 67, top);
    g.scale(size, size);
    g.translate(-605, 0);
    draw(g, p);
    g.restore();
    if (!transparent) indicate(state, elapsed, p.mouth);
    if (!data.ready) data.ready = 'true';
  }

  function resume() {
    if (frame !== null) cancelAnimationFrame(frame);
    frame = null;
    due = 0;
    if (!draw || document.hidden) return;
    last = performance.now();
    frame = requestAnimationFrame(tick);
  }
  window.addEventListener('resize', () => { resizeNeeded = true; });
  document.addEventListener('visibilitychange', resume);
  window.addEventListener('pagehide', () => {
    if (frame !== null) cancelAnimationFrame(frame);
    frame = null;
  });
  window.addEventListener('pageshow', resume);

  async function load(path) {
    const img = new Image();
    img.src = path;
    await img.decode();
    return img;
  }
  Promise.all([load('./assets/canonical-base.png'), load('./assets/waving.png'), scene?.ready])
    .then(([base, wave]) => {
      if (base.naturalWidth !== 1205 || base.naturalHeight !== 1306 ||
          wave.naturalWidth !== 2172 || wave.naturalHeight !== 724) throw Error('Unexpected art dimensions');
      draw = buildPortrait(base, wave);
      resume();
    })
    .catch(() => {
      data.ready = 'false';
      document.getElementById('error').hidden = false;
    });
})();
