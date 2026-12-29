'use strict';
// The studio has its own settings. No WebView bridge, user data or real paths
// from drag-and-drop enter this page. It works with networking disabled.
(()=>{
const $=id=>document.getElementById(id),all=q=>Array.from(document.querySelectorAll(q));
const source=window.AMADEUS_STUDY;
const preferences='Amadeus.LocalStudy.2';
let before={};
try{before=JSON.parse(localStorage.getItem(preferences)||'{}')||{}}catch{}
let wear=before.wear==='lab'?'lab':'classic',language=[-1,0,1].includes(before.language)?before.language:1;
const retain=()=>{try{localStorage.setItem(preferences,JSON.stringify({wear,language}))}catch{}};
const data=source.cuts.classic,voice=$('audio'),paper=$('paper');
const poses=source.actions.map((a,i)=>({...a,i})).filter(a=>data[a.id]);
const acts=Object.fromEntries(poses.map(a=>[a.id,a]));
const rehearsal=window.rehearseAsides(source,{...acts,stride_r3:{id:'stride_r3',i:-1,label:'散步'}},start);
const {min,max,floor,round,abs}=Math;
const bounded=(x,a,b)=>min(max(a,x),b),pad=n=>String(n).padStart(2,'0');
let view='pose',mode='wave',plan=[],at=0,task=null,playing=false,zoom=false,loop=false;
let phase=0,last=0,frame=0,dir=1,lastAngle=0,moving=false,faceDrag=null;
let noticeId=0,look=-1,filter=[],item='',busy=false,queue=false,route=false,drag=null;
let way='l',distance=data.stride_l3?3:2;
const reader=window.studyPaper(source,paper,$('reference'),error,request);
const endIndex=()=>view==='face'?source.angles.length-1:task.count;
function message(s,hold=false){
   clearTimeout(noticeId);$('notice').textContent=s;$('notice').hidden=!s;
   if(!hold)noticeId=setTimeout(()=>{$('notice').hidden=true},3400);
}
function error(s){pause();message(s,true)}
function mark(css,prop,val){
   for(const el of all(css))el.setAttribute('aria-pressed',String(el.dataset[prop]===String(val)));
}
function actionName(id){
  if(acts[id])return acts[id].label;
  if(id.startsWith('stride'))return id[7]==='l'?'向左走':'向右走';
  return ({reach:'接住物品',offer:'递出物品',store:'收进回收站',return_file:'原样退还',idle:'等待接取',idle_shift:'重心转移',idle_breathe:'呼吸',idle_study:'观察'})[id]||'动作预览';
}
function setPlay(flag){
   playing=flag;
   $('toggle').dataset.playing=String(flag);
   $('toggle').setAttribute('aria-label',flag?'暂停':'播放');
   $('playlist').textContent=queue&&flag?'停止连播':'顺序播放';
}
function pause(){
   voice.pause();setPlay(false);last=0;
   if(task)task.lag=0;
   if(view==='drop'&&task&&busy){busy=false;fileControls()}
}
function stopSound(){
   voice.pause();
   if(voice.hasAttribute('src')){voice.removeAttribute('src');voice.load()}
}
function playLine(){
   const current=task;
   if(!current||!current.line||language<0||current.silent||!playing||view==='face')return;
   if(current.voiced){
      if(voice.paused&&hasLineInProgress())startAudio();
      return;
   }
   if(phase>=current.line.pcm[language][0]){current.silent=true;return}
   current.voiced=true;
   const loc=language===1?'ja-JP':'zh-CN';
   voice.src='../../conversation/.voice_cache/'+source.version+'/'+current.line.id+'.'+loc+'.wav';
   if(phase>.018)voice.currentTime=phase;
   startAudio();
   function startAudio(){
      const attempt=current.attempt=(current.attempt||0)+1;
      current.lastHeard=performance.now();
      current.cursor=voice.currentTime;
      voice.play().catch(e=>{
         if(attempt!==current.attempt)return;
         if(e.name==='AbortError'||current!==task||!playing||current.silent)return;
         current.silent=true;message('录音暂时无法播放，动画与字幕会继续。');
      });
   }
}
function hasLineInProgress(){
   return task?.voiced&&!task.silent&&language>=0&&voice.hasAttribute('src')&&!voice.error&&!voice.ended;
}
function checkLine(now){
   if(!playing||!hasLineInProgress())return;
   if(voice.currentTime>task.cursor+.005){
      task.cursor=voice.currentTime;
      task.lastHeard=now;
   }else if(now-task.lastHeard>3250){
      task.silent=true;
      stopSound();message('录音没有响应。这一段会继续显示动作和字幕。');
   }
}
function mouth(){
   if(!task?.voiced||voice.paused||voice.ended||language<0||task.silent)return -1;
   const track=task.line.visemes?.[language];
   if(track)return Number(track[floor(voice.currentTime*30)]||0);
   const [duration,amp]=task.line.pcm[language];
   const point=floor(voice.currentTime*amp.length/duration);
   const v=max(amp[point]||0,.56*(amp[point-1]||0),.42*(amp[point+1]||0));
   return v>72?3:v>37?2:v>8?1:0;
}
function text(){
   const line=task?.line;
   $('line').lang=language===1?'ja':'zh-CN';
   $('subline').lang=language===1?'zh-CN':'ja';
   if(task?.quiet){
     $('line').lang=$('subline').lang='zh-CN';
     $('line').textContent=task.label+' · 无台词';
     $('subline').textContent='点循环可以连续观察。选一条台词即可试听。';
     return;
   }
   $('line').textContent=line?(language===1?line.ja:line.zh):'接取演示已就绪。';
   $('subline').textContent=line?(language===1?line.zh:line.ja):'画面中的示例与本机文件互相独立。';
}
function showTask(){
   const label=task?.label||actionName(task.id);
   $('scene').textContent=label;
   $('clock').textContent='';
   $('time').max=String(endIndex());
   $('time').value=String(frame);
   $('field').setAttribute('aria-busy','true');
   $('counter').textContent=view==='pose' ? pad(acts[task.id].i+1)+' / '+pad(poses.length) :
       view==='walk'?Math.abs(task.clip.steps)+' / 6':item==='app'?'APP':'FILE';
   if(view==='pose'){
      mode=task.id;mark('.cut','cut',mode);
      const active=document.querySelector('.cut[aria-pressed="true"]');
      const grid=$('grid');
      if(active){
        const b=active.getBoundingClientRect(),g=grid.getBoundingClientRect();
        if(b.bottom>g.bottom||b.top<g.top)grid.scrollTop+=b.top-g.top-2;
      }
   }
   if(view==='ambient')rehearsal.show(task);
   busy=view==='drop'&&!!item&&!task.still;
   if(view==='drop')fileControls();
   text();
}
// The desktop hands over the icon before performing the acknowledgement.
// Keep the two original sample rates and let one spoken line span them both.
function cutFor(step){
   const strip=source.cuts[wear],a=strip[step.id],b=strip[step.reply];
   if(!a||!b)return a;
   return {seconds:a.seconds+b.seconds,split:a.frames.length-1,
           at:a.seconds,first:a,second:b};
}
function timeAt(i){
   const a=task.clip;
   if(!a.second)return a.seconds*i/task.count;
   return i<=a.split?a.at*i/a.split:a.at+a.second.seconds*(i-a.split)/(task.count-a.split);
}
function frameAt(t){
   const a=task.clip;
   if(!a.second)return round(task.count*t/a.seconds);
   return t<=a.at?round(a.split*t/a.at):
          a.split+round((task.count-a.split)*(t-a.at)/a.second.seconds);
}
function cue(n,play=true,poster=false){
   pause();stopSound();at=n;look=-1;
   const step=plan[n],id=step.id,clip=cutFor(step);
   if(!clip){error('这一段还没有导出。');return}
   const count=clip.second?clip.split+clip.second.frames.length-1:clip.frames.length-1;
   const rec=step.line===null?null:source.dialogue[step.line||source.links[id]];
   task={...step,id,clip,count,lag:0,line:rec,voiced:false,silent:false,frozen:poster,done:false,waiting:true};
   phase=poster?clip.seconds*.485:0;frame=frameAt(phase);last=0;
   showTask();setPlay(play);request();
}
function start(items,play=true,poster=false,seq=false){
   queue=seq;plan=items.map(x=>typeof x==='string'?{id:x}:x);
   if(!plan.length)return;
   cue(0,play,poster);
}
function toggle(){
   if(playing){pause();return}
   if(view==='face'){
      if(frame>=endIndex())dir=-1;
      if(frame<=0)dir=1;
      moving=true;last=0;setPlay(true);request();return;
   }
   if(task.done||task.frozen||frame>=task.count&&!hasLineInProgress()){cue(task.done&&at===plan.length-1?0:at,true);return}
   setPlay(true);last=0;
   if(view==='drop'&&item){busy=true;fileControls()}
   if(!task.waiting)playLine();
   request();
}
function stepTo(k){
   pause();stopSound();
   frame=bounded(round(k),0,endIndex());
   if(view==='face'){phase=frame;lastAngle=source.angles[frame][1];moving=false}
   else{
      task.voiced=task.done=task.silent=task.frozen=false;
      phase=timeAt(frame);
      if(view==='drop'){
         $('confirm').hidden=true;busy=false;look=-1;
         task.done=frame===task.count;
         fileControls();
      }
   }
   request();
}
function report(){
   const end=endIndex(),face=view==='face';
   $('time').value=String(frame);
   $('time').style.setProperty('--fraction',(frame/end*100)+'%');
   const value=face?source.angles[frame][1]+'°':frame+' / '+end+' 帧';
   $('time').setAttribute('aria-valuetext',value);
   if(face){
     const a=source.angles[frame][1];$('degree').textContent=(a>0?'+':'')+a+'°';
     $('clock').textContent=value;$('counter').textContent=(frame+1)+' / '+(end+1);
   }else $('clock').textContent=timeAt(frame).toFixed(2)+' / '+task.clip.seconds.toFixed(2)+' s';
}
let scheduled=0;
function request(){
   if(!scheduled&&!document.hidden)scheduled=requestAnimationFrame(tick);
}
function tick(now){
   scheduled=0;
   try{
     const dt=last?bounded((now-last)*.001,0,.067):0;
     last=now;
     if(view==='face'){
       const speed=endIndex()/5;
       let candidate=playing?bounded(phase+speed*dt*dir,0,endIndex()):phase;
       const k=round(candidate);
       if(reader.angle(k,dir)){
         frame=k;phase=candidate;lastAngle=source.angles[k][1];report();
         if(playing&&(candidate===0&&dir<0||candidate===endIndex()&&dir>0)){
            dir=-dir;
            if(!loop&&candidate===0)pause();
         }
       }
       if(playing)request();
       return;
     }
     if(!task)return;
     checkLine(now);
     // Carry a short decode delay into subsequent refreshes. Advance at
     // most one sample at a time, and discard debt on a pause or seek.
     const n=task.count,seconds=task.clip.seconds,step=task.waiting?0:dt+task.lag;
     const candidate=playing?min(seconds,phase+step):phase;
     const i=playing?min(frameAt(candidate),frame+1,n):frame;
     const projected=min(candidate,timeAt(i+.39));
     const aware=playing&&seconds>=2.35&&task.id!=='reach'&&task.id!=='blush';
     const blink=aware?max(0,1-abs(projected-1.79)/.102):0;
     const secondary=!!task.clip.second&&i>task.clip.split;
     // The spoken line can continue for several seconds after the gesture.
     // Continue from neutral with its own breathing, blink and PCM lip cells.
     const talking=view==='ambient'&&task.line&&playing&&language>=0;
     const tail=talking&&i===n&&hasLineInProgress()&&voice.currentTime>seconds;
     if(talking&&i>=n-6&&task.line.pcm[language][0]>seconds)reader.load(wear,'idle');
     const part=tail?'idle':secondary?task.reply:task.id;
     const rest=data.idle;
     const sample=tail?round((voice.currentTime-seconds)%rest.seconds*(rest.frames.length-1)/rest.seconds):secondary?i-task.clip.split:i;
     const lateBlink=tail?max(0,1-abs(voice.currentTime-seconds-1.06)/.12):0;
     if(!secondary&&task.clip.second&&i>=task.clip.split-6)reader.load(wear,task.reply);
     const drawn=reader.draw({wear,id:part,framing:task.id,i:sample,voice:mouth(),blink:max(blink,lateBlink),zoom,glance:look,
         walking:view==='walk'||!!task.clip.steps,offset:task.offset||0,routeWidth:task.routeWidth||0,shortcut:item==='app'});
     task.lag=playing?bounded(drawn?candidate-projected:step,0,.115):0;
     if(drawn){
        phase=projected;frame=i;
        if(paper.dataset.shot!==part)paper.dataset.shot=part;
        if(task.waiting){task.waiting=false;$('field').setAttribute('aria-busy','false');if(playing)playLine()}
        report();
        if(i>=n-4&&at+1<plan.length)reader.load(wear,plan[at+1].id);
     }
     if(!playing)return;
     if(drawn&&phase>=seconds&&!hasLineInProgress()){
       if(at+1<plan.length){cue(at+1,true);return}
       if(loop&&view!=='drop'){cue(0,true);return}
       pause();task.done=true;busy=false;queue=false;setPlay(false);
       if(view==='drop')fileControls();
       if(task.voiced)request();
       return;
     }
     request();
   }catch(e){console.error(e);error('预览遇到问题，重新选一个动作再试。')}
}
function library(){
   const q=$('query').value.trim().toLowerCase(),category=$('category').value;
   filter=poses.filter(a=>{
      const row=source.dialogue[source.links[a.id]];
      return (!category||a.group===category)&&(!q||[a.label,a.group,row.ja,row.zh,a.id].some(s=>s.toLowerCase().includes(q)));
   });
   $('grid').replaceChildren();$('grid').scrollTop=0;
   $('amount').textContent=String(filter.length);
   $('empty').hidden=!!filter.length;$('playlist').disabled=!filter.length;
   const nodes=document.createDocumentFragment();
   for(const a of filter){
      const b=document.createElement('button');
      b.className='cut';b.type='button';b.dataset.cut=a.id;
      b.setAttribute('aria-pressed',String(a.id===mode));
      const img=document.createElement('span');
      img.className='thumb';img.setAttribute('aria-hidden','true');
      img.style.backgroundImage='url(studio/gestures-'+wear+'.png)';
      img.style.backgroundPosition=(a.i%7)*100/6+'% '+floor(a.i/7)*100/6+'%';
      const label=document.createElement('span');label.className='name';label.textContent=a.label;
      b.title=a.label+' · '+a.seconds.toFixed(2)+' 秒';
      b.append(img,label);nodes.append(b);
   }
   $('grid').append(nodes);
}
function pose(id){
   start([id]);
}
function changeWear(target){
   if(wear===target||view==='face'||!source.cuts[target])return;
   const scroll=$('grid').scrollTop;
   wear=target;retain();mark('[data-wear]','wear',wear);library();
   $('grid').scrollTop=scroll;
   if(view==='ambient')rehearsal.refresh(wear,language);
   task.clip=cutFor(task);last=0;task.lag=0;task.waiting=true;request();
}
function setZoom(value){
   zoom=value;$('app').dataset.zoom=String(value);$('crop').setAttribute('aria-pressed',String(zoom));
   $('crop').querySelector('span').textContent=zoom?'全身':'近景';
   request();
}
function nearest(a){
   return source.angles.reduce((k,p,i)=>abs(p[1]-a)<abs(source.angles[k][1]-a)?i:k,0);
}
function point(a){
   stepTo(nearest(a));dir=a>=89?-1:1;
   mark('[data-angle]','angle',a);
}
function walk(play=false){
   route=false;
   mark('[data-way]','way',way);
   $('distance').value=String(distance);
   $('span').textContent=distance+' / 6';
   const id='stride_'+way+distance;
   start([{id,offset:(way==='l'?1:-1)*distance*280}],play);
}
function circuit(){
   route=true;
   start([{id:'stride_l2',offset:0,routeWidth:4},{id:'stride_r4',offset:-1120,routeWidth:4},{id:'stride_l2',offset:1120,routeWidth:4}]);
}
function fileControls(){
   const held=task.id==='reach'&&task.done;
   if(!held)$('confirm').hidden=true;
   const primed=held&&$('confirm').hidden;
   $('menu').hidden=!primed;
   $('prompt').textContent=held?'选一项操作，看看她的回应。':busy?'她正在接取或处理示例。':'把示例拖到人物身上，或点一下示例交给她。';
   $('menu').querySelector('[data-act="admin"]').hidden=item!=='app';
   for(const b of all('[data-item]')){
      b.disabled=busy;b.setAttribute('aria-pressed',String(b.dataset.item===item&&(busy||held)));
   }
}
function receive(kind){
   if(view!=='drop'||busy||!['app','note'].includes(kind))return;
   item=kind;$('confirm').hidden=true;
   start(['reach']);
}
function answer(op){
   if(view!=='drop'||task.id!=='reach'||!task.done)return;
   if(op==='recycle'){
      $('menu').hidden=true;$('confirm').hidden=false;
      $('what').textContent=item==='app'?'演示回收快捷方式？桌面上只会处理链接本身。':'演示把实验笔记移入回收站？';
      $('confirm').querySelector('button').focus();
      return;
   }
   if(op==='admin'&&item!=='app'||op==='store'&&$('confirm').hidden)return;
   const byKey={open:['openaccepted','打开','nod'],admin:['adminaccepted','管理员运行','raise_hand'],locate:['locateaccepted','定位文件','explain']};
   if(byKey[op]){
      const [line,label,reply]=byKey[op];
      start([{id:'offer',reply,line:'companion.drop.'+line,label:label+' · '+actionName(reply)}]);
   }else if(op==='return')start(['return_file']);
   else if(op==='store')start(['store']);
}
function panel(next){
   pause();stopSound();queue=route=busy=moving=false;item='';faceDrag=null;look=-1;
   view=next;message('');
   $('app').dataset.view=next;mark('nav button','view',view);
   for(const p of all('[data-section]'))p.hidden=p.dataset.section!==view;
   $('voice').hidden=next==='face';
   $('wardrobe').hidden=next==='face';$('plate').hidden=$('degree').hidden=next!=='face';
   $('plate').querySelector('span').textContent=source.angles.length+' 视角';
   $('crop').hidden=next!=='pose'&&next!=='ambient';$('repeat').disabled=next==='drop';
   setZoom(false);
   if(view==='pose'){
      library();start([mode],false,true);
   }else if(view==='ambient'){
      rehearsal.refresh(wear,language);start([rehearsal.current()],false,true);
   }else if(view==='walk'){
      walk();
   }else if(view==='drop'){
      start([{id:'idle',line:null,still:true}],false);
   }else{
      task=null;plan=[];
      $('time').max=String(endIndex());$('scene').textContent='转动头部';point(lastAngle);
   }
   $('playlist').textContent='顺序播放';
}
function bind(){
   for(const group of new Set(poses.map(a=>a.group)))$('category').add(new Option(group,group));
   $('query').oninput=$('category').onchange=library;
   $('clear').onclick=()=>{$('category').value=$('query').value='';library();$('query').focus()};
   $('grid').onclick=e=>{
      const b=e.target.closest('[data-cut]');if(b)pose(b.dataset.cut);
   };
   $('playlist').onclick=()=>{
      if(queue&&playing){pause();queue=false;plan=[plan[at]];at=0;return}
      if(filter.length)start(filter.map(a=>a.id),true,false,true);
   };
   $('views').onclick=e=>{const p=e.target.closest('[data-view]');if(p&&p.dataset.view!==view)panel(p.dataset.view)};
   for(const b of all('[data-lang]'))b.onclick=()=>{
      const target=Number(b.dataset.lang);if(language===target)return;
      language=target;retain();mark('[data-lang]','lang',language);
      if(!task)return;
      if(view==='ambient')rehearsal.refresh(wear,language);
      stopSound();task.voiced=task.silent=false;text();
      if(playing&&language!==-1&&!task.waiting)playLine();
      request();
   };
   for(const b of all('[data-wear]'))b.onclick=()=>changeWear(b.dataset.wear);
   $('toggle').onclick=toggle;$('crop').onclick=()=>setZoom(!zoom);
   $('prev').onclick=()=>stepTo(frame-1);$('next').onclick=()=>stepTo(frame+1);
   $('time').oninput=e=>stepTo(+e.target.value);
   $('repeat').onclick=()=>{loop=!loop;$('repeat').setAttribute('aria-pressed',String(loop))};
   for(const b of all('[data-angle]'))b.onclick=()=>point(+b.dataset.angle);
   for(const b of all('[data-way]'))b.onclick=()=>{
      way=b.dataset.way;
      if(!data['stride_'+way+distance])distance=way==='l'?2:4;
      walk(true);
   };
   $('distance').oninput=e=>{
      const n=+e.target.value;
      if(data['stride_'+way+n]){distance=n;walk()}
   };
   $('distance').onchange=()=>walk(true);$('both').onclick=circuit;
   for(const b of all('[data-act]'))b.onclick=()=>answer(b.dataset.act);
   for(const b of all('[data-item]')){
      b.addEventListener('click',e=>{if(e.detail===0)receive(b.dataset.item)});
      b.onpointerdown=e=>{
         if(e.button!==0||!e.isPrimary||busy)return;
         e.preventDefault();b.setPointerCapture(e.pointerId);
         drag={x:e.clientX,y:e.clientY,kind:b.dataset.item,p:e.pointerId};
      };
      b.onpointermove=e=>{
         if(!drag||drag.p!==e.pointerId)return;
         if(!drag.el&&Math.hypot(e.clientX-drag.x,e.clientY-drag.y)>7){
            drag.el=document.createElement('div');drag.el.className='ghost';
            drag.el.textContent=b.textContent;document.body.append(drag.el);$('target').hidden=false;
         }
         if(drag.el){
            drag.el.style.transform='translate('+(e.clientX-28)+'px,'+(e.clientY-24)+'px)';
            $('target').textContent=reader.over(e.clientX,e.clientY)?'松开交给她':'拖到人物身上';
         }
      };
      b.onpointerup=e=>{
         if(!drag||e.pointerId!==drag.p)return;
         const ok=!drag.el||reader.over(e.clientX,e.clientY),kind=drag.kind;
         resetDrag();
         if(ok)receive(kind);
      };
      b.onpointercancel=b.onlostpointercapture=resetDrag;
   }
   function resetDrag(){drag?.el?.remove();drag=null;$('target').hidden=true}
   paper.onpointerdown=e=>{
      if(view!=='face'||!e.isPrimary||e.button!==0)return;
      e.preventDefault();paper.setPointerCapture(e.pointerId);pause();
      faceDrag={p:e.pointerId,from:e.clientX,a:lastAngle};
   };
   paper.onpointermove=e=>{
      if(faceDrag&&e.pointerId===faceDrag.p){
         point(bounded(round(faceDrag.a+(e.clientX-faceDrag.from)*266/paper.clientWidth),-90,90));
      }else if(view==='drop'&&task?.done&&task.id==='reach'){
         const bounds=paper.getBoundingClientRect();
         const x=(e.clientX-bounds.left)/bounds.width-.5,y=(e.clientY-bounds.top)/bounds.height-.25;
         look=abs(x)>.21?x<0?6:7:abs(y)>.26?y<0?8:9:-1;request();
      }
   };
   paper.onpointerleave=()=>{look=-1;request()};
   paper.onpointerup=paper.onpointercancel=paper.onlostpointercapture=()=>{faceDrag=null};
   window.addEventListener('keydown',e=>{
      if(e.altKey||e.ctrlKey||e.metaKey||e.target.closest('input,select,textarea'))return;
      if(e.key==='Escape'){
         if(drag)resetDrag();
         else if(view==='drop'&&task.id==='reach'&&task.done)answer('return');
         else pause();
         return;
      }
      if(e.code==='Space'&&e.target.matches('button'))return;
      if(e.code==='Space')toggle();
      else if(e.key==='ArrowLeft')stepTo(frame-1);
      else if(e.key==='ArrowRight')stepTo(frame+1);
      else return;
      e.preventDefault();
   });
   window.addEventListener('dragover',e=>{e.preventDefault();if(e.dataTransfer)e.dataTransfer.dropEffect='none'});
   window.addEventListener('drop',e=>{e.preventDefault();message('这里只能拖动示例，请在桌面人物上操作真实文件。')});
   window.addEventListener('resize',request);
   new ResizeObserver(request).observe(paper);
   document.addEventListener('visibilitychange',()=>{
      if(document.hidden){pause();resetDrag();cancelAnimationFrame(scheduled);scheduled=0}
      else request();
   });
   window.addEventListener('pagehide',()=>{
      pause();stopSound();reader.clear();
      if(task){task.voiced=false;task.waiting=true}
   });
   window.addEventListener('pageshow',request);
   voice.onended=request;
   voice.onerror=()=>{
      if(!voice.hasAttribute('src')||!task||!voice.error)return;
      task.silent=true;
      message('录音暂时无法播放，动画与字幕会继续。');request();
   };
}
bind();mark('[data-wear]','wear',wear);mark('[data-lang]','lang',language);panel('pose');
})();
