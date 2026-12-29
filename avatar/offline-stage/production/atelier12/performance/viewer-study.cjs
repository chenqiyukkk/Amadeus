'use strict';
// Browser-only contact prints. Read the launched product's exact atlas, check
// its per-page digests, and publish original pages or 2:1 contact prints.
// The native application never looks for these small browser copies.
const fs=require('fs'),path=require('path'),crypto=require('crypto'),assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp');
sharp.cache(false);sharp.concurrency(1);
const opt=(name,d)=>process.argv.slice(2).find(x=>x.startsWith('--'+name+'='))?.slice(name.length+3)??d;
const host=path.resolve(opt('root',process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..')));
const base=path.join(host,'avatar/offline-stage/ensemble');
const out=path.resolve(opt('out',path.join(host,'avatar/offline-stage/studio')));
const angleDir=path.resolve(opt('views',path.join(__dirname,'views')));
const original=opt('original','0')==='1';
const partial=opt('sample','').split(',').filter(Boolean);
const idxOnly=opt('metadata','0')==='1',jobs=+opt('jobs','2');
const read=p=>fs.readFileSync(p,'utf8'),digest=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const manifest=JSON.parse(read(path.join(base,'manifest.json')));
const code=read(path.join(base,'player.js'));
assert(digest(code)===manifest.playerSHA256);
const book=JSON.parse(code.split('const book=')[1].split(';\n')[0]);
const actions=require('../planning/actions.json'),{ids}=require('./performances.cjs');
const language=read(path.join(host,'integration/voice-acceptance/listen.html'));
const m=language.match(/<script id="catalog" type="application\/json">([^<]*)<\/script>/);
assert(m,'Generate the local phrase index before creating the study');
const catalog=JSON.parse(m[1]);
assert.equal(catalog.records.length,237);
const record=Object.fromEntries(catalog.records.map(x=>[x.id,x]));
const links={};
for(const a of actions){
 const item=catalog.records.filter(r=>r.groups.includes(1)&&r.name===a.label);
 assert.equal(item.length,1,'voice of '+a.label);links[a.id]=item[0].id;
}
for(const id of ids)if(id.startsWith('stride_'))links[id]='companion.gesture.stroll-'+(id[7]==='l'?'left':'right');
Object.assign(links,{reach:'companion.drop.received',store:'companion.drop.recycled',offer:'companion.drop.openaccepted',return_file:'desktop.cancelled',idle:'wave',idle_shift:'nod',idle_study:'offline.experiment',idle_breathe:'offline.rest'});
const vital=new Set(Object.values(links));
for(const r of catalog.records)if(r.groups.includes(3))vital.add(r.id);
// Build the rehearsal list from the exact pools used on the desktop. A renamed
// caption or gesture must surface during publication instead of playing another take.
const schedule=read(path.join(host,'desktop/AmbientLines.cs'));
const pools={voiced:'问候',lines:'随想',morning:'早晨',lunch:'午间',afternoon:'下午',evening:'傍晚',night:'深夜',hoverLines:'悬停',contact_hair:'头发',contact_face:'面部',contact_sleeve:'衣袖',contact_hand:'手边',contact_feet:'腿部',contact_stroll:'闲时走动'};
const ambient=[];
const asides=catalog.records.filter(x=>x.groups.includes(0));
for(const [pool,group] of Object.entries(pools)){
 const block=schedule.split('string[,] '+pool+'={')[1]?.split('};')[0];
 assert(block,pool);
 for(const [,id,zh] of block.matchAll(/\{"([a-z_]+)","([^"]+)"\}/g)){
   const pose=pool==='contact_stroll'&&id==='none'?'stride_r3':id;
   assert(actions.some(s=>s.id===pose)||pose==='stride_r3',pose);
   const items=asides.filter(r=>r.zh===zh);
   assert.equal(items.length,1,'Scheduled line '+zh);
   const line=items[0].id;
   vital.add(line);
   ambient.push({id:pose,group,line});
 }
}
assert.equal(ambient.length,128);
assert.deepEqual(ambient.map(q=>q.line).sort(),asides.map(a=>a.id).sort());
// The clock fixture links the desktop's actual WAV validation, playback
// gain and trailing 20 ms RMS analysis. The waveform on the listening
// page is deliberately for display only when the clock is supplied.
const timing=opt('timing','');
const clocks=timing?new Map(JSON.parse(read(path.resolve(timing))).map(q=>[q.key+'|'+q.lang,q])):null;
if(clocks)assert.equal(clocks.size,430);
for(const id of vital){
 assert(/^[a-z0-9_.-]+$/i.test(id)&&record[id],id);
 for(const loc of ['ja-JP','zh-CN']){
  const wave=path.join(opt('audioRoot',host),'conversation/.voice_cache',catalog.version,id+'.'+loc+'.wav');
  assert(fs.statSync(wave).size>44,wave);
  if(clocks){
    const d=record[id],k=clocks.get(id+'|'+loc),slot=loc==='ja-JP'?1:0;
    assert(k&&d.zh===k.zh&&d.ja===k.ja,'Line and clock differ '+id);
    assert(Math.abs(d.pcm[slot][0]*1000-k.ms)<1.01&&k.visemes.length===Math.ceil(k.samples/1600));
    assert(k.visemes[0]===0&&k.visemes.some(m=>m>0)&&k.visemes.every(m=>[0,1,2,3].includes(m)));
    (d.visemes??=[])[slot]=k.visemes.join('');
  }
 }
}
const first=fs.openSync(path.join(base,'frames.pak'),'r');
const header=Buffer.alloc(manifest.indexBytes);
assert.equal(fs.readSync(first,header,0,header.length,0),header.length);
assert.equal(digest(header),manifest.indexSHA256);
assert.equal(header.subarray(0,8).toString(),'AMD2WebP');
const offset=[header.length];
for(let i=0;i<manifest.pages;i++)offset.push(offset.at(-1)+header.readUInt32LE(24+i*36));
assert.equal(offset.at(-1),manifest.archiveBytes);
const directory=path.join(out,'prints');
fs.mkdirSync(directory,{recursive:true});
const atlas={};
const prints=[],pageMap=new Map();
function loadPage(n){
 const size=offset[n+1]-offset[n],data=Buffer.allocUnsafe(size);
 assert.equal(fs.readSync(first,data,0,size,offset[n]),size);
 assert.equal(digest(data),header.toString('hex',28+36*n,60+36*n).toUpperCase());
 return data;
}
for(const wear of ['classic','lab']){
 const map=atlas[wear]={};
 for(const id of ids){
   if(partial.length&&!partial.includes(id))continue;
   const action=book.wardrobe[wear][id];
   const pages=[...new Set(action.frames.map(f=>f.page))];
   if(original){
      // Multiple adjacent gestures can share a page. Keep one exact copy
      // per unique page and use the same integer source coordinates.
      for(const page of pages){
        if(pageMap.has(page))continue;
        const [width,height]=book.sheets[page];
        pageMap.set(page,prints.length);
        prints.push({name:'plate-'+page,width,height,page});
      }
      map[id]={...action,frames:action.frames.map(f=>({...f,page:pageMap.get(f.page)}))};
      continue;
   }
   const translated=new Map();
   for(let k=0;k<pages.length;k+=4){
      const group=pages.slice(k,k+4);
      const columns=Math.min(2,group.length);
      const bw=Math.max(...group.map(p=>book.sheets[p][0])),bh=Math.max(...group.map(p=>book.sheets[p][1]));
      assert(bw%2===0&&bh%2===0);
      const desc={name:wear[0]+'-'+id+'-'+(k/4),width:bw*columns/2,height:bh*Math.ceil(group.length/columns)/2,tiles:[]};
      assert(desc.width*desc.height<7000000);
      group.forEach((p,i)=>{
         const [w,h]=book.sheets[p],x=i%columns*bw,y=Math.floor(i/columns)*bh;
         assert(w%2===0&&h%2===0);
         translated.set(p,[prints.length,x,y]);
         desc.tiles.push([p,w/2,h/2,x/2,y/2]);
      });
      prints.push(desc);
   }
   map[id]={...action,frames:action.frames.map(f=>{
     const [page,x,y]=translated.get(f.page);
     const [u,v,...dims]=f.rect;
     return {...f,page,rect:[u+x,v+y,...dims],patches:f.patches.map(([key,u,v,...rest])=>[key,u+x,v+y,...rest])};
   })};
 }
}
const shots=path.join(angleDir,'shots.json');
const views=JSON.parse(read(fs.existsSync(shots)?shots:path.join(__dirname,'angle-set.json')));
const index={source:manifest.playerSHA256,art:manifest.rig,ppu:book.ppu,scale:original?1:2,height:book.height,design:book.design,actions,
    ambient,cuts:atlas,images:prints.map(p=>[p.name,p.width,p.height]),links,version:catalog.version,
    dialogue:Object.fromEntries([...vital].map(k=>[k,record[k]])),
    angles:views.map(([name,pose])=>[name,pose.look])};
let cursor=0,done=0,total=0;
async function render(){
 while(cursor<prints.length){
   const {page,tiles,width,height,name}=prints[cursor++],layers=[];
   if(original){
     const webp=loadPage(page);
     const meta=await sharp(webp).metadata();
     assert(meta.format==='webp'&&meta.width===width&&meta.height===height&&meta.hasAlpha);
     const target=path.join(directory,name+'.webp');
     fs.writeFileSync(target,webp);total+=webp.length;
     assert.equal(digest(fs.readFileSync(target)),digest(webp));
     if(++done%300===0)console.log(done+'/'+prints.length,Math.round(total/1048576)+' MiB',name);
     continue;
   }
   for(const [id,w,h,left,top] of tiles){
     const data=await sharp(loadPage(id)).ensureAlpha().resize(w,h,{kernel:'lanczos3'}).raw().toBuffer();
     layers.push({input:data,left,top,raw:{width:w,height:h,channels:4}});
   }
   const ink=sharp({create:{width,height,channels:4,background:{r:0,g:0,b:0,alpha:0}}}).composite(layers);
   const webp=await ink.webp({quality:94,alphaQuality:100,effort:2,smartSubsample:true}).toBuffer();
   const file=path.join(directory,name+'.webp');
   fs.writeFileSync(file,webp);
   const meta=await sharp(file).metadata();
   assert(meta.width===width&&meta.height===height&&meta.hasAlpha);
   total+=webp.length;
   if(++done%35===0)console.log(done+'/'+prints.length,Math.round(total/1048576)+' MiB',name);
 }
}
(async()=>{
 try{
   if(!idxOnly)await Promise.all(Array.from({length:Math.max(1,Math.min(4,jobs))},render));
   for(const [name] of views){
      assert(/^spot\d+$/.test(name));const p=path.join(angleDir,name+'.png');
      const a=await sharp(p).metadata();assert.equal(a.width,520);assert.equal(a.height,545);
      fs.copyFileSync(p,path.join(directory,name+'.png'));
   }
   for(const f of ['gestures-classic.png','gestures-lab.png'])fs.copyFileSync(path.join(base,f),path.join(out,f));
   for(const [name] of index.images)assert(fs.existsSync(path.join(directory,name+'.webp')));
   fs.writeFileSync(path.join(out,'catalog.js'),'window.AMADEUS_STUDY='+JSON.stringify(index)+';\n');
   console.log('Study',index.source.slice(0,12),done,'sheets',total,'bytes',index.angles.length,'angles',vital.size,'line pairs',ambient.length,'ambient cues');
 }finally{fs.closeSync(first)}
})().catch(e=>{console.error(e.stack);process.exitCode=1})

