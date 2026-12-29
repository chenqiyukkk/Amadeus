'use strict';
// Two real offline stages on one deterministic clock. Each frame compares
// the half camera with the full figure before the contact sheet is encoded.
const assert=require('node:assert/strict');
const {readFileSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const {spawn}=require('node:child_process');
const {once}=require('node:events');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),preview=join(root,'preview');
const stage=process.argv.includes('--stage'),baked=process.argv.includes('--baked');
const video=process.argv.includes('--video'),save=!process.argv.includes('--check');
const script=join(root,baked?'../../desktop/actor-baked.js':stage?'preview/_stage/bundle.js':'bundle.js');
const hash=()=>createHash('sha256').update(readFileSync(script)).digest('hex');
const output=name=>join(preview,(stage?'_':'')+'Hips-'+name);
const site='https://amadeus.invalid';
const files=new Map([['/wallpaper.html','index.html'],['/style.css','style.css'],['/bundle.js',script]]);
const markup='<style>iframe{border:0;height:1080px}</style>'+['front','full'].map(view=>
  '<iframe width="1520" src="/wallpaper.html?view='+view+'&captions=0"></iframe>').join('');
function clock(){
  const jobs=new Map();
  let now=1000,id=0;
  window.requestAnimationFrame=fn=>{jobs.set(++id,fn);return id};
  window.cancelAnimationFrame=id=>jobs.delete(id);
  performance.now=()=>now;
  Date.now=()=>1787047595012;
  window.tick=()=>{
    now+=1000/30;
    const batch=[...jobs.values()];jobs.clear();
    for(const run of batch)run(now);
  };
}
function setup(){
  const boxes=[frames[0],frames[1]],views=boxes.map(b=>b.document.getElementById('actor'));
  const get=(w,h)=>{const layer=document.createElement('canvas');layer.width=w;layer.height=h;
    return layer.getContext('2d',{willReadFrequently:true})};
  const out=get(1600,1080),sheet=get(1920,1296),half=get(1080,1080),body=get(520,1080);
  const sky=out.createLinearGradient(0,850,1600,0);
  sky.addColorStop(0,'#eddbdf');sky.addColorStop(.53,'#c8d1ed');sky.addColorStop(1,'#9ccbdc');
  const event=(kind,detail)=>boxes.forEach(w=>w.dispatchEvent(new w.CustomEvent('amadeus:'+kind,{detail})));
  event('fps',{fps:30,paused:false});
  const sample=[-1,12,21,28,44,69,86,98];
  let rest,stand;
  const fail=(i,msg)=>{throw Error('Frame '+i+' '+msg)};
  window.take=(fit,i,video)=>{
    if(i===-14){
      event('outfit',fit?'classic':'lab');
      event('state',{state:'idle',action:'none',text:''});
    }
    if(i===0)event('state',{state:'idle',action:'hands_on_hips',text:''});
    boxes.forEach(b=>b.tick());
    for(const [k,g] of [half,body].entries()){
      const canvas=views[k];
      g.clearRect(0,0,g.canvas.width,1080);g.drawImage(canvas,Math.floor((g.canvas.width-canvas.width)/2),0);
    }
    let moved=0;
    const feet=body.getImageData(135,908,250,162).data;
    if(i<0)rest=feet;
    else for(let j=0;j<feet.length;j+=4)if(Math.abs(rest[j+3]-feet[j+3])>2)moved++;
    if(moved>0)fail(i,'feet moved, '+moved+' pixels');
    // Unoccluded waist, lower coat and both legs. Compare all four channels
    // with the final actual idle frame, including transparent pixels. Keep
    // swinging hands out of the waist measurement. No masks below the palms.
    const torso=body.getImageData(0,332,520,748).data;
    const changed=[0,0,0];
    if(i<0)stand=torso;
    else if(i<108){
      // The fabric creases under the fingertips reach x=253 at the
      // peak of pressure. Sample the button strip and buckle between them.
      for(const [region,left,right,top,bottom] of [[0,256,267,0,102],[1,243,277,102,167],[1,230,290,167,253],[2,0,520,253,748]]){
        for(let y=top;y<bottom;y++)for(let x=left;x<right;x++){
          const j=(y*520+x)*4;
          if(torso[j]!==stand[j]||torso[j+1]!==stand[j+1]||torso[j+2]!==stand[j+2]||torso[j+3]!==stand[j+3])
            changed[region]++;
        }
      }
      if(changed.some(Boolean))fail(i,'waist, coat or lower body changed: '+changed.join(','));
    }
    const elbows=views.map(v=>v.__wrists);
    for(const hand of ['left','right']){
      if(Math.abs(elbows[0][hand].flex-elbows[1][hand].flex)>.0001)fail(i,hand+' arm out of sync');
    }
    const edge=half.getImageData(0,1077,1080,2).data;
    let hem=0;
    for(let n=3;n<edge.length;n+=4)if(edge[n]>225)hem++;
    if(hem<420)fail(i,'short coat hem, covered '+hem+'px');
    // Hair and neck must form a continuous silhouette from the lower eye
    // line to the shoulder line. Record horizontal holes in its centre.
    const zoom=Math.min(1,Math.max(.865,1-.135*elbows[0].left.flex));
    const ring=half.getImageData(270,Math.round(58+370*zoom),480,Math.round(106*zoom)).data;
    let holes=0,widest=0;
    for(let y=0;y<ring.length;y+=4*480){
      let first=-1,last=0,gap=0;
      for(let x=0;x<480;x++){
        if(ring[y+4*x+3]<120){if(first>=0)gap++;continue}
        if(first===-1)first=x;
        if(gap>0){widest=Math.max(widest,gap);holes+=gap;gap=0}
        last=x;
      }
      if(last-first<125)fail(i,'hair or neck missing');
    }
    if(widest>8)fail(i,'gap in neck or hair, '+widest+'px');
    const hash=sample.indexOf(i);
    if(video||hash!==-1){
      out.fillStyle=sky;out.fillRect(0,0,1600,1080);
      out.drawImage(half.canvas,0,0);out.drawImage(body.canvas,1080,0);
      out.fillStyle='#ffffffaa';out.fillRect(1080,36,2,1008);
      if(hash!==-1)sheet.drawImage(out.canvas,(hash%4)*480+1,(fit*2+Math.floor(hash/4))*324+1,478,322);
    }
    return {hem,holes,widest,moved,changed,frame:video?out.canvas.toDataURL('image/jpeg',.973).split(',')[1]:null};
  };
  window.proof=()=>sheet.canvas.toDataURL().split(',')[1];
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',viewport:{width:1600,height:1080}});
  const before=hash(),errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  await page.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===site){
      if(url.pathname==='/')return route.fulfill({body:markup,contentType:'text/html'});
      if(files.has(url.pathname))return route.fulfill({path:url.pathname==='/bundle.js'?script:join(root,files.get(url.pathname))});
    }
    errors.push(url.href);return route.abort();
  });
  await page.addInitScript(clock);await page.goto(site);
  for(let i=0;i<180&&!await page.evaluate(()=>Array.from(document.querySelectorAll('iframe')).every(f=>f.contentDocument.body.dataset.ready==='true'));i++)await page.waitForTimeout(40);
  assert.deepEqual(errors,[]);
  await page.evaluate(setup);
  const summary={hash:before,baked,samples:0,frames:0,movingFootPixels:0,minHem:1080,maxGap:0,
    comparisonFrames:0,changedWaistPixels:0,changedCoatPixels:0,changedLowerPixels:0};
  const images=[];
  for(const fit of [0,1])for(let i=-14;i<120;i++){
    const row=await page.evaluate(args=>window.take(...args),[fit,i,video]);
    if(row.frame)images.push(Buffer.from(row.frame,'base64'));
    summary.frames++;summary.samples+=2;
    summary.movingFootPixels+=row.moved;
    if(i>=0&&i<108)summary.comparisonFrames++;
    summary.changedWaistPixels+=row.changed[0];
    summary.changedCoatPixels+=row.changed[1];
    summary.changedLowerPixels+=row.changed[2];
    summary.minHem=Math.min(summary.minHem,row.hem/2);
    summary.maxGap=Math.max(row.widest,summary.maxGap);
  }
  assert.equal(before,hash());assert.deepEqual(errors,[]);
  if(save)writeFileSync(output('motion.png'),Buffer.from(await page.evaluate(()=>proof()),'base64'));
  if(video){
    const proc=spawn('ffmpeg',['-nostdin','-y','-hide_banner','-loglevel','error','-framerate','30',
      '-f','image2pipe','-vcodec','mjpeg','-i','pipe:0','-an','-c:v','libx264','-threads','3',
      '-preset','fast','-pix_fmt','yuv420p','-crf','15','-movflags','+faststart',output('motion.mp4')],
      {windowsHide:true,stdio:['pipe','ignore','inherit']});
    const finish=once(proc,'close');
    for(const frame of images)if(!proc.stdin.write(frame))await once(proc.stdin,'drain');
    proc.stdin.end();assert.equal((await finish)[0],0);
  }
  if(save)writeFileSync(output('motion.json'),JSON.stringify(summary,null,2)+'\n');
  console.log(JSON.stringify(summary));
}).catch(e=>{console.error(e);process.exitCode=1});
