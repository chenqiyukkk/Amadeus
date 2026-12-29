(() => {
  'use strict';
  if (window !== window.top || location.origin !== 'https://amadeus.invalid' ||
      location.pathname !== '/wallpaper.html' || new URLSearchParams(location.search).get('preview') !== '1' ||
      !window.chrome?.webview || typeof window.amadeusMacCSS !== 'string' || !window.amadeusMacCSS.trim()) return;

  function mount() {
    if (window.amadeusMac || document.getElementById('amadeus-mac')) return;
    const host = document.createElement('div');
    host.id = 'amadeus-mac';
    host.dataset.state = 'close';
    const root = host.attachShadow({mode:'open'});
    const css = document.createElement('style');
    css.textContent = window.amadeusMacCSS;
    // All paths, controls and copy are local constants. No user data enters the markup.
    const paths = {
      brand:'M3 20 11 4h2l8 16M7 14h10M10 18h4',
      finder:'M3 8V6q0-2 2-2h5l3 3h6q2 0 2 2v9q0 2-2 2H5q-2 0-2-2V8Zm0 2h18',
      search:'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0Zm-2 5 6 6',
      chat:'M3 11c0-10 18-10 18 0 0 5-5 9-11 8l-5 2 1-4q-3-2-3-6Zm5 0h.1m3.9 0h.1m3.9 0h.1',
      views:'M16 8a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM5 20c0-8 14-8 14 0',
      orbit:'M14 12a2 2 0 1 1-4 0 2 2 0 1 1 4 0Zm-1-8a8 8 0 1 0 7 8m1-6a3 3 0 1 1-6 0 3 3 0 1 1 6 0Z',
      pause:'M9 3A9.1 9.1 0 1 0 21 15 9.5 9.5 0 0 1 9 3ZM17 3v5m-2.5-2.5h5',
      help:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0ZM9 9c1-4 8-2 5 2l-2 2v.5M12 17h.1',
      controls:'M3 7h6m5 0h7M3 17h10m5 0h3M14 7a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0ZM18 17a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0Z',
      full:'M4 8V4h4m8 0h4v4m0 8v4h-4m-8 0H4v-4M12 8v.1M12 11v6m-3-5h6',
      folded:'M15.5 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0ZM5 20v-3q0-4 4-4h6q4 0 4 4v3M7 16l9 4m1-4-9 4',
      next:'M9 6l6 6-6 6'
    };
    const glyph = key => `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${paths[key]}"/></svg>`;
    const art = key => `<i class="art ${key}">${glyph(key)}</i>`;
    const tabs = {finder:'常用操作',views:'角色构图',orbit:'环绕图标',help:'使用说明'};
    const side = key => `<button data-tab="${key}">${glyph(key)}${tabs[key]}</button>`;
    const tile = (key,label,control) => `<button ${control} aria-label="${label}">${art(key)}<span>${label}</span></button>`;
    const row = (key,label,description,control) => `<button class="row" ${control}>${art(key)}
      <span><strong>${label}</strong><small>${description}</small></span>${glyph('next')}</button>`;
    const toggle = row('orbit','显示或隐藏环绕图标','切换人物周围的快捷入口','data-post="mac.orbit"');
    const pages = {
      finder: row('chat','输入消息','打开文字与语音输入窗口','data-post="summon"') +
        row('views','切换构图','全身、正面半身或抱臂半身','data-tab="views"') + toggle +
        row('pause','暂停预览','从任务栏托盘选择「恢复」继续','data-post="mac.pause"'),
      views: row('full','全身 · 居中','显示完整人物','data-post="mac.full"') +
        row('views','正面 · 半身','拉近视角，面向你交谈','data-post="mac.front"') +
        row('folded','抱臂 · 半身','切换到抱臂姿势','data-post="mac.folded"'),
      orbit: toggle + `<article><h3>选择图标</h3>右键任务栏托盘中的 Amadeus，选择「选择环绕图标…」。
        需要个人快捷方式时，再允许列出名称。<h3>打开项目</h3>点击人物周围的图标，在系统确认窗口中核对目标。选择「否」可取消。</article>`,
      help: `<article><h3>与 Amadeus 对话</h3>点击人物或从任务栏托盘选择「输入消息」。按回车发送，按 Esc 放弃草稿。
        <h3>显示快捷栏</h3>把鼠标移到画面底边中央。移开鼠标后，快捷栏会自动收起。
        <h3>返回控制窗口</h3>右键任务栏托盘中的 Amadeus，选择「返回调试窗口」。</article>`
    };
    root.innerHTML = `
      <header>
        <div class="left">
          <button data-ui="finder" aria-label="Amadeus 常用操作">${glyph('brand')}<b>Amadeus</b></button>
          <button data-tab="views" class="extra">构图</button>
          <button data-tab="orbit" class="optional">图标</button>
          <button data-tab="help" class="optional">帮助</button>
        </div>
        <div class="right">
          <button data-post="summon" class="extra" aria-label="输入消息">${glyph('chat')}</button>
          <button data-ui="search" aria-label="快捷提问">${glyph('search')}</button>
          <button data-ui="finder" class="extra" aria-label="常用操作">${glyph('controls')}</button>
          <time></time>
        </div>
      </header>
      <div class="edge">
        <nav aria-label="快捷栏">
          ${tile('finder','常用操作','data-ui="finder"')}
          ${tile('search','快捷提问','data-ui="search"')}
          ${tile('chat','输入消息','data-post="summon"')}
          ${tile('views','角色构图','data-tab="views"')}
          ${tile('orbit','环绕图标','data-post="mac.orbit"')}
          <s></s>${tile('pause','暂停预览','data-post="mac.pause"')}
        </nav>
      </div>
      <section class="finder-panel" role="dialog" aria-label="Amadeus 操作">
        <aside>
          <div class="lights">
            <button data-ui="close" aria-label="关闭">×</button>
            <button data-ui="dock" aria-label="收起到快捷栏">−</button>
            <button data-ui="expand" aria-label="切换窗口大小">+</button>
          </div>
          <h4>桌面</h4>${side('finder')}${side('views')}${side('orbit')}
          <h4>支持</h4>${side('help')}
        </aside>
        <div class="pane"><div class="toolbar"><h2></h2><button data-ui="search" aria-label="快捷提问">${glyph('search')}</button></div>
          <div class="content"></div>
        </div>
      </section>
      <section class="search-panel" role="dialog" aria-label="快捷提问">
        <div class="question">${glyph('search')}<strong>向 Amadeus 提问</strong><button data-ui="close" aria-label="关闭">Esc</button></div>
        ${row('chat','打开输入框','输入文字或录制语音，确认后发送','data-post="summon"')}
        <p>可以试试说「查看音量」或「应用清单」</p>
      </section>`;
    root.prepend(css);
    document.body.append(host);
    const edge = root.querySelector('.edge');
    const panel = root.querySelector('.finder-panel');
    const clock = root.querySelector('time');
    let dismiss, tick, paused = false;
    function updateClock() {
      clearTimeout(tick);
      if (paused || document.hidden) return;
      const now = new Date();
      clock.textContent = '周' + '日一二三四五六'[now.getDay()] + ' ' + now.toTimeString().slice(0,5);
      tick = setTimeout(updateClock, 60020 - Date.now() % 60000);
    }
    function show(state, tab = 'finder') {
      if (!['close','finder','search','dock'].includes(state) || (paused && state !== 'close')) return false;
      clearTimeout(dismiss);
      if (state === 'finder') {
        if (!Object.hasOwn(pages, tab)) return false;
        root.querySelector('h2').textContent = tabs[tab];
        const content = root.querySelector('.content');
        content.innerHTML = pages[tab];
        content.scrollTop = 0;
        for (const b of root.querySelectorAll('aside [data-tab]'))
          b.setAttribute('aria-pressed', String(b.dataset.tab === tab));
      } else panel.classList.remove('large');
      host.dataset.state = state;
      return true;
    }
    const hide = () => show('close');
    const posts = new Set(['summon','mac.front','mac.folded','mac.full','mac.orbit','mac.pause']);
    root.addEventListener('click', event => {
      event.stopPropagation();
      const button = event.target.closest('button');
      if (!button || paused || !event.isTrusted || event.button !== 0 || event.detail > 1 ||
          event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || document.hidden) return;
      const {post,tab,ui} = button.dataset;
      if (posts.has(post)) {
        if (event.detail !== 1 || !document.hasFocus()) return;
        hide();
        window.chrome.webview.postMessage(post);
      } else if (tab) show('finder', tab);
      else if (ui === 'expand') panel.classList.toggle('large');
      else show(ui === host.dataset.state ? 'close' : ui);
    });
    edge.addEventListener('pointerenter', event => {
      clearTimeout(dismiss);
      if (event.isTrusted && event.pointerType === 'mouse' && !event.buttons && host.dataset.state === 'close') show('dock');
    });
    edge.addEventListener('pointerleave', () => {
      if (host.dataset.state === 'dock') dismiss = setTimeout(hide, 250);
    });
    addEventListener('pointerdown', event => {
      if (host.dataset.state !== 'close' && !event.composedPath().includes(host)) hide();
    }, {capture:true,passive:true});
    addEventListener('keydown', event => {
      if (host.dataset.state === 'close' || event.key !== 'Escape' || event.isComposing) return;
      event.preventDefault();
      event.stopPropagation();
      hide();
    }, true);
    addEventListener('blur', hide);
    addEventListener('pagehide', hide);
    document.addEventListener('visibilitychange', () => { hide(); updateClock(); });
    addEventListener('amadeus:state', ({detail}) => { if (detail?.state === 'listening') hide(); });
    addEventListener('amadeus:fps', ({detail}) => {
      const next = detail?.paused === true || detail?.fps === 0;
      if (paused === next) return;
      paused = host.hidden = next;
      hide();
      updateClock();
    });
    updateClock();
    Object.defineProperty(window,'amadeusMac',{value:Object.freeze({test:state => show(state),hide})});
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded',mount,{once:true});
  else mount();
})();
