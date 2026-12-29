'use strict';
// Draw the walk-turn head at fixed yaw and with both original chirality
// and counter-mirroring, without starting the live host or any web server.
const fs=require('node:fs');
const {join}=require('node:path');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),pack=join(root,'../../art-review/Kurisu-2D');
const output=name=>join(root,'preview','Turn-head-'+name);
const urls={};
for(const [id,file] of Object.entries({front:'portrait/front.png',folded:'portrait/folded-arms.png',
  mouth:'art/mouth.png',uniform:'references/tv/tv-02-lab-front.png',jacket:'art/jacket.png'}))
  urls[id]='data:image/png;base64,'+fs.readFileSync(join(pack,file)).toString('base64');
const clips=require('../hand-pack.cjs')(urls);
const program='const handCels='+JSON.stringify(clips)+';\n'+
  ['face','wardrobe','pose-hips','hands','character','motion','side-art','gait','turn-head','turn-body','stroll']
    .map(id=>fs.readFileSync(join(root,id+'.js'),'utf8')).join(';\n');

async function render({urls,quick}) {
  const art={};
  await Promise.all(Object.entries(urls).map(async([key,src])=>{
    const img=new Image();img.src=src;await img.decode();art[key]=img;
  }));
  const turn=makeTurnHead(art);
  const drawStroll=makeStroll(art),body=makeCharacter(art);
  const idle=makeMotion({},new URLSearchParams('view=full'),{matches:false},()=>{}).frame(0,.01);
  const canvas=(w,h)=>{
    const sheet=document.createElement('canvas');sheet.width=w;sheet.height=h;
    const g=sheet.getContext('2d',{willReadFrequently:true});
    g.imageSmoothingQuality='high';return g;
  };
  const png=g=>g.canvas.toDataURL().split(',')[1];
  function draw(g,t,d,scale,x,y,outfit='lab',returning=false){
    const w=strollPose(0,d*3240,returning?strollDuration(3240)-t*strollSettle:t*strollLead);
    g.save();g.translate(x,y);g.scale(scale,scale);g.translate(-509,0);
    drawStroll(g,{...idle,outfit},w,body);
    g.restore();
  }
  const files={};
  const plate=(w,h)=>{
    const g=canvas(w,h),bg=g.createLinearGradient(0,0,w,h);
    bg.addColorStop(0,'#d3cee5');bg.addColorStop(1,'#9ac6d7');
    g.fillStyle=bg;g.fillRect(0,0,w,h);return g;
  };
  const face=plate(1650,1728);
  for(let i=0;i<9;i++){
    const x=i%3*550,y=Math.floor(i/3)*576;
    face.save();face.beginPath();face.rect(x,y,550,576);face.clip();
    draw(face,i/8,-1,.79,x+280,y+11);
    face.restore();
  }
  files.close=png(face);
  const sheet=plate(1960,1080);
  for(let d=-1;d<=1;d+=2)for(let i=0;i<7;i++){
    const x=i*280,y=(d+1)*270;
    sheet.save();sheet.beginPath();sheet.rect(x,y,280,540);sheet.clip();
    draw(sheet,i/6,d,.31,x+140,y+8,d<0?'lab':'classic',d>0);
    sheet.restore();
  }
  files.sheet=png(sheet);
  const ref=plate(1680,700);
  for(const d of [-1,0,1]){
    ref.save();ref.beginPath();ref.rect((d+1)*560,0,560,700);ref.clip();
    draw(ref,d?.005:0,d||-1,.995,(d+1)*560+273,0);
    ref.restore();
  }
  files.match=png(ref);
  if(quick)return {files};
  const check=(ok,msg)=>{if(!ok)throw Error(msg);};
  const stats={angles:0,walkFrames:0,blinkPoses:0,shoulderPoses:0,minCrown:Infinity,
    maxCrown:0,largestChinShift:0,largestEyeShift:0,largestCrownShift:0,largestMaterialChange:0,
    minVisibleIris:Infinity,largestBoundaryChange:0,largestBoundaryShift:0};
  function measure(g,d){
    const w=g.canvas.width,h=g.canvas.height,rgba=g.getImageData(0,0,w,h).data;
    let left=w,right=-1,top=h,chinY=0,chinX=0,count=0,eyeX=0,eyeMax=0,iris=0;
    const row=y=>y*w*4;
    for(let x=0;x<w;x++)if(rgba[row(135)+4*x+3]>=200){
      left=Math.min(left,x);right=Math.max(right,x);
    }
    for(let y=0;y<h&&top===h;y++)for(let x=0;x<w;x++)if(rgba[row(y)+x*4+3]>240){top=y;break;}
    const flipped=d>0;
    for(let y=h-1;y>280&&count===0;y--){
      for(let x=0;x<w;x++){
        const i=row(y)+x*4;
        if(rgba[i]>=218&&rgba[i+1]>=177&&rgba[i+2]<230&&rgba[i+3]===255){
          chinY=y;chinX+=x;count++;
        }
      }
    }
    for(let y=173;y<222;y++)for(let x=0;x<w;x++){
      const i=row(y)+x*4;
      if(rgba[i+2]-rgba[i]>16&&rgba[i+2]>54&&rgba[i+3]>200){
        const depth=flipped?w-x-1:x;
        eyeMax=Math.max(eyeMax,depth);
      }
    }
    for(let y=173;y<222;y++)for(let x=0;x<w;x++){
      const i=row(y)+x*4;
      if(rgba[i+2]-rgba[i]>16&&rgba[i+2]>54&&rgba[i+3]>200){
        const depth=flipped?w-x-1:x;
        if(depth>=eyeMax-32){eyeX+=depth;iris++;}
      }
    }
    return {left,right,top,chinY,chinX:chinX/Math.max(1,count),count,
      iris,eyeX:eyeX/Math.max(1,iris),rgba};
  }
  const g=canvas(400,339);
  function fixed(deg,d,p={}){
    const f=deg/90,w={direction:d,faceTurn:f,turn:f,shoulderTurn:f};
    g.clearRect(0,0,400,339);g.save();g.translate(200,0);g.scale(-d*.5,.5);g.translate(-509,0);
    turn.back(g,w,p);turn.front(g,w,p);g.restore();
    return measure(g,d);
  }
  function change(a,b){
    let delta=0,n=0;
    for(let i=0;i<a.length;i+=4){
      if(a[i+3]===0&&b[i+3]===0)continue;
      delta+=Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2]);n++;
    }
    return delta/(3*n);
  }
  for(const d of [-1,1]){
    let old;
    for(let angle=0;angle<=90;angle++){
      const m=fixed(angle,d),width=m.right-m.left+1;
      stats.angles++;
      stats.minCrown=Math.min(stats.minCrown,width);
      stats.maxCrown=Math.max(stats.maxCrown,width);
      stats.minVisibleIris=Math.min(stats.minVisibleIris,m.iris);
      check(width>235&&width<310&&m.top>=7&&m.top<=9,'skull contour '+d+'/'+angle);
      check(m.count&&m.chinY>302&&m.chinY<320,'lost jaw '+d+'/'+angle);
      check(m.iris>8,'lost eye '+d+'/'+angle);
      for(const y of [74,128,161,199,229,252]) {
        const start=y*400*4+3;
        for(let x=111;x<=280;x++)check(m.rgba[start+x*4]>=249,'gap '+[d,angle,x,y]);
      }
      if(old){
        stats.largestChinShift=Math.max(stats.largestChinShift,Math.hypot(m.chinX-old.chinX,m.chinY-old.chinY));
        stats.largestEyeShift=Math.max(stats.largestEyeShift,Math.abs(m.eyeX-old.eyeX));
        stats.largestCrownShift=Math.max(stats.largestCrownShift,Math.abs(m.left-old.left),Math.abs(m.right-old.right));
        stats.largestMaterialChange=Math.max(stats.largestMaterialChange,change(m.rgba,old.rgba));
      }
      old=m;
    }
    for(const a of [0,18,45,58,76,90]){
      const shut=fixed(a,d,{blink:1}),open=fixed(a,d,{blink:0});
      check(shut.iris===0&&open.iris>8,'blink exposed pupil '+[d,a]);
      stats.blinkPoses+=2;
      for(const v of [-1,1]) {
        const tilt=fixed(a,d,{roll:.04*v,dy:v*5,dx:v*6,hair:v*9,gazeX:v,open:.45});
        check(tilt.count>0&&tilt.iris>0,'lean or speech lost face '+[d,a,v]);
        stats.shoulderPoses++;
      }
    }
    for(const outfit of ['lab','classic'])for(const returning of [false,true]){
      let old;
      const steps=Math.ceil(60*(returning?strollSettle:strollLead));
      for(let frame=0;frame<=steps;frame++){
        g.clearRect(0,0,400,339);
        draw(g,frame/steps,d,.5,200,0,outfit,returning);
        const m=measure(g,d);
        check(m.left>0&&m.right<399&&m.top>0&&m.iris>8,'walk contour '+[d,outfit,returning,frame,m.left,m.right,m.top,m.iris]);
        if(frame===1){
          stats.largestBoundaryChange=Math.max(stats.largestBoundaryChange,change(m.rgba,old.rgba));
          stats.largestBoundaryShift=Math.max(stats.largestBoundaryShift,
            Math.abs(m.eyeX-old.eyeX),Math.abs(m.left-old.left),Math.abs(m.right-old.right));
        }
        old=m;stats.walkFrames++;
      }
    }
  }
  for(const [k,v] of Object.entries(stats))stats[k]=Number(v.toFixed(3));
  check(stats.largestChinShift<4.5&&stats.largestEyeShift<4,'jump between adjacent yaw stations');
  check(stats.largestCrownShift<=2&&stats.largestMaterialChange<11,'abrupt change of skull or materials');
  check(stats.largestBoundaryChange<18&&stats.largestBoundaryShift<=6,'discontinuous idle/turn handoff');
  return {files,report:stats};
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',viewport:{width:1600,height:1200}});
  const failures=[];
  page.on('pageerror',e=>failures.push(String(e)));
  page.on('request',r=>{if(/^https?:/.test(r.url()))failures.push(r.url())});
  await page.addScriptTag({content:program});
  const quick=process.argv.includes('--sheet');
  const {files,report}=await page.evaluate(render,{urls,quick});
  assert.deepEqual(failures,[]);
  if(!process.argv.includes('--check'))for(const [id,data] of Object.entries(files))
    fs.writeFileSync(output(id+'.png'),Buffer.from(data,'base64'));
  if(report){
    if(!process.argv.includes('--check'))fs.writeFileSync(output('checks.json'),JSON.stringify(report,null,2)+'\n');
    console.log(JSON.stringify(report));
  }
}).catch(err=>{console.error(err);process.exitCode=1;});
