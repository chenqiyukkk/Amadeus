(() => {
  'use strict';
  const bridge = window.chrome.webview;
  // Register before the shared menu installs its own Escape handler.
  addEventListener('keydown', event => {
    if (!event.isTrusted || event.isComposing || event.key !== 'Escape') return;
    event.preventDefault();
    event.stopImmediatePropagation();
    bridge.postMessage('shelf.close');
  }, true);

  function start() {
    const root = document.getElementById('amadeus-mac')?.shadowRoot;
    if (!root || !window.AmadeusOrbit) return;
    const note = document.getElementById('note');
    bridge.addEventListener('message', ({data}) => {
      if (data?.type === 'shelf-note' && typeof data.text === 'string') note.textContent = data.text;
      if (data?.type === 'orbit') note.textContent = data.enabled ? '' : '点击快捷栏的环绕图标可重新显示';
    });
    // Only fixed controls may ask the host to act. No keyboard shortcut,
    // window position, shortcut label or executable crosses the bridge.
    function action(button, value) {
      button.addEventListener('click', e => {
        e.stopPropagation();
        if (e.isTrusted && e.button === 0 && e.detail === 1 && !document.hidden &&
            !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.altKey &&
            (value === 'shelf.close' || document.hasFocus())) bridge.postMessage(value);
      });
    }
    const close = document.createElement('button');
    close.id = 'shut';
    close.textContent = '×';
    close.setAttribute('aria-label', '关闭快捷面板');
    root.querySelector('.right').append(close);
    action(close, 'shelf.close');
    action(document.getElementById('ask'), 'summon');

    // Use the same menu and Dock. Replace preview-only instructions locally.
    const content = root.querySelector('.content');
    new MutationObserver(() => {
      const article = content.querySelector('article');
      if (article) {
        const tab = root.querySelector('aside [aria-pressed="true"]')?.dataset.tab;
        article.replaceChildren();
        const tips = tab === 'orbit' ? [
          ['系统图标','快捷面板只提供此电脑、回收站和控制面板，不读取桌面快捷方式。'],
          ['打开项目','点击图标后核对系统确认框中的目标。选择「否」可取消。']
        ] : [
          ['输入消息','点击中间的输入按钮或托盘图标，在原生输入框中发消息。'],
          ['收起面板','按 Esc、点击右上角关闭按钮或切换到其他窗口。'],
          ['恢复壁纸','右键托盘图标，选择「恢复」。']
        ];
        for (const [title, text] of tips) {
          const heading = document.createElement('h3');
          heading.textContent = title;
          article.append(heading, text);
        }
      }
      const pause = content.querySelector('[data-post="mac.pause"] strong');
      if (pause) pause.textContent = '暂停壁纸';
      const description = content.querySelector('[data-post="mac.orbit"] small');
      if (description) description.textContent = '切换面板两侧的系统入口';
    }).observe(content, {childList:true});
    for (const button of root.querySelectorAll('nav [data-post="mac.pause"]')) {
      button.setAttribute('aria-label','暂停壁纸');
      button.querySelector('span').textContent = '暂停壁纸';
    }
    const coord = v => Number.isFinite(v) && v >= 0 && v <= 1;
    addEventListener('amadeus:orbit', ({detail:d}) => {
      if (d?.phase === 'leave') bridge.postMessage('shelf.leave');
      if (d?.phase === 'enter' && coord(d.normalizedX) && coord(d.normalizedY)) {
        bridge.postMessage('shelf.hover.' + Math.round(d.normalizedX * 10000) +
          '.' + Math.round(d.normalizedY * 10000));
      }
    });
    document.body.dataset.shelf = 'ready';
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded',start,{once:true});
  else start();
})();
