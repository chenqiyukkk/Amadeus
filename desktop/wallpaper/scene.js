'use strict';
(() => {
  const field = document.querySelector('#field'), tile = document.querySelector('#tile');
  const actor = document.querySelector('#actor'), caption = document.querySelector('#caption');
  const preview = new URLSearchParams(location.search).get('preview') === '1';
  const still = document.getElementById('portrait');
  let selected='front', displayed='', wanted='front', roaming=false, faceBox, lastSize='';
  const art=new Map();
  async function loadPortrait(name, path) {
    const img = new Image();
    img.src=path;
    try {
      await img.decode();
      if (img.naturalWidth===1024 && img.naturalHeight===1536) art.set(name,img);
    } catch { /* The existing full-length 2D renderer remains available. */ }
  }
  const ready=Promise.all([loadPortrait('front','./front.png'),loadPortrait('folded','./folded-arms.png')]);
  addEventListener('amadeus:motion',({detail})=>{
    if (['front','folded','full'].includes(detail)) selected=detail;
    else if (detail==='on'||detail==='off') roaming=detail==='on';
  });
  const size = {w:0,h:0};
  const motion = createMotion();
  let unit, head, box, dpr, fading, page, actorStart, targetX;
  addEventListener('amadeus:viewport', ({detail}) => {
    if (![detail.w, detail.h].every(x=>Number.isInteger(x) && x>0 && x<=16384)) return;
    if (detail.w === size.w && detail.h === size.h) return;
    size.w = detail.w; size.h = detail.h;
    dispatchEvent(new Event('resize'));
  });

  function layer(c, w, h, y) {
    c.width = Math.ceil(w); c.height = Math.ceil(h);
    Object.assign(c.style,{width:c.width/size.w*100+'%',height:c.height/size.h*100+'%',top:y/size.h*100+'%'});
  }

  function resize() {
    dpr = devicePixelRatio || 1;
    if (!size.w || !size.h || !window.chrome?.webview) {
      size.w=Math.round(innerWidth*dpr); size.h=Math.round(innerHeight*dpr);
    }
    const {w,h}=size;
    if (box && field.width===w && field.height===h) return;
    // The uniform CSS background needs no decoded image or per-frame full-screen paint.
    field.width=w; field.height=h;
    unit=Math.min(h/1416, w/716);
    head=Math.round((h-unit*1306)*.5);
    layer(actor,700*unit,h,0);
    layer(tile,108*unit,108*unit,head+(248-54)*unit);
    if (window.amadeusTile) {
      const c=tile.getContext('2d');
      c.scale(unit,unit); window.amadeusTile(c,54,54,1,0,false,false);
    }
    actorStart=targetX=null;
    box={y:head,w:396*unit,h:1306*unit};
    motion.layout(w/unit);
    document.body.dataset.viewport=w+'x'+h;
  }

  function frame(g,draw,p,t) {
    if (devicePixelRatio!==dpr) resize();
    const {x,drop,tileX}=motion.frame(p,t);
    wanted=(roaming || document.body.dataset.motion!=='home' || !art.has(selected)) ? 'full' : selected;
    if (displayed!==wanted || lastSize!==document.body.dataset.viewport) {
      displayed= wanted;
      lastSize=document.body.dataset.viewport;
      actor.hidden=displayed!=='full';
      still.hidden=!actor.hidden;
      document.body.dataset.art=displayed;
      if (actor.hidden) {
        tile.hidden=true;targetX=null;
        const halfWidth=Math.floor(Math.min(size.h*.94/3, size.w*.55));
        const width=halfWidth*2, height=halfWidth*3;
        const anchor=displayed==='front'?509:498;
        const l=Math.round(size.w*.5-anchor*width/1024);
        Object.assign(still.style,{width:width/size.w*100+'%',height:height/size.h*100+'%',left:l/size.w*100+'%'});
        still.src=art.get(displayed).src;
        faceBox={x:l+width*.18,y:size.h-height,w:width*.64,h:height};
      }
    }
    const cx=Math.round(size.w/2+x*unit);
    const left=cx-Math.round(350*unit);
    if(left!==actorStart) {
      actorStart=left;
      actor.style.left=left/size.w*100+'%';
      box.x=cx-box.w*.5;
      document.body.dataset.centerX=String(cx);
    }
    if (tileX!==targetX) {
      targetX=tileX;
      tile.hidden=tileX===null;
      if (!tile.hidden) tile.style.left=(Math.round(size.w/2+tileX*unit)-tile.width/2)/size.w*100+'%';
    }
    if (actor.hidden) return;
    g.clearRect(0,0,actor.width,actor.height);
    g.save();
    g.translate(cx-left,head); g.scale(unit,unit);
    // Small contact shadow, with a transparent perimeter on the otherwise flat background.
    g.save();
    g.translate(0,1299);g.scale(164,15);
    const shadow=g.createRadialGradient(0,0,0,0,0,1);
    shadow.addColorStop(0,'#06132468');shadow.addColorStop(1,'#06132400');
    g.fillStyle=shadow;g.fillRect(-1,-1,2,2);g.restore();
    // x=599 is the median centre of the supplied full-length silhouette.
    g.translate(-599,drop);
    draw(g,p);
    g.restore();
  }
  function say(text) {
    clearTimeout(fading);clearInterval(page);
    if (!text.trim()) {
      if(caption.hidden) return;
      caption.classList.remove('shown');
      fading=setTimeout(()=>{caption.hidden=true;caption.textContent='';},430);
      return;
    }
    const chars=Array.from(text.trim());
    const limit=Math.max(24,Math.min(54,Math.floor(innerWidth*.8/Math.max(15,innerHeight*.031))*2-4));
    let index=0;
    function next() {
      caption.textContent=chars.slice(index,index+limit).join('');
      index+=limit;
      if(index>=chars.length)clearInterval(page);
    }
    caption.hidden=false; next();
    if(index<chars.length)page=setInterval(next,Math.max(1100,Math.min(4200,14000/Math.ceil(chars.length/limit))));
    void caption.offsetWidth;
    caption.classList.add('shown');
  }
  if (preview) addEventListener('click', e=>{
    if(!e.isTrusted || !box || e.button!==0) return;
    const x=e.clientX*size.w/innerWidth, y=e.clientY*size.h/innerHeight;
    const hit=actor.hidden ? faceBox : box;
    if(x>=hit.x && x<=hit.x+hit.w && y>=hit.y && y<=hit.y+hit.h)
      window.chrome?.webview?.postMessage('summon');
  });
  window.amadeusWallpaper=Object.freeze({ready,resize,caption:say,frame});
})();
