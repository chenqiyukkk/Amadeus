'use strict';
// Run the compiled offline entry, including its motion clock and walk
// controller, on the host's 30 Hz cadence. The synthetic clock keeps both
// outfits on exactly the same step even if an image encoder is busy.
const assert=require('node:assert/strict');
const {createHash}=require('node:crypto');
const {readFileSync,writeFileSync}=require('node:fs');
const {join,resolve}=require('node:path');
const {pathToFileURL}=require('node:url');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),preview=join(root,'preview');
const viewport={width:1536,height:1200},fps=30;
const sample=process.argv.find(x=>x.startsWith('--bundle='));
const script=sample?resolve(sample.slice('--bundle='.length)):join(root,'bundle.js');
// Reuse the verified image and hand dictionaries from the installed page.
// A source-only trial lives entirely in memory. No delivery bundle is built.
const source=process.argv.includes('--source');
function payload(){
  const raw=readFileSync(script,'utf8');
  if(!source)return raw;
  const header=raw.match(/^[\s\S]*?const handCels=\{[^\n]+\};\n/)[0];
  const ids=['face','wardrobe','pose-hips','hands','character','motion','attention','gait',
    'turn-head','turn-body','stroll','walk-controller','stage'];
  return header+ids.map(key=>readFileSync(join(root,key+'.js'),'utf8')).join(';\n')+';\n})()';
}
const hash=()=>createHash('sha256').update(payload()).digest('hex');

function clock(){
  let now=1000,token=0;
  const pending=new Map();
  performance.now=()=>now;
  window.requestAnimationFrame=cb=>{pending.set(++token,cb);return token};
  window.cancelAnimationFrame=id=>pending.delete(id);
  window.tick=frame=>{
    now=1000+1000*frame/30;
    const queue=[...pending.values()];pending.clear();
    for(const cb of queue)cb(now);
  };
}
async function scene(browser,outfit,errors){
  const page=await browser.newPage({viewport,offline:true,serviceWorkers:'block',reducedMotion:'no-preference'});
  page.on('pageerror',e=>errors.push(e.message));
  page.on('request',r=>{if(!r.url().startsWith('file:'))errors.push(r.url().slice(0,70))});
  await page.addInitScript(clock);
  let served=false;
  if(sample||source)await page.route('**/bundle.js',route=>{
    served=true;return route.fulfill({body:payload(),contentType:'application/javascript'});
  });
  const url=pathToFileURL(join(root,'index.html'));
  url.search=new URLSearchParams({demo:'walk',view:'full',outfit});
  await page.goto(url.href);
  if(sample||source)assert(served,'Offline sample was not loaded');
  await page.waitForFunction(()=>document.body.dataset.ready!==undefined,null,{polling:40});
  await page.evaluate(()=>{
    if(document.body.dataset.ready!=='true')throw Error('Stage failed to load');
    dispatchEvent(new CustomEvent('amadeus:fps',{detail:{fps:30,paused:false}}));
  });
  return page;
}

// Measure the rendered silhouette, including the visible shoulder, jaw and
// lower hem. Keep the original canvas untouched by reading from a copy.
function measure(){
  const actor=document.querySelector('#actor'),d=document.body.dataset;
  const layer=document.createElement('canvas');
  layer.width=actor.width;layer.height=actor.height;
  const ctx=layer.getContext('2d',{willReadFrequently:true});
  const w=layer.width,h=layer.height;
  function read(){
    ctx.clearRect(0,0,w,h);ctx.drawImage(actor,0,0);
    const v=ctx.getImageData(0,0,w,h).data;
    const result={};
    let coat=0;
    for(let y=0;y<h;y++){
      let filled=0,jaw=0,pale=0,gold=0;
      for(let i=y*w*4;i<(y+1)*w*4;i+=4){
        const r=v[i],g=v[i+1],b=v[i+2];
        if(v[i+3]<160)continue;
        filled++;
        if(r>209&&r>g+6&&r>b+12&&g>151&&b>139)jaw++;
        if(r>141&&Math.max(r,g,b)-Math.min(r,g,b)<24)pale++;
        if(r>105&&r-g>15&&r-g<47&&g-b>19&&b>61)gold++;
      }
      if(filled>2){result.crown??=y;result.sole=y}
      if(y>137&&y<216&&jaw>5)result.chin=y;
      // A narrow collar changes apparent width on rotation. The top of
      // the tan sleeve is a better shoulder reference than the white shirt.
      if(d.outfit==='classic'&&y>250&&y<325&&gold>6)result.sleeve??=y;
      if(d.outfit==='classic'&&y>440&&y<517&&pale>14)result.belt=y;
      if(y>610&&y<960&&pale>9)result.hem=y;
      if(y>740&&y<825)coat+=pale;
    }
    if((d.outfit==='lab')!==(coat>1000))throw Error('Wrong garment in '+d.stroll+' '+d.facing);
    return result;
  }
  const events=[],metrics=[],times=[];
  let previous='';
  for(let i=0;i<234;i++){
    if(i)window.tick(i);
    if(+d.frames!==i+1||d.ready!=='true'||d.art!=='full')throw Error('Lost frame '+i);
    const stage=d.stroll+'/'+(d.facing||'front');
    if(stage!==previous){events.push(stage);previous=stage}
    if([[19,36],[83,102],[141,158],[205,224]].some(([a,b])=>i>=a&&i<=b))
      metrics.push({i,stage,...read()});
    times.push(+d.centerX);
  }
  // On the second walk, switch in both directions in all views. Correct
  // style must be visible on the very next rendered frame.
  const switches=[];
  for(let i=234;i<480;i++){
    if(i>259&&i%2===0){
      const next=d.outfit==='lab'?'classic':'lab';
      dispatchEvent(new CustomEvent('amadeus:outfit',{detail:next}));
    }
    window.tick(i);
    if(+d.frames!==i+1||d.ready!=='true')throw Error('Lost switch frame '+i);
    if(i>259&&i%2===0){read();switches.push(d.outfit+'/'+d.facing)}
  }
  return {events,metrics,min:Math.min(...times),home:times.at(-1),switches:switches.length,views:[...new Set(switches)].sort()};
}
function checkPose(name,rows){
  const limits={crown:3,sole:2,hem:7,chin:14};
  if(name==='classic')Object.assign(limits,{hem:12,chin:11,sleeve:5,belt:5});
  const report={};
  for(const [key,limit] of Object.entries(limits)){
    const values=rows.map(r=>r[key]);
    assert(values.every(Number.isFinite),name+' missing '+key);
    const range=Math.max(...values)-Math.min(...values);
    const jump=Math.max(...rows.map((r,i)=>i&&r.i===rows[i-1].i+1?Math.abs(r[key]-rows[i-1][key]):0));
    report[key]={range,jump};
    assert(range<=limit,name+' '+key+' span '+range+' '+JSON.stringify(report));
    if(key==='chin')assert(jump<=6,name+' jaw jump '+jump);
  }
  return report;
}
async function inspect(browser){
  const errors=[],out={bundle:hash(),viewport,fps};
  for(const name of ['lab','classic']){
    const page=await scene(browser,name,errors);
    const report=out[name]=await page.evaluate(measure);
    await page.close();
    report.delta=checkPose(name,report.metrics);
    console.log(name,report.delta,report.switches+' changes');
    assert.equal(report.home,viewport.width/2);
    assert(Math.abs(report.min-report.home+1680*viewport.height/4680)<.001);
    assert.equal(report.views.length,6);
    assert.deepEqual(report.events,['home/front','out/front','out/quarter','out/profile','out/quarter','out/front',
      'rest/front','return/front','return/quarter','return/profile','return/quarter','return/front','home/front']);
  }
  assert.deepEqual(errors,[]);
  assert.equal(hash(),out.bundle,'The bundle changed during capture');
  if(!process.argv.includes('--check'))writeFileSync(join(preview,'Stroll-stage.json'),JSON.stringify(out,null,2)+'\n');
}
if(require.main===module)run(inspect).catch(e=>{console.error(e);process.exitCode=1});
module.exports={scene,hash,preview,viewport,fps};
