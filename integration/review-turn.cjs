'use strict';
// Measure the actual silhouettes, not just skeleton markers or foot positions.
// Every recorded pair is adjacent at 30 Hz, with the same natural head motion.
const assert=require('node:assert/strict');
const {readFileSync,writeFileSync,mkdirSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const run=require('../avatar/tests/chromium.cjs');
const flags=new Set(process.argv.slice(2));
const before=flags.has('--baseline'),source=flags.has('--source'),trial=flags.has('--trial');
const out=join(__dirname,'test-output/turn-review');
const root=join(__dirname,'../avatar/kurisu2d');
const version=before?'previous':trial?'trial':source?'source':'desktop';
const script=before?join(__dirname,'../desktop/.cache/companion-motion-20261227.11/actor-baked.js'):
  trial?join(root,'preview/_stage/bundle.js'):source?join(root,'bundle.js'):join(__dirname,'../desktop/actor-baked.js');
const host='https://amadeus.invalid';
mkdirSync(out,{recursive:true});
function init(){
  let time=1000,token=1;
  const pending=new Map();
  performance.now=()=>time;
  Math.random=()=>.16;
  Date.now=()=>1787047595012;
  window.requestAnimationFrame=cb=>{pending.set(++token,cb);return token};
  window.cancelAnimationFrame=id=>pending.delete(id);
  window.stepFrame=i=>{
    time=1000+1000*i/30;
    const entries=[...pending.values()];pending.clear();
    for(const fn of entries)fn(time);
  };
}
function assess({direction}){
  dispatchEvent(new CustomEvent('amadeus:fps',{detail:{fps:30,paused:false}}));
  const d=document.body.dataset,a=document.querySelector('#actor');
  const H=a.height,W=a.width, height=4318*H/4680, top=Math.round((H-height)/2);
  const canvas=(w,h)=>{
    const e=document.createElement('canvas');e.width=w;e.height=h;return e;
  };
  const temp=canvas(W,H),g=temp.getContext('2d',{willReadFrequently:true});
  const regions={head:[0,.157],shoulders:[.157,.312],waist:[.312,.52],legs:[.52,.91],shoes:[.91,1]};
  const l=new Int16Array(H),r=new Int16Array(H);
  let last=null;
  const round=n=>Math.round(n*1000)/1000;
  const sheets=new Map(),rows=[];
  const group=(key,cols,w,h,offset,size)=>{
    const sheet=canvas(w*cols,h*2);
    sheets.set(key,{ctx:sheet.getContext('2d'),sheet,cols,w,h,offset,size});
  };
  group('start',10,162,434,-.015,1.037);
  group('face',8,208,267,-.006,.205);
  group('return',10,162,434,-.015,1.037);
  group('stop',10,162,434,-.015,1.037);
  group('home',10,162,434,-.015,1.037);
  group('soles',10,190,156,.852,.16);
  group('entry',4,345,510,-.005,.465);
  const capture=(key,index,i,src=a)=>{
    const {ctx:c,cols,w,h,offset,size}=sheets.get(key),x=w*(index%cols),y=h*Math.floor(index/cols);
    const body=h-26;
    c.save();c.translate(x,y);
    const bg=c.createLinearGradient(0,0,0,h);bg.addColorStop(0,'#cfdaef');bg.addColorStop(1,'#90bbce');
    c.fillStyle=bg;c.fillRect(0,0,w,h);
    c.fillStyle='#17283e';c.fillRect(0,body,w,26);
    c.fillStyle='#e4f7ff';c.textAlign='center';c.font='14px "Segoe UI",sans-serif';c.fillText(String(i),w*.5,h-8);
    const b=height*size,aw=b*w/body;
    c.imageSmoothingQuality='high';
    c.drawImage(src,(W-aw)*.5,top+height*offset,aw,b,0,0,w,body);
    c.restore();
  };
  const pct=(a,q)=>a.sort((x,y)=>x-y)[Math.min(a.length-1,Math.floor(a.length*q))]||0;
  const score=(i)=>{
    g.clearRect(0,0,W,H);g.drawImage(a,0,0);
    const pixels=g.getImageData(0,0,W,H).data;
    const row={i,phase:d.stroll,facing:d.facing,dir:+d.direction,center:+d.centerX};
    const prev=last;
    let union=0,toggle=0,repaint=0;
    for(const [id,[start,end]] of Object.entries(regions)){
      const first=top+Math.round(start*height),next=top+Math.round(end*height);
      let used=0,changed=0,color=0,area=0;
      const moved=[];
      for(let y=first;y<next;y++){
        let left=W,right=0;
        for(let x=0;x<W;x++){
          const k=4*(y*W+x);
          const filled=pixels[k+3]>160;
          if(filled){left=Math.min(left,x);right=x;area++}
          if(!prev)continue;
          const shown=prev[k+3]>160;
          if(!filled&&!shown)continue;
          used++;
          if(filled!==shown)changed++;
          else if(Math.abs(prev[k]-pixels[k])+Math.abs(prev[k+1]-pixels[k+1])+Math.abs(prev[k+2]-pixels[k+2])>115)color++;
        }
        if(prev&&left<W&&l[y]<W)moved.push(Math.abs(left-l[y]),Math.abs(right-r[y]));
        l[y]=left;r[y]=right;
      }
      row[id]={mask:round(100*changed/Math.max(1,used)),color:round(100*color/Math.max(1,used)),
        outline:round(1000*pct(moved,.90)/height),area};
      union+=used;toggle+=changed;repaint+=color;
    }
    row.mask=round(100*toggle/Math.max(1,union));row.rgb=round(100*repaint/Math.max(1,union));
    last=pixels;
    rows.push(row);
  };
  stepFrame(1);
  if(amadeusStroll.start(direction)!=='started')throw Error('Unable to start');
  score(0);capture('start',0,0);capture('face',0,0);capture('soles',0,0);capture('entry',0,0);
  // Keep a 20-frame rolling window with fixed-size image cells, and only
  // unwrap it once we actually land. The sequence can change tempo.
  function align(key,i){
    const {sheet,ctx,cols,w,h}=sheets.get(key);
    const buf=canvas(sheet.width,sheet.height);buf.getContext('2d').drawImage(sheet,0,0);
    for(let n=0;n<20;n++){
      const a=(i+1+n)%20;
      ctx.drawImage(buf,(a%cols)*w,Math.floor(a/cols)*h,w,h,(n%cols)*w,Math.floor(n/cols)*h,w,h);
    }
  }
  const prior=canvas(W,H),priorCtx=prior.getContext('2d');
  let reached=0,release=0;
  for(let i=1;i<=280;i++){
    stepFrame(i+1);
    if(d.ready!=='true'||+d.frames!==i+2)throw Error('Clock dropped at '+i);
    score(i);
    if(i<20)capture('start',i,i);
    if(i<16)capture('face',i,i);
    if(i<20)capture('soles',i,i);
    if(i===1)capture('entry',1,i);
    if(rows[i-1].phase!==d.stroll){
      const j={rest:3,return:5,home:7}[d.stroll];
      capture('entry',j-1,i-1,prior);
      capture('entry',j,i);
    }
    priorCtx.clearRect(0,0,W,H);priorCtx.drawImage(a,0,0);
    if(!reached)capture('stop',i%20,i);
    if(d.stroll==='rest'&&!reached){reached=i;align('stop',i)}
    if(d.stroll==='return'&&!release)release=i;
    if(release&&i-release<20)capture('return',i-release,i);
    if(release)capture('home',i%20,i);
    if(d.stroll==='home'){align('home',i);break;}
  }
  if(!release||!reached||d.stroll!=='home')throw Error('Incomplete excursion');
  const changing=rows.filter(({i,center},j)=>j>0&&(
    (i<22)||(i>reached-22&&i<reached+1)||(i>=release&&i<release+22)||(i>rows.length-22))&&
    Math.abs(center-rows[j-1].center)<.2);
  const measured={};
  for(const [key,fn] of Object.entries({mask:r=>r.mask,rgb:r=>r.rgb,
      head:r=>r.head.outline,faceColor:r=>r.head.color,chest:r=>r.shoulders.outline,
      arms:r=>r.waist.outline,shoes:r=>r.shoes.outline})){
    const values=changing.map(fn),worst=Math.max(...values);
    measured[key]={worst,frame:changing[values.indexOf(worst)].i,p90:pct(values,.9)};
  }
  const seams=[rows[1],rows[reached],rows[release],rows.at(-1)];
  measured.boundary={mask:Math.max(...seams.map(r=>r.mask)),head:Math.max(...seams.map(r=>r.head.mask)),
    legs:Math.max(...seams.map(r=>r.legs.mask)),shoes:Math.max(...seams.map(r=>r.shoes.mask))};
  return {measured,rows,sheets:Object.fromEntries([...sheets].map(([key,v])=>[key,v.sheet.toDataURL().split(',')[1]]))};
}
run(async browser=>{
  const data={sha256:createHash('sha256').update(readFileSync(script)).digest('hex'),fps:30};
  const errors=[],files=new Map([['/index.html',join(root,'index.html')],['/style.css',join(root,'style.css')],['/bundle.js',script]]);
  for(const outfit of ['lab','classic']){
    const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'no-preference',viewport:{width:1560,height:1200}});
    page.on('pageerror',e=>errors.push(e.message));
    page.on('console',msg=>{if(msg.type()==='error')console.error(msg.text().slice(0,420));});
    await page.route('**/*',r=>{
      const url=new URL(r.request().url());
      if(url.origin===host&&files.has(url.pathname))return r.fulfill({path:files.get(url.pathname)});
      errors.push('Unknown resource '+url);return r.abort();
    });
    await page.addInitScript(init);
    await page.goto(host+'/index.html?view=full&fps=60&outfit='+outfit);
    await page.waitForFunction(()=>document.body.dataset.ready!==undefined,null,{polling:45});
    const {sheets,rows,measured}=await page.evaluate(assess,{direction:-1});
    for(const [id,bytes] of Object.entries(sheets))
      writeFileSync(join(out,version+'-'+outfit+'-'+id+'.png'),Buffer.from(bytes,'base64'));
    console.log(outfit,JSON.stringify(measured));
    data[outfit]={rows,measured};
    await page.close();
  }
  assert.deepEqual(errors,[]);
  writeFileSync(join(out,version+'.json'),JSON.stringify(data,null,2));
  // 30 Hz, 1,107 px from crown to sole, +/- rounding on the outlines.
  // Leave room for antialiasing while guarding the cut on both outfits.
  // --baseline normally records only. --strict proves that the previous
  // abrupt quarter/profile change is detected by these same checks.
  if(!before||flags.has('--strict')){
    for(const name of ['lab','classic']){
      const {rows,measured:m}=data[name];
      assert.deepEqual([...new Set(rows.map(r=>r.phase))],['out','rest','return','home']);
      assert.deepEqual([...new Set(rows.filter(r=>r.facing==='profile').map(r=>r.dir))],[-1,1]);
      assert(m.mask.worst<13&&m.rgb.worst<19,name+' silhouette or clothing jumped on a turn');
      assert(m.head.worst<11&&m.faceColor.worst<19,name+' head or face jumped');
      assert(m.chest.worst<15&&m.arms.worst<18,name+' shoulder or arms jumped');
      assert(m.shoes.worst<20,name+' shoe outline jumped');
      assert(m.boundary.mask<5&&m.boundary.head<6&&m.boundary.legs<7&&m.boundary.shoes<15,
        name+' standing to turn registration');
    }
    console.log('PASS both outfits, four pivots per outfit, consecutive colour, contour and boundary checks');
  }
}).catch(error=>{console.error(error);process.exitCode=1});
