'use strict';
// Isolated in-memory front renderer, sharing the reviewed hand atlas, face
// and live gesture code with the desktop bundle. No host or local web server.
const fs=require('node:fs');
const {join}=require('node:path');
const assert=require('node:assert/strict');
const run=require('../../tests/chromium.cjs');
const root=join(__dirname,'..'), pack=join(root,'../../art-review/Kurisu-2D');
const output=name=>join(root,'preview','Wardrobe-'+name);
const images={};
for(const [key,file] of Object.entries({front:'portrait/front.png',folded:'portrait/folded-arms.png',
  mouth:'art/mouth.png',uniform:'references/tv/tv-02-lab-front.png',jacket:'art/jacket.png'}))
  images[key]='data:image/png;base64,'+fs.readFileSync(join(pack,file)).toString('base64');
const clips=require('../hand-pack.cjs')(images);
const scripts=['face','wardrobe','pose-hips','hands','character','motion'].map(file=>fs.readFileSync(join(root,file+'.js'),'utf8'));
const program=["'use strict'",'const handCels='+JSON.stringify(clips),...scripts,
  'window.testCharacter=makeCharacter;window.motionData=armTimings;'].join(';\n');

async function render({src,quick}) {
  const srcImages={};
  await Promise.all(Object.entries(src).map(async([id,url])=>{
    const img=new Image();img.src=url;await img.decode();srcImages[id]=img;
  }));
  const check=(ok,message)=>{ if(!ok)throw Error(message); };
  const canvas=(w,h)=>{
    const sheet=document.createElement('canvas');sheet.width=w;sheet.height=h;
    const g=sheet.getContext('2d',{willReadFrequently:true});
    g.imageSmoothingQuality='high';return g;
  };
  const png=g=>g.canvas.toDataURL().split(',')[1];
  check(makeWardrobe({})===null,'Legacy bundle fallback');
  const draw=testCharacter(srcImages);
  let time=0;
  const still={art:'full',outfit:'classic',smile:0,think:0,blink:0,listen:0,care:0,proud:0,shy:0,no:0,
    open:0,vowel:'a',joy:0,doubt:0,curious:0,surprise:0,wink:0,sleep:0,breath:0,bow:0,gazeX:0,gazeY:0,
    roll:0,dx:0,dy:0,hair:0,shoulder:0,sway:0,yaw:0,lockYaw:0,hand:'left',arm:'none',reach:0,drop:0,
    carry:0,lift:0,secondLift:0,armTime:0,ack:0,swing:0,accent:0,intensity:1};
  function pose(g,scale,options={},left=g.canvas.width/2-516*scale,top=0){
    const p={...still,...options,time:time+=.095};
    g.save();g.translate(left,top);g.scale(scale,scale);draw(g,p,p.art);g.restore();
    return g.canvas.__wrists;
  }
  function bounds(g,threshold=30){
    const w=g.canvas.width,h=g.canvas.height,a=g.getImageData(0,0,w,h).data;
    let x0=w,x1=0,y0=h,y1=0;
    for(let y=0,i=3;y<h;y++)for(let x=0;x<w;x++,i+=4)if(a[i]>threshold){
      x0=Math.min(x0,x);x1=Math.max(x1,x);y0=Math.min(y0,y);y1=Math.max(y1,y);
    }
    return [x0,x1,y0,y1];
  }
  const preview=canvas(512,770),scale=765/4301;
  pose(preview,scale,{},256-516*scale,-.3);
  const span=bounds(preview,2);
  const half=Math.max(256-span[0],span[1]-255)+2;
  const settings=canvas(2*half,770);
  settings.drawImage(preview.canvas,256-half,0,2*half,770,0,0,2*half,770);
  const portrait=canvas(1024,1536);
  pose(portrait,1,{art:'front'},0);
  const folded=canvas(1024,1536);
  pose(folded,1,{art:'folded'},0);
  const figure=canvas(620,2160);
  pose(figure,.498,{},620/2-516*.498,0);
  const shirt=portrait.getImageData(135,1152,1,1).data;
  check(shirt[0]<185&&shirt[3]>150,'Classic jacket band missing');
  const plate=canvas(1536,1512);
  const sky=['#dddcf2','#b9e5ed','#e4d9eb','#c0e0f5','#c9d9ef','#cae9e1'];
  const captions=['常服','白大褂','双臂抱胸','思考','招手','双手欢呼'];
  const sheet=canvas(1600,1180);
  function backdrop(g,index,x,y,w,h,label) {
    const ramp=g.createLinearGradient(x,y,x+w,y+h);
    ramp.addColorStop(0,sky[index%6]);ramp.addColorStop(1,'#91b9db');
    g.fillStyle=ramp;g.fillRect(x,y,w,h);
    g.fillStyle='#193457';g.font='600 20px "Microsoft YaHei UI",sans-serif';
    g.fillText(label,x+17,y+35);
  }
  function tile(context,i,w,h,s,options,title,cols=3) {
    const x=(i%cols)*w,y=Math.floor(i/cols)*h;
    context.save();context.beginPath();context.rect(x+1,y+1,w-2,h-2);context.clip();
    backdrop(context,i,x,y,w,h,title);
    const wrists=pose(context,s,options,x+w/2-516*s,y+9);
    context.restore();return wrists;
  }
  tile(plate,0,512,756,.17,{},captions[0]);
  tile(plate,1,512,756,.17,{outfit:'lab'},captions[1]);
  tile(plate,2,512,756,.466,{art:'folded',proud:.85,roll:-.034,smile:.48},captions[2]);
  const tiny=canvas(5,5);
  function move(o) {
    for(let i=0;i<7;i++)pose(tiny,1,o,100,100);
  }
  const p1={lift:1,arm:'ponder',armTime:1.3,think:.71,gazeY:.54,roll:-.055,hair:.033,gazeX:.38};
  const p2={lift:1,arm:'wave',armTime:1.21,smile:.6,wink:.9,hand:'right',roll:.03,swing:-.54};
  const p3={lift:1,secondLift:1,arm:'cheer',armTime:1.6,joy:.94,open:.42,smile:.91};
  for(const [i,p] of [p1,p2,p3].entries()){
    move(p);tile(plate,3+i,512,756,i===0?.411:.323,p,captions[3+i]);move({});
  }
  const hip='hands_on_hips';
  check(hip in window.motionData,'Missing hands-on-hips gesture');
  const list=[
    ['举手',{arm:'raise_hand',lift:1,armTime:.99,open:.23}],
    ['解释',{arm:'explain',lift:1,armTime:1.2,hand:'right',open:.4,smile:.42}],
    ['耸肩',{arm:'shrug',lift:1,secondLift:1,armTime:1.35,surprise:.45}],
    ['托起',{reach:1,armTime:.82,hand:'left'}],
    ['叉腰',{arm:hip,lift:1,secondLift:1,armTime:1.45,proud:.85}],
    ['转头',{yaw:.24,lockYaw:.192,smile:.34,gazeX:-.5}],
    ['摇头',{yaw:-.24,lockYaw:-.196,no:.68,gazeX:.54}],
    ['抱臂',{art:'folded',no:.32}]
  ];
  for(const [i,[name,p]] of list.entries()){
    move(p);tile(sheet,i,400,590,i<5 ? .222 : .365,p,name,4);move({});
  }
  const hipPose=canvas(1152,1170);
  move(list[4][1]);pose(hipPose,.61,list[4][1]);move({});
  // The shirt edge and the lining share a curved seam. Inspect both
  // joins while the upper arms point away from the ribs.
  for(const x of [354,726]){
    const panel=hipPose.getImageData(x,612,72,63).data;
    for(let k=3;k<panel.length;k+=4)check(panel[k]>200,'Sleeve seam exposed the background');
  }
  const tights=figure.getImageData(0,1180,620,684).data;
  for(let k=0;k<tights.length;k+=4)if(tights[k+3]>105)
    check(tights[k]<130&&tights[k+1]<120&&tights[k+2]<120,'Stocking retained a source background pixel');
  const edges=bounds(settings);
  check(Math.abs(edges[0]+edges[1]+1-settings.canvas.width)<=1,'Off-centre settings preview');
  check(edges[2]>=1&&edges[2]<=4&&edges[3]>=765&&edges[3]<769,'Settings height');
  // Sample each side while raising and lowering the arms. The lab sleeve
  // separates at y=1005 and has natural negative space below that point.
  // The classic jacket's facing extends farther down the armhole.
  const joins=[];
  if(!quick||quick==='joints')for(const factor of [1080/4680,1440/4680,2160/4680,.61,1080*.946/1514,1.25]){
    const view=canvas(Math.ceil(812*factor),Math.ceil(170*factor));
    const panX=112,panY=948;
    view.imageSmoothingQuality=factor<.65?'medium':'low';
    for(const outfit of ['lab','classic']){
      const [x0,x1,y0,y1]=outfit==='lab'?[220,253,967,997]:[163,276,1010,1090];
      let samples=0,minAlpha=255;
      for(const hand of ['left','right']){
        move({outfit});
        for(let frame=0;frame<=20;frame++){
          const lift=1-Math.abs(10-frame)/10;
          const options={outfit,arm:hip,hand,lift,secondLift:Math.max(0,(lift-.075)/.925),armTime:frame*.17};
          view.clearRect(0,0,view.canvas.width,view.canvas.height);
          pose(view,factor,options,-panX*factor,-panY*factor);
          for(const side of ['left','right']){
            const left=side==='left'?x0:1032-x1;
            const x=Math.ceil((left-panX)*factor),y=Math.ceil((y0-panY)*factor);
            const w=Math.floor((x1-x0)*factor)-1,h=Math.floor((y1-y0)*factor)-1;
            const pixels=view.getImageData(x,y,w,h).data;
            for(let i=3;i<pixels.length;i+=4){
              const alpha=pixels[i];
              if(alpha<minAlpha)minAlpha=alpha;
              if(alpha<200)throw Error('Shoulder gap '+JSON.stringify({outfit,side,hand,factor,frame,
                x:Math.round((x+(i>>>2)%w)/factor+panX),y:Math.round((y+Math.floor((i>>>2)/w))/factor+panY),alpha}));
            }
            samples++;
          }
        }
      }
      joins.push({factor,outfit,samples,minAlpha});
    }
  }
  // Watch the rendered joints between action extremes. A detached hand
  // or limb can stay invisible in a conventional end-pose contact sheet.
  const w=480,h=1090,scaleQA=.25;
  const proof=canvas(w,h),queue=new Int32Array(w*h);
  proof.imageSmoothingQuality='medium';
  let ref,frames=0,worst=0,nearest=w,soleY=[];
  function checkFrame(options){
    proof.clearRect(0,0,w,h);
    const wrists=pose(proof,scaleQA,options);
    const p=proof.getImageData(0,0,w,h).data;
    const foot=p.subarray(w*750*4);
    if(!frames){
      ref=new Uint8ClampedArray(foot);
      for(const x of [352,674]){
        const col=(w/2+(x-516)*scaleQA)|0;
        let v=h-1;
        while(v&&p[(v*w+col)*4+3]<127)v--;
        soleY.push(v);
      }
      check(Math.abs(soleY[0]-1078)<2&&Math.abs(soleY[1]-1075)<2,'Boot contact '+soleY);
    }else{
      for(let i=0;i<foot.length;i++)if(foot[i]!==ref[i])
        throw Error('Moving support foot '+JSON.stringify({i,frame:frames,actual:foot[i],expected:ref[i],options}));
    }
    for(let v=182;v<462;v++)check(p[(v*w+w/2)*4+3]>185,'Open seam at '+v);
    for(const hand of Object.values(wrists||{}))
      check(Number.isFinite(hand.x+hand.y+hand.angle),'Wrist coordinates');
    // 4-connected flood from the centre of the tie. Ignore tiny antialias
    // specks but detect the smallest detached finger on either side.
    let seen=1;
    queue[0]=w*310+w/2;
    p[queue[0]*4+3]=0;
    for(let i=0;i<seen;i++){
      const k=queue[i];
      for(const j of [k-w,k-1,k+1,k+w])if(p[j*4+3]>29){
        queue[seen++]=j;p[j*4+3]=0;
      }
      nearest=Math.min(nearest,k%w,w-1-k%w);
    }
    let disconnected=0;
    for(let i=3;i<p.length;i+=4)if(p[i]>127)++disconnected;
    worst=Math.max(worst,disconnected);
    check(disconnected<16,'Detached limb '+options.arm+' at '+options.lift+' ('+disconnected+')');
    check(nearest>0,'Side clipping '+options.arm);
    ++frames;
  }
  // Let Chromium settle the initial CPU/GPU backing transition before
  // capturing the fixed boot reference, as in the lab foot regression.
  for(let i=0;i<5;i++){
    proof.clearRect(0,0,w,h);pose(proof,scaleQA,{});
    proof.getImageData(0,0,w,h);
  }
  checkFrame({});
  if(!quick)for(const arm of Object.keys(window.motionData)){
    for(const hand of ['left','right']){
      for(const k of [0,.18,.33,.48,.64,.84,1,.87,.62,.42,.23,.04,0,0]){
        checkFrame({arm,hand,lift:k,secondLift:window.motionData[arm].length>2?k:0,armTime:k,
          hair:k*.046,sway:-k*.009,shoulder:k*.015,roll:k*.038,swing:.25});
      }
    }
  }
  for(const tilt of [-1,1])checkFrame({yaw:.255*tilt,lockYaw:.197*tilt,roll:.055*tilt});
  // Toggle the outfit while holding a pose. On the waist the jacket seam
  // sits ten design units farther out on each side. The marker is inset
  // seven units along the forearm, so it also moves slightly in Y.
  const continuity=[];
  if(!quick)for(const p of [{},p2,p3,list[4][1],{yaw:.24,lockYaw:.19,open:.57,wink:.82,art:'front'}]){
    move(p);
    const capture=outfit=>{
      proof.clearRect(0,0,w,h);
      const hands=pose(proof,scaleQA,{...p,outfit});
      return {hands,pixels:proof.getImageData(0,0,w,h).data};
    };
    const a=capture('lab'),b=capture('classic'),c=capture('lab');
    check(JSON.stringify(a.hands)===JSON.stringify(c.hands),'Wrists failed to return after '+p.arm);
    const offsets={};
    if(p.arm===hip){
      for(const side of ['left','right']){
        const lab=a.hands[side],classic=b.hands[side];
        const dx=(classic.x-lab.x)/scaleQA,dy=(classic.y-lab.y)/scaleQA;
        offsets[side]={dx,dy};
        check(Math.abs(dx-(side==='left'?-10:10))<.05&&Math.abs(dy)<.05&&
          Math.abs(lab.angle-classic.angle)<.001&&lab.kind===hip&&classic.kind===hip&&
          lab.flex===1&&classic.flex===1&&lab.frame===2&&classic.frame===2,
          'Hand lost contact with '+side+' waist seam '+JSON.stringify({dx,dy,lab,classic}));
      }
    }else check(JSON.stringify(a.hands)===JSON.stringify(b.hands),'Wardrobe changed wrist positions during '+p.arm);
    let face=0,cloth=0,restore=0;
    for(let j=0;j<w*h;j++){
      const x=j%w,y=(j/w)|0,i=j*4;
      if(a.pixels[i]!==c.pixels[i]||a.pixels[i+1]!==c.pixels[i+1]||
        a.pixels[i+2]!==c.pixels[i+2]||a.pixels[i+3]!==c.pixels[i+3])restore++;
      if(Math.abs(a.pixels[i]-b.pixels[i])+Math.abs(a.pixels[i+1]-b.pixels[i+1])+
        Math.abs(a.pixels[i+2]-b.pixels[i+2])<25)continue;
      if(x>=205&&x<=275&&y>=82&&y<=140)face++;
      if(y>212&&y<381)cloth++;
    }
    check(face===0&&cloth>2000&&restore===0,
      'Outfit continuity failed '+JSON.stringify({p,face,cloth,restore}));
    continuity.push({pose:p.arm||p.art||'idle',face,cloth,restore,...(p.arm===hip?{offsets}:{})});
    move({});
  }
  return {files:{settings:png(settings),portrait:png(portrait),folded:png(folded),full:png(figure),hips:png(hipPose),
    contact:png(plate),gestures:png(sheet)},report:{settings:[2*half,770],bounds:edges,
      hip,frames,worst,nearest,soleY,continuity,joins}};
}
run(async browser=>{
  const page=await browser.newPage({offline:true,serviceWorkers:'block',viewport:{width:1600,height:1200}});
  const failures=[];
  page.on('pageerror',e=>failures.push(String(e)));
  page.on('request',r=>{if(/^https?:/.test(r.url()))failures.push(r.url())});
  await page.addScriptTag({content:program});
  const quick=process.argv.includes('--joints')?'joints':process.argv.includes('--sheet');
  const {files,report}=await page.evaluate(render,{src:images,quick});
  assert.deepEqual(failures,[]);
  if(!process.argv.includes('--check'))for(const [id,data] of Object.entries(files))
    fs.writeFileSync(output(id+'.png'),Buffer.from(data,'base64'));
  if(!quick)fs.writeFileSync(output('checks.json'),JSON.stringify(report,null,2)+'\n');
  console.log(JSON.stringify(report));
}).catch(err=>{console.error(err);process.exitCode=1;});
