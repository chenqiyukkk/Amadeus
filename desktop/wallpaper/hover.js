(() => {
  'use strict';
  if (window !== window.top || location.origin !== 'https://amadeus.invalid' ||
      location.pathname !== '/wallpaper.html' || new URLSearchParams(location.search).get('preview') !== '1' ||
      Object.hasOwn(window, 'amadeusHover')) return;

  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const rate = 50; // One latest sample per 50 ms, no idle loop.
  const unit = n => Number.isFinite(n) && n >= 0 && n <= 1;
  const actorId = 'actor';
  let actor, main, data, probe, pulse;
  let active = '', observed = false, samples = 0, paused = false, pending, timer, last = -Infinity;

  function eligible() {
    return data?.ready === 'true' && !paused && !document.hidden &&
      data.state === 'idle' && data.action === 'none' && data.motion === 'home' &&
      data.pickup === 'clear' && data.itemVisible !== 'true';
  }

  function clear(notify = true) {
    clearTimeout(timer);
    timer = pending = null;
    pulse?.remove();
    pulse = null;
    if (!active) return;
    const owned = !observed;
    active = '';
    observed = false;
    data.pointerTarget = 'none';
    if (owned && notify) dispatchEvent(new CustomEvent('amadeus:leave'));
  }

  // A tiny offscreen canvas avoids changing the actor's drawing context or
  // allocating a viewport-sized readback. Ignore translucent contact shadows.
  function hit(nx, ny) {
    if (actor.hidden || !probe) return false;
    const r = actor.getBoundingClientRect();
    if (!r.width || !r.height) return false;
    const x = Math.floor((nx * innerWidth - r.left) * actor.width / r.width);
    const y = Math.floor((ny * innerHeight - r.top) * actor.height / r.height);
    if (x < 0 || y < 0 || x >= actor.width || y >= actor.height) return false;
    try {
      probe.clearRect(0, 0, 1, 1);
      probe.drawImage(actor, x, y, 1, 1, 0, 0, 1, 1);
      return probe.getImageData(0, 0, 1, 1).data[3] >= 160;
    } catch {
      // No rectangular fallback on a failed or tainted read.
      probe = null;
      return false;
    }
  }

  function flash(nx, ny) {
    if (reduced.matches || !Element.prototype.animate) return;
    const ring = pulse = document.createElement('span');
    ring.setAttribute('aria-hidden', 'true');
    Object.assign(ring.style, {
      position:'fixed', pointerEvents:'none', width:'18px', height:'18px', margin:'-9px',
      left:nx * 100 + '%', top:ny * 100 + '%', borderRadius:'50%', zIndex:10,
      border:'1px solid #c0f9ff', boxShadow:'0 0 4px #3ecfff88,inset 0 0 3px #3ecfff66'
    });
    main.append(ring);
    ring.animate([{transform:'scale(.6)',opacity:.9}, {transform:'scale(1.6)',opacity:0}],
      {duration:260,easing:'ease-out'}).onfinish = () => {
        ring.remove();
        if (pulse === ring) pulse = null;
      };
  }

  function flush() {
    timer = null;
    if (!pending || !eligible()) return clear();
    const delay = last + rate - performance.now();
    if (delay > 0) {
      timer = setTimeout(flush, Math.ceil(delay));
      return;
    }
    const detail = pending;
    pending = null;
    const {targetId:id, normalizedX:x, normalizedY:y} = detail;
    last = performance.now();
    if (id === actorId && !hit(x, y)) return clear();
    if (active !== id) {
      active = id;
      data.pointerTarget = id === actorId ? 'actor' : 'icon';
      flash(x, y);
    }
    data.pointerSamples = String(++samples);
    dispatchEvent(new CustomEvent('amadeus:hover', {detail:Object.freeze(detail)}));
  }

  function queue(id, x, y) {
    if (!eligible() || !unit(x) || !unit(y)) { clear(); return false; }
    if (observed || (active && active !== id)) clear();
    pending = {targetId:id, normalizedX:x, normalizedY:y};
    if (!timer) flush();
    return true;
  }

  // Each icon owns its own hit test. A late icon leave must not erase an
  // actor sample that has already taken over the pointer.
  function leaveIcon() {
    if ((pending?.targetId || active) !== actorId) clear();
  }
  function update(id, nx, ny) {
    if (typeof id !== 'string' || id === actorId || !/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/.test(id) ||
        !unit(nx) || !unit(ny)) { leaveIcon(); return false; }
    return queue(id, nx, ny);
  }
  Object.defineProperty(window, 'amadeusHover', {value:Object.freeze({update,leave:leaveIcon})});

  // The orbit layer emits its own hover/leave pair before this notification.
  // Only mirror its presence. Never forward or repeat those events.
  function orbit({detail:d}) {
    if (!d || typeof d.targetId !== 'string' || !/^[0-9a-f]{32}$/.test(d.targetId)) return;
    if (d.phase === 'leave' && observed && active === d.targetId) clear();
    if (d.phase !== 'enter' || !eligible() || !unit(d.normalizedX) || !unit(d.normalizedY) ||
        !document.getElementById('amadeus-orbit')) return;
    clear(false);
    active = d.targetId;
    observed = true;
    data.pointerTarget = 'icon';
    data.pointerSamples = String(++samples);
  }

  function move(e) {
    if (!e.isTrusted || e.pointerType !== 'mouse' || !e.isPrimary) return;
    if (e.buttons || !eligible()) return clear();
    if (e.target.id === 'amadeus-orbit' || e.target.closest?.('[data-amadeus-icon]')) {
      if ((pending?.targetId || active) === actorId) clear();
      return;
    }
    if (e.target !== main && e.target !== document.body && e.target !== actor) return clear();
    queue(actorId, e.clientX / innerWidth, e.clientY / innerHeight);
  }

  function init() {
    main = document.querySelector('main');
    actor = document.getElementById('actor');
    if (!main || !actor) return;
    data = document.body.dataset;
    data.pointerTarget = 'none';
    data.pointerSamples = '0';
    const pixel = document.createElement('canvas');
    pixel.width = pixel.height = 1;
    probe = pixel.getContext('2d', {willReadFrequently:true});

    // The injected artwork owns the SVG and hotspot. A missing asset keeps
    // the native pointer. Don't style the surrounding page or blank areas.
    document.documentElement.style.setProperty('--amadeus-hover-cursor', window.OrbitPointers?.hover?.css || 'pointer');
    const style = document.createElement('style');
    style.textContent = 'body{cursor:auto!important}body[data-motion]:not([data-motion="home"]) #amadeus-orbit{display:none!important}' +
      'body[data-pointer-target="actor"] main,body[data-pointer-target="icon"] [data-amadeus-icon],' +
      'body[data-pointer-target="icon"] [data-amadeus-icon] *{cursor:var(--amadeus-hover-cursor)}';
    document.head.append(style);

    const passive = {capture:true,passive:true};
    addEventListener('amadeus:orbit', orbit);
    addEventListener('pointermove', move, passive);
    document.documentElement.addEventListener('pointerleave', clear, {passive:true});
    for (const name of ['pointerdown','pointercancel','blur','pagehide','resize','visibilitychange',
      'amadeus:viewport','amadeus:state','amadeus:motion','amadeus:pickup']) addEventListener(name, clear, passive);
    addEventListener('amadeus:fps', ({detail}) => {
      paused = detail?.paused === true || detail?.fps === 0;
      if (paused) clear();
    });
    addEventListener('amadeus:moving', e => { if (e.detail === true) clear(); });
    reduced.addEventListener('change', clear);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init, {once:true});
  else init();
})();
