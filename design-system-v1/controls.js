const dockButtons = [['chat','对话'],['settings','人物与语音','voice'],['settings','桌面与屏幕','screen'],
  ['pause','暂停壁纸'],['settings','设置','ai']];
function dockHTML(s) {
  return '<nav class="glass dock" aria-label="Amadeus Dock">'+dockButtons.map(([id,label,page],i)=>{
    const active=i===0?s.mode==='chat':i===3?s.paused:s.mode==='settings'&&(i===4?!['voice','screen'].includes(s.page):s.page===page);
    const title=i===3&&s.paused?'恢复壁纸':label;
    const key=['chat','voice','screen',s.paused?'play':'pause','settings'][i];
    return '<button class="slot" '+op(id,page)+' aria-label="'+title+'" data-active="'+active+'">'+
      '<span class="lift">'+tile(key,'dock')+'</span><span class="tip" aria-hidden="true">'+title+'</span></button>';
  }).join('')+'</nav>';
}
function dockMotion(node) {
  const slots=[...node.children];
  let hot=-1, last=NaN;
  function light(index,offset=0) {
    const cursor=index+offset;
    if(index===hot&&cursor===last)return;
    node.classList.toggle('tracking',index>=0&&hot>=0);
    hot=index;
    last=cursor;
    slots.forEach((b,i)=>{
      const d=i-cursor;
      const weight=index<0?0:Math.exp(-1.3*d*d);
      b.classList.toggle('hot',i===index);
      b.style.setProperty('--grow',1+.43*weight);
      b.style.setProperty('--dy',-15*weight+'px');
      b.style.setProperty('--dx',(index<0?0:12*d*Math.exp(-.45*d*d))+'px');
    });
  }
  for(const name of ['pointerover','pointermove','focusin']) node.addEventListener(name,e=>{
    if(!e.isTrusted)return;
    const target=e.target.closest('button');
    const offset=name==='focusin'||!target?0:(e.clientX-target.getBoundingClientRect().left-30)/60;
    light(slots.indexOf(target),Math.round(offset*30)/30);
  });
  for(const name of ['pointerleave','focusout'])node.addEventListener(name,()=>light(-1));
  node.addEventListener('keydown',e=>{
    const i=slots.indexOf(e.target);
    if(!e.isTrusted||i<0)return;
    const next={ArrowRight:(i+1)%5, ArrowLeft:(i+4)%5,Home:0,End:4}[e.key];
    if(Number.isInteger(next)){e.preventDefault(); slots[next].focus();}
  });
}
function mount(element,{surface,onIntent,state,texture,material='backdrop'}={}) {
  if(!['dock','panel'].includes(surface)||typeof onIntent!=='function') throw TypeError('Missing surface or callback');
  const dock=surface==='dock';
  const root=element.shadowRoot||element.attachShadow({mode:'open'});
  if(root.childNodes.length) throw Error('Already mounted');
  const style=document.createElement('style'), content=document.createElement('div'), live=document.createElement('div');
  style.textContent=sheet;
  content.className='surface '+surface+'-area';
  content.dataset.material=material;
  live.className='sr'; live.setAttribute('role','status');
  root.append(style,content,live);
  const find=q=>content.querySelector(q);
  const ui={history:false,index:0,step:0,dialog:'',draft:'',composition:false};
  let s, disposed=false, lastRequest='', pendingClick=false, timer, deferred;
  function say(text) {live.textContent=text;}
  function notify(text) {
    const note=find('.notice');
    if(note) note.textContent=text; else say(text);
  }
  function send(id,value) {
    if(disposed||!s?.visible||document.hidden)return;
    // Ignore repeats only for actions awaiting a native acknowledgement.
    if(pendingClick && lastRequest===id)return;
    if(!['settings','voice','position','size','chat','fold','back','guide'].includes(id)){
      lastRequest=id;pendingClick=true;
      clearTimeout(timer);timer=setTimeout(()=>{pendingClick=false;},550);
    }
    onIntent(value===undefined?{op:id}:{op:id,value});
  }
  function tuneInput() {
    const input=find('textarea');
    if(!input)return;
    input.style.height='auto';
    input.style.height=Math.min(76,input.scrollHeight)+'px';
    const b=find('[data-op="submit"]');
    if(b)b.disabled= !input.value.trim()||s.busy||s.paused||ui.composition||
      ['stopped','unknown','connecting'].includes(s.connection);
  }
  function focus() {
    if(!s?.visible||disposed)return;
    (find('[data-op="dismiss"]')||find('textarea')||find('[aria-current]')||find('.primary')||find('button'))?.focus({preventScroll:true});
  }
  function refresh(auto=false) {
    const previous=root.activeElement, field=find('textarea'), selected=previous===field&&!!field;
    if(field)ui.draft=sensitive.test(field.value)?'':field.value;
    const caret=selected?[field.selectionStart,field.selectionEnd]:null;
    const scroll=find('.prefs'), log=find('.transcript');
    const logTop=log?.scrollTop;
    const keepLog=log&&!auto&&!ui.history&&log.scrollHeight-log.clientHeight-logTop>8;
    const top=scroll?.scrollTop;
    const key=previous?.dataset?.op,val=previous?.dataset?.value;
    if(!dock&&s.mode==='folded'){ui.draft='';ui.dialog='';ui.history=false;}
    let html='';
    if(dock) html=dockHTML(s);
    else switch(s.mode) {
      case 'chat': html=chat(s,ui);break;
      case 'folded': html=folded(s);break;
      case 'settings': html=settings(s);break;
      case 'guide': html=guide(s,ui.step);break;
    }
    content.innerHTML=html+(ui.dialog?confirmation(ui.dialog):'');
    if(dock&&html)dockMotion(find('nav'));
    if(ui.dialog)content.firstElementChild.inert=true;
    const input=find('textarea');
    if(input){input.value=ui.draft;tuneInput();}
    if(find('.prefs')&&!auto)find('.prefs').scrollTop=s.feedback?find('.prefs').scrollHeight:top||0;
    const thread=find('.transcript');
    if(thread)thread.scrollTop=ui.history?0:keepLog?logTop:thread.scrollHeight;
    if(auto||ui.dialog)focus();
    else if(selected&&input){input.focus({preventScroll:true}); input.setSelectionRange(...caret);}
    else if(key) {
      const next=[...content.querySelectorAll('button')].find(b=>b.dataset.op===key && b.dataset.value===val);
      if(next&&!next.disabled)next.focus({preventScroll:true});
      else if(previous)focus();
    }
  }
  function render(data,{activate=false,transcript}={}) {
    if(disposed||!data)return;
    if(['backdrop','solid','local'].includes(data.material))content.dataset.material=data.material;
    const next=snapshot(data,dock);
    if(ui.composition && next.visible && next.mode==='chat' && !dock){
      deferred=[next,{activate,transcript:string(transcript,1000)||undefined}];return;
    }
    deferred=null;pendingClick=false;
    const old=s;
    s=next;
    element.hidden=!s.visible || s.mode==='hidden';
    if(element.hidden){ui.composition=false;ui.dialog='';live.textContent='';root.activeElement?.blur();}
    if(!old || old.mode!==s.mode || old.page!==s.page) {
      ui.dialog='';ui.step=0;
      if(s.mode!=='chat') ui.composition=false;
    }
    if(!dock){
      if(!s.turns.length||s.pending)ui.history=false;
      ui.index=ui.history?Math.max(0,Math.min(ui.index,s.turns.length-1)):s.turns.length-1;
      if(old?.pending!==s.pending&&s.visible) say(s.pending?'正在思考，可以取消':old?.pending?'本次等待已结束':'');
      if(s.pending)ui.dialog='';
    }
    if(!old||JSON.stringify(old)!==JSON.stringify(s))refresh(activate);
    else if(activate)focus();
    if(!dock&&typeof transcript==='string'&&s.mode==='chat'&&s.visible&&!s.recording) {
      const input=find('textarea');input.value=string(transcript,1000);tuneInput();focus();
    }
  }
  function submit() {
    const input=find('textarea'), button=find('[data-op="submit"]');
    if(!input||!button||button.disabled||ui.composition||(pendingClick&&lastRequest==='submit'))return;
    const value=input.value.trim();
    if(!value||value.length>1000)return;
    input.value=ui.draft='';tuneInput();
    if(sensitive.test(value)){notify('疑似密钥，未发送。请在设置中打开 AI 模型。');return;}
    ui.history=false;
    send('submit',value);
  }
  function dismiss() {
    const which=ui.dialog; ui.dialog=''; refresh();
    find(which==='clear'?'[data-op="askClear"]':'[data-op="askExit"]')?.focus();
  }
  function escape() {
    if(ui.dialog)return dismiss();
    if(s.mode==='guide')send('skip');
    else if(s.mode==='settings')send('back');
    else if(s.mode==='chat') {
      if(ui.history){ui.history=false;refresh(true);}
      else if(s.recording)send('stopRecord');
      else send('fold');
    }
  }
  function click(e) {
    const b=e.target.closest('button');
    if(!e.isTrusted||e.button!==0||e.detail>1||e.altKey||e.ctrlKey||e.metaKey||!b||b.disabled||ui.composition||!s?.visible)return;
    const {op:id,value}=b.dataset;
    if(dock)return send(id,value);
    switch(id) {
      case 'submit':return submit();
      case 'suggest':find('textarea').value=value;tuneInput();focus();return;
      case 'nextStep':ui.step=1;refresh(true);return;
      case 'previousStep':ui.step=0;refresh(true);return;
      case 'history':ui.history=!ui.history;ui.index=s.turns.length-1;refresh();return;
      case 'prev':case 'next':
        ui.index+=id==='prev'?-1:1;refresh();say('本次回看，第 '+(ui.index+1)+' 轮');return;
      case 'askClear':case 'askExit':ui.dialog=id==='askClear'?'clear':'exit';refresh();return;
      case 'dismiss':return dismiss();
      case 'clear':case 'exit':
        if(ui.dialog!==id)return;
        ui.dialog='';refresh(true);break;
    }
    send(id,value);
  }
  content.addEventListener('click',click);
  content.addEventListener('input',tuneInput);
  content.addEventListener('compositionstart',()=>{ui.composition=true;tuneInput();});
  content.addEventListener('compositionend',()=>{
    ui.composition=false;tuneInput();
    if(deferred)render(...deferred);
  });
  content.addEventListener('keydown',e=>{
    if(!e.isTrusted||e.isComposing||ui.composition||e.keyCode===229||dock||!s?.visible)return;
    if(e.key==='Escape'){e.preventDefault();if(!e.repeat)escape();}
    if(e.key==='Enter'&&e.target.matches('textarea')&&!e.shiftKey&&!e.altKey&&!e.ctrlKey&&!e.metaKey) {
      e.preventDefault();if(!e.repeat)submit();
    }
    if(e.key==='Tab'&&ui.dialog){
      e.preventDefault();const buttons=find('.scrim').querySelectorAll('button');
      buttons[root.activeElement===buttons[0]?1:0].focus();
    }
  });
  function setTexture(png) {
    // Host-supplied crop already blurred by DesktopGlass. Never accept arbitrary URLs.
    if(typeof png==='string' && png.length<=2500000 && /^iVBORw0KGgo[A-Za-z0-9+/]*={0,2}$/.test(png)) {
      content.style.setProperty('--am-crop','url("data:image/png;base64,'+png+'")');
    } else content.style.removeProperty('--am-crop');
  }
  function unmount() {
    if(disposed)return;
    disposed=true;clearTimeout(timer);deferred=s=null;ui.draft='';
    content.replaceChildren();live.textContent='';root.replaceChildren();
  }
  if(texture)setTexture(texture);
  if(state)render(state);else element.hidden=true;
  return Object.freeze({render,focus,unmount,setTexture});
}
