// Work in one wallpaper viewport's CSS pixels. The host converts monitor origins,
// taskbar bounds and DPI before calling plan(). No desktop or DOM access here.
(() => {
  'use strict';

  const clamp = (v, min, max) => Math.min(max, Math.max(min, v));
  const nonnegative = v => Number.isFinite(v) ? Math.max(0, v) : 0;
  const integer = v => Math.min(Number.MAX_SAFE_INTEGER, Math.floor(nonnegative(v)));
  const limit = 9; // per side

  function slice(count, requested, capacity, iconSize) {
    const pages = capacity ? Math.max(1, Math.ceil(count / capacity)) : 1;
    const page = Math.min(integer(requested), pages - 1);
    return { slots: [], page, pages, capacity, iconSize };
  }

  // The ring needs a compact portrait. A caller-supplied exclusion is always
  // respected; if its corners cannot fit inside the ellipse, use side arcs.
  function ring(g, avoid) {
    const { left, right, top, bottom, footer, w, h, gap, count, requested, iconSize } = g;
    const cx = avoid.x + avoid.w / 2, cy = avoid.y + avoid.h / 2;
    const rx = Math.min(cx - left - w / 2, right - cx - w / 2, (right - left) * .4);
    const ry = Math.min(cy - top - h / 2, Math.min(bottom, footer) - cy - h / 2);
    if (rx <= 0 || ry <= 0 ||
        Math.hypot((avoid.w / 2 + w / 2 + gap) / rx, (avoid.h / 2 + h / 2 + gap) / ry) > 1)
      return null;

    // In unit-circle space, every chord must be longer than the diagonal
    // of a padded box. This holds even for an odd, sparsely filled last page.
    const diagonal = Math.hypot((w + gap) / rx, (h + gap) / ry);
    let capacity = 2 * limit;
    while (capacity >= 4 && 2 * Math.sin(Math.PI / capacity) < diagonal) capacity -= 2;
    if (capacity < 4) return null;
    const result = slice(count, requested, capacity, iconSize);
    const start = result.page * capacity, n = Math.min(capacity, count - start);
    for (let i = 0; i < n; i++) {
      const sign = i % 2 ? 1 : -1;
      // Mirror pairs across the vertical axis. For odd n, finish at the apex.
      const angle = n === 1 ? Math.PI / 2 : i === n - 1 && n % 2 ? 0 :
        (2 * Math.floor(i / 2) + 1 + n % 2) * Math.PI / n;
      const y = -Math.cos(angle);
      const side = y < -.8 ? 'top' : y > .8 ? 'bottom' : sign < 0 ? 'left' : 'right';
      result.slots.push({ index: start + i, x: cx + sign * rx * Math.sin(angle),
        y: cy + ry * y, w, h, side });
    }
    return result;
  }

  function arcs(g, avoid) {
    const { left, right, top, bottom, footer, h, gap, count, requested, iconSize } = g;
    const edgeL = clamp(avoid.x, left, right);
    const edgeR = clamp(avoid.x + avoid.w, left, right);
    const cx = (edgeL + edgeR) / 2;
    const inner = (edgeR - edgeL) / 2 + gap;
    const room = [cx - inner - left, right - cx - inner];
    // Shorten only the caption area on narrow screens. Keep two text lines
    // and the requested icon scale; don't force a tiny target into a sliver.
    const minimum = Math.ceil(iconSize + 28 * g.scale);
    const available = room.filter(space => space >= minimum);
    if (!available.length) return slice(count, requested, 0, iconSize);
    const w = Math.floor(Math.min(g.w, ...available));
    const near = inner + w / 2;
    // A common radius keeps the two arcs mirrored with an asymmetric taskbar.
    const far = near + Math.min(Math.min(...available) - w, (right - left) * .105, (bottom - top) * .22);
    const sides = [-1, 1].filter((_, i) => room[i] >= w);
    const clearFooter = sides.every(sign => sign < 0 ? cx - inner <= g.pagerLeft : cx + inner >= g.pagerRight);
    const low = top + h / 2, high = (clearFooter ? bottom : Math.min(bottom, footer)) - h / 2;
    const span = high - low;
    if (span < 0) return slice(count, requested, 0, iconSize);
    const rows = Math.min(limit, 1 + Math.floor(span / (h + gap)));
    const capacity = rows * sides.length;
    const result = slice(count, requested, capacity, iconSize);
    const start = result.page * capacity, n = Math.min(capacity, count - start);
    for (let i = 0; i < n; i++) {
      const lane = i % sides.length, sign = sides[lane];
      const amount = Math.ceil((n - lane) / sides.length);
      const t = (amount - 1) / Math.max(1, rows - 1);
      // Small groups gather near the face; larger groups use the full height.
      // The concave spacing curve always leaves at least one box plus a gap.
      const spread = Math.min(span * (1 - Math.pow(1 - t, 1.45)), (amount - 1) * (h + gap) * 2.15);
      const middle = clamp(low + span * .445, low + spread / 2, high - spread / 2);
      const dy = amount === 1 ? 0 : (Math.floor(i / sides.length) / (amount - 1) - .5) * spread;
      const u = span ? 2 * dy / span : 0;
      const radius = Math.sqrt(far * far - (far * far - near * near) * u * u);
      result.slots.push({ index: start + i, x: cx + sign * radius,
        y: middle + dy, w, h, side: sign < 0 ? 'left' : 'right' });
    }
    return result;
  }

  function plan(options = {}) {
    const width = nonnegative(options.width), height = nonnegative(options.height);
    const inset = options.insets || {};
    const x0 = nonnegative(inset.left), y0 = nonnegative(inset.top);
    const x1 = width - nonnegative(inset.right), y1 = height - nonnegative(inset.bottom);
    const scale = Number.isFinite(options.scale) ? clamp(options.scale, .65, 3) : 1;
    const count = integer(options.count), requested = options.page;
    const iconSize = Math.round(scale * clamp(32 + Math.min(width, height) / 45, 40, 64));
    if (!(x1 > x0 && y1 > y0) || width > 1e6 || height > 1e6)
      return slice(count, requested, 0, iconSize);
    const dx = x1 - x0, dy = y1 - y0;
    const marginX = clamp(dx * .03, 8 * scale, 80 * scale);
    const marginY = clamp(dy * .047, 8 * scale, 96 * scale);
    const gap = clamp(Math.min(dx, dy) * .014, 8 * scale, 18 * scale);
    const pagerHalf = Math.min(180 * scale, dx * .3);
    const g = {
      left: x0 + marginX, right: x1 - marginX, top: y0 + marginY, bottom: y1 - marginY,
      pagerLeft: x0 + dx / 2 - pagerHalf, pagerRight: x0 + dx / 2 + pagerHalf,
      footer: y1 - 84 * scale - gap, gap, count, requested, iconSize, scale,
      w: Math.round(iconSize + 60 * scale), h: Math.round(iconSize + 44 * scale)
    };
    const a = options.avoid;
    const valid = a && [a.x, a.y, a.w, a.h].every(Number.isFinite) && a.w >= 0 && a.h >= 0;
    if (a && !valid) return slice(count, requested, 0, iconSize);
    const body = a || { x: x0 + dx * .34, y: y0, w: dx * .32, h: dy };
    if (options.mode === 'ring') {
      const axis = (g.top + Math.min(g.bottom, g.footer)) / 2;
      const portrait = a || { x: body.x, w: body.w, y: axis - dy * .19, h: dy * .38 };
      const full = ring(g, portrait);
      if (full) return full;
    }
    return arcs(g, body);
  }

  function neighbor(slots, index, key) {
    const pivot = slots.find(s => s.index === index);
    if (!pivot || !['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(key)) return index;
    const horizontal = key === 'ArrowLeft' || key === 'ArrowRight';
    const sign = key === 'ArrowLeft' || key === 'ArrowUp' ? -1 : 1;
    const ring = slots.some(s => s.side === 'top' || s.side === 'bottom');
    let best = Infinity, bestCross = Infinity, target = index;
    for (const slot of slots) {
      const x = slot.x - pivot.x, y = slot.y - pivot.y;
      const forward = sign * (horizontal ? x : y);
      const cross = Math.abs(horizontal ? y : x);
      if (forward <= .01) continue;
      // Stay in an arc for Up/Down, cross over for Left/Right. On a ring,
      // step one row at a time to avoid skipping the bulging middle items.
      if (!ring && horizontal === (slot.side === pivot.side)) continue;
      const score = !horizontal && ring ? forward : forward + 2 * cross + cross * cross / forward;
      if (score < best || (score === best && cross < bestCross)) {
        best = score; bestCross = cross; target = slot.index;
      }
    }
    return target;
  }

  const api = Object.freeze({ plan, neighbor });
  if (typeof window !== 'undefined') window.OrbitLayout = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})();
