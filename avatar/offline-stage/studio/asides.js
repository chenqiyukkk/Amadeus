'use strict';
// Replay a chosen cue from the desktop schedule. No timers or system activity
// checks are installed here. Only an explicit click can start a recording.
window.rehearseAsides=function rehearseAsides(source,actions,start){
  const $=id=>document.getElementById(id);
  const rows=source.ambient.map((row,i)=>({...row,i}));
  const clips=Object.fromEntries(rows.map(s=>[s.line,s]));
  const menu=$('period'),terms=$('findLine'),list=$('sayings'),quiet=$('rests');
  let wear='classic',language=1,last=rows[0],active=last.line,rest='',matches=[];
  for(const k of new Set(rows.map(r=>r.group)))menu.add(new Option(k,k));
  function scene(row){
    return {...row,offset:row.id==='stride_r3'?-840:0,label:row.group+' · '+actions[row.id].label};
  }
  function play(row){
    if(!row)return;
    last=row;start([scene(row)]);
  }
  function mark(reveal=false){
    for(const b of quiet.querySelectorAll('[data-idle]'))b.setAttribute('aria-pressed',String(b.dataset.idle===rest));
    for(const b of list.children){
       const chosen=b.dataset.say===active;
       b.setAttribute('aria-pressed',String(chosen));
       if(chosen&&reveal){
          const box=b.getBoundingClientRect(),visible=list.getBoundingClientRect();
          if(box.bottom>visible.bottom)list.scrollTop+=box.bottom-visible.bottom+3;
          else if(box.top<visible.top)list.scrollTop-=visible.top-box.top+3;
       }
    }
  }
  function filter(preserve=false){
    const term=terms.value.trim().toLowerCase(),scroll=preserve?list.scrollTop:0;
    const body=document.createDocumentFragment();
    matches=rows.filter(row=>{
       if(menu.value&&menu.value!==row.group)return false;
       const r=source.dialogue[row.line],p=actions[row.id];
       return !term||[row.group,p.label,r.zh,r.ja,p.id].some(s=>s.toLowerCase().includes(term));
    });
    for(const row of matches){
       const {i,label}=actions[row.id],d=source.dialogue[row.line];
       const b=document.createElement('button'),img=document.createElement('span');
       b.type='button';b.dataset.say=row.line;b.className='lineTake';b.title=d.zh+'\n'+d.ja;
       img.className='thumb';img.setAttribute('aria-hidden','true');
       img.style.backgroundImage='url(studio/gestures-'+wear+'.png)';
       if(i===-1){
          img.style.backgroundImage='url(studio/stroll-'+wear+'.png)';
          img.style.backgroundSize='100% 100%';
       }else img.style.backgroundPosition=(i%7)*100/6+'% '+Math.floor(i/7)*100/6+'%';
       const info=document.createElement('span'),words=document.createElement('span'),hint=document.createElement('small');
       info.className='details';words.className='words';words.lang=language===1?'ja':'zh-CN';
       words.textContent=language===1?d.ja:d.zh;
       hint.textContent=row.group+' · '+label+(language<0?'':'　'+d.pcm[language][0].toFixed(1)+' s');
       info.append(words,hint);b.append(img,info);body.append(b);
    }
    list.replaceChildren(body);
    list.hidden=!matches.length;list.scrollTop=scroll;
    $('cueCount').textContent=String(matches.length);
    $('noSaying').hidden=!!matches.length;$('shuffleLine').disabled=!matches.length;
    mark(false);
  }
  let oldWidth=innerWidth;
  addEventListener('resize',()=>{
     if(oldWidth!==innerWidth&&!$('asides').hidden)requestAnimationFrame(()=>mark(true));
     oldWidth=innerWidth;
  });
  terms.oninput=menu.onchange=()=>filter();
  $('resetLine').onclick=()=>{menu.value=terms.value='';filter();terms.focus()};
  $('shuffleLine').onclick=()=>{
    const pool=matches.length>1?matches.filter(r=>r.line!==active):matches;
    if(pool.length)play(pool[Math.floor(Math.random()*pool.length)]);
  };
  list.onclick=e=>play(clips[e.target.closest('[data-say]')?.dataset.say]);
  quiet.onclick=e=>{
     const b=e.target.closest('[data-idle]');
     if(b)start([{id:b.dataset.idle,label:b.textContent,line:null,quiet:true}]);
  };
  return {
    current:()=>scene(last),
    refresh(w,lang){wear=w;language=lang;filter(true)},
    show(task){
       active=task.line?.id||'';rest=task.quiet?task.id:'';
       $('counter').textContent=task.quiet?'LOOP':String(task.i+1).padStart(3,'0')+' / '+rows.length;
       mark(true);
    }
  };
};
