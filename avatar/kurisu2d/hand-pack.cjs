'use strict';
const fs=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const assert=require('node:assert/strict');
const sha=b=>createHash('sha256').update(b).digest('hex');
const pack=join(__dirname,'../../art-review/Kurisu-2D-Hands');
const lock=join(__dirname,'hand-frames.json');
function load(images,{trial=false,update=false}={}){
  const dir=trial?join(pack,'_build/trial'):pack;
  const readJson=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
  const manifest=readJson(join(dir,'manifest.json'));
  assert.deepEqual([manifest.width,manifest.height,...manifest.anchor],[512,512,256,420]);
  assert.equal(manifest.localDirection,'fingers-up');
  const checks={}, clips={}, lookup=new Map();
  for(const id of ['point','offer','wave']){
    for(const dirName of ['up','down']){
      const key=id+'_'+dirName;
      const clip=manifest.clips[key];
      assert(clip&&Array.isArray(clip.frames),'Missing hand clip '+key);
      assert.equal(clip.frames.length,12,key);
      let end=0;
      clips[key]=clip.frames.map(({file,durationMs},i)=>{
        assert.equal(file,key+'/'+String(i).padStart(2,'0')+'.png');
        const image=fs.readFileSync(join(dir,file));
        assert(image.readUInt32BE(16)===512&&image.readUInt32BE(20)===512&&image[25]===6,'Bad RGBA frame '+file);
        const digest=sha(image);
        if(!lookup.has(digest)){
          const name='wrist'+lookup.size;
          lookup.set(digest,name);
          images[name]='data:image/png;base64,'+image.toString('base64');
        }
        assert(Number.isInteger(durationMs)&&durationMs>0);
        checks[file]={sha256:digest,durationMs};
        end+=durationMs;
        return {name:lookup.get(digest),end:end/clip.durationMs};
      });
      assert.equal(end,clip.durationMs);
      assert.equal(new Set(clips[key].map(f=>f.name)).size,12,'Repeated frame '+key);
    }
  }
  // Both halves meet at the same hand, though their intermediate
  // finger drawings differ. A cue may start in any of the three modes.
  for(const kind of ['point','wave','offer']){
    const up=clips[kind+'_up'],down=clips[kind+'_down'];
    assert.equal(up[0].name,clips.point_up[0].name);
    assert.equal(down[11].name,up[0].name);
    assert.equal(down[0].name,up[11].name);
    assert(down.slice(1,-1).some((f,i)=>f.name!==up[10-i].name),'Release replays ascent');
  }
  if(!trial){
    if(update)fs.writeFileSync(lock,JSON.stringify(checks,null,2)+'\n');
    else assert.deepEqual(checks,readJson(lock),'Reviewed hand frames changed');
  }
  console.log('72 checked hand frames, '+lookup.size+' unique PNGs');
  return clips;
}
if(require.main===module){
  if(!process.argv.includes('--accept'))throw Error('Review the shared frames before using --accept');
  load({},{update:true});
}
module.exports=load;
