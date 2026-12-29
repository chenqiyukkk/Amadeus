'use strict';
// Verify the entire lower body before the animated arm layers obscure it.
const {readFileSync,writeFileSync}=require('node:fs');
const {join}=require('node:path');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..');
const images={};
for(const [name,file] of Object.entries({front:'portrait/front.png',folded:'portrait/folded-arms.png',
  mouth:'art/mouth.png',uniform:'references/tv/tv-02-lab-front.png',jacket:'art/jacket.png'}))
  images[name]='data:image/png;base64,'+readFileSync(join(root,'../../art-review/Kurisu-2D',file)).toString('base64');
const cels=require('../hand-pack.cjs')(images);
const script=['face','wardrobe','pose-hips','hands','character','motion'].map(s=>readFileSync(join(root,s+'.js'),'utf8')).join(';\n');
async function sample(images){
  const art={};
  await Promise.all(Object.entries(images).map(async([k,src])=>{
    const image=new Image();image.src=src;await image.decode();art[k]=image;
  }));
  const get=(w,h)=>{const c=document.createElement('canvas');c.width=w;c.height=h;return c.getContext('2d',{willReadFrequently:true})};
  const full=get(1760,1152),crop=get(1700,1560),macro=get(1680,920);
  const stage=get(704,1536),scale=.34,top=(1536-4318*scale)/2;
  const waist=Math.floor(top+1280*scale);
  let baseline,frame,fit;
  const summary={frames:0,comparedPixels:0,changedPixels:0,startY:1280,outfits:['lab','classic']};
  // Observe between the torso and sleeve draws. The artwork, movement,
  // lighting and sleeve operations all run as in the production renderer.
  const make=window.makeHands;
  window.makeHands=(...args)=>{
    const drawArms=make(...args);
    const observe=(g,p)=>{
      if(g===stage&&frame>=-1){
        const row=new Uint32Array(g.getImageData(0,waist,704,1536-waist).data.buffer);
        if(frame<0)baseline=row;
        else {
          summary.frames++;summary.comparedPixels+=row.length;
          for(let i=0;i<row.length;i++)if(row[i]!==baseline[i])summary.changedPixels++;
          if(summary.changedPixels)throw Error(fit+' lower layer moved at frame '+frame+' by '+summary.changedPixels+' pixels');
        }
      }
      drawArms(g,p);
    };
    observe.travel=drawArms.travel;return observe;
  };
  const draw=makeCharacter(art);
  const data={state:'idle',action:'none',motion:'home',pickup:'clear'};
  let t=1;performance.now=()=>t*1000;Date.now=()=>1787047595012;
  const motion=makeMotion(data,new URLSearchParams('view=full'),{matches:false},()=>{});
  const cue=action=>dispatchEvent(new CustomEvent('amadeus:state',{detail:{action,state:'idle',text:''}}));
  function paint(g,p,x,y,w,h,s,atX,atY,title){
    g.save();g.translate(x,y);g.beginPath();g.rect(1,1,w-2,h-2);g.clip();
    const ramp=g.createLinearGradient(0,0,w,h);
    ramp.addColorStop(0,'#b4cce6');ramp.addColorStop(1,'#e7dfed');
    g.fillStyle=ramp;g.fillRect(0,0,w,h);
    if(title){
      g.fillStyle='#1d344e';g.font='600 21px "Microsoft YaHei UI"';g.fillText(title,20,35);
    }
    g.translate(atX,atY);g.scale(s,s);draw(g,p,'full');g.restore();
  }
  for(const [idx,name] of summary.outfits.entries()){
    fit=name;baseline=null;cue('none');
    for(frame=-28;frame<108;frame++){
      if(frame===0)cue('hands_on_hips');
      const p=motion.frame(t+=1/30,1/30);
      p.outfit=fit;p.ack=0;
      const previous=summary.frames;
      stage.clearRect(0,0,704,1536);stage.save();
      stage.translate(352-509*scale,top);stage.scale(scale,scale);draw(stage,p,'full');stage.restore();
      if(frame===-1&&(!baseline||!baseline.some(value=>value!==0)))throw Error(fit+' missing idle torso');
      if(frame>=0&&summary.frames!==previous+1)throw Error(fit+' missing or duplicate sample at '+frame);
      if(frame===48){
        const held=wrist=>wrist?.kind==='hands_on_hips'&&wrist.flex>.985&&wrist.frame===2;
        const hands=stage.canvas.__wrists;
        if(!held(hands?.left)||!held(hands?.right))throw Error(fit+' never reached the two-hand hold');
      }
      if(frame===-1||frame===48){
        const active=frame>0,col=2*idx+Number(active),title=(idx?'常服':'白大褂')+' · '+(active?'叉腰':'待机');
        paint(full,p,col*440,0,440,1152,.25,220-509*.25,47,title);
        paint(crop,p,Number(active)*850,idx*780,850,780,.412,425-509*.412,49,title);
        if(active){
          paint(macro,p,0,idx*460,480,460,2.1,-165,-1570,'');
          paint(macro,p,480,idx*460,600,460,1.4,-138,-1878,'');
          paint(macro,p,1080,idx*460,600,460,1.4,-710,-1878,'');
        }
      }
    }
  }
  if(summary.frames!==216)throw Error('Expected 108 frames in each outfit');
  return {summary,shots:[full,crop,macro].map(g=>g.canvas.toDataURL().split(',')[1])};
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block'});
  await page.addScriptTag({content:'const handCels='+JSON.stringify(cels)+';\n'+script});
  const out=await page.evaluate(sample,images);
  for(const [i,label] of ['full','close','macro'].entries())writeFileSync(join(root,'preview','Hip-study-'+label+'.png'),Buffer.from(out.shots[i],'base64'));
  writeFileSync(join(root,'preview','Hip-study-check.json'),JSON.stringify(out.summary,null,2)+'\n');
  console.log(JSON.stringify(out.summary));
}).catch(e=>{console.error(e);process.exitCode=1});
