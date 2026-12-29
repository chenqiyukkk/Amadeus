'use strict';
// The actor is the actual 2D player canvas. The editorial panel, waveform
// and translations are shown beside it and never repaint the character.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),{spawnSync}=require('child_process');
const {canvas,encoder,loadImage,val,sha,folder,read}=require('./review.cjs');
const {GlobalFonts}=require(path.join(process.env.CANVAS_MODULES||path.resolve(__dirname,'../node_modules'),'@napi-rs/canvas'));
GlobalFonts.registerFromPath('C:/Windows/Fonts/YuGothM.ttc','Yugoth');
GlobalFonts.registerFromPath('C:/Windows/Fonts/YuGothB.ttc','YugothB');
const stage=path.resolve(val('stage',path.resolve(__dirname,'../stage')));
const input=path.resolve(val('live')),lines=path.resolve(val('clock'));
const film=read(path.join(input,'live.json')),full=val('still','0')!=='1';
const manifest=read(path.join(stage,'avatar/offline-stage/ensemble/manifest.json'));
assert.equal(manifest.playerSHA256,film.player);
assert(film.full&&film.fps===30&&film.clips.length===9);
assert.deepEqual(film.axes,[1232,1172]);
const W=1920,H=1080,F=30;
const out=canvas(W,H),{layer,c,text,fill,still}=out;
const paper='#faf9f6',slate='#e9e8e4',ink='#27292c',mute='#65635f',red='#953d31',teal='#366861',line='#dad7cf';
const pad=num=>String(num).padStart(2,'0');
const title=['挥手','侧耳倾听','灵光一闪','整理刘海','双手比心','接住文件','收起文件','接住快捷方式','递出图标与举手'];
const stems=['01-greeting','02-hover','03-idea','04-hair','05-heart','06-receive','07-bin','08-link','09-admin'];
const pos=[32,15,23,23,32,32,14,35,63];
function rows(s,n){
 if(s.length<=n)return [s];
 const m=Math.ceil(s.length*.5);
 let stop=[...s].map((v,i)=>'、。！？ ，'.includes(v)?i+1:-1).filter(i=>i>0&&i<=n&&i>=s.length-n);
 stop.sort((a,b)=>Math.abs(a-m)-Math.abs(b-m));
 const k=stop[0]||m;return [s.slice(0,k),s.slice(k)];
}
function prepare(){
 const data=Buffer.alloc(film.frames*3200),markers=[];
 let active=0,poses=0,spoken=0;
 for(const [j,shot] of film.clips.entries()){
    const {from,count,key,lang,sha256,samples}=shot;
    assert(/^[a-z0-9._-]+$/.test(key)&&['ja-JP','zh-CN'].includes(lang));
    const buf=fs.readFileSync(path.join(lines,key+'.'+lang+'.pcm'));
    assert.equal(sha(buf).toUpperCase(),sha256);
    assert(buf.length===2*samples&&buf.length<count*3200);
    buf.copy(data,from*3200);spoken+=samples;
    const span=105,energy=[];
    for(let i=0;i<span;i++){
       let s=0;
       const a=Math.floor(i*samples/span),b=Math.floor((i+1)*samples/span);
       for(let k=a;k<b;k++)s+=buf.readInt16LE(k*2)**2;
       energy.push(Math.sqrt(s/(b-a)));
    }
    const top=Math.max(...energy);
    shot.bars=energy.map(x=>Math.max(3,Math.round(83*(x/top)**.78)));
    active+=shot.frames.filter(x=>x.lips>0).length;
    const countPose=new Set(shot.frames.filter(x=>!x.pose.startsWith('idle')).map(x=>x.pose+x.index)).size;
    poses+=countPose;
    markers.push({title:shot.label,key,lang,from,duration:count,voiceMs:shot.ms,actorFrames:countPose,acting:title[j]});
 }
 const info={player:film.player,frames:film.frames,clock:'30 fps, scripted local events only',fps:30,seconds:film.frames/30,
    outputSamples:data.length/2,speechSamples:spoken,movingMouthFrames:active,actorFrames:poses,clips:markers};
 fs.writeFileSync(path.join(folder,'speech-timing.json'),JSON.stringify(info,null,2));
 if(full)fs.writeFileSync(path.join(folder,'speech.s16le'),data);
}
async function paint(j,i){
 const a=film.clips[j],index=a.from+i,jp=a.lang==='ja-JP',color=jp?red:teal,prop=j>=5;
 const image=await loadImage(fs.readFileSync(path.join(input,index+'.png')));
 const X=1170,head=106,foot=987;
 fill(0,0,W,H,paper);fill(0,head,1087,foot-head,slate);
 fill(1087,head,833,1,line);fill(1087,foot-1,833,1,line);
 fill(48,35,5,34,red);
 text('互动配音',76,52,31,ink,'YaHeiB');
 text('AMADEUS',291,52,26,red,'Consolas');
 text(a.wear==='classic'?'经典常服':'白大褂',1042,52,23,mute,'YaHei','right');
 text('本机语音 A',X,52,24,ink,'YaHeiB');
 text('48 kHz     /     30 fps',W-56,52,24,mute,'Consolas','right');
 const wide=j>=7;
 const height=wide?1165:1000,scale=(foot-head)/height,y=wide?-25:154;
 c.save();c.beginPath();c.rect(0,head,1087,foot-head);c.clip();
 c.drawImage(image,544-image.width*scale/2,head-y*scale,image.width*scale,image.height*scale);c.restore();
 text(pad(j+1)+'    /    09',X,206,26,color,'Consolas');
 text(prop?'文件接取演示':j<3?'闲时互动':'动作指令',W-76,206,23,mute,'YaHei','right');
 text(a.label,X,305,49,ink,'YaHeiB');
 fill(X,371,665,1,line);
 fill(X,429,4,24,color);
 text(jp?'日语':'普通话',X+20,441,23,color,'YaHeiB');
 const main=rows(jp?a.ja:a.zh,17),other=rows(jp?a.zh:a.ja,21);
 main.forEach((msg,n)=>text(msg,X,517+n*54,37,ink,jp?'YugothB':'YaHeiB'));
 other.forEach((msg,n)=>text(msg,X,542+main.length*54+n*43,29,mute,jp?'YaHei':'Yugoth'));
 const ratio=Math.min(1,i*1600/a.samples);
 for(const [k,h] of a.bars.entries())fill(X+k*6.36,771-h*.5,3.75,h,k/a.bars.length<=ratio?color:'#d9d6cd');
 text(title[j],X,876,25,ink,'YaHeiB');
 text((a.ms/1000).toFixed(2)+' s',W-84,876,25,mute,'Consolas','right');
 text(prop?'模拟操作，未访问实际文件':'使用应用播放器画面与本机录音',48,1031,22,mute);
 text('1.00×    '+(index/30).toFixed(2).padStart(5,'0')+' s    /    '+(film.frames/30).toFixed(2)+' s',W-56,1030,24,ink,'Consolas','right');
 fill(0,H-5,W,5,line);
 fill(0,H-5,(index+1)*W/film.frames,5,red);
}
(async()=>{
 prepare();
 const vid=full?encoder('stage.mp4',W,H,F):null;
 try{
   for(const [j,line] of film.clips.entries()){
     for(let i=0;i<line.count;i++){
       if(!full&&i!==pos[j])continue;
       await paint(j,i);if(i===pos[j])still(stems[j]);
       if(vid)await vid.write(layer);
     }
     console.log(line.key,line.count);
   }
 }finally{if(vid)await vid.end()}
 if(full){
    const q=spawnSync('ffmpeg',['-v','error','-nostdin','-y','-i','stage.mp4','-f','s16le','-ac','1','-ar','48000','-i','speech.s16le',
       '-map','0:v:0','-map','1:a:0','-c:v','copy','-c:a','aac','-b:a','160k','-movflags','+faststart','Amadeus-Voice.mp4'],
       {stdio:'inherit',windowsHide:true,cwd:folder});
    assert.equal(q.status,0);
 }
 console.log('OK',film.frames,'frames');
})().catch(e=>{console.error(e.stack);process.exitCode=1});
