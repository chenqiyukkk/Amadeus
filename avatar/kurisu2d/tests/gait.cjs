'use strict';
// Kinematic regression, shared 30-frame side cycle and optional PNG export.
// The generated cycle shares the pose solver with the interactive stage.
const {readFileSync,writeFileSync,mkdirSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const {runInNewContext}=require('node:vm');
const assert=require('node:assert/strict');
const root=join(__dirname,'..'), exportDir=join(root,'preview','walk-left');
const source=name=>readFileSync(join(root,name+'.js'),'utf8');
const code=source('motion')+'\n'+source('gait');
const {walkPose,tripDuration,profileScale,turnSeconds,stepSeconds}=runInNewContext(code+
  ';({walkPose,tripDuration,profileScale,turnSeconds,stepSeconds})');
function test(){
  let maxSlip=0,frames=0,contacts=0;
  for(const [from,to] of [[0,-1730],[-1730,0],[0,2010],[2010,0],[0,-300],[-303,1130],[0,-4091],[-2345,-2345]]) {
    const duration=tripDuration(to-from),d=Math.sign(to-from);
    const prev={};let x=from;
    for(let i=0;i<=Math.ceil(duration*120);i++){
      const p=walkPose(from,to,Math.min(i/120,duration));frames++;
      assert.ok((p.x-x)*d>=-1e-7,'backwards root motion');
      assert.ok(Math.abs(p.x-x)<18,'velocity spike');
      assert.ok(Math.abs(p.nearUp)<.001||Math.abs(p.farUp)<.001,'no planted shoe');
      assert.ok(Math.abs(p.nearX)<320&&Math.abs(p.farX)<320);
      if(p.facing!=='profile')assert.ok(p.x===from||Math.abs(p.x-to)<.000001);
      for(const leg of ['near','far']){
        const planted=p[leg+'Up']<1e-7;
        const world=p.x-d*p[leg+'X']*profileScale;
        if(planted&&prev[leg]!==undefined){contacts++;maxSlip=Math.max(maxSlip,Math.abs(prev[leg]-world))}
        prev[leg]=planted?world:undefined;
      }
      x=p.x;
    }
    assert.equal(x,to);
  }
  assert.ok(maxSlip<1e-6,'stance drift');
  console.log({frames,contacts,maxSlip});
  return {frames,contacts,maxSlip};
}
const regression=test();
if(process.argv.includes('--export')){
  process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
  const run=require('../../tests/chromium.cjs');
  const input=readFileSync(join(root,'../../art-review/Kurisu-2D/references/tv/tv-03-lab-side.png'));
  const sha=p=>createHash('sha256').update(p).digest('hex');
  assert.equal(sha(input),'509894cc0b07f6a95e763cdb98726a9d12c8d22d66860bdba40c5034fbb93b02');
  mkdirSync(exportDir,{recursive:true});
  run(async browser=>{
    const page=await browser.newPage({viewport:{width:640,height:480},offline:true});
    await page.addScriptTag({content:source('side-art')});
    await page.evaluate(async src=>{
      const profile=new Image();profile.src=src;await profile.decode();
      window.layer=makeSideArt(profile);
      window.c=document.createElement('canvas');c.width=997;c.height=1937;
      window.grid=document.createElement('canvas');grid.width=1620;grid.height=1320;
      const g=grid.getContext('2d');g.fillStyle='#3c5569';g.fillRect(0,0,grid.width,grid.height);
    },'data:image/png;base64,'+input.toString('base64'));
    const frames=[];
    for(let index=0;index<30;index++){
      const p=walkPose(0,-360*5*profileScale,turnSeconds+2*stepSeconds+index/30);
      const result=await page.evaluate(({p,index})=>{
        const g=c.getContext('2d');g.clearRect(0,0,c.width,c.height);layer(g,p);
        const gridCtx=grid.getContext('2d');
        const x=index%6*270,y=Math.floor(index/6)*264;
        gridCtx.imageSmoothingQuality='high';
        gridCtx.drawImage(c,x+67,y,136,264);
        gridCtx.font='13px monospace';gridCtx.fillStyle='#c2d7e7';gridCtx.fillText(String(index+1).padStart(2,'0'),x+17,y+25);
        return c.toDataURL().split(',')[1];
      },{p,index});
      const bytes=Buffer.from(result,'base64');
      const file=String(index).padStart(2,'0')+'.png';
      writeFileSync(join(exportDir,file),bytes);
      frames.push({file,sha256:sha(bytes),phase:p.phase,offsetX:-24*index,
        support:p.planted,near:[519+p.nearX,1871-p.nearUp],far:[519+p.farX,1871-p.farUp]});
    }
    assert.equal(new Set(frames.map(f=>f.sha256)).size,frames.length);
    const sheet=await page.evaluate(()=>grid.toDataURL('image/png').split(',')[1]);
    writeFileSync(join(exportDir,'contact.png'),Buffer.from(sheet,'base64'));
    writeFileSync(join(exportDir,'manifest.json'),JSON.stringify({version:1,canvas:[997,1937],
      direction:'left',mirrorAxis:519,fps:30,loop:true,baseline:1871,root:[519,1871],
      stride:720,advancePerFrame:-24,sourceSha256:sha(input),regression,frames},null,2)+'\n');
    console.log('PASS 30 unique transparent profile frames and sheet');
  }).catch(e=>{console.error(e);process.exitCode=1});
}
