'use strict';
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const {close,encoder,canvas,read,sha,take,frame,actor,project,reference,raw,folder,val,DESIGN,loadImage}=require('./review.cjs');
const ref=read(path.join(reference,'metadata.json'));
assert.equal(ref.sha256,sha(fs.readFileSync(path.join(project,ref.source))));
assert(ref.width===1200&&ref.height===880&&ref.groundY===840&&ref.fps===24);
const W=1920,H=1080,F=60,L=10,S=809,G=940;
const profile=val('crop')==='face',mag=profile?3.45:1;
const full=val('still','0')!=='1',compact=val('tier')==='compact';
const {layer,c,text,fill,still}=canvas(W,H);
const colors=['#486862','#9a4338'];
const times=[[0,'idle',0],[.5,'stride_l2',0],[3.3416666666666663,'stride_r4',-1120],[6.841666666666667,'stride_l2',1120],[9.416666666666666,'idle',0]];
const stops={0:'01-standing',54:'02-turn',97:'03-left',218:'04-reverse',274:'05-right',440:'06-home',594:'07-rest'};
function section(t){
   const [start,id,at]=times.filter(q=>q[0]<=t+1e-6).at(-1);
   const info=take('lab',id,compact),k=Math.min(1,(t-start)/info.clip.seconds);
   return {at,id,i:Math.round(info.n*k)};
}
const upper={};
async function paint(t){
 const s=section(t),index=Math.min(ref.frameCount-1,Math.floor(t*24+1e-5)),a=ref.frames[index];
 if(upper.index!==index){upper.image=await loadImage(path.join(reference,a.file));upper.index=index}
 if(upper.id!==s.id||upper.i!==s.i){upper.f=await frame('lab',s.id,s.i,compact);upper.id=s.id;upper.i=s.i}
 const shot=upper.f,foot=(s.at+shot.distance)*S/DESIGN;
 fill(0,0,W,H,'#faf9f6');fill(0,102,W,875,'#e9e8e4');
 if(!profile)fill(0,G,W,1,'#d8d7d3');fill(959,101,2,877,'#ffffff');
 for(let i=0;i<2;i++){
   const x=i*960,cx=x+480;
   fill(x+48,35,5,32,colors[i]);
   text(i?'新版 · 离线三渲二':'原版 · 二维动画',x+73,50,28,'#2c2f35','YaHeiB');
   text(i?(raw?'模型试片   /   30 fps':'应用帧包   /   30 fps'):'原始录帧   /   24 fps',x+913,50,22,'#62666d','YaHei','right');
   c.save();c.beginPath();c.rect(x+2,102,956,875);c.clip();
   if(profile){
      const base=144+S*mag;
      if(!i){c.translate(cx,base);c.scale(mag,mag);c.drawImage(upper.image,-a.centerX,-840)}
      else actor(c,shot,cx,base,S*mag,false);
   }
   else if(!i)c.drawImage(upper.image,cx-600,G-840);
   else actor(c,shot,cx+foot,G,S);
   c.restore();
 }
 const title=t<.5?'待机':t<3.04?'转向左侧':t<3.3416?'停步':t<6.54?'向右折返':t<6.84?'停步':t<9.4?'回到中央':'待机';
 text('AMADEUS',48,1027,27,'#3b393c','Consolas');text(profile?'02    /    侧脸与长发':'01    /    折返行走',201,1029,23,'#36373c','YaHeiB');
 text(title,494,1028,23,'#34363b');text(profile?'跟随人物位置，同倍率放大':'相同地面与步行距离',1413,1029,22,'#62666d','YaHei','right');
 text('1.00×    '+t.toFixed(2).padStart(5,'0')+' s     /    10.00 s',1871,1027,23,'#454951','Consolas','right');
 fill(0,1075,W*Math.min(1,(t+1/F)/L),5,colors[1]);
 return {t,old:index,oldX:a.offset,id:s.id,frame:s.i,look:shot.look,rootX:foot};
}
(async()=>{
 const video=full?encoder(profile?'Amadeus-Profile.mp4':'Amadeus-Walk.mp4',W,H,F):null;
 const sequence=[];
 try{
 for(let i=0;i<F*L;i++){
   if(!full&&!stops[i])continue;
   sequence.push(await paint(i/F));
   if(stops[i])still(stops[i]);
   if(full)await video.write(layer);
   if(i%120===0)console.log('walk',i);
 }
 }finally{if(video)await video.end();close()}
 if(full){
    const root=sequence.map(x=>x.rootX),bounds=[Math.min(...root),Math.max(...root)];
    assert(Math.abs(bounds[0]+210.60)<1&&Math.abs(bounds[1]-210.60)<1&&Math.abs(root.at(-1))<.1);
    assert.equal(new Set(sequence.map(r=>r.old)).size,ref.frameCount);
    fs.writeFileSync(path.join(folder,profile?'profile-timing.json':'walk-timing.json'),JSON.stringify({source:ref.source,sha256:ref.sha256,crop:profile?'head':'full',magnification:mag,framesPerSecond:F,duration:L,raw:!!raw,compact,sequence}));
 }
 console.log('OK',sequence.length,'samples');
})().catch(e=>{console.error(e);process.exitCode=1});
