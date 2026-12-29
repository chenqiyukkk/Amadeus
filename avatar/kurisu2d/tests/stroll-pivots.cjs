'use strict';
// Inspect the source rig in isolation, never the user's desktop page.
const assert=require('node:assert/strict');
const {readFileSync,writeFileSync,existsSync}=require('node:fs');
const {join}=require('node:path');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'),preview=join(root,'preview');
const before=process.argv.includes('--before');
const pack=readFileSync(join(root,'bundle.js'),'utf8');
const split=pack.match(/const sourceImages=(\{[^\n]+\});\nconst handCels=(\{[^\n]+\});/);
const source=name=>readFileSync(join(root,name+'.js'),'utf8');
async function examine(browser){
  const page=await browser.newPage({offline:true,serviceWorkers:'block'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  if(before)await page.addScriptTag({content:pack.slice(0,pack.indexOf('function runStage()'))+
    'window.rig={sourceImages,makeStroll,makeCharacter,makeMotion,strollPose,strollLead};})();'});
  else await page.addScriptTag({content:split[0]+'\n'+
    ['face','wardrobe','pose-hips','hands','character','motion','gait','turn-head','turn-body','stroll']
      .filter(id=>existsSync(join(root,id+'.js'))).map(source).join(';\n')+
    ';window.rig={sourceImages,makeStroll,makeCharacter,makeMotion,strollPose,strollLead};'});
  const output=await page.evaluate(async ()=>{
    const {sourceImages,makeStroll,makeCharacter,makeMotion,strollPose,strollLead}=window.rig;
    const art={};
    await Promise.all(Object.entries(sourceImages).map(async ([key,src])=>{
      const img=new Image();img.src=src;await img.decode();art[key]=img;
    }));
    const walk=makeStroll(art),draw=makeCharacter(art);
    const idle=makeMotion({},new URLSearchParams('view=full'),{matches:false},()=>{}).frame(0,.01);
    const c=(w,h)=>{
      const canvas=document.createElement('canvas');canvas.width=w;canvas.height=h;
      const ctx=canvas.getContext('2d',{willReadFrequently:true});
      ctx.fillStyle='#c1d5e6';ctx.fillRect(0,0,w,h);return ctx;
    };
    const scale=.26,w=480,h=1140,g=c(w,h);
    const frames=Math.ceil(strollLead*30)+1;
    const sheet=c(195*Math.ceil(frames/2),464*4),detail=c(360*5,1140*2);
    const stats={};
    for(const [j,outfit] of ['lab','classic'].entries()){
      const report=stats[outfit]=[];
      let previous;
      for(let i=0;i<frames;i++){
        const sample=strollPose(0,-1680,i/30);
        g.clearRect(0,0,w,h);
        g.save();g.translate(w/2,8);g.scale(scale,scale);g.translate(-509,0);
        walk(g,{...idle,outfit},sample,draw);g.restore();
        const pixels=g.getImageData(0,0,w,h).data;
        const row=y=>{
          const runs=[];
          for(let x=0;x<w;x++){
            if(pixels[4*(Math.round(y*scale+8)*w+x)+3]<140)continue;
            const last=runs.at(-1);
            if(last&&x===last[1]+1)last[1]=x;
            else runs.push([x,x]);
          }
          return runs.filter(([a,b])=>b-a>1).map(pair=>pair.map(x=>Math.round(509+(x-w/2)/scale)));
        };
        let solid=0,area=0,changed=0;
        for(let n=3;n<pixels.length;n+=4){
          const on=pixels[n]>110,was=previous&&previous[n]>110;
          if(on)solid++;
          if(on!==!!was)area++;
          if(on&&was&&Math.abs(pixels[n-3]-previous[n-3])>55)changed++;
        }
        previous=pixels;
        const points=[680,835,1100,1210,1480,1710,1920,2050,2290,2710,3160,3520,3820,4090,4240];
        report.push({i,view:sample.facing,turn:+sample.turn.toFixed(3),solid,area,changed,rows:points.map(y=>[y,row(y)])});
        const col=Math.ceil(frames/2);
        sheet.imageSmoothingQuality='high';
        sheet.drawImage(g.canvas,(i%col)*195,(2*j+Math.floor(i/col))*464,195,464);
        for(const [k,t] of [0,1,Math.floor(frames*.25),Math.floor(frames*.55),frames-1].entries()){
          if(i===t)detail.drawImage(g.canvas,60,0,360,h,k*360,j*h,360,h);
        }
      }
    }
    const png=ctx=>ctx.canvas.toDataURL().split(',')[1];
    return {stats,steps:png(sheet),detail:png(detail)};
  });
  const prefix=before?'Stroll-before-':'Stroll-turn-';
  if(!process.argv.includes('--check')){
    for(const name of ['steps','detail'])
      writeFileSync(join(preview,prefix+name+'.png'),Buffer.from(output[name],'base64'));
    writeFileSync(join(preview,prefix+'study.json'),JSON.stringify(output.stats)+'\n');
  }
  for(const [name,frames] of Object.entries(output.stats)){
    const diffs=frames.slice(1).map((f,i)=>2*f.area/(f.solid+frames[i].solid+f.area));
    console.log(name,{start:diffs[0],max:Math.max(...diffs)});
    if(!before){
      assert(diffs[0]<.033,name+' idle-to-pivot silhouette mismatch');
      assert(Math.max(...diffs)<.113,name+' discontinuous silhouette');
      assert(diffs.every(x=>x>.0002),name+' frozen angle');
    }
  }
  assert.deepEqual(errors,[]);
}
run(examine).catch(e=>{console.error(e);process.exitCode=1});
