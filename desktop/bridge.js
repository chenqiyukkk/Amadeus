(() => {
  "use strict";
  if (window !== window.top || location.origin !== "https://amadeus.invalid") return;
  window.addEventListener("error", e => {
    if (e.target instanceof HTMLScriptElement || e instanceof ErrorEvent)
      window.__amadeusStageFault = true;
  }, true);

  // Limit main-document rAF without changing the timestamp used by animation engines.
  const request = window.requestAnimationFrame.bind(window);
  addEventListener('DOMContentLoaded', () => {
    if (location.pathname !== '/wallpaper.html') return;
    const style=document.createElement('style');
    style.textContent='#caption[data-ja]::after{content:attr(data-ja);display:block;font-size:.79em;line-height:1.48;color:#c8e7f8;letter-spacing:.03em;margin-top:.16em}';
    document.head.append(style);
  }, {once:true});
  const cancel = window.cancelAnimationFrame.bind(window);
  const queue = new Map();
  function actionInProgress() {
    // Include the final hold of the prop. Its hand can settle before the
    // actual 'store'/'miss' phase completes. No timer survives a pause.
    const phase = document.body?.dataset.motion;
    return moving || document.body?.dataset.audioClock==='true' || document.body?.dataset.walk==='true' || document.body?.dataset.performing==='true' ||
      performance.now() < reactionUntil ||
      phase === 'reach' || phase === 'store' || phase === 'miss';
  }
  let nextId = 0, frame = 0, timer = 0, due = 0, fps = 15, moving = false;
  let lastTick=0, reactionUntil=0;
  function wakeMotion() {
    if (fps !== 12) return;
    due=Math.min(due,lastTick+1000/30);
    if (timer) { clearTimeout(timer); timer=0; schedule(); }
  }
  window.addEventListener('amadeus:moving', e => {
    moving = e.detail === true;
    // The first moving frame may run inside a 12 Hz idle dispatch. Do not
    // leave its 83 ms deadline in place after movement has started.
    if (moving) wakeMotion();
  });

  function schedule() {
    if (!fps || !queue.size || timer || frame) return;
    const wait = due - performance.now();
    // Use native display ticks during movement. Reserve a sleep timer for idle.
    if (!actionInProgress() && fps < 30 && wait > 25) {
      timer = setTimeout(() => { timer = 0; schedule(); }, wait - 16);
    } else {
      frame = request(tick);
    }
  }
  function tick(now) {
    frame = 0;
    if (!fps) return;
    if (now + 1.75 >= due) {
      lastTick=now;
      const step = 1000 / (actionInProgress() && fps === 12 ? 30 : fps);
      due = due > 0 && now - due < step * .84 ? due + step : now + step;
      for (const id of Array.from(queue.keys())) {
        const fn = queue.get(id);
        if (!fn) continue;
        queue.delete(id);
        try { fn(now); } catch (error) { reportError(error); }
      }
    }
    schedule();
  }
  window.requestAnimationFrame = fn => {
    if (typeof fn !== "function") throw new TypeError("Animation callback required");
    const id = ++nextId;
    queue.set(id, fn);
    schedule();
    return id;
  };
  window.cancelAnimationFrame = id => queue.delete(id);

  window.chrome.webview.addEventListener("message", ({ data }) => {
    if (data?.type === "rate" && [0, 12, 15, 30].includes(data.fps)) {
      if (frame) cancel(frame);
      if (timer) clearTimeout(timer);
      frame = timer = due = 0;
      fps = data.fps;
      if (!fps) reactionUntil=0;
      schedule();
      window.dispatchEvent(new CustomEvent("amadeus:fps", { detail: { fps, paused: !fps } }));
    } else if (data?.type === "desktop-card") {
      window.amadeusLayout?.avoid(data);
    } else if (data?.type === "actor-tap" && fps>0) {
      // The native target reports monitor coordinates after CSS placement.
      // Undo the actor's scale around the eye anchor before testing face zones.
      const positioned=Number.isFinite(data.x) && Number.isFinite(data.y);
      const layout=positioned && window.amadeusLayout?.measure();
      const anchors=positioned && window.amadeusAvatar?.getAnchors();
      const source=layout && anchors?.eyes;
      // Half-length artwork has no extra native CSS transform. Its anchors
      // are already expressed in the host's physical monitor coordinates.
      const direct=anchors && ['front','folded'].includes(anchors.art);
      if (positioned && !direct && (!source || !(layout.actor.height>0))) return;
      const scale=layout ? layout.actor.height/layout.height : 1;
      const x=source ? source.x+(data.x-layout.eyes.x/layout.width)/scale : direct ? data.x : undefined;
      const y=source ? source.y+(data.y-layout.eyes.y/layout.height)/scale : direct ? data.y : undefined;
      if (window.amadeusAvatar?.tap?.(x,y)) {
        // The short blink and answering nod run while the host is still
        // idle. Render the existing reaction at the gesture frame rate.
        reactionUntil=performance.now()+1300;
        wakeMotion();
      }
    } else if (["shelf-hover","actor-hover","ring-hover"].includes(data?.type) &&
               Number.isFinite(data.x) && Number.isFinite(data.y)) {
      const placed=window.amadeusLayout?.measure(), source=window.amadeusAvatar?.getAnchors()?.eyes;
      const clamp=x=>Math.max(0,Math.min(1,x));
      const scale=placed && data.type==="actor-hover" ? placed.actor.height/placed.height : 1;
      const normalizedX=placed && source ? clamp(source.x+(data.x-placed.eyes.x/placed.width)/scale) : data.x;
      const normalizedY=placed && source ? clamp(source.y+(data.y-placed.eyes.y/placed.height)/scale) : data.y;
      if (data.type==="ring-hover")
        window.dispatchEvent(new CustomEvent("amadeus:orbit",{detail:{phase:"enter",targetId:"shell-item",normalizedX,normalizedY}}));
      else
        window.dispatchEvent(new CustomEvent("amadeus:hover",{detail:{targetId:data.type==="actor-hover"?"actor":"native-orbit",normalizedX,normalizedY}}));
    } else if (data?.type === "actor-leave") {
      window.dispatchEvent(new CustomEvent("amadeus:leave",{detail:{targetId:"actor"}}));
    } else if (data?.type === "ring-leave") {
      window.dispatchEvent(new CustomEvent("amadeus:orbit",{detail:{targetId:"shell-item",phase:"leave"}}));
    } else if (data?.type === "shelf-leave") {
      window.dispatchEvent(new CustomEvent("amadeus:leave",{detail:{targetId:"native-orbit"}}));
    } else if (data?.type === "hideMenu") {
      window.amadeusMac?.hide();
    } else if (data?.type === "viewport") {
      window.dispatchEvent(new CustomEvent("amadeus:viewport", {detail: {w: data.w, h: data.h}}));
    } else if (data?.type === "mouth" && typeof data.active==="boolean" &&
               Number.isFinite(data.open) && data.open>=0 && data.open<=1) {
      window.amadeusMouth=data.active ? data.open : null;
      document.body.dataset.audioClock=String(data.active);
      if(data.active)wakeMotion();
      if(!data.active) {
        const caption=document.getElementById("caption");
        // A cached greeting can finish before its gesture. Its caption is
        // owned by the ambient state, which is also dismissed by real input.
        if(caption && !caption.hasAttribute('data-ambient')){
          caption.hidden=true;caption.textContent='';caption.classList.remove('shown');delete caption.dataset.ja;
        }
      }
    } else if (data?.type === "outfit" && (data.name==="lab" || data.name==="classic")) {
      window.dispatchEvent(new CustomEvent("amadeus:outfit", {detail:data.name}));
    } else if (data?.type === "stroll-stop") {
      window.amadeusStroll?.stop();
    } else if (data?.type === "motion") {
      window.dispatchEvent(new CustomEvent("amadeus:motion", {detail:data.mode}));
    } else if (data?.type === "pickup") {
      window.dispatchEvent(new CustomEvent("amadeus:pickup", { detail: { phase: data.phase, shortcut: !!data.shortcut } }));
    } else if (data?.type === "state") {
      const caption = document.getElementById("caption");
      if (caption) {
        if (data.detail?.state==="speaking" && typeof data.ja==="string" && data.ja.length<=240)
          caption.dataset.ja=data.ja;
        else delete caption.dataset.ja;
      }
      // A new PCM chunk can change the subtitle before a gesture finishes.
      // The stage owns gesture timing. Keep only the same live action, so a
      // later chunk can neither restart it nor select another action.
      const keep = data.detail?.action==="none" && typeof data.continuing==="string" &&
        data.continuing===document.body?.dataset.action;
      const detail = keep ? {...data.detail, action:data.continuing} : data.detail;
      window.dispatchEvent(new CustomEvent("amadeus:state", { detail }));
    }
  });
})();
