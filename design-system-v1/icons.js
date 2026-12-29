/* Original vector artwork. No fonts, external resources, or runtime SVG imports. */
const strokes = {
  close: 'M6 6l12 12M6 18 18 6',
  fold:'M5 9l7 7 7-7', next:'M9 5l7 7-7 7', prev:'M15 5l-7 7 7 7',
  send:'M12 20V4m-7 7 7-7 7 7', stop:'M7 7h10v10H7z',
  history:'M3 11a9 9 0 1 1 2 7M3 5v6h5m4-4v5l3 2',
  tune:'M3 7h4m4 0h10M3 17h10m4 0h4M7 7a2 2 0 1 0 4 0 2 2 0 1 0-4 0m6 10a2 2 0 1 0 4 0 2 2 0 1 0-4 0',
  mic:'M9 6a3 3 0 1 1 6 0v6a3 3 0 1 1-6 0ZM5 11v1a7 7 0 1 0 14 0v-1M12 19v3',
  ai:'M10 3c1 6 2 8 8 9-6 1-7 3-8 9-1-6-2-8-8-9 6-1 7-3 8-9ZM19 2v5m-2.5-2.5h5',
  voice:'M3 10v4m4.5-8v12M12 3v18m4.5-14v10m4.5-7v4',
  screen:'M5 4h14q2 0 2 2v9q0 2-2 2H5q-2 0-2-2V6q0-2 2-2ZM12 17v3m-4 0h8',
  speed:'M3 16a9 9 0 1 1 18 0l-1 2H4ZM12 14l4-5m-4 4a1 1 0 1 0 0 2 1 1 0 1 0 0-2',
  privacy:'M12 2 4 5v6q0 7 8 11 8-4 8-11V5ZM9 12l2 2 4-5',
  about:'M11.9 7h.2M11 11h1v6m-1 0h2M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0',
  lock:'M7 10V8a5 5 0 1 1 10 0v2m-9 0h12v10H4V10Zm4 4v2',
  check:'M4 12l5 5L20 6', trash:'M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15m-8 4v7m4-7v7',
  power:'M12 2v10M7 5a8.5 8.5 0 1 0 10 0',
  chat:'M12 3a10 8 0 1 1-3 15.6L4 21l1.5-4A10 8 0 0 1 12 3Zm-4 8h.1m3.9 0h.1m3.9 0h.1',
};
function icon(name, size = 18) {
  return '<svg aria-hidden="true" width="'+size+'" height="'+size+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round"><path d="'+strokes[name]+'"/></svg>';
}
// One small folded ribbon. Its diagonal also marks the conversation entry.
function brand() {
  return '<svg class="brand" aria-hidden="true" viewBox="0 0 44 44"><path fill="#cd4353" d="M3 36 20 5h5L13 36Z"/><path d="M20 5h5l16 31H31Z" fill="#8d1d36"/><path d="m12 28 14-7 3 7Z" fill="#ef6a67"/></svg>';
}
const tones = {chat:['#72e89e','#02a65f'],voice:['#fe88a0','#df164f'],screen:['#6fcaff','#205be9'],pause:['#515c72','#12192b'],play:['#515c72','#12192b'],settings:['#f7faff','#94a3b9']};
function tile(name, scope) {
  const id = scope+'-'+name;
  const [a,b] = tones[name];
  const fill = key => 'url(#'+id+key+')';
  function grad(key, colors, diagonal=false) {
    return '<linearGradient id="'+id+key+'" x2="'+(diagonal?1:0)+'" y2="1">'+
      colors.map((c,i)=>'<stop offset="'+(i/(colors.length-1))+'" stop-color="'+c+'"/>').join('')+'</linearGradient>';
  }
  const defs = grad('base',[a,b])+grad('shine',['#ffffff75','#ffffff08','#ffffff00'])+
     grad('white',['#fff','#fff','#e4f1ff'])+grad('silver',['#fffffe','#a1afc4','#f5f6fc','#8498aa'],true)+
     grad('night',['#1b2341','#3159ac','#48d7fc'],true);
  const pearl=fill('white'),metal=fill('silver');
  let art='';
  if(name==='chat') {
    art='<path fill="#02623655" transform="translate(0 2)" d="M19 44 14 52Q21 52 28 48A22 18 0 1 0 19 44Z"/>'+
      '<path fill="'+pearl+'" d="M19 44 14 52Q21 52 28 48A22 18 0 1 0 19 44Z"/>';
  } else if(name==='voice') {
    art='<path fill="#800d3c24" d="M0 27Q15 15 32 32T64 36V48Q48 51 32 38T0 34Z"/>'+
      [8,19,33,21,43,27,15,23,8].map((h,i)=>'<rect x="'+(8+5.5*i)+'" y="'+(32-h/2)+'" width="4" height="'+h+'" rx="2" fill="'+pearl+'"/>').join('');
  } else if(name==='screen') {
    art='<path d="M28 41H36L38 49H41Q44 49 44 52H20Q20 49 23 49H26Z" fill="'+metal+'"/>'+
      '<rect x="7" y="12" width="50" height="33" rx="4" fill="'+pearl+'"/><rect x="10" y="15" width="44" height="26" rx="1.5" fill="'+fill('night')+'"/>'+
      '<circle cx="42" cy="23" r="5" fill="#ffdbc0"/><path fill="#c7defb" d="M10 39 26 22 35 31 39 28 54 40H10Z"/>'+
      '<path fill="#5e94ff" d="M10 40 22 31 33 37 48 29 54 36V41H10Z"/>';
  } else if(name==='settings') {
    art='<circle cx="32" cy="32" r="26" fill="#222c40" stroke="#fff" stroke-width="1.3"/>'+
      Array.from({length:24},(_,i)=>'<path transform="rotate('+(15*i)+' 32 32)" d="M31 8h2l1 6h-4Z" fill="'+metal+'"/>').join('')+
      '<circle cx="32" cy="32" r="20" fill="#63768c" stroke="#e3e9f1"/>'+
      Array.from({length:9},(_,i)=>'<path transform="rotate('+(40*i)+' 32 32)" d="M29 14h6l1 8-8 1Z" fill="#253447"/>').join('')+
      '<circle cx="32" cy="32" r="13" fill="#293444" stroke="'+metal+'" stroke-width="5"/><circle cx="32" cy="32" r="7" fill="'+metal+'"/>';
  } else {
    art='<circle cx="32" cy="32" r="23" fill="#161e33" stroke="#ffffff48" stroke-width="1"/>'+
      '<g fill="'+pearl+'">'+(name==='play'?'<path d="M24 20Q24 17 27 19L46 31Q48 32 46 34L27 46Q24 48 24 44Z"/>':
      '<rect x="21" y="18" width="8" height="28" rx="3"/><rect x="35" y="18" width="8" height="28" rx="3"/>')+'</g>';
  }
  return '<svg class="tile" aria-hidden="true" viewBox="0 0 64 64"><defs>'+defs+'</defs>'+
    '<rect width="64" height="64" rx="15.7" fill="'+fill('base')+'"/>'+art+
    '<rect x=".55" y=".55" width="62.9" height="62.9" rx="15.2" fill="'+fill('shine')+'" stroke="#ffffff75" stroke-width="1.1"/></svg>';
}
