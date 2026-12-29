'use strict';
/* All pixels come from actual offline plates. Register the figure to its
   original ground, and compose face cells in the same coordinate system. */
window.studyPaper=function studyPaper(data,element,guide,fault,onReady) {
  const ctx=element.getContext('2d',{alpha:true}),model=guide.getContext('2d');
  const bank=new Map(),{min,max,round,PI}=Math;
  const fit=(n,a,b)=>min(1,max(0,(n-a)/(b-a)));
  const smooth=(n,a,b)=>{const t=fit(n,a,b);return t*t*(3-2*t)};
  let W=0,H=0,lastRef='',here=null,previousKey='';
  const source=new Image();
  source.onload=()=>{lastRef='';onReady()};
  source.onerror=()=>fault('没有找到原画。请保留项目内的 art-review 文件夹。');
  source.src='../../art-review/Kurisu-2D/art/head.png';
  function dimensions(){
     const r=element.getBoundingClientRect();
     W=r.width;H=r.height;
     const d=min(2.5,devicePixelRatio||1,2540/max(W,H,1));
     const w=max(1,round(W*d)),h=max(1,round(H*d));
     if(element.width!==w||element.height!==h){element.width=w;element.height=h}
     ctx.setTransform(w/max(W,1),0,0,h/max(H,1),0,0);
     ctx.imageSmoothingEnabled=true;ctx.imageSmoothingQuality='high';
  }
  function read(key,priority=false){
    if(bank.has(key)){
       const current=bank.get(key);
       if(priority){bank.delete(key);bank.set(key,current)}
       return current.ready?current.image:null;
    }
    const sheet=typeof key==='number',entry={image:new Image(),ready:false};
    const [name,width,height]=sheet?data.images[key]:[key,520,545];
    const image=entry.image;
    bank.set(key,entry);
    image.onload=async()=>{
       try{await image.decode()}catch{}
       if(!bank.has(key)||bank.get(key)!==entry)return;
       if(image.naturalWidth!==width||image.naturalHeight!==height){fault('预览画面大小异常。请检查本机预览包。');return}
       entry.ready=true;onReady();
    };
    image.onerror=()=>{if(bank.get(key)===entry)fault('预览资源缺失。请在完整的 Amadeus 目录中打开。')};
    image.fetchPriority=priority?'high':'auto';
    image.src='studio/prints/'+name+(sheet?'.webp':'.png');
    while(bank.size>7){
       const remove=bank.keys().next().value;
       const u=bank.get(remove);
       u.image.onerror=u.image.onload=null;
       u.image.removeAttribute('src');bank.delete(remove);
    }
    return null;
  }
  function icon(ctx,shortcut){
    ctx.save();ctx.lineJoin='round';
    ctx.beginPath();ctx.roundRect(-69,-69,138,138,28);
    ctx.fillStyle='#20394f';ctx.fill();ctx.strokeStyle='#b4daf2';ctx.lineWidth=3;ctx.stroke();
    ctx.fillStyle='#e5f5ff';ctx.fill(new Path2D('M-31 -45H12L33 -24V44H-31Z'));
    ctx.fillStyle='#88adc5';ctx.fill(new Path2D('M12 -45V-24H33ZM-18 -8H20V-2H-18ZM-18 8H20V14H-18ZM-18 24H7V30H-18Z'));
    if(shortcut){
      ctx.fillStyle='#ffc67c';ctx.beginPath();ctx.arc(-43,39,24,0,2*PI);ctx.fill();
      ctx.fillStyle='#163347';ctx.fill(new Path2D('M-57 50Q-57 31 -43 31V24L-28 36L-43 47V40Q-52 39 -57 50Z'));
    }
    ctx.restore();
  }
  function angle(index,direction){
     const [key,a]=data.angles[index],img=read(key,true);
     for(let i=1;i<=3;i++){
        const next=data.angles[index+i*direction];
        if(next)read(next[0]);
     }
     if(!img)return false;
     previousKey='';dimensions();ctx.clearRect(0,0,W,H);
     const s=min(W/.914,H/.98)*.77/520;
     ctx.drawImage(img,(W-img.width*s)/2,(H-img.height*s)*.49,img.width*s,img.height*s);
     const side=Math.abs(a)>65,front=Math.abs(a)<23,reflect=side?a>0:!front&&a<0;
     const view=front?'正面':side?'正侧面':'斜侧面';
     const label=view+(reflect?' · 镜像':'');
     if(lastRef!==label&&source.naturalWidth){
        lastRef=label;
        const ox=side?1130:front?395:383,oy=side||front?0:508;
        model.save();model.fillStyle='#fff';model.fillRect(0,0,426,442);
        model.translate(213,0);model.scale(reflect?-1:1,1);
        model.drawImage(source,-ox,-oy);model.restore();
        document.getElementById('labelArt').textContent=label;
     }
     return true;
  }
  function load(wear,id,i=0){
     const clip=data.cuts[wear][id];
     if(!clip)return null;
     const page=clip.frames[i].page;
     const img=read(page,true);let next=page,remaining=2;
     for(let k=i+1;k<clip.frames.length&&remaining>0;k++){
        const p=clip.frames[k].page;
        if(p!==next){read(p);next=p;--remaining}
     }
     return img;
  }
  // Frame the entire motion before drawing its first sample. The camera
  // then keeps that size through the rest of a longer spoken line.
  const framingMemo=new Map();
  function cropLimits(wear,id){
     const key=wear+'/'+id;
     if(!framingMemo.has(key)){
        const cells=data.cuts[wear][id].frames;
        let up=0,side=0;
        for(const {rect:[,,width,,x,y]} of cells){
          up=max(up,-y);side=max(side,-x,x+width);
        }
        const unit=data.ppu*data.height;
        framingMemo.set(key,[max(.1,up/unit-.798),side/unit]);
     }
     return framingMemo.get(key);
  }
  function draw({wear,id,framing=id,i,zoom,voice,blink,shortcut,walking,offset,routeWidth=0,glance=-1}){
     const clip=data.cuts[wear][id],f=clip.frames[i],image=load(wear,id,i);
     if(!image)return false;
     const lid=max(blink,f.blink||0);
     const eye=lid>.72?4:lid>.273?5:glance;
     const tag=[wear,id,framing,i,zoom,voice,eye,shortcut,walking,offset,routeWidth,
                  element.clientWidth,element.clientHeight,devicePixelRatio].join('|');
     if(tag===previousKey)return true;
     dimensions();ctx.clearRect(0,0,W,H);
     const close=zoom&&!walking,street=walking?max(routeWidth,Math.abs(clip.steps))*560/data.design:0;
     const pad=W<460?49:29;
     let tall=min((H-pad)/(close?.489:1.177),(W-26)/(close?.409:walking?.431+street:.906));
     if(!close)tall=min(tall,(H*.93-(W<550?62:max(21,H*.032)))/1.13);
     if(close){
       const [up,side]=cropLimits(wear,framing);
       // Raised fingertips can enter the wardrobe controls on narrow screens.
       const rim=W<570?66:W<820&&up>.25?79:31;
       tall=max(1,min(tall,(H*.51-rim)/up,(W*.5-12)/side));
     }
     const factor=tall/data.height/data.ppu,base=close?H*.51+tall*.798:H*.93;
     const drift=walking?((f.walk?.[0]||0)+offset)/data.design:0;
     const anchor=W*.5+tall*drift;
     here={x:anchor,y:base-tall*.51,w:tall*.40,h:tall};
     if(!close){
       ctx.save();ctx.translate(anchor,base);
       ctx.beginPath();ctx.moveTo(-anchor,0);ctx.lineTo(W-anchor,0);
       ctx.strokeStyle='rgba(122,111,95,.16)';ctx.lineWidth=.75;ctx.stroke();
       ctx.scale(tall*.132,tall*.012);
       const g=ctx.createRadialGradient(0,0,0,0,0,1);
       g.addColorStop(0,'rgba(31,18,25,.29)');g.addColorStop(.63,'rgba(29,15,23,.13)');g.addColorStop(1,'rgba(11,22,45,0)');
       ctx.fillStyle=g;ctx.fillRect(-1,-1,2,2);ctx.restore();
     }
     ctx.save();ctx.translate(anchor,base);ctx.scale(factor,factor);
     const [x,y,w,h,dx,dy]=f.rect,rate=data.scale;
     ctx.drawImage(image,x/rate,y/rate,w/rate,h/rate,dx,dy,w,h);
     for(const [key,u,v,width,height,ox,oy] of f.patches){
        if(key!==voice&&key!==eye)continue;
        ctx.drawImage(image,u/rate,v/rate,width/rate,height/rate,dx+ox,dy+oy,width,height);
     }
     ctx.restore();
     if(f.hand){
        const t=i/(clip.frames.length-1);
        const n=id==='reach'?smooth(t,.02,.23):id==='store'?1-smooth(t,.40,.64):1-smooth(t,.47,.79);
        if(n>.01){
          const k=tall/data.design;
          ctx.save();
          ctx.translate(anchor+factor*f.hand[0],base+factor*f.hand[1]-102*k*n);
          ctx.rotate((id==='return_file'?-.14:.08)*Math.sin(PI*t));
          ctx.scale(k*n,k*n);icon(ctx,shortcut);ctx.restore();
        }
     }
     previousKey=tag;
     return true;
  }
  function over(x,y){
     if(!here)return false;
     const r=element.getBoundingClientRect();
     return Math.abs(x-r.left-here.x)<here.w*.68&&Math.abs(y-r.top-here.y)<here.h*.58;
  }
  function clear(){
     for(const b of bank.values()){b.image.onload=b.image.onerror=null;b.image.removeAttribute('src')}
     previousKey='';bank.clear();
  }
  return {angle,draw,load,over,clear};
};
