// Keep only the current expression sheets, a small read-ahead window and
// the neutral pose. Pages are local immutable WebP images, never arbitrary URLs.
function sheets(data) {
  const cache=new Map(),inflight=new Map(),faults=new Map();
  const clock=()=>performance.now();
  let pixels=0,high=0,neutral=-1,urgent=-1,used=new Set(),job=0,waiting=0;
  let budget=18*1024*1024;
  function record(){
    high=Math.max(high,pixels);
    data.pageCount=String(cache.size);data.pagePixels=String(pixels);
    data.pagePeak=String(high);data.decoding=String(inflight.size);
  }
  function limit(){
    if(pixels<=budget)return;
    for(const [page,entry] of cache){
      if(page===neutral||page===urgent||used.has(page))continue;
      cache.delete(page);pixels-=entry.size;release(entry.image);
      if(pixels<=budget)return;
    }
  }
  function failed(page){
    const state=faults.get(page);
    return !!state && state.count>=2;
  }
  // A read-only buffer from the local host keeps transient WebP bitmaps
  // out of the browser's long-lived decoded-image resource cache.
  const port=window.chrome?.webview;
  let native=typeof port?.releaseBuffer==='function'&&typeof createImageBitmap==='function';
  const readers=new Map();
  let serial=0,delivered=0,timeouts=0;
  function receive(ticket,source){
    const item=readers.get(ticket);
    if(!item)return;
    readers.delete(ticket);clearTimeout(item.timeout);
    item.resolve(source);
  }
  if(native){
    port.addEventListener('sharedbufferreceived',event=>{
       const {ticket,page}=event.additionalData||{};
       let view;
       try {
         view=event.getBuffer();
         const item=readers.get(ticket);
         if(!item||item.page!==page)return;
         receive(ticket,new Blob([view],{type:'image/webp'}));
       }catch{receive(ticket,null)}
       finally{if(view)port.releaseBuffer(view)}
    });
    port.addEventListener('message',e=>{
       if(e.data?.type==='sheet-retry')receive(e.data.ticket,null);
    });
  }
  function transfer(page){
    const ticket=serial=serial>=999999998?1:serial+1;
    return new Promise(resolve=>{
      const timeout=setTimeout(()=>receive(ticket,null),900);
      readers.set(ticket,{resolve,timeout,page});
      try{port.postMessage('cell:'+ticket+':'+page)}catch{receive(ticket,null)}
    });
  }
  function release(frame){
    if(typeof frame.close==='function')frame.close();else frame.removeAttribute('src');
  }
  async function unpack(page,ver){
    if(native)try{
      const source=await transfer(page);
      if(ver!==job)return null;
      if(source){
         const img=await createImageBitmap(source);
         if(ver!==job){release(img);return null}
         timeouts=0;data.mapped=String(++delivered);data.transport='mapped';
         return img;
      }
      if(++timeouts>=2&&!delivered)native=false;
    }catch{if(ver===job&&!delivered)native=false}
    if(ver!==job)return null;
    data.transport='image';
    const img=new Image();img.decoding='async';img.fetchPriority='high';img.src='/cells/'+page+'.webp';
    try{await img.decode();return img}
    catch(e){release(img);throw e}
  }
  async function decode(page,ver){
    const [w,h]=book.sheets[page];
    let image=null;
    try{
      image=await unpack(page,ver);
      if(!image)return;
      if((image.naturalWidth||image.width)!==w||(image.naturalHeight||image.height)!==h)
         throw Error('Incorrect page bounds');
      if(ver!==job||(!used.has(page)&&neutral!==page&&urgent!==page)){release(image);return}
      cache.set(page,{image,size:w*h});pixels+=w*h;faults.delete(page);
      limit();
    }catch(e){
      if(image)release(image);
      if(ver!==job)return;
      const count=(faults.get(page)?.count||0)+1;
      faults.set(page,{count,at:clock()});
      if(count>=2){data.offlineFault=String(page);console.error('Unavailable local frame page',page)}
    }finally{
      if(inflight.get(page)===ver)inflight.delete(page);
      record();
    }
  }
  function prefetch(page){
    if(cache.has(page)||inflight.has(page)||inflight.size>=3)return;
    const error=faults.get(page);
    if(error&&(error.count>=2||clock()-error.at<150))return;
    inflight.set(page,job);void decode(page,job);
  }
  // A sheet should be available before the first frame that references it.
  // If the first decode is late, keep the painting and its root at the same
  // clock time. No lost walk frames or background-only flashes.
  function demand(clip,i,tail,current,reverse=false){
    const page=clip.frames[i].page;
    if(page===urgent)urgent=-1;
    used=new Set([page]);
    const step=reverse?-1:1;
    for(let j=i+step;j>=0&&j<clip.frames.length&&used.size<3;j+=step)used.add(clip.frames[j].page);
    if(tail&&used.size<3)used.add(tail.frames[0].page);
    if(Number.isInteger(current))used.add(current);
    prefetch(page);
    if(urgent>=0)prefetch(urgent);
    for(const p of used)prefetch(p);
    limit();
    const item=cache.get(page);
    if(!item){data.pageWaits=String(++waiting);return null}
    cache.delete(page);cache.set(page,item);return item.image;
  }
  function cue(clip){
    urgent=clip?.frames?.[0]?.page??-1;
    if(urgent>=0)prefetch(urgent);
  }
  function pin(clip,small){
    budget=(small?10:18)*1024*1024;
    neutral=clip.frames[0].page;urgent=-1;
    prefetch(neutral);
  }
  function clean(){
    job++;urgent=-1;used.clear();inflight.clear();
    for(const key of readers.keys())receive(key,null);
    for(const [page,entry] of cache)if(page!==neutral){
      release(entry.image);cache.delete(page);pixels-=entry.size;
    }
    record();
  }
  return {demand,pin,cue,failed,clean};
}
