'use strict';
// Link the 2D player, immutable page index and the host's expected digests.
// The .pak is a series of lossless WebP pages. No JS, paths or instructions
// are read from this binary by either host.
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const {schedule,quantum,HEIGHT,DESIGN}=require('./performances.cjs');
const val=(k,d)=>process.argv.slice(2).find(a=>a.startsWith('--'+k+'='))?.slice(k.length+3)??d;
const source=path.resolve(val('source','../assets/pagesFinal'));
const project=path.resolve(val('root','../stage'));
const debug=process.argv.includes('--test');
const read=file=>fs.readFileSync(file,'utf8'),asJSON=file=>JSON.parse(read(file));
const target=path.resolve(val('out',path.join(project,'avatar/offline-stage/ensemble')));
const keys=require('../planning/actions.json');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const assert=(q,why)=>{if(!q)throw Error(why)};
const stash=(name,b)=>{const p=name+'.tmp-'+process.pid;fs.mkdirSync(path.dirname(name),{recursive:true});fs.writeFileSync(p,b);fs.renameSync(p,name)};
const candidates=debug?(val('wear','classic')).split(','):['classic','lab'];
const subset=debug?val('clips','all'):'all';
const pages=[],table=[],counts={},byHash=new Map();
const book={revision:2,design:DESIGN,height:HEIGHT,quantum,ppu:0,wardrobe:{},sheets:[]};
let packer=null,rig=null,amount=0,total=0,sets=0,area=0;
const compactSource=val('compact','')
const seamSource=val('raw',''),seamCompact=val('raw-compact','')
assert(debug||seamSource&&seamCompact&&compactSource,'Include both desktop transition passes')
const edits=schedule.map(v=>v[0]).filter(id=>id.startsWith('stride_')||id==='return_file'||id==='store')
assert(edits.length===14,'Wrong transition count')
const passes={main:null,transitions:null};
let compactFrames=0,compactPacker=null;
function attach(root,edition,small=false){
 let engine=null;
 for(const wear of candidates){
  assert(['classic','lab'].includes(wear),'Unknown costume');
  let sheet=edition.wardrobe[wear]={};if(!small)counts[wear]=0;
  const order=[...schedule].sort((a,b)=>Number(b[0]==='idle')-Number(a[0]==='idle'));
  for(const [id,seconds,fps,steps=0] of order){
     if(subset!=='all'&&!subset.split(',').includes(id))continue;
     const isEdit=!!seamSource&&edits.includes(id),pass=isEdit?'transitions':'main'
     const at=path.join(root,wear,id),entry=asJSON(path.join(at,'clip.json'));
     if(isEdit){
       const orig=asJSON(path.join(small?seamCompact:seamSource,wear,id,'take.json'))
       assert(orig.idHash===passes.main&&orig.clip.id===entry.id&&orig.cam.meter===entry.ppu&&orig.wear===wear&&orig.clip.poses.length===entry.frames.length,'Source take mismatch')
       const q=x=>Math.round(x*100)/100
       assert(entry.frames.every((r,i)=>{
         const pose=orig.clip.poses[i],m=orig.frames[i],c=orig.cam
         const walk=orig.clip.steps?[q(pose.distance),q(pose.look),q(pose.yaw),pose.support]:undefined
         const eyes=[Math.round((m.eyeA[0]+m.eyeB[0]-c.width)*.5),Math.round((m.eyeA[1]+m.eyeB[1])*.5-c.top*c.meter)]
         const hand=m.hand?[q(m.hand[0]-c.width/2),q(m.hand[1]-c.top*c.meter)]:undefined
         return JSON.stringify(r.walk)===JSON.stringify(walk)&&JSON.stringify(r.eyes)===JSON.stringify(eyes)&&JSON.stringify(r.hand)===JSON.stringify(hand)
       }),'Changed actor path, eyes or file anchors '+at)
     }
     assert(entry.wear===wear&&entry.id===id&&entry.fps===fps&&entry.seconds===seconds&&entry.steps===steps,'Bad timing in '+at);
     assert(entry.frames.length===Math.round(seconds*fps)+1&&!entry.preview,'Incomplete '+at);
     engine??=entry.engine;passes[pass]??=entry.idHash;
     edition.ppu||=entry.ppu;
     assert(entry.engine===engine && entry.ppu===edition.ppu && passes[pass]===entry.idHash,'Mixed versions '+at);
     assert(engine.includes('-exact-')&&(small?edition.ppu>=640&&edition.ppu<book.ppu:edition.ppu>=800),'Expected lossless size tier');
     assert(entry.pages.every(([w,h])=>w*h<=(small?2400000:3800000)),'Exceeded page budget for '+at);
     const map=entry.pages.map(([w,h,n,digest],index)=>{
       assert(w>0&&h>0&&w<=4096&&h<=4096&&w*h<=8800000&&n>0&&n<=16777216&&/^[A-F0-9]{64}$/.test(digest),'Bad page');
       if(byHash.has(digest))return byHash.get(digest);
       const i=pages.length;
       byHash.set(digest,i);area=Math.max(area,w*h);
       pages.push({size:n,digest,file:path.join(at,index+'.webp')});
       const row=Buffer.alloc(36);row.writeInt32LE(n);Buffer.from(digest,'hex').copy(row,4);
       table.push(row);book.sheets.push([w,h]);amount+=n;
       return i;
     });
     for(const fr of entry.frames){
        const [w,h]=entry.pages[fr.page],fits=(x,y,r,s)=>[x,y,r,s].every(Number.isInteger)&&x>=0&&y>=0&&r>0&&s>0&&x+r<=w&&y+s<=h;
        assert(fits(...fr.rect)&&fr.eyes.every(Number.isFinite),'Bad cell '+at);
        assert(fr.patches.every(([key,...rest])=>key>=0&&key<=9&&fits(...rest)),'Bad patch '+at);
        if(steps)assert(Array.isArray(fr.walk)&&Number.isFinite(fr.walk[0]),'No root motion');
        fr.page=map[fr.page];
        if(!small){total++;counts[wear]++;}
        else compactFrames++;
     }
     if(steps)assert(Math.abs(entry.frames.at(-1).walk[0]-steps*quantum)<.02,'Incorrect landing');
     sheet[id]={seconds,fps,steps,frames:entry.frames};
     if(!small)sets++;
     else {
        const match=book.wardrobe[wear][id];
        assert(match.frames.length===entry.frames.length&&match.seconds===seconds,'Duration mismatch '+at);
        if(steps)for(const [j,row] of match.frames.entries())
           assert(row.walk.every((v,k)=>v===entry.frames[j].walk[k]),'Movement mismatch in '+at);
     }
  }
  assert(sheet.idle,'Missing initial costume pose');
 }
 return engine;
}
packer=attach(source,book);
if(compactSource){
 book.compact={ppu:0,wardrobe:{}};
 compactPacker=attach(path.resolve(compactSource),book.compact,true);
 assert(compactFrames===total,'Incomplete alternate resolution');
}
assert(debug||(passes.main&&passes.transitions&&passes.main!==passes.transitions),'Missing render identities')
rig=crypto.createHash('sha256').update(JSON.stringify({passes,edits})).digest('hex')
assert(debug||sets===schedule.length*2&&keys.length===49,'Missing clips');
const first=candidates.map(w=>book.wardrobe[w].idle.frames[0].page);
if(book.compact)for(const w of candidates)first.push(book.compact.wardrobe[w].idle.frames[0].page);
assert(pages.length<=99999,'Too many image pages');
const head=Buffer.alloc(24);head.write('AMD2WebP',0,8,'ascii');
head.writeInt32LE(2,8);head.writeInt32LE(pages.length,12);
const length=amount+24+36*pages.length;head.writeBigInt64LE(BigInt(length),16);
const index=Buffer.concat([head,...table]),signature=hash(index);
fs.mkdirSync(target,{recursive:true});
const pack=path.join(target,'frames.pak'),receipt=path.join(target,'manifest.json');
function samePack(){
 if(!fs.existsSync(pack)||fs.statSync(pack).size!==length)return false;
 const fd=fs.openSync(pack,'r');
 try{const current=Buffer.alloc(index.length);return fs.readSync(fd,current)===current.length&&hash(current)===signature}
 finally{fs.closeSync(fd)}
}
if(!samePack()){
 const file=pack+'.part-'+process.pid,fd=fs.openSync(file,'wx');
 try{
   fs.writeFileSync(fd,index);
   for(const page of pages){
     const b=fs.readFileSync(page.file);
     assert(page.size===b.length&&hash(b)===page.digest,'Page changed: '+page.file);
     fs.writeFileSync(fd,b);
   }
   fs.fsyncSync(fd);
 }finally{fs.closeSync(fd)}
 assert(fs.statSync(file).size===length,'Pack was truncated');
 fs.renameSync(file,pack);
}
const baked=fs.readFileSync(path.join(project,'desktop/actor-baked.js'));
assert(hash(baked)==='AE8AD25BF8CE1E24FF55D34FC1DA610AB7D05E4534030CF83BB837F0C75F0998','Unreviewed original player');
const base=baked.toString('utf8').replaceAll('\r','');
function block(a,b){
 const start=base.indexOf(a),end=base.indexOf(b,start);
 assert(start>=0&&end>start&&end-start<48000,'Missing expected player block '+a);
 return base.slice(start,end).trimEnd();
}
const durations='// Gesture seconds. Playback advances on the host animation clock.\nconst durations={none:0,'+keys.map(q=>q.id+':'+q.seconds).join(',')+'};';
const float=block('const clamp=x=>Math.max(0,Math.min(1,x));','function makeDemo(name)')
 .replace(/const durations=\{none:0,[^}]+\};/,durations)
 .replace("if(data.action!=='none'&&a>durations[data.action])data.action='none';",'// The shot owns the clock, including any local page decode.')
 .replace("lastMouth=state==='speaking'?clamp(window.amadeusMouth):0;","lastMouth=clamp(window.amadeusMouth);")
 .replace("const pose=art==='folded'&&(active||hip)?'front':art;",'const pose=art;');
assert(float.includes("lastMouth=clamp(window.amadeusMouth);"),'Voice clock was not integrated');
assert(float.includes(durations)&&!float.includes('a>durations[data.action]'),'Timing replacement failed');
const attention=block('function makeAttention(data,reduced)','  function publish(p,v)')+'\n'+read(path.join(__dirname,'../player/anchors.js'));
const bits=n=>read(path.join(__dirname,'../player',n+'.js')).trimEnd();
const say=block('  let hideTimer,nextPage=null;','  const motion=makeMotion(data,q,reduced,say)');
const icon=block('  function icon(ctx,shortcut){','  function frame(ms) {');
const script=Buffer.from([
"// Local offline character. All body and face artwork is pre-rendered.\n(()=>{\n'use strict';",
'const book='+JSON.stringify(book)+';',float,attention,bits('sheets'),bits('sequence'),
bits('performer').replace('// CAPTION_RENDERER',()=>say).replace('// FILE_ICON',()=>icon),
'runStage();\n})();\n'
].join('\n'));
new (require('vm').Script)(script.toString('utf8'));
const digest=hash(script);
const record={version:2,production:!debug,costumes:candidates,actions:keys.length,clips:sets,frames:total,counts,rig,passes,edits,packer,
  ppu:book.ppu,compact:book.compact?{ppu:book.compact.ppu,frames:compactFrames,packer:compactPacker}:null,playerBytes:script.length,playerSHA256:digest,archiveBytes:length,indexBytes:index.length,
  indexSHA256:signature,pages:pages.length,first,maxPagePixels:area};
const constants=['// Generated with bind.cjs. Kept inside the two executables, never read from a manifest.',
'namespace Amadeus.Media','{','    internal static class EnsembleCatalog','    {',
'        internal const int Pages = '+pages.length+', PlayerSize = '+script.length+';',
'        internal const long ArchiveSize = '+length+'L;',
'        internal const string IndexHash = "'+signature+'";',
'        internal const string ScriptHash = "'+digest+'";',
'        internal static readonly int[] First = new int[] { '+first.join(', ')+' };',
'    }','}',''].join('\r\n');
stash(path.join(target,'player.js'),script);
stash(path.join(target,'actions.json'),read(path.join(__dirname,'../planning/actions.json')));
stash(path.join(target,'cues.js'),durations+'\n');
stash(receipt,JSON.stringify(record,null,2)+'\n');
stash(debug?path.join(target,'EnsembleCatalog.cs'):path.join(project,'desktop/EnsembleCatalog.cs'),constants);
console.log(JSON.stringify(record,null,2));

