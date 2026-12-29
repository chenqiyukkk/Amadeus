// Screen-space physical pixels. Rectangles are half-open. No DOM or saved state.
(function (root) {
  'use strict';
  const sizes = Object.freeze({
    folded: [320, 58, 260, 58],
    chat: [386, 438, 302, 302],
    settings: [634, 480, 318, 315],
    guide: [386, 330, 300, 270]
  });
  const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
  const overlap = (a, b) => a.l < b.r && b.l < a.r && a.t < b.b && b.t < a.b;
  const pad = (a, n) => ({ l:a.l-n, t:a.t-n, r:a.r+n, b:a.b+n });
  const hidden = () => ({ dock:null, panel:null, side:null });

  function bounds(rect, inner = false) {
    if (!rect) return null;
    const { x, y, width, height } = rect;
    if (![x, y, width, height].every(Number.isFinite) || width <= 0 || height <= 0 ||
        x < -2147483648 || y < -2147483648 || x+width > 2147483647 || y+height > 2147483647) return null;
    const start = inner ? Math.ceil : Math.floor, end = inner ? Math.floor : Math.ceil;
    const l = start(x), t = start(y), r = end(x+width), b = end(y+height);
    return r > l && b > t ? { l, t, r, b } : null;
  }

  // Project the obstacles crossing a strip, then visit the unoccupied intervals.
  // Pre-sorted projections let us search edges, never scan pixels or sample a grid.
  function gaps(lo, hi, sorted, start, end, a, b, c, d, visit) {
    for (const box of sorted) {
      if (box[a] >= hi) break;
      if (box[c] >= end || box[d] <= start || box[b] <= lo) continue;
      if (box[a] > lo) visit(lo, box[a]);
      lo = box[b];
      if (lo >= hi) return;
    }
    if (lo < hi) visit(lo, hi);
  }

  function dockAt(work, actor, obstacles, px, side, panel) {
    const width = px(342), height = px(76), y = work.b-px(16)-height;
    const wing = px(22), rise = px(80), span = width+2*wing;
    if (y-rise < work.t || span > work.r-work.l) return null;
    const widen = box => ({ ...box, l:box.l-wing, r:box.r+wing });
    const boxes = obstacles.map(widen);
    if (panel) boxes.push(widen(pad(bounds(panel), px(12))));
    // The tooltip may float over the character. The glass itself must stay clear.
    const body = pad(actor, px(6));
    if (body.t < y+height && body.b > y) boxes.push(body);
    boxes.sort((u,v) => u.l-v.l);
    const center = Math.round((work.l+work.r-width)/2);
    let best = null, distance = Infinity;
    gaps(work.l+wing, work.r-wing, boxes, y-rise, y+height, 'l','r','t','b', (l,r) => {
      if (r-l < width) return;
      const x = clamp(center, l, r-width), dx = Math.abs(x-center);
      if (dx < distance || (dx === distance && side === 'left')) {
        best = { x, y, width, height };
        distance = dx;
      }
    });
    return best;
  }

  function panelAt(work, actor, obstacles, px, mode, side, dock) {
    const [w,h,minW,minH] = sizes[mode].map(px);
    const margin = px(12), area = pad(work, -margin);
    if (area.b-area.t < minH) return null;
    const boxes = obstacles.map(box => pad(box, margin));
    if (dock) boxes.push(pad({
      l:dock.x-px(22), t:dock.y-px(80), r:dock.x+dock.width+px(22), b:dock.y+dock.height
    }, margin));
    const centerY = work.t+(work.b-work.t)*(mode === 'folded' ? .55 : .45);
    let best = null;
    for (const where of [side, side === 'left' ? 'right' : 'left']) {
      const right = where === 'right';
      const l = right ? Math.max(area.l, actor.r+margin) : area.l;
      const r = right ? area.r : Math.min(area.r, actor.l-margin);
      if (r-l < minW) continue;
      const inSide = boxes.filter(box => overlap(box, { ...area, l, r }));
      const byX = inSide.sort((u,v) => u.l-v.l);
      // Any free rectangle can slide up to a blocker bottom or the work edge.
      // This determines the widest possible panel at its minimum height.
      let width = 0;
      for (const y of new Set([area.t, ...byX.map(box => box.b)])) {
        if (y+minH > area.b) continue;
        gaps(l, r, byX, y, y+minH, 'l','r','t','b', (a,b) => { width = Math.max(width,b-a); });
        if (width >= w) break;
      }
      width = Math.min(w, width);
      if (width < minW || (best && width < best.panel.width)) continue;
      const byY = inSide.sort((u,v) => u.t-v.t);
      const ideal = right ? actor.r+px(42) : actor.l-px(42)-width;
      const starts = new Set([clamp(ideal,l,r-width), l, r-width]);
      for (const box of byY) { starts.add(box.r); starts.add(box.l-width); }
      // Fixed width: free vertical intervals change only at these x edges.
      // Compare dimensions first, then preferred side and distance to the anchor.
      for (const x of starts) {
        if (x < l || x+width > r) continue;
        gaps(area.t, area.b, byY, x, x+width, 't','b','l','r', (a,b) => {
          const height = Math.min(h, b-a);
          if (height < minH) return;
          const target = Math.round(centerY-height/2);
          const y = clamp(target, a, b-height);
          const distance = (x-ideal)**2 + (y-target)**2;
          if (!best || width > best.panel.width || height > best.panel.height ||
              (height === best.panel.height && where === best.side && distance < best.distance))
            best = { panel:{ x, y, width, height }, side:where, distance };
        });
      }
      if (best && best.panel.width === w && best.panel.height === h) break;
    }
    return best;
  }

  function plan(input) {
    if (!input) return hidden();
    const { scale, mode, visible = true, side = 'right', blocked } = input;
    const work = bounds(input.work, true), actor = bounds(input.actor);
    if (visible !== true || !work || !actor || !overlap(actor,work) ||
        !Number.isFinite(scale) || scale < .5 || scale > 5 ||
        typeof mode !== 'string' || !Object.hasOwn(sizes,mode) ||
        (side !== 'left' && side !== 'right') || !Array.isArray(blocked) || blocked.length > 4096) return hidden();
    const px = n => Math.ceil(n*scale);
    const obstacles = [];
    for (const item of blocked) {
      const box = bounds(item);
      if (!box) return hidden();
      if (overlap(box, pad(work,px(12)))) obstacles.push(box);
    }
    let dock = dockAt(work,actor,obstacles,px,side);
    let chosen = panelAt(work,actor,obstacles,px,mode,side,dock);
    if (!chosen && dock) {
      const alone = panelAt(work,actor,obstacles,px,mode,side,null);
      if (alone) {
        const moved = dockAt(work,actor,obstacles,px,side,alone.panel);
        if (moved || mode !== 'folded') { dock = moved; chosen = alone; }
      }
    }
    return { dock, panel:chosen?.panel ?? null, side:chosen?.side ?? null };
  }

  const api = Object.freeze({ plan });
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.AmadeusGeometry = api;
})(globalThis);
