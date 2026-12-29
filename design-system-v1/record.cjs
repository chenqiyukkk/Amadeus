'use strict';
// Record the offline fixture's own surface. Never open a display or audio device.
const {run,open,out}=require('./test-browser.cjs');
const {spawn}=require('node:child_process'),{once}=require('node:events'),path=require('node:path');
const wait=ms=>new Promise(resolve=>setTimeout(resolve,ms));
run(async browser=>{
  const p=await open(browser,{width:1600,height:1000,start:'folded'});
  const c=await p.context().newCDPSession(p);
  // Chromium omits the pointer in screencasts. Show its actual local hotspot.
  await p.evaluate(()=>{
    const pointer=document.createElement('div');
    pointer.setAttribute('aria-hidden','true');
    pointer.style.cssText='position:fixed;left:-2px;top:-2px;z-index:10;pointer-events:none;filter:drop-shadow(0 1px 1px #04182b80)';
    pointer.innerHTML='<svg width="21" height="25" viewBox="0 0 21 25"><path d="M2 2V21L7.5 16 11 24 15 22 11 14H19Z" fill="#13263a" stroke="white" stroke-width="1.6" stroke-linejoin="round"/></svg>';
    document.body.append(pointer);
    addEventListener('pointermove',e=>pointer.style.transform='translate('+e.clientX+'px,'+e.clientY+'px)');
  });
  const frames=[];
  c.on('Page.screencastFrame',event=>{
    frames.push({t:event.metadata.timestamp,data:Buffer.from(event.data,'base64')});
    c.send('Page.screencastFrameAck',{sessionId:event.sessionId}).catch(()=>{});
  });
  let x=475,y=720;
  await p.mouse.move(x,y);
  const fly=async(sel,ms=600,click=false)=>{
    const b=await p.locator(sel).first().boundingBox();
    if(!b)throw Error(sel);
    const tx=b.x+b.width/2,ty=b.y+b.height/2;
    const t=Date.now();
    for(;;){
      const a=Math.min(1,(Date.now()-t)/ms),v=.5-.5*Math.cos(Math.PI*a);
      await p.mouse.move(x+(tx-x)*v,y+(ty-y)*v);
      if(a===1)break;
      await wait(16);
    }
    x=tx;y=ty;await wait(190);
    if(click){await p.mouse.down();await wait(80);await p.mouse.up();}
  };
  await c.send('Page.startScreencast',{format:'jpeg',quality:93,everyNthFrame:1});
  await wait(500);
  await fly('#dock [data-op=chat]');
  await fly('#dock [data-value=ai]',1450);
  await fly('#dock [data-op=chat]',850,true);
  await fly('textarea',650);
  for(const ch of 'こんにちは'){await p.keyboard.insertText(ch);await wait(135);}
  await fly('[data-op=submit]',400,true);
  await p.waitForSelector('.answer');await wait(1000);
  await fly('#dock [data-value=voice]',650,true);await wait(680);
  await fly('#panel nav [data-value=privacy]',690,true);await wait(1050);
  await fly('#panel [data-op=back]',620,true);await wait(400);
  await fly('[data-op=fold]',460,true);await wait(800);
  await c.send('Page.stopScreencast');
  if(frames.length<40||p.faults.length)throw Error('Capture failed');
  const duration=frames.at(-1).t-frames[0].t;
  const result=path.join(out,'Amadeus-Glass.mp4');
  const proc=spawn('ffmpeg',['-hide_banner','-loglevel','error','-y','-f','image2pipe','-framerate','30',
    '-vcodec','mjpeg','-i','pipe:0','-an','-c:v','libx264','-threads','4','-preset','veryfast','-crf','16',
    '-vf','scale=in_range=pc:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709,format=yuv420p',
    '-color_range','tv','-colorspace','bt709','-color_trc','bt709','-color_primaries','bt709',
    '-movflags','+faststart',result],{windowsHide:true,stdio:['pipe','ignore','inherit']});
  const exit=once(proc,'close');
  let j=0;
  for(let n=0;n<=Math.round(duration*30);n++){
    while(j+1<frames.length && frames[j+1].t<=frames[0].t+n/30)j++;
    if(!proc.stdin.write(frames[j].data))await once(proc.stdin,'drain');
  }
  proc.stdin.end();
  if((await exit)[0]!==0)throw Error('Encoding failed');
  console.log(frames.length,'original frames,',duration.toFixed(1),'seconds;',result);
}).catch(err=>{console.error(err);process.exitCode=1;});
