'use strict';
// Offline renderer. Exercise the same source and art at a known host scale.
const assert=require('node:assert/strict');
const {readFileSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),output=name=>join(root,'preview','Stroll-'+name);
const source=id=>readFileSync(join(root,id+'.js'),'utf8');
const urls={};
for(const [name,file] of Object.entries({
  front:'Kurisu-2D/portrait/front.png',
  folded:'Kurisu-2D/portrait/folded-arms.png',
  mouth:'Kurisu-2D/art/mouth.png',
  uniform:'Kurisu-2D/references/tv/tv-02-lab-front.png',
  jacket:'Kurisu-2D/art/jacket.png'
}))urls[name]='data:image/png;base64,'+readFileSync(join(root,'../../art-review',file)).toString('base64');
const clips=require('../hand-pack.cjs')(urls);
async function inspect(urls) {
  const art={};
  await Promise.all(Object.entries(urls).map(async ([key,src])=>{
    const img=new Image();img.src=src;await img.decode();art[key]=img;
  }));
  const draw=makeStroll(art),frontRig=makeCharacter(art);
  const motion=makeMotion({},new URLSearchParams('view=full'),{matches:false},()=>{});
  const idle=motion.frame(0,.01);
  const canvas=document.createElement('canvas'),sheet=document.createElement('canvas');
  const height=1300,s=height/4301,w=Math.ceil(1920*s),floor=height+10;
  canvas.width=w;canvas.height=floor+8;
  const g=canvas.getContext('2d',{willReadFrequently:true});
  const cellW=260,cellH=602;
  sheet.width=cellW*6;sheet.height=cellH*2;
  const ctx=sheet.getContext('2d');
  const grad=ctx.createLinearGradient(0,0,0,cellH*2);
  grad.addColorStop(0,'#c9d3ef');grad.addColorStop(.5,'#add8e3');grad.addColorStop(1,'#d5c8eb');
  ctx.fillStyle=grad;ctx.fillRect(0,0,sheet.width,sheet.height);
  let front=0,turns=0;
  function body(g,p,art){
    if(art!=='full')throw Error('invalid front view');
    frontRig(g,p,art);front++;
  }
  body.travel=(...params)=>{turns++;frontRig.travel(...params)};
  function render(outfit,dist,t) {
    const wPose=strollPose(0,dist,t);
    g.clearRect(0,0,canvas.width,canvas.height);
    g.save();g.translate(w/2,10-15*s);g.scale(s,s);g.translate(-509,0);
    draw(g,{...idle,outfit},wPose,body);
    g.restore();return wPose;
  }
  for(const [j,outfit] of ['lab','classic'].entries()) {
    for(const [i,t] of [0,strollLead*.5,...[1.17,1.5,2,2.68].map(f=>strollLead+.51*f)].entries()) {
      render(outfit,-4400,t);
      ctx.imageSmoothingQuality='high';
      ctx.drawImage(canvas,i*cellW,j*cellH,cellW,cellH);
    }
  }
  const stats={frames:0,minFloor:999,maxFloor:-999,minMargin:w,whiteBoot:0,errors:[]};
  const detail=document.createElement('canvas');detail.width=400*4;detail.height=640*2;
  const closeup=detail.getContext('2d');closeup.fillStyle='#9fbaca';closeup.fillRect(0,0,detail.width,detail.height);
  for(const [j,outfit] of ['lab','classic'].entries()){
    for(const [i,t] of [0,.055,strollLead*.5,strollLead].entries()){
      render(outfit,-4400,t);closeup.drawImage(canvas,w/2-200,3,400,640,i*400,j*640,400,640);
    }
  }
  for(const outfit of ['lab','classic'])for(const distance of [-248,895,1630,-2650,4400]){
    const duration=strollDuration(distance);
    for(let i=0;i<=Math.ceil(duration*30);i++){
      const p=render(outfit,distance,i/30);
      stats.frames++;
      const edges=[0,w-20].map(x=>g.getImageData(x,0,20,canvas.height).data);
      let margin=20;
      for(const [j,edge] of edges.entries())
        for(let n=3;n<edge.length;n+=4)if(edge[n]>100){
          const x=(n>>2)%20;margin=Math.min(margin,j?19-x:x);
        }
      const line=g.getImageData(0,floor-7,w,14).data;
      let low=-8;
      for(let n=3;n<line.length;n+=4)if(line[n]>90)low=Math.floor(n/(w*4))-7;
      stats.minFloor=Math.min(stats.minFloor,low);stats.maxFloor=Math.max(stats.maxFloor,low);
      stats.minMargin=Math.min(stats.minMargin,margin);
      if(margin<2 || low < -2 || low>1)stats.errors.push({outfit,distance,i,margin,low});
      if(outfit==='classic'){
        const lower=g.getImageData(w/2-15,floor-height*.33,30,15).data;
        for(let k=0;k<lower.length;k+=4)if(lower[k]>190&&lower[k+3]>150)stats.whiteBoot++;
      }
    }
  }
  stats.front=front;stats.turnArms=turns;
  const png=c=>c.toDataURL('image/png').split(',')[1];
  return {stats,sheet:png(sheet),detail:png(detail)};
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block'});
  const errors=[];
  page.on('request',r=>errors.push(r.url().slice(0,60)));
  page.on('pageerror',e=>errors.push(e.message));
  await page.addScriptTag({content:'const handCels='+JSON.stringify(clips)+';\n'+
    ['face','wardrobe','pose-hips','hands','character','motion','gait','turn-head','turn-body','stroll'].map(source).join(';\n')});
  const result=await page.evaluate(inspect,urls);
  const {stats}=result;
  if(!process.argv.includes('--check')){
    writeFileSync(output('poses.png'),Buffer.from(result.sheet,'base64'));
    writeFileSync(output('detail.png'),Buffer.from(result.detail,'base64'));
    writeFileSync(output('render.json'),JSON.stringify(stats,null,2)+'\n');
  }
  console.log({...stats,errors:stats.errors.slice(0,6)});
  assert.deepEqual(errors,[]);
  assert.equal(stats.errors.length,0,'stance or bounds');
  assert.equal(stats.whiteBoot,0,'lab coat visible in jacket walk');
  assert(stats.front>=20 && stats.turnArms>stats.frames && stats.frames>400);
}).catch(e=>{console.error(e);process.exitCode=1});
