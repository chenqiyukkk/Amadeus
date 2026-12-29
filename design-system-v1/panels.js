const pages = {
  ai:'AI 模型', voice:'人物与语音', screen:'桌面与屏幕',
  speed:'交互与性能', privacy:'隐私与记忆', about:'关于与退出'
};
const modes = ['folded','chat','settings','guide'];
const connections = {
  offline:'离线规则', mock:'模拟在线', online:'已联网', unverified:'联网待验证',
  connecting:'连接中', error:'回复异常', stopped:'服务中断', unknown:'待检查'
};
const voices = {silent:'静音', ja:'日语', zh:'普通话'};
const positions = {left:'居左', center:'居中', right:'居右'};
const sensitive = /sk-[a-z0-9_-]{12,}/i;
const string = (v,n=64) => typeof v==='string' && !sensitive.test(v) ? v.slice(0,n) : '';
const pick = (o,k,d) => typeof k==='string' && Object.hasOwn(o,k) ? k : d;
const esc = v => String(v).replace(/[&<>"']/g, c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function snapshot(s,dock) {
  // Project only display fields. Never cache a native object, token, URL or credential.
  const x={
    mode:modes.includes(s.mode)?s.mode:'hidden', page:pick(pages,s.page,'ai'),
    visible:s.visible===true, paused:s.paused===true, voice:pick(voices,s.voice,'silent')
  };
  if(dock) return x;
  const turns = Array.isArray(s.turns)?s.turns.slice(-32).filter(t=>t && typeof t.question==='string').map(t=>({
    question:string(t.question,1000), answer:t.answer===null?null:string(t.answer,8192),
    japanese:string(t.japanese,8192), time:string(t.time,12), source:string(t.source,26)
  })):[];
  return Object.assign(x,{
    turns, pending:turns.at(-1)?.answer===null, playing:s.playing===true, busy:s.busy===true,
    position:pick(positions,s.position,'center'), size:[58,72,80].includes(s.size)?s.size:72,
    connection:pick(connections,s.connection,'unknown'), model:string(s.model,48), screen:string(s.screen,60),
    invite:s.invite===true, memory:s.memory===true, saved:s.saved===true, version:string(s.version,20),
    record:s.record===true, recording:s.recording===true, info:string(s.info,120),
    feedback:string(s.feedback,120), demo:s.demo===true
  });
}
const op = (id,value='') => 'data-op="'+id+'"'+(value!==''?' data-value="'+value+'"':'');
function tool(id,label,name,extra='',value='') {
  return '<button class="tool" '+op(id,value)+' aria-label="'+label+'" title="'+label+'" '+extra+'>'+icon(name)+'</button>';
}
function submitLabel(s) {
  return s.pending?'取消等待':s.playing?'打断朗读':s.recording?'取消录音':'发送';
}
function folded(s) {
  return '<button class="glass folded" data-op="chat" aria-label="展开对话">'+brand()+
    '<span>'+(s.pending?'正在思考，点此查看…':s.paused?'壁纸已暂停':'和我聊聊…')+'</span><i>'+icon('send',19)+'</i></button>';
}
function bubbles(s,i,group=true) {
  const t=s.turns[i];
  const prior=s.turns[i-1];
  const minutes=time=>/^\d\d:\d\d$/.test(time)?Number(time.slice(0,2))*60+Number(time.slice(3)):NaN;
  const delta=minutes(t.time)-minutes(prior?.time);
  const continued=group&&prior?.source===t.source&&delta>=0&&delta<5;
  return '<div class="exchange"><p class="stamp">'+(continued?'':esc([t.time,t.source].filter(Boolean).join(' · ')))+'</p>'+
    '<p class="bubble me" dir="auto"><span class="sr">我说</span>'+esc(t.question)+'</p>'+
    (t.answer===null?'<p class="bubble thinking"><b></b><b></b><b></b>正在思考…</p>':
    '<div class="bubble answer" dir="auto"><span class="sr">红莉栖回复</span>'+esc(t.answer)+
    (t.japanese?'<p lang="ja">'+esc(t.japanese)+'</p>':'')+'</div>')+'</div>';
}
function chat(s,ui) {
  const n=s.turns.length, hist=ui.history, i=ui.index, cancelling=s.pending||s.playing||s.recording;
  const intro='<div class="starter"><h2>今天想聊些什么？</h2><p>试试下面的问候，或直接给我留言。</p><div>'+
    ['你好','请举手','こんにちは'].map(t=>'<button '+op('suggest',t)+'>'+t+'</button>').join('')+'</div></div>';
  const transcript=hist?(n?bubbles(s,i,false):'<p class="empty">这里会保留本次最近 32 轮对话。</p>'):
    n?s.turns.map((_,k)=>bubbles(s,k)).join(''):intro;
  const unusable=s.paused||s.busy||['stopped','unknown','connecting'].includes(s.connection);
  const hint=s.feedback||(s.paused?'壁纸已暂停，请先恢复。':s.recording?'录音中，识别结果只填入草稿。':unusable?'暂时无法发送，请检查连接状态。':'');
  return '<section class="glass chat" aria-label="与红莉栖对话">'+
    '<header>'+brand()+'<div class="who"><h1>红莉栖</h1><button class="connection" '+op('settings','ai')+'><b data-connection="'+s.connection+'"></b>'+
    connections[s.connection]+icon('next',11)+'</button></div>'+
    tool('history',hist?'返回最新对话':'回看本次对话','history','aria-pressed="'+hist+'"')+
    tool('settings','打开设置','tune','', 'ai')+tool('fold','收起对话','fold')+'</header>'+
    (hist?'<div class="pager">'+tool('prev','上一轮','prev',i<=0?'disabled':'')+
      '<span>本次回看　'+(n?i+1:0)+' / '+n+'</span>'+tool('next','下一轮','next',i+1>=n?'disabled':'')+
      '<button class="link" data-op="askClear" '+(!n||s.pending||s.busy?'disabled':'')+'>清空回看</button></div>':'')+
    '<div class="transcript" role="region" tabindex="0" aria-label="'+(hist?'本次回看':'对话内容')+'">'+transcript+'</div>'+
    '<p class="notice" role="status">'+esc(hint)+'</p>'+
    '<div class="composer"><textarea rows="1" maxlength="1000" autocomplete="off" autocorrect="off" spellcheck="false" aria-label="输入消息，回车发送，Shift 加回车换行" placeholder="输入消息…" dir="auto"></textarea>'+
    (s.record&&!cancelling?tool('record','请求本次录音','mic',unusable?'disabled':''):'')+
    '<button '+op(s.pending?'cancel':s.recording?'stopRecord':s.playing?'interrupt':'submit')+
      ' class="submit'+(cancelling?' stop':'')+'" aria-label="'+submitLabel(s)+'" '+(cancelling?'':'disabled')+'>'+
      (cancelling?icon('stop',15)+(s.playing?'打断':'取消'):icon('send',21))+'</button></div></section>';
}
function group(content) { return '<div class="group">'+content+'</div>'; }
function action(id,label,primary=false) {
  return '<button class="'+(primary?'primary':'light')+'" '+op(id)+'>'+label+'</button>';
}
function row(label,detail,control='') {
  return '<div class="row"><div><strong>'+label+'</strong>'+(detail?'<p>'+esc(detail)+'</p>':'')+'</div>'+control+'</div>';
}
function segments(id,title,options,chosen,disabled=false) {
  return '<div class="stack"><strong>'+title+'</strong><div class="segments" role="group" aria-label="'+title+'">'+
    Object.entries(options).map(([v,name])=>'<button '+op(id,v)+' aria-pressed="'+(String(chosen)===v)+'" '+(disabled?'disabled':'')+'>'+name+'</button>').join('')+'</div></div>';
}
function toggle(id,title,on) {
  return '<button role="switch" aria-label="'+title+'" '+op(id)+' aria-checked="'+on+'"><i></i></button>';
}
function preference(s) {
  switch(s.page) {
    case 'ai': {
      const local=s.connection==='offline';
      return '<div class="model">'+brand()+'<div><strong>'+connections[s.connection]+'</strong><p>'+
        esc(s.info||(local?'使用本机规则回复，无需密钥。':'请在本机设置中检查服务状态。'))+'</p></div></div>'+
        group(row('对话模型',s.model||'由本机管理',action('credentials','配置…'))+
        row('安全凭据',s.saved?'已在本机保存':'未配置',icon('lock',20)))+
        '<p class="note">密钥仅在原生窗口输入。联网、额度和测试请求都需另行确认。</p>'+
        '<button class="link" data-op="retry" '+(s.pending||s.busy||s.connection==='connecting'?'disabled':'')+'>重新连接本机服务</button>';
    }
    case 'voice':
      return group(segments('position','人物位置',positions,s.position,s.paused)+
      segments('size','人物大小',{58:'小',72:'标准',80:'大'},s.size,s.paused))+
      group(segments('voice','回复语音',voices,s.voice))+
      '<p class="note">红莉栖 · A　朗读使用本机语音，默认静音。切换语音不会打开麦克风。</p>';
    case 'screen':
      return group(row('显示器',s.screen||'由宿主选择',action('screens','选择屏幕…'))+
        row('环绕图标','仅展示已授权的项目。',action('icons','管理…')))+
        '<p class="note">默认保留系统图标和任务栏。列出个人快捷方式前，需在本机单独授权。</p>';
    case 'speed':
      return group(row('人物入口','悬停人物时显示对话入口。',toggle('invite','人物入口',s.invite))+
        row('播放壁纸',s.paused?'已手动暂停。':'被应用遮挡时自动停帧。',toggle('pause','播放壁纸',!s.paused)))+
        group(row('桌面控件','可从系统托盘重新打开。',action('hide','收起控件')))+
        '<p class="note">开启系统的减少动态效果后，Dock 保留高亮和文字反馈。</p>';
    case 'privacy':
      return group(row('本地记忆',s.memory?'允许记录与召回。':'不写入新的记忆。',toggle('memory','本地记忆',s.memory))+
        row('已保存的记录','可查看、更正和删除。',action('review','管理…')))+
        '<p class="note">记忆保存在本机，数据库未加密。关闭记忆会保留已有记录。本次对话的回看可在聊天中单独清空。</p>';
    case 'about':
      return '<div class="model">'+brand()+'<div><strong>Amadeus</strong><p>桌面伴侣'+(s.version?' · '+esc(s.version):'')+'</p></div></div>'+
        group(row('打开对话','Alt + Shift + A　·　Esc 收起')+row('首次使用引导','',action('guide','再看一次')))+
        '<button class="danger light" data-op="askExit">'+icon('power',16)+'退出 Amadeus</button>';
  }
}
function settings(s) {
  return '<section class="glass settings" aria-label="Amadeus 设置">'+
    '<nav aria-label="设置分类"><div class="identity">'+brand()+'<strong>Amadeus</strong></div>'+
    Object.entries(pages).map(([id,label])=>'<button '+op('settings',id)+' title="'+label+'" aria-label="'+label+'" '+
      (id===s.page?'aria-current="page"':'')+'><i class="mini '+id+'">'+icon(id,17)+'</i><span>'+label+'</span></button>').join('')+
    '</nav><div class="detail"><header><h1>'+pages[s.page]+'</h1>'+tool('back','关闭设置','close')+'</header>'+
    '<div class="prefs" tabindex="0" role="region" aria-label="'+pages[s.page]+'选项">'+preference(s)+
    '<p role="status" class="notice">'+esc(s.feedback)+'</p></div></div></section>';
}
function guide(s,step) {
  return '<section class="glass guide" aria-label="首次使用引导"><header><div class="steps" aria-label="第 '+(step+1)+' 步，共两步"><i></i><i></i></div>'+
    '<button class="link" data-op="skip">跳过</button></header><div class="tour">'+
    (step===0?'<div class="emblem">'+brand()+'</div><h1>欢迎使用 Amadeus</h1><p>点我身旁的输入条，就可以和我聊天。<br>按 Esc 收起对话。</p>':
      '<div class="examples">'+tile('chat','guide')+tile('voice','guide')+tile('settings','guide')+'</div><h1>常用操作都在 Dock</h1><p>鼠标移到图标上查看用途。<br>声音、屏幕和记忆都在设置里。</p>')+
    '</div><footer>'+(step?'<button class="link" data-op="previousStep">上一步</button>':
      '<small>'+(s.demo?'本机演示 · 不会联网':'可在设置中重看')+'</small>')+
      (step?action('done','开始聊天',true):action('nextStep','继续',true))+'</footer></section>';
}
function confirmation(which) {
  const clear=which==='clear';
  return '<div class="scrim"><section role="alertdialog" aria-modal="true" aria-labelledby="ask" aria-describedby="effect">'+
    '<h2 id="ask">'+(clear?'清空本次回看？':'退出 Amadeus？')+'</h2><p id="effect">'+
    (clear?'仅移除本次对话列表，已保存的本地记忆不受影响。':'将关闭桌面伴侣和本机服务。未发送的内容会丢失。')+
    '</p><footer>'+action('dismiss','取消')+'<button class="danger light" '+op(which)+'>'+(clear?'清空':'退出')+'</button></footer></section></div>';
}
