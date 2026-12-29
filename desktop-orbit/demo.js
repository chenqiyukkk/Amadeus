(() => {
  'use strict';
  // Offline demonstration only. This file never posts a web message.
  const demo = new URLSearchParams(location.search);
  const note = document.getElementById('cue');
  let timer;
  const say = text => {
    clearTimeout(timer);
    note.textContent=text;
    timer=setTimeout(()=>note.textContent='',2600);
  };
  if (!window.OrbitFixture) {
    note.textContent = '请先运行 desktop-orbit/Verify.cmd 构建离线演示。';
    return;
  }
  const list = OrbitFixture;
  const show = () => AmadeusOrbit.mount(list,{
    insets:{bottom:48}, onRequest:id=>{
      const chosen = list.find(x=>x.id===id);
      if (chosen) say('已选中「'+chosen.name+'」 · 演示不会打开程序');
    },
    onExit:()=>say('环绕图标已收起 · 按 O 重新显示')
  });
  if (demo.get('host')==='1') return;
  if (!demo.has('view')) dispatchEvent(new CustomEvent('amadeus:motion',{detail:'front'}));
  show();
  window.addEventListener('keydown',e=>{
    if(e.isTrusted && !e.repeat && !e.altKey && !e.ctrlKey && !e.metaKey && e.key.toLowerCase()==='o') {
      if (AmadeusOrbit.status()) AmadeusOrbit.unmount(); else show();
    }
  });
})();
