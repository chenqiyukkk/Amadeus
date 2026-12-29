const assert=require('node:assert/strict'), path=require('node:path'), fs=require('node:fs');
const {pathToFileURL}=require('node:url');
const home=process.env.USERPROFILE;
const dep=process.env.PLAYWRIGHT_CORE||path.join(home,'.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright-core');
const {chromium}=require(dep);
const chrome=process.env.CHROME_PATH||['C:/Program Files/Google/Chrome/Application/chrome.exe','C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(p=>fs.existsSync(p));

const {spawn}=require('node:child_process');
const {once}=require('node:events');
const folder=path.resolve(process.argv[2]||path.join(__dirname,'..'));
const output=path.resolve(process.argv[3]||'Amadeus-motion.mp4');
const fps=24,seconds=22,frames=seconds*fps;
(async()=>{
  const browser=await chromium.launch({headless:true,executablePath:chrome,args:['--mute-audio']});
  let exportVideo;
  try{
    const p=await browser.newPage({viewport:{width:1440,height:880},offline:true,serviceWorkers:'block'});
    const errors=[];p.on('pageerror',e=>errors.push(e.message));
    // Render the actual viewer on a deterministic 24 Hz clock. Audio is muxed
    // exactly once, from the same PCM that drives the interactive mouth.
    await p.addInitScript(()=>{
      let seq=0, t=0, audio, playing=false, started=0, timers=new Map(),jobs=new Map();
      window.requestAnimationFrame=fn=>{jobs.set(++seq,fn);return seq};
      window.cancelAnimationFrame=k=>jobs.delete(k);
      window.setTimeout=(fn,ms,...args)=>{timers.set(++seq,{at:t+ms,fn,args});return seq};
      window.clearTimeout=k=>timers.delete(k);
      const pending=new Set();
      const OriginalImage=Image;
      window.Image=class extends OriginalImage {
        set src(x){
          super.src=x;
          const ready=this.decode();pending.add(ready);
          ready.then(()=>pending.delete(ready));
        }
        get src(){return super.src;}
      };
      window.Audio=class {
        play(){audio=this;started=t;playing=true;return Promise.resolve()}
        pause(){playing=false}
        get currentTime(){return (t-started)/1000;}
        get paused(){return !playing;}
      };
      function click(q){document.querySelector(q).click();}
      window.captureAt=async f=>{
        t=1000+(f*1000/24);
        if(f===0){click('#next');click('#sweep');}
        if(f===18)click('#say');
        if(playing&&audio.currentTime>=AMA_LINES.raise_hand['ja-JP'].mouth.length/30){
          playing=false;audio.onended();
        }
        if(f===150){click('#full');click('#sequence');}
        if(f===383)click('#parcel');
        if(f===449){
          if(document.querySelector('#menu').hidden)throw new Error('missed catch');
          click('[data-op=return]');
        }
        for(const [id,task] of [...timers]){
          if(t+.01>=task.at){timers.delete(id);task.fn(...task.args);}
        }
        for(let i=0;i<5;i++){
          await Promise.all([...pending]);
          const frame=[...jobs.values()];jobs.clear();
          for(const fn of frame)fn(t);
          if(!pending.size)break;
        }
        return {...document.getElementById('canvas').dataset};
      };
    });
    await p.goto(pathToFileURL(path.join(folder,'index.html')).href);
    await p.evaluate(()=>document.fonts.ready);
    const client=await p.context().newCDPSession(p);
    exportVideo=spawn('ffmpeg',['-nostdin','-hide_banner','-loglevel','error','-y','-f','image2pipe','-framerate','24','-vcodec','mjpeg','-i','pipe:0','-i',path.join(folder,'sound/raise_hand.ja-JP.wav'),'-filter:a','adelay=750:all=1,apad=whole_dur='+seconds,'-t',String(seconds),'-c:a','aac','-b:a','144k','-ar','48000','-c:v','libx264','-threads','4','-crf','16','-preset','veryfast','-pix_fmt','yuv420p','-movflags','+faststart',output],{stdio:['pipe','ignore','inherit'],windowsHide:true});
    const finished=once(exportVideo,'exit');
    let prev='',open=0,sawAngles=new Set(),didCatch=false;
    for(let f=0;f<frames;f++){
      const state=await p.evaluate(i=>window.captureAt(i),f);
      if(!state.action){sawAngles.add(state.frame);if(+state.mouth)open++;}
      if(f===433&&state.frame==='19'&&state.action==='reach')didCatch=true;
      if(state.action!==prev){console.log(f,state.action,state.frame,state.offset);prev=state.action;}
      const {data}=await client.send('Page.captureScreenshot',{format:'jpeg',quality:97,optimizeForSpeed:true});
      if(!exportVideo.stdin.write(Buffer.from(data,'base64')))await once(exportVideo.stdin,'drain');
    }
    exportVideo.stdin.end();
    assert.equal((await finished)[0],0);
    assert.deepEqual(errors,[]);assert(open>30&&sawAngles.size>=46&&didCatch);
    console.log('PASS frames',frames,'speaking',open,'distinct orientations sampled',sawAngles.size,'held parcel',didCatch);
  }finally{if(exportVideo&&!exportVideo.stdin.writableEnded)exportVideo.stdin.end();await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
