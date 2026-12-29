'use strict';
const assert=require('assert/strict'),fs=require('fs'),path=require('path'),crypto=require('crypto');
const modules=process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const sharp=require(process.env.SHARP_PATH||'sharp');
const arg=(key,def='')=>process.argv.slice(2).find(s=>s.startsWith('--'+key+'='))?.slice(key.length+3)??def;
const root=path.resolve(arg('stage',path.resolve(__dirname,'../../../..')));
const product=path.resolve(arg('product',root)),origin='https://amadeus.invalid';
const pack=path.resolve(product,'avatar/offline-stage/ensemble');
const art=path.resolve(root,'avatar/kurisu2d'),desktop=path.resolve(root,'desktop');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const run=()=>chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--mute-audio','--disable-backgrounding-occluded-windows','--disable-renderer-backgrounding']});
const read=f=>fs.readFileSync(f,'utf8');
function archive(){
 const fd=fs.openSync(path.join(pack,'frames.pak'),'r'),manifest=JSON.parse(read(path.join(pack,'manifest.json')));
 const get=(n,k)=>{const b=Buffer.alloc(k);assert.equal(fs.readSync(fd,b,0,k,n),k);return b};
 const header=get(0,manifest.indexBytes);
 assert.equal(hash(header),manifest.indexSHA256);
 assert.equal(header.toString('ascii',0,8),'AMD2WebP');
 assert.equal(header.readInt32LE(8),2);assert.equal(header.readInt32LE(12),manifest.pages);
 assert.equal(Number(header.readBigInt64LE(16)),fs.fstatSync(fd).size);
 let offset=header.length;
 const entries=Array.from({length:manifest.pages},(_,i)=>{
   const start=offset,n=24+36*i,size=header.readInt32LE(n);
   offset+=size;
   return {start,size,digest:header.toString('hex',n+4,n+36).toUpperCase()};
 });
 assert.equal(offset,manifest.archiveBytes);
 const script=fs.readFileSync(path.join(pack,'player.js'));
 assert.equal(hash(script),manifest.playerSHA256);
 function bytes(i){
   if(!Number.isInteger(i)||i<0||i>=entries.length)return null;
   const a=entries[i],b=get(a.start,a.size);
   assert.equal(hash(b),a.digest);return b;
 }
 return {bytes,manifest,script,close:()=>fs.closeSync(fd)};
}
async function stage(browser,opts={}){
 const {width=1600,height=900,outfit='classic',actor='ensemble',host=true,manual=false,bridge=true,view='full',fps=12}=opts;
 const context=await browser.newContext({viewport:{width,height},deviceScaleFactor:opts.scale||1,offline:true,serviceWorkers:'block'});
 const page=await context.newPage();
 const assets=actor==='ensemble'?archive():null;
 const port=origin+'/wallpaper.html?view='+view+'&fps=60&outfit='+outfit;
 const book=assets?null:fs.readFileSync(actor==='original'?path.join(art,'bundle.js'):actor==='baked'?path.join(desktop,'actor-baked.js'):actor);
 const errors=[],received=[],requests=new Map(),unexpected=[];
 page.on('pageerror',e=>errors.push(e.stack));
 page.on('console',e=>{if(e.type()==='error')errors.push(e.text().slice(0,320))});
 page.setDefaultTimeout(15000);
 await context.route('**/*',async route=>{
   const url=route.request().url();
   const finish=(body,contentType)=>route.fulfill({body,contentType,headers:{'cache-control':'no-store'}});
   if(url===port)return finish(fs.readFileSync(path.join(art,'index.html')),'text/html; charset=utf-8');
   if(url===origin+'/style.css')return finish(fs.readFileSync(path.join(art,'style.css')),'text/css; charset=utf-8');
   if(url===origin+'/bundle.js')return finish(book||assets.script,'text/javascript; charset=utf-8');
   const id=url.match(/^https:\/\/amadeus\.invalid\/cells\/(0|[1-9][0-9]{0,4})\.webp$/);
   if(id&&assets){
     const i=+id[1];const data=assets.bytes(i);
     requests.set(i,(requests.get(i)||0)+1);
     if(opts.delay)await new Promise(r=>setTimeout(r,opts.delay));
     if(opts.reject?.(i,requests.get(i)))return route.fulfill({status:403});
     if(data)return finish(data,'image/webp');
   }
   unexpected.push(url.slice(0,180));return route.fulfill({status:403});
 });
 await page.addInitScript({content:[
  String.raw`window.chrome=window.chrome||{};window.feedback=[];
   window.chrome.webview=new EventTarget();window.chrome.webview.postMessage=x=>feedback.push(x);
   window.receive=data=>window.chrome.webview.dispatchEvent(new MessageEvent('message',{data}));`,
  manual?("window.frameQ=new Map();window.fakeClock=100;window.nextId=0;"+
   "const realFrame=requestAnimationFrame.bind(window);window.realFrame=realFrame;"+
   "window.requestAnimationFrame=fn=>{frameQ.set(++nextId,fn);return nextId};"+
   "window.cancelAnimationFrame=id=>frameQ.delete(id);"+
   "window.tick=t=>{fakeClock+=t;const q=[...frameQ];frameQ.clear();for(const [i,fn] of q)fn(fakeClock)};"+
   "Object.defineProperty(performance,'now',{value:()=>fakeClock});"):"",
  bridge?read(path.join(desktop,'bridge.js')):"",
  host?read(path.join(desktop,'NativeLayout.js')):""
 ].join('\n')});
 try{
   await page.goto(port,{waitUntil:'load'});
   const send=async x=>page.evaluate(d=>receive(d),x);
   if(bridge&&!manual)await send({type:'rate',fps});
   const info=()=>page.evaluate(()=>({...document.body.dataset}));
   if(manual){
     await page.evaluate(async()=>{
       for(let i=0;i<400&&document.body.dataset.ready!=='true';i++){tick(34);await new Promise(r=>setTimeout(r,10))}
     });
   }else await page.waitForFunction(()=>['true','false'].includes(document.body.dataset.ready),null,{polling:50,timeout:10000});
   if((await info()).ready!=='true')throw Error('Load failure '+JSON.stringify(await info()).slice(0,240));
   const state=(action='none',text='',state=text?'speaking':'idle',ja='')=>send({type:'state',detail:{state,action,text},ja});
   const capture=async name=>{await page.screenshot({path:name});return name};
   const probe=()=>page.evaluate(()=>({data:{...document.body.dataset},layout:window.amadeusLayout?.measure(),anchors:window.amadeusAvatar?.getAnchors(),blob:document.getElementById('caption').textContent,feedback:feedback.slice()}));
   const until=(field,value,timeout=10000)=>page.waitForFunction(([field,value])=>document.body.dataset[field]===value,[field,value],{polling:25,timeout});
   return {page,assets,errors,received,requests,unexpected,context,send,state,info,capture,probe,until,
    close:async()=>{await context.close();assets?.close()}};
 }catch(e){
    console.error(errors.slice(0,3),unexpected);await context.close();assets?.close();throw e;
 }
}
module.exports={stage,run,root,product,pack,archive,origin,arg,sharp};
