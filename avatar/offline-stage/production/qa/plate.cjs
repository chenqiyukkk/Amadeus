'use strict';
// Register both versions using their native pixel scales. The guide gives
// three actual orientations. No reflected image is needed on this sheet.
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const {project,folder,canvas,loadImage,val,sha,read}=require('./review.cjs');
const dir=path.resolve(val('views',path.join(project,'avatar/offline-stage/studio/prints')));
const guide=path.join(project,'art-review/Kurisu-2D/art/head.png');
const layout=[
  {caption:'正面',theta:0,old:[395,0],offset:[260,0]},
  {caption:'斜侧面',theta:43,old:[393,508],offset:[244,5]},
  {caption:'正侧面',theta:-90,old:[1128,0],offset:[231,11]}
];
const W=1728,H=1264,C=497,L=200,A=461;
const {layer,c,text,fill,still}=canvas(W,H);
const ink='#242827',soft='#62625f',red='#903c33',jade='#41665e',border='#e0ded8';
(async()=>{
 const ref=await loadImage(guide);
 const sheet=fs.existsSync(path.join(dir,'shots.json'))?read(path.join(dir,'shots.json')):null;
 assert.equal(ref.width,1536);assert.equal(ref.height,1024);
 fill(0,0,W,H,'#f8f7f2');fill(42,33,6,39,red);
 text('侧脸与发束',72,51,34,ink,'YaHeiB');
 text('头部视角对照',313,53,24,soft);
 text('AMADEUS    /    20261228.1',W-45,52,24,red,'Consolas','right');
 fill(42,95,W-84,1,border);
 const meta={reference:sha(fs.readFileSync(guide)),views:[]};
 for(const [k,{caption,theta,old,offset}] of layout.entries()){
    const x=L+C*k,w=C-2,center=x+Math.floor(w/2);
    const id='spot'+(90+theta);
    if(sheet)assert.equal(sheet[theta+90][1].look,theta);
    const data=fs.readFileSync(path.join(dir,id+'.png'));
    const sample=await loadImage(data);
    assert.equal(sample.width,520);assert.equal(sample.height,545);
    meta.views.push({id,look:theta,sha256:sha(data)});
    text(caption,x+22,137,25,ink,'YaHeiB');
    text((theta>0?'+':'')+theta+'°',x+w-23,137,24,red,'Consolas','right');
    for(let i=0;i<2;i++){
       const y=177+i*(A+17),coord=i?offset:old;
       const accent=i?red:jade;
       fill(x,y,w,A+18,'#ffffff');
       if(!k){
          fill(42,y+32,35,4,accent);
          text(i?'新版':'原二维',42,y+84,26,accent,'YaHeiB');
          text(i?'三渲二':'设定图',42,y+124,22,ink);
          text(i?'3D':'2D',42,y+A-4,24,accent,'Consolas');
       }
       c.save();c.beginPath();c.rect(x+1,y+10,w-2,A+8);c.clip();
       c.drawImage(i?sample:ref,center-coord[0],y+15-coord[1]);
       c.restore();
       fill(x,y+A+15,w,3,'#edeae3');
    }
 }
 fill(42,1170,W-84,1,border);
 text('上排为项目原画，下排为同一头模的三个视角。角度标注对应下排，均按原始像素取景。',42,1214,21,soft);
 text('01   /   MODEL SHEET',W-45,1214,21,red,'Consolas','right');
 still('Amadeus-Study');
 fs.writeFileSync(path.join(folder,'study.json'),JSON.stringify(meta,null,2));
 console.log('Native-scale plates',meta.views.map(q=>q.id).join(', '));
})().catch(e=>{console.error(e.stack);process.exitCode=1});
