(() => {
  'use strict';
  if (window !== window.top || window.AmadeusOrbit) return;
  const node = (tag, cls, text) => {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (text !== undefined) el.textContent = text;
    return el;
  };
  const opaque = /^[0-9a-f]{32}$/;
  const approved = items => {
    if (!Array.isArray(items) || !items.length || items.length > 128) throw Error('Invalid orbit size');
    const seen = new Set();
    return items.map(({ id, name, icon, kind }) => {
      if (typeof id !== 'string' || !opaque.test(id) || seen.has(id) ||
          !['system','shortcut'].includes(kind) || typeof name !== 'string' || !name.trim() ||
          name.length > 255 || /[\p{Cc}\p{Cf}\u2028\u2029]/u.test(name) ||
          typeof icon !== 'string' || icon.length > 200000 ||
          !/^data:image\/png;base64,iVBORw0KGgo[A-Za-z0-9+/]+={0,2}$/.test(icon)) throw Error('Invalid orbit item');
      seen.add(id);
      return Object.freeze({ id, name, icon, kind });
    });
  };
  const signal = (name, detail) => window.dispatchEvent(new CustomEvent(name, {detail: Object.freeze(detail)}));
  const unit = v => Math.min(1, Math.max(0, v));
  let active;
  function unmount() { active?.destroy(); }
  function mount(items, options = {}) {
    unmount();
    const list = approved(items);
    const pointers = window.OrbitPointers, layout = window.OrbitLayout;
    if (!pointers || !layout || !document.body) throw Error('Orbit dependencies missing');
    const host = node('div');
    host.id = 'amadeus-orbit';
    Object.assign(host.style,{position:'fixed', inset:'0', pointerEvents:'none', zIndex:'50'});
    const dom = host.attachShadow({mode:'open'});
    const style = node('style');
    style.textContent = options.css || window.OrbitStyles || '';
    const group = node('div','layer');
    group.setAttribute('role','group');
    group.setAttribute('aria-label','环绕桌面图标');
    const note = node('div','notice');
    note.setAttribute('role','status');
    const cursor = node('style');
    // Own only our page's stylesheet. Never touch native cursor handles or
    // overwrite the host's inline style or pre-existing cursor declarations.
    cursor.textContent = 'body { cursor:' + pointers.normal.css + ' }';
    host.style.setProperty('--orbit-pointer', pointers.hover.css);
    dom.append(style,group,note);
    document.body.append(host);
    const before = document.activeElement;
    const lifecycle = new AbortController();
    const listen = (el, name, fn) => el.addEventListener(name, fn, {signal:lifecycle.signal});
    let paused = false, closed = false, page = 0, focusedIndex = 0, geometry, lastTarget;
    let pending, pendingId, lastOpen = -Infinity, noticeTimer, resizeFrame, hideNotice;
    let buttons = new Map();
    const focusItem = (index, move) => {
      const next = buttons.get(index);
      if (!next) return;
      for (const [i, el] of buttons) el.tabIndex = i === index ? 0 : -1;
      focusedIndex = index;
      if (move) next.focus({preventScroll:true});
    };
    function leave(id) {
      if (!id || id === pendingId) {
        clearTimeout(pending); pendingId = null;
      }
      if (!lastTarget || (id && lastTarget.targetId !== id)) return;
      const old = lastTarget;
      lastTarget = null;
      host.removeAttribute('data-looking');
      signal('amadeus:leave', old);
      signal('amadeus:orbit', {...old,phase:'leave'});
    }
    function look(item, button) {
      if (closed || paused || document.hidden || pendingId === item.id) return;
      if (lastTarget?.targetId === item.id) return;
      leave();
      pendingId = item.id;
      // A dwell filters pass-throughs. Coordinates always point at the icon
      // center, not at the pointer or a text label.
      pending = setTimeout(() => {
        if (closed || paused || document.hidden || !button.isConnected || pendingId !== item.id) return;
        pendingId = null;
        const r = button.querySelector('img').getBoundingClientRect();
        if (!r.width || !r.height) return;
        lastTarget = Object.freeze({ targetId:item.id, normalizedX:unit((r.left+r.width/2)/innerWidth),
          normalizedY:unit((r.top+r.height/2)/innerHeight) });
        host.setAttribute('data-looking','true');
        signal('amadeus:hover', lastTarget);
        signal('amadeus:orbit',{...lastTarget,phase:'enter'});
      }, 85);
    }
    function toast(text) {
      clearTimeout(noticeTimer);
      note.textContent = text;
      note.classList.add('show');
      noticeTimer=setTimeout(hideNotice,2500);
    }
    hideNotice = () => { note.classList.remove('show'); note.textContent=''; };
    function open(e, item, button) {
      e.stopPropagation();
      if (!e.isTrusted || e.button !== 0 || e.detail > 1 || paused || closed || document.hidden ||
          e.ctrlKey || e.altKey || e.shiftKey || e.metaKey || !button.isConnected ||
          !document.hasFocus() || performance.now()-lastOpen < 550) return;
      lastOpen=performance.now();
      leave();
      // This is a request for a native review card. No path or command can
      // cross this boundary. Never signal success for a click.
      options.onRequest?.(item.id);
    }
    function changePage(next, focus = true) {
      if (!geometry?.capacity || next < 0 || next >= geometry.pages || next === page) return;
      page = next;
      focusedIndex = page * geometry.capacity;
      render(focus);
    }
    function navigation(e, index) {
      if (!e.isTrusted || paused || closed || e.ctrlKey || e.metaKey || e.altKey) return;
      let target;
      switch(e.key) {
        case 'ArrowLeft': case 'ArrowRight': case 'ArrowUp': case 'ArrowDown':
          target=layout.neighbor(geometry.slots,index,e.key); break;
        case 'Home': target=geometry.slots[0].index; break;
        case 'End': target=geometry.slots.at(-1).index; break;
        case 'PageUp': changePage(page-1); break;
        case 'PageDown': changePage(page+1); break;
        case 'Enter': case ' ':
          e.stopPropagation();
          if (e.repeat) e.preventDefault();
          return;
        default: return;
      }
      e.preventDefault(); e.stopPropagation();
      if (target !== undefined) focusItem(target,true);
    }
    function buttonFor(s) {
      const item = list[s.index], b = node('button','item');
      b.type='button'; b.tabIndex=-1;
      b.dataset.target=item.id;
      b.setAttribute('aria-label',item.name);
      b.dataset.side=s.side;
      b.style.cssText='left:'+s.x+'px;top:'+s.y+'px;width:'+s.w+'px;height:'+s.h+'px';
      const orb = node('span','orb'), img = node('img');
      img.alt=''; img.draggable=false; img.src=item.icon;
      orb.append(img);
      const label = node('span','label',item.name);
      b.append(orb,label);
      if (item.name.length > 6) b.title=item.name;
      b.addEventListener('pointerenter', e => { if(e.isTrusted && e.pointerType!=='touch') look(item,b); });
      b.addEventListener('pointerleave', () => leave(item.id));
      b.addEventListener('pointercancel', () => leave(item.id));
      b.addEventListener('focus', () => {
        focusItem(s.index,false);
        if (b.matches(':focus-visible')) look(item,b);
      });
      b.addEventListener('blur', () => leave(item.id));
      b.addEventListener('keydown', e => navigation(e,s.index));
      b.addEventListener('click', e => open(e,item,b));
      return b;
    }
    function rails(slots) {
      const svg = document.createElementNS('http://www.w3.org/2000/svg','svg');
      svg.setAttribute('class','rails');
      svg.setAttribute('aria-hidden','true');
      // Small engraved ticks between adjacent objects. Do not draw across
      // the central portrait in asymmetric or paged layouts.
      for (const side of ['left','right','top','bottom']) {
        const vertical = side==='left'||side==='right';
        const points = slots.filter(s=>s.side===side).sort((a,b)=>vertical?a.y-b.y:a.x-b.x);
        for (let i=1;i<points.length;i++) {
          const a=points[i-1], b=points[i];
          const l=Math.hypot(a.x-b.x,a.y-b.y);
          if(l<100 || l>Math.max(innerHeight, innerWidth)*.38) continue;
          const g = document.createElementNS(svg.namespaceURI,'g');
          const angle=Math.atan2(b.y-a.y,b.x-a.x)*180/Math.PI;
          g.setAttribute('transform','translate('+ (a.x+b.x)/2 +' '+ (a.y+b.y)/2 +') rotate('+angle+')');
          const marks=document.createElementNS(svg.namespaceURI,'path');
          const span=Math.min(36, (l-90)*.36);
          if(span>5) marks.setAttribute('d','M'+(-span)+' 0H-6M6 0H'+span+' M-2 0L0 -1.6L2 0L0 1.6Z');
          g.append(marks); svg.append(g);
        }
      }
      return svg;
    }
    function pager() {
      const bar=node('div','pager');
      for (const d of [-1,1]) {
        const b=node('button','step',d<0?'‹':'›');
        b.type='button'; b.setAttribute('aria-label',d<0?'上一页':'下一页');
        b.disabled = d<0?page===0:page===geometry.pages-1;
        b.addEventListener('click',e=>{e.stopPropagation();if(e.isTrusted)changePage(page+d);});
        bar.append(b);
        if(d<0) bar.append(node('span','number',(page+1)+' / '+geometry.pages));
      }
      return bar;
    }
    let settings = { mode:options.mode, scale:options.scale, insets:options.insets, avoid:options.avoid };
    function render(focus = false) {
      if (closed || paused) return;
      leave();
      const bounds = {width:innerWidth,height:innerHeight};
      geometry=layout.plan({...settings,...bounds,page,count:list.length});
      page=geometry.page;
      group.replaceChildren(); buttons.clear();
      group.style.setProperty('--size',geometry.iconSize+'px');
      group.style.setProperty('--bottom', Math.max(0,settings.insets?.bottom||0)+'px');
      const left = settings.insets?.left || 0, right = settings.insets?.right || 0;
      group.style.setProperty('--center', (innerWidth+left-right)/2+'px');
      group.style.setProperty('--pager-scale', Math.min(1, (innerWidth-left-right)*.6/140, settings.scale || 1)+'');
      host.dataset.page=page; host.dataset.pages=geometry.pages;
      if (!geometry.slots.length) {
        cursor.remove();
        toast('当前可用空间不足，请调整视图。');
        return;
      }
      if (!cursor.isConnected) document.head.append(cursor);
      hideNotice();
      group.append(rails(geometry.slots));
      for(const slot of geometry.slots) {
        const b=buttonFor(slot);
        buttons.set(slot.index,b); group.append(b);
      }
      if (geometry.pages>1) group.append(pager());
      focusItem(buttons.has(focusedIndex)?focusedIndex:geometry.slots[0].index,focus);
    }
    function pause(value) {
      if (closed || paused===value) return;
      paused=value;
      if (paused) {
        leave(); cursor.remove(); host.hidden=true; dom.activeElement?.blur();
      } else { host.hidden=false; render(); }
    }
    function destroy() {
      if (closed) return;
      closed=true;
      const restoreFocus=document.activeElement===host;
      lifecycle.abort();
      clearTimeout(noticeTimer);
      cancelAnimationFrame(resizeFrame);
      leave(); cursor.remove(); host.remove(); buttons.clear();
      if (active===api) active=undefined;
      if(restoreFocus && before?.isConnected && before!==document.body) before.focus({preventScroll:true});
    }
    const api = Object.freeze({
      destroy,pause,
      update(patch={}) {
        for(const k of ['mode','scale','insets','avoid']) if (Object.hasOwn(patch,k)) settings[k]=patch[k];
        render(document.activeElement===host);
      },
      focus(){if(!closed&&!paused)focusItem(focusedIndex,true);},
      status(){return {paused,closed,page,pages:geometry.pages,capacity:geometry.capacity,visible:buttons.size};}
    });
    active=api;
    listen(window,'resize',()=>{leave();cancelAnimationFrame(resizeFrame);
      resizeFrame=requestAnimationFrame(()=>render(document.activeElement===host));});
    listen(window,'blur',()=>leave());
    listen(window,'pagehide',destroy);
    listen(document,'visibilitychange',()=>{if(document.hidden)leave();});
    listen(window,'amadeus:fps',({detail})=>{if(typeof detail?.paused==='boolean')pause(detail.paused);});
    listen(window,'amadeus:motion',()=>leave());
    listen(window,'keydown',e=>{
      if(!paused && e.isTrusted && !e.defaultPrevented && e.key==='Escape' &&
          (e.target===host || e.target===document.body)) {
        e.stopPropagation();e.preventDefault();destroy();options.onExit?.();
      }
    });
    try { render(); } catch(error) { destroy(); throw error; }
    return api;
  }
  function connect() {
    if(location.origin!=='https://amadeus.invalid' || location.pathname!=='/wallpaper.html' ||
        !window.chrome?.webview) return;
    const channel=window.chrome.webview;
    channel.addEventListener('message', ({data:d})=>{
      if (d?.type !== 'orbit') return;
      if (!d.enabled) { unmount();return; }
      if (d.enabled!==true || typeof d.session !== 'string' || !opaque.test(d.session)) return;
      const post = value => channel.postMessage('orbit.'+d.session+'.'+value);
      try {
        mount(d.items,{mode:d.mode, insets:d.insets, scale:d.scale, avoid:d.avoid,
          onRequest:id=>post(id),onExit:()=>post('exit')});
      } catch { unmount();post('error'); }
    });
  }
  window.AmadeusOrbit=Object.freeze({mount,unmount,focus:()=>active?.focus(),status:()=>active?.status()||null});
  connect();
})();
