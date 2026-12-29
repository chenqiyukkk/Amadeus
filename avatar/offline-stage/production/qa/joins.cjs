'use strict';
// Check the actual distributed frames, including the variable-width crop,
// the ten expression overlays, the hand-off grip and both foot origins.
const fs=require('fs'),assert=require('assert/strict');
const {arg,sharp,archive}=require('./page.cjs');
const file=arg('out'),all=process.argv.includes('--all');
const p=archive(),txt=p.script.toString('utf8'),start=txt.indexOf('const book=')+11;
const book=JSON.parse(txt.substring(start,txt.indexOf(';\n',start)));
const {schedule}=require('../performance/performances.cjs');
const distinct=new Map(),decoded=new Set(),types=['shut','small','mid','wide','lid','half','left','right','up','down'];
const stat={rig:p.manifest.rig,pages:p.manifest.pages,decoded:0,poses:0,groups:[],patches:Object.fromEntries(types.map(a=>[a,0]))};
const {abs,max,min,round}=Math;
sharp.cache(false);sharp.concurrency(1);
async function readPage(n){
  const bytes=p.bytes(n);
  const {data,info:{width,height,channels}}=await sharp(bytes,{failOn:'warning'}).ensureAlpha().raw().toBuffer({resolveWithObject:true});
  assert.deepEqual([width,height],book.sheets[n]);
  assert.equal(channels,4);
  decoded.add(n);
  return {data,width,height};
}
function rect(area,x,y,w,h){
  assert([x,y,w,h].every(Number.isInteger)&&min(x,y)>=0&&min(w,h)>=1&&x+w<=area[0]&&y+h<=area[1]);
}
function inspect(fr){
   const [x,y,w,h,l,t]=fr.rect,area=book.sheets[fr.page];
   rect(area,x,y,w,h);
   assert(Number.isFinite(l)&&Number.isFinite(t));
   const keys=new Set();
   for(const [k,a,b,u,v,i,j] of fr.patches){
      assert(Number.isInteger(k)&&k>=0&&k<10&&!keys.has(k));
      keys.add(k);rect(area,a,b,u,v);rect([w,h],i,j,u,v);
      stat.patches[types[k]]++;
   }
   if(!distinct.has(fr.page))distinct.set(fr.page,[]);
   distinct.get(fr.page).push(fr);
   ++stat.poses;
}
function ink(page,fr){
   // An indexed sprite may never bleed into the gutter of its neighbour.
   const [x,y,w,h]=fr.rect;
   const alpha=(i,j)=>page.data[4*((y+j)*page.width+x+i)+3];
   for(let j=0;j<h;j++)assert.equal(alpha(0,j)|alpha(w-1,j),0);
   for(let i=0;i<w;i++)assert.equal(alpha(i,0)|alpha(i,h-1),0);
   for(const [k,a,b,u,v,i,j] of fr.patches){
     let hit=false;
     top:for(let row=0;row<v;row++){
       let c=((y+j+row)*page.width+x+i)*4,r=((b+row)*page.width+a)*4;
       for(let col=0;col<u;col++,c+=4,r+=4){
         if(page.data[c+3]<230||page.data[r+3]<230)continue;
         if(max(abs(page.data[c]-page.data[r]),abs(page.data[c+1]-page.data[r+1]),abs(page.data[c+2]-page.data[r+2]))>6){hit=true;break top;}
       }
     }
     assert(hit,'Empty patch in '+fr.page+' '+types[k]);
   }
}
async function snap(fr){
   const page=await readPage(fr.page);
   const [x,y,w,h,l,t]=fr.rect,z=Buffer.allocUnsafe(w*h*4);
   for(let i=0;i<h;i++){const k=((y+i)*page.width+x)*4;page.data.copy(z,i*w*4,k,k+4*w)}
   return {l,t,w,h,z,eyes:fr.eyes,hand:fr.hand};
}
function diff(a,b){
  const l=min(a.l,b.l),r=max(a.l+a.w,b.l+b.w),t=min(a.t,b.t),end=max(a.t+a.h,b.t+b.h);
  const soff=(s,x,y)=>x>=s.l&&x<s.l+s.w&&y>=s.t&&y<s.t+s.h?4*((y-s.t)*s.w+x-s.l):-1;
  let avg=0,peak=0,above=0,visible=0,silhouette=0;
  for(let y=t;y<end;y++)for(let x=l;x<r;x++){
    const i=soff(a,x,y),j=soff(b,x,y),u=i<0?0:a.z[i+3],v=j<0?0:b.z[j+3];
    if(!u&&!v)continue;
    let d=abs(u-v);
    if((u>127)!==(v>127))++silhouette;
    if(i>=0&&j>=0)for(let k=0;k<3;k++)d=max(d,abs(a.z[i+k]*u-b.z[j+k]*v)/255);
    ++visible;avg+=d;peak=max(peak,d);if(d>32)++above;
  }
  const delta=(c,d)=>max(...c.map((v,i)=>abs(v-d[i])));
  assert(visible>20000);
  return {mae:round(1e6*avg/visible)/1e6,above,peak:round(peak),silhouette,
    eyes:delta(a.eyes,b.eyes),hand:a.hand?round(1e3*delta(a.hand,b.hand))/1e3:0};
}
async function run(edition,wear){
 const clips=edition.wardrobe[wear],refs={rest:await snap(clips.idle.frames[0]),grip:await snap(clips.reach.frames.at(-1))};
 const group={wear,ppu:edition.ppu,joins:0,maximum:{},outliers:[]};
 for(const [id,seconds,fps,steps=0] of schedule){
    const c=clips[id];
    assert.equal(c.frames.length,round(seconds*fps)+1);
    assert.equal(c.seconds,seconds);assert.equal(c.steps,steps);
    for(const fr of c.frames)inspect(fr);
    for(const [edge,fr] of [['in',c.frames[0]],['out',c.frames.at(-1)]]){
       const pose=(edge==='out'?id==='reach':['offer','store','return_file'].includes(id))?'grip':'rest';
       if(steps)assert(abs(fr.walk[0]-(edge==='out'?steps*book.quantum:0))<.01);
       const result=diff(refs[pose],await snap(fr));
       ++group.joins;
       for(const [key,value] of Object.entries(result)){
          if(!group.maximum[key]||group.maximum[key].value<value)group.maximum[key]={id,edge,value};
       }
       if(result.mae>.025||result.above>16||result.silhouette>20||result.hand>.025||result.eyes>1)
          group.outliers.push({id,edge,...result});
    }
 }
 stat.groups.push(group);
 console.log(wear,edition.ppu,'joins',group.joins,'outliers',group.outliers.length,'worst',group.maximum.mae,group.maximum.silhouette);
 if(group.outliers.length)process.exitCode=1;
}
(async()=>{
 try{
  for(const edition of [book,book.compact])for(const wear of ['classic','lab'])await run(edition,wear);
  assert.equal(distinct.size,p.manifest.pages);assert.equal(stat.poses,p.manifest.frames+p.manifest.compact.frames);
  if(all)for(const [page,rows] of distinct){
     const pixels=await readPage(page);
     for(const row of rows)ink(pixels,row);
     if(page%1000===0)console.log('Decoded',page+1);
  }
  stat.decoded=decoded.size;
  if(all)assert.equal(stat.decoded,stat.pages);
  console.log('frames',stat.poses,'patches',Object.values(stat.patches).reduce((a,b)=>a+b,0),'pages',stat.decoded);
  if(file)fs.writeFileSync(file,JSON.stringify(stat,null,2)+'\n');
 }finally{p.close()}
})().catch(e=>{console.error(e.message?.slice(0,150),e.stack?.split('\n').slice(-4).join('\n'));process.exitCode=1});
