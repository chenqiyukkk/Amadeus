/* Standalone, in-memory fixture only. Never included in the injected bundle. */
(()=>{
  'use strict';
  const $=id=>document.getElementById(id);
  const entry=new URLSearchParams(location.search).get('start');
  const storageKey='amadeus.glass.demo.welcome.v1';
  let first=true;
  try{ first=localStorage.getItem(storageKey)!=='1'; }catch{}
  const s={
    visible:true,demo:true,mode:['folded','chat','guide','settings'].includes(entry)?entry:first?'guide':'folded',
    page:'ai',connection:'offline',turns:[],voice:'silent',position:'center',size:80,invite:true,
    screen:'当前预览区域', model:'本机规则',version:'交互演示',info:'演示模式，仅使用示例回复。'
  };
  let returnMode='folded',serial=0;
  const dock=AmadeusGlass.mount($('dock'),{surface:'dock',onIntent:handle});
  const panel=AmadeusGlass.mount($('panel'),{surface:'panel',onIntent:handle});
  const off=()=>s.mode==='hidden';
  function place(el,box,k) {
    el.hidden=!box;
    if(!box)return;
    const px=n=>n/k+'px';
    Object.assign(el.style,{left:px(box.x),top:px(box.y),width:px(box.width),height:px(box.height)});
  }
  function layout(){
    const k=devicePixelRatio,w=innerWidth,h=innerHeight;
    const tall=Math.max(1,Math.min((h-104)*s.size/100,w*.92)), cx=w*({left:.25,center:.5,right:.75}[s.position]);
    const top=Math.max(0,(h-104-tall)/2);
    const actor=$('actor');
    actor.style.setProperty('--cx',cx+'px');
    actor.style.setProperty('--h',tall*4680/4318+'px');
    actor.style.setProperty('--top',(top-tall*181/4318)+'px');
    const frame=AmadeusGeometry.plan({
      work:{x:0,y:0,width:w*k,height:h*k}, scale:k, visible:!off(),mode:s.mode,blocked:[],
      actor:{x:(cx-.17*tall)*k,y:top*k,width:.34*tall*k,height:tall*k}
    });
    place($('panel'),frame.panel,k);
    const d=frame.dock;
    place($('dock'),d&&{x:d.x-22*k,y:d.y-80*k,width:d.width+44*k,height:d.height+80*k},k);
    $('fallback').hidden=off()||!!frame.panel;
    $('restore').hidden=!off();
    document.body.dataset.mode=s.mode;
    document.body.dataset.side=frame.side||'none';
  }
  function render(activate=false){
    dock.render(s);panel.render(s,{activate});layout();
  }
  function reply(question) {
    if(question.includes('こんにちは'))return ['你好。今天过得怎么样？','こんにちは。今日はどんな一日だった？'];
    if(/挥手|举手/.test(question))return ['收到。这份演示只展示对话，动作留给桌面版。'];
    if(/晚安/.test(question))return ['晚安。明天见。','おやすみ。また明日。'];
    if(/你好|早上好/.test(question))return ['你好，我是牧濑红莉栖。今天想聊点什么？','こんにちは、牧瀬紅莉栖よ。'];
    return ['这里是离线界面演示。我能回应「你好」「晚安」和「こんにちは」。'];
  }
  function handle({op,value}){
    let activate=false;
    s.feedback='';
    switch(op) {
      case 'chat':s.mode='chat';activate=true;break;
      case 'fold':s.mode='folded';break;
      case 'settings':
        if(s.mode!=='settings')returnMode=s.mode;
        s.mode='settings';s.page=value;break;
      case 'back':s.mode=returnMode;activate=s.mode==='chat';break;
      case 'guide':s.mode='guide';break;
      case 'skip':case 'done':
        try{localStorage.setItem(storageKey,'1');}catch{}
        s.mode=op==='done'?'chat':'folded';activate=op==='done';break;
      case 'submit': {
        if(s.turns.at(-1)?.answer===null||s.paused)return;
        const id=++serial;
        const t={question:value,answer:null,source:'离线演示',time:new Date().toTimeString().slice(0,5)};
        s.turns.push(t);s.turns=s.turns.slice(-32);activate=true;
        setTimeout(()=>{
          if(serial!==id)return;
          [t.answer,t.japanese]=reply(value);
          render();
        },1450);
        break;
      }
      case 'cancel':
        if(s.turns.at(-1)?.answer===null){serial++;s.turns.at(-1).answer='已取消本次等待。';}
        activate=true;break;
      case 'clear':s.turns=[];activate=true;break;
      case 'position':s.position=value;break;
      case 'size':s.size=Number(value);break;
      case 'voice':s.voice=value;s.feedback='仅预览语言选择，不播放声音。';break;
      case 'pause':
        s.paused=!s.paused;
        dispatchEvent(new CustomEvent('amadeus:fps',{detail:{paused:s.paused,fps:0}}));
        break;
      case 'invite':s.invite=!s.invite; s.feedback='仅预览入口偏好。';break;
      case 'exit':case 'hide':
        s.mode='hidden';
        if(op==='exit'){serial++;s.turns=[];s.paused=false;dispatchEvent(new CustomEvent('amadeus:fps',{detail:{paused:true,fps:0}}));}
        break;
      default:
        s.feedback=({screens:'选屏需要桌面宿主。本次未切换显示器。',credentials:'需要原生安全窗口。此演示不接收密钥。',
          icons:'请在桌面版管理授权。此处未读取任何图标。',retry:'演示未连接服务。',memory:'需在原生窗口确认。此处不保存记忆。',
          review:'仅桌面版可管理本机记录。'})[op]||'此操作仅在桌面版可用。';
    }
    render(activate);
  }
  $('restore').onclick=()=>{
    s.mode='folded';dispatchEvent(new CustomEvent('amadeus:fps',{detail:{paused:s.paused,fps:0}}));render();
  };
  document.addEventListener('keydown',e=>{
    if(!e.isTrusted||e.isComposing||e.defaultPrevented||off())return;
    if(e.altKey&&e.shiftKey&&e.code==='KeyA'){e.preventDefault();handle({op:'chat'});}
    if(e.key==='Escape'&&!e.composedPath().includes($('panel'))){
      if(s.mode==='chat')handle({op:'fold'});
      else if(s.mode==='settings')handle({op:'back'});
      else if(s.mode==='guide')handle({op:'skip'});
    }
  });
  document.addEventListener('click',e=>{
    if(!e.isTrusted||e.composedPath().some(x=>[$('dock'),$('panel'),$('restore')].includes(x)))return;
    if(s.mode==='settings')handle({op:'back'});
    else if(s.mode==='chat')handle({op:'fold'});
  });
  addEventListener('resize',layout);
  render();
})();
