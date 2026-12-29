// Injected by the native wallpaper host and its isolated layout check only.
// Coordinates exposed to the host are physical pixels relative to its monitor.
(() => {
  'use strict';
  if (window !== window.top || location.origin !== 'https://amadeus.invalid' ||
      location.pathname !== '/wallpaper.html' || window.amadeusLayout) return;
  let percent = 72, position = 'center', insets = [0, 0, 0, 0], fitWork = false;
  let field, actor, caption, layout, obstacle;
  const round = n => Math.round(n * 100) / 100;
  const box = (left, top, width, height) => ({
    left:round(left), top:round(top), width:round(width), height:round(height),
    right:round(left + width), bottom:round(top + height)
  });
  function pixels(element) {
    const r = element.getBoundingClientRect(), viewport = field.getBoundingClientRect();
    const sx = field.width / viewport.width, sy = field.height / viewport.height;
    return box((r.left - viewport.left) * sx, (r.top - viewport.top) * sy, r.width * sx, r.height * sy);
  }
  function fitCaption() {
    if (!layout || caption.hidden) return;
    // Measure the real Chinese page and the bridge's Japanese ::after together.
    // Neither the text nor the avatar's pagination / audio events are changed.
    const zone = layout.zone, viewport = field.getBoundingClientRect();
    const limit = zone.height * viewport.height / field.height;
    const fits = size => {
      caption.style.setProperty('--native-font', size + 'px');
      const rect = caption.getBoundingClientRect();
      return rect.height <= limit - .5 && caption.scrollWidth <= caption.clientWidth + 1;
    };
    let hi = Math.min(viewport.width, viewport.height) * .0275, lo = 1;
    if (caption.hasAttribute('data-ambient')) hi = Math.max(13, Math.min(19, hi * .60));
    if (fits(hi)) return;
    for (let i = 0; i < 9; ++i) {
      const mid = (lo + hi) / 2;
      if (fits(mid)) lo = mid;
      else hi = mid;
    }
    fits(lo);
  }
  // A single, static raster per physical viewport. Both the native glass
  // sampler and the WebView see exactly the same artwork on the field canvas.
  let paper = '', flat = false;
  function backdrop() {
    if (!field || !field.width || !field.height) return;
    const key = [field.width, field.height, flat].join('/');
    if (paper === key) return;
    const c = field.getContext('2d');
    if (!c) return;
    paper = key;
    c.save();
    c.setTransform(field.width / 1600, 0, 0, field.height / 1000, 0, 0);
    c.clearRect(0, 0, 1600, 1000);
    if (!flat) {
      function gradient(x,y,X,Y,stops) {
        const g=c.createLinearGradient(x,y,X,Y);
        for (const [at,tone] of stops) g.addColorStop(at,tone);
        return g;
      }
      function glow(x,y,r,tint) {
        const g=c.createRadialGradient(x,y,0,x,y,r);
        g.addColorStop(0,tint+'c9');g.addColorStop(1,tint+'00');
        c.fillStyle=g;c.fillRect(0,0,1600,1000);
      }
      function fold(path, color, line) {
        const p=new Path2D(path);
        c.fillStyle=color;c.fill(p);
        c.strokeStyle=line;c.lineWidth=1.15;c.stroke(p);
      }
      c.fillStyle=gradient(0,0,1500,970,[[0,'#14294b'],[.4,'#566eaa'],[.68,'#537fae'],[1,'#164874']]);
      c.fillRect(0,0,1600,1000);
      glow(1180,-80,890,'#87ddd9');glow(630,225,655,'#beadf4');
      glow(784,455,445,'#ffdfd4');
      fold('M-30 120 C180 695 559 716 997 476 S1446 115 1690 297 V1090 H-30Z',
        gradient(1250,177,1414,845,[[0,'#defaff98'],[.22,'#8bd9ea60'],[.69,'#497aceb8'],[1,'#164775']]),'#e8faff66');
      fold('M-30 198 C190 681 511 830 995 536 S1518 191 1660 272 V1100 H-30Z',
        gradient(46,531,1420,888,[[0,'#b0e8ffa6'],[.27,'#a7d3f8ad'],[.61,'#86adf4af'],[1,'#3097c7da']]),'#ecfdff66');
      fold('M-20 264 C191 676 481 813 866 664 C1181 541 1335 262 1680 250 V1080 H-20Z',
        gradient(1233,372,1393,986,[[0,'#b5f3ffe8'],[.33,'#6cbce2'],[.72,'#4164b4'],[1,'#163769']]),'#e6fbff83');
      fold('M-20 457 C344 915 762 759 1061 681 S1518 495 1690 303 V1050 H-20Z',
        gradient(694,680,741,1024,[[0,'#b0cfffbb'],[.42,'#4c7fcad6'],[1,'#234381']]),'#ffffff41');
      fold('M-20 482 C268 753 544 798 867 812 S1420 767 1650 541 V1030 H-20Z',
        gradient(299,661,200,1040,[[0,'#a2caeae8'],[.42,'#698fcf'],[1,'#38539a']]),'#d9f5ff99');
      glow(34,931,485,'#265697');glow(1575,989,760,'#153775');
    }
    c.restore();
  }
  function setBackdrop(useFlat) { flat = useFlat === true; backdrop(); }
  function captionBand(w,h,workH,band) {
    const [l,,r,b]=insets, pad=(w-l-r)*.025;
    const mid=w/2, edge=h-b-workH*.011-band;
    // ChatSpace normally puts the editor above this band. When an older
    // anchor or a transient card touches it, wrap on both sides equally.
    // The anchor is the physical monitor midpoint, even for a side taskbar.
    let half=mid-Math.max(l,r)-pad;
    if (obstacle && obstacle.bottom>edge && obstacle.top<edge+band) {
      const clearance=Math.max(obstacle.left-mid,mid-obstacle.right)-pad;
      if (clearance>0) half=Math.min(half,clearance);
    }
    half=Math.max(.5,half);
    return box(mid-half,edge,2*half,band);
  }
  function placeCaption(zone,h) {
    caption.style.setProperty('--native-width', zone.width/field.width*100+'%');
    caption.style.setProperty('--native-top', (zone.top+zone.height/2)/h*100+'%');
    document.body.dataset.nativeLayout = 'on';
    fitCaption();
  }
  // Walk distances are in portrait units. Keep the original composition
  // and caption anchor; translate only the already cropped actor canvas.
  // This calculation runs on layout changes, not in the animation loop.
  let offset=0;
  function floor(){
    if(!layout?.unit)return null;
    return {min:layout.min,max:layout.max,unit:layout.unit};
  }
  function shift(distance) {
    if(!layout?.unit || !Number.isFinite(distance) || distance<layout.min || distance>layout.max)return false;
    offset=distance;
    const px=distance*layout.unit;
    actor.style.setProperty('--native-x', ((layout.x+px)*layout.css)+'px');
    return Math.round(px);
  }
  function arrange() {
    layout = null;
    if (!field) return;
    backdrop();
    const body = document.body;
    if (body.dataset.ready !== 'true') {
      delete body.dataset.nativeLayout;
      return;
    }
    const w = field.width, h = field.height, viewport = field.getBoundingClientRect();
    const [l, t, r, b] = insets, workW = w - l - r, workH = h - t - b;
    if (!viewport.width || !viewport.height || !actor.width || actor.height !== h ||
        workW < 64 || workH < 64) {
      delete body.dataset.nativeLayout;
      return;
    }
    if (body.dataset.art !== 'full') {
      offset=0;
      // Portraits have no feet to clear, but use the same monitor anchor.
      const zone=captionBand(w,h,workH,workH*.125);
      layout={w,h,zone};
      placeCaption(zone,h);
      return;
    }
    // Match runStage.geometry's full-body coordinates, including its half-pixel
    // correction. The local canvas has transparent space above and below the art.
    const ensemble = body.dataset.version === 'ensemble.2';
    const unitScale = ensemble ? Math.min(h/5000, w/3940) : Math.min(h/4680,w/1920);
    const sourceH = 4318 * unitScale;
    const sourceTop = ensemble ? Math.round(568 * unitScale) : Math.round((h - sourceH) / 2);
    const pivot = Math.round(actor.width / 2) + w / 2 - Math.round(w / 2);
    const pad = workW * .025, gap = workH * .022, bottomPad = workH * .011;
    const scale = Math.min((fitWork?workH:h) * percent / 100 / sourceH, (workW - 2 * pad) / actor.width,
      (workH * (ensemble ? .948 : .925) - gap - bottomPad) / (sourceTop + sourceH));
    const bodyH = sourceH * scale;
    const desired = position === 'center' ? w / 2 : l + workW * (position === 'left' ? .25 : .75);
    const center = Math.max(l + pad + pivot * scale,
      Math.min(desired, w - r - pad - (actor.width - pivot) * scale));
    const available = workH - (sourceTop + sourceH) * scale - bottomPad - gap;
    const band = Math.min(workH * .125, available);
    const zone = captionBand(w,h,workH,band);
    const top = Math.min(t + (workH - bodyH) / 2, zone.top - gap - bodyH);
    const x = center - pivot * scale, y = top - sourceTop * scale;
    actor.style.setProperty('--native-y', (y * viewport.height / h) + 'px');
    actor.style.setProperty('--native-scale', String(scale));
    const unit=sourceH*scale/4318,css=viewport.width/w;
    let low=l+pad-x,high=w-r-pad-x-actor.width*scale;
    if(obstacle && obstacle.bottom>top && obstacle.top<top+bodyH) {
      // Account for the card shadow. An obstacle touching the starting
      // pose only blocks travel in the direction of that obstacle.
      const margin=Math.max(8,workH*.012);
      if(obstacle.left>=center)high=Math.min(high,obstacle.left-margin-x-actor.width*scale);
      else if(obstacle.right<=center)low=Math.max(low,obstacle.right+margin-x);
      else low=high=0;
    }
    const min=Math.min(0,Math.ceil(low/unit)),max=Math.max(0,Math.floor(high/unit));
    layout = { w, h, sourceTop, pivot, zone, gap, x, css, unit, min, max };
    if(shift(offset)===false) {
      window.amadeusStroll?.stop();
      shift(0);
    }
    placeCaption(zone,h);
  }
  function avoid(rect) {
    if(![rect.left,rect.top,rect.right,rect.bottom].every(Number.isInteger))return;
    obstacle=rect.right>rect.left && rect.bottom>rect.top ? rect:null;
    arrange();
  }
  function set(heightPercent, side, edges, interior = false) {
    if (![58,72,80].includes(heightPercent) || !['left','center','right'].includes(side) ||
        !Array.isArray(edges) || edges.length !== 4 ||
        !Array.from(edges).every(n => Number.isInteger(n) && n >= 0 && n <= 16384)) return false;
    if (field && document.body.dataset.ready === 'true' &&
        (edges[0] + edges[2] > field.width - 64 || edges[1] + edges[3] > field.height - 64)) return false;
    window.amadeusStroll?.stop();
    percent = heightPercent; position = side; insets = edges.slice(); fitWork = interior === true;
    arrange();
    return true;
  }
  function measure() {
    const a = window.amadeusAvatar?.getAnchors();
    if (!layout || !a?.feet || !a.leftFoot || !a.rightFoot || !a.eyes ||
        a.art !== 'full' || a.width !== layout.w || a.height !== layout.h) return null;
    const { w, h, pivot, sourceTop, zone, gap } = layout;
    const rect = pixels(actor), sx = rect.width / actor.width, sy = rect.height / h;
    const centerX = rect.left + pivot * sx;
    const point = p => ({ x:round(centerX + (p.x - .5) * w * sx), y:round(rect.top + p.y * rect.height) });
    const feet = point(a.feet), leftFoot = point(a.leftFoot), rightFoot = point(a.rightFoot);
    const top = rect.top + sourceTop * sy, feetY = Math.max(feet.y, leftFoot.y, rightFoot.y);
    const text = caption.hidden ? null : pixels(caption);
    const [l,t,r,b] = insets;
    const safe = rect.left >= l - 1 && rect.right <= w - r + 1 && top >= t &&
      feetY + gap <= zone.top + 1 && zone.bottom <= h - b && (!text ||
        (text.top >= zone.top - 1 && text.bottom <= zone.bottom + 1 &&
         text.left >= zone.left - 1 && text.right <= zone.right + 1));
    return { width:w, height:h, heightPercent:percent, position, insets:insets.slice(),
      centerX:round(centerX), top:round(top), feetY, bodyHeight:round(feetY - top),
      actualPercent:round((feetY - top) * 100 / h), actor:rect, eyes:point(a.eyes), feet, leftFoot, rightFoot,
      captionZone:{...zone}, caption:text, safe };
  }
  function install() {
    field = document.getElementById('field');
    actor = document.getElementById('actor');
    caption = document.getElementById('caption');
    if (!field || !actor || !caption) { field = null; return; }
    const style = document.createElement('style');
    style.textContent =
      'body[data-native-layout=on][data-art=full] #actor{transform-origin:0 0;' +
      'transform:translate3d(var(--native-x),var(--native-y),0) scale(var(--native-scale))!important}' +
      'body[data-native-layout=on] #caption{left:50%;top:var(--native-top);bottom:auto;text-align:center;' +
      'max-width:var(--native-width);transform:translate(-50%,-50%);transition-property:opacity;' +
      'font-size:var(--native-font);line-height:1.32;letter-spacing:.025em;padding:.29em .9em .36em}' +
      'body[data-native-layout=on] #caption[data-ja]::after{line-height:1.32;margin-top:.12em}' +
      'body[data-native-layout=on] #caption[data-ambient]{background:rgba(13,24,42,.64);' +
      'color:white;letter-spacing:.01em;padding:.48em 1.02em;border-radius:1.1em}';
    let pendingAside = '';
    window.chrome?.webview?.addEventListener('message', ({data}) => {
      if (data?.type === 'ambient-caption') {
        pendingAside = typeof data.text === 'string' && data.text.length <= 48 ? data.text : '';
      } else if (data?.type === 'state') {
        const aside = !!pendingAside && data.detail?.state === 'speaking' &&
          !data.ja && data.detail?.text === pendingAside;
        pendingAside = '';
        caption.toggleAttribute('data-ambient', aside);
      }
    });
    document.head.append(style);
    new MutationObserver(arrange).observe(document.body,
      { attributes:true, attributeFilter:['data-ready','data-viewport','data-art'] });
    new MutationObserver(fitCaption).observe(caption,
      { attributes:true, attributeFilter:['hidden','data-ja','data-ambient'], childList:true, subtree:true, characterData:true });
    addEventListener('resize', arrange);
    arrange();
  }
  window.amadeusLayout = Object.freeze({set, measure, avoid, setBackdrop, floor, shift});
  if (document.readyState === 'loading') addEventListener('DOMContentLoaded', install, {once:true});
  else install();
})();
