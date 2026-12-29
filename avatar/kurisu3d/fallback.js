'use strict';
// A missing bundle cannot report its own failure. In a WebView let the host
// select its trusted fallback instead of attempting an unauthorized navigation.
(() => {
  function fallback() {
    document.body.dataset.ready = 'false';
    document.getElementById('error').hidden = false;
    window.__amadeusStageFault = true;
    if (location.protocol !== 'file:' || new URLSearchParams(location.search).get('fallback') === '0') return;
    const target = new URL('../index.html', location.href);
    target.search = location.search;
    location.replace(target.href);
  }
  if (!window.__kurisuStartup) fallback();
  else window.__kurisuStartup.catch(error => {
    console.error('3D startup failed:', error.message);
    fallback();
  });
})();
