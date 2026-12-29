// Local artwork only. The caller decides which surface gets a cursor.
(() => {
  'use strict';

  const size = 34, x = 2, y = 2;
  const rim = `
    <linearGradient id="rim" gradientUnits="userSpaceOnUse" x1="4" y1="4" x2="18" y2="30">
      <stop stop-color="#ffe6a1"/>
      <stop offset=".28" stop-color="#c28b41"/>
      <stop offset=".46" stop-color="#fff2bc"/>
      <stop offset=".67" stop-color="#be793a"/>
      <stop offset=".92" stop-color="#fff0b2"/>
      <stop offset="1" stop-color="#df9a4f"/>
    </linearGradient>`;
  const porcelain = `
    <linearGradient id="glaze" gradientUnits="userSpaceOnUse" x1="6" y1="18" x2="17" y2="11">
      <stop stop-color="#aabbe1"/>
      <stop offset=".36" stop-color="#fff8df"/>
      <stop offset=".62" stop-color="#ffffff"/>
      <stop offset="1" stop-color="#ffedc3"/>
    </linearGradient>`;
  const amber = `
    <linearGradient id="glaze" gradientUnits="userSpaceOnUse" x1="6" y1="18" x2="17" y2="11">
      <stop stop-color="#e56c1c"/>
      <stop offset=".35" stop-color="#ffad22"/>
      <stop offset=".68" stop-color="#ffdc5b"/>
      <stop offset="1" stop-color="#fff9ba"/>
    </linearGradient>`;

  // Keep the point and the silhouette still when crossing a hit target.
  const arrow = `
    <path fill="#131933" stroke="#131933" stroke-width=".65" stroke-linejoin="round"
      d="M2 2 26 15.1Q27.8 16.3 25.65 17L17.65 19.15 23.2 27.8Q23.86 28.9 22.6 29.69L18.65 32.1Q17.55 32.7 16.88 31.6L11.22 22.7 5.75 28.15Q4.25 29.68 4.07 27.6Z"/>
    <path fill="url(#rim)" d="M3.5 4.2 24.67 15.95 15.62 18.34 22.05 28.45 18.1 30.85 11.44 20.56 5.38 26.47Z"/>
    <path fill="url(#glaze)" d="M4.64 6.08 22.1 15.7 13.98 17.75 20.61 28.12 18.39 29.45 11.66 18.99 6.15 24.08Z"/>
    <path fill="#fff" opacity=".75" d="M4.64 6.08 9.75 13.86 6.15 24.08Z"/>
    <path fill="#fff" opacity=".7" d="M4.64 6.08 22.1 15.7 17.9 15.2Z"/>
    <path fill="#493366" opacity=".24" d="M21.5 15.84 13.98 17.75 20.61 28.12 12.58 17.25Z"/>
    <g transform="rotate(-32 11 15)">
      <path fill="#ff795d" stroke="#502441" stroke-width=".88" stroke-linejoin="round"
        d="M11 11.65 13.4 15 11 18.35 8.6 15Z"/>
      <path fill="#bd3547" d="M8.95 15H13.05L11 17.8Z"/>
      <path fill="#ffb08b" d="M11 12.2V15H8.95Z"/>
      <path fill="#fff9df" d="M11 12.2 11.7 13.2 10.3 14.3 9.8 13.9Z"/>
    </g>`;
  const sparks = `
    <g stroke="#232043" stroke-linejoin="round" stroke-width="1.05" fill="#ffd360">
      <path d="M23.5 1.5Q24.1 5.95 27.9 6.8 24.05 7.4 23.5 12 22.85 7.4 19.1 6.8 22.9 5.95 23.5 1.5Z"/>
      <path d="M30 8.9 30.8 11.1 32.8 11.9 30.8 12.6 30 14.7 29.2 12.6 27.3 11.9 29.2 11.1Z"/>
    </g>
    <path fill="#fffef4" d="M23.5 3.5 24.18 6.1 26.6 6.8 24.18 7.4 23.5 9.9 22.8 7.4 20.4 6.8 22.8 6.1Z"/>`;

  function pointer(glaze, detail, fallback) {
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">
      <defs>${rim}${glaze}</defs>${arrow}${detail}</svg>`;
    const uri = 'data:image/svg+xml,' + encodeURIComponent(svg.replace(/>\s+</g, '><'));
    return Object.freeze({ uri, x, y, size, css: `url("${uri}") ${x} ${y}, ${fallback}` });
  }

  const pointers = Object.freeze({
    normal: pointer(porcelain, '', 'auto'),
    hover: pointer(amber, sparks, 'pointer')
  });
  if (typeof window !== 'undefined') window.OrbitPointers = pointers;
  if (typeof module !== 'undefined' && module.exports) module.exports = pointers;
})();
