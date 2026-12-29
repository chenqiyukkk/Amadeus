'use strict';
// Test the exact transparent sprite sheets read by the WinForms picker.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const sharp=require(process.env.SHARP_PATH||'sharp');
const root=path.resolve(process.argv[2]),pack=path.resolve(process.argv[3]||path.join(root,'avatar/offline-stage/ensemble'));
const folder=path.join(root,'avatar/offline-stage/ensemble');
const read=f=>fs.readFileSync(path.join(folder,f));
const manifest=JSON.parse(fs.readFileSync(path.join(pack,'manifest.json'))),keys=require('../planning/actions.json');
const pages=JSON.parse(read('gestures.json')),cs=fs.readFileSync(path.join(root,'desktop/GesturePosters.cs'),'utf8');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
sharp.cache(false);sharp.concurrency(1);
(async()=>{
 assert.equal(pages.rig,manifest.rig);
 assert.equal(pages.player,manifest.playerSHA256);
 const {w,h,cols,rows,previews}=pages;
 assert.equal(previews.length,keys.length*2);assert.equal(pages.images.length,keys.length);
 for(const {wear,hash:digest,bytes} of pages.targets) {
  const img=read('gestures-'+wear+'.png');
  assert.equal(hash(img),digest);assert(cs.includes(digest));assert.equal(img.length,bytes);
  const m=await sharp(img).metadata();assert.equal(m.width,w*cols);assert.equal(m.height,h*rows);assert(m.hasAlpha);
 }
 const raw=read('gestures-motion.pak');assert.equal(raw.toString('ascii',0,8),'AMDbooks');
 let offset=8,count=0,peak=0,least=1000;
 for(const [i,p] of previews.entries()){
    const {id,wear,n,ms,start,bytes,digest,cover}=p,k=keys[i%keys.length];
    assert.equal(id,k.id);assert.equal(wear,i>=keys.length?'lab':'classic');
    assert(n>=15&&Math.abs(n-k.seconds*15)<=.6 && ms===Math.round(1000*k.seconds),'tempo '+id);
    assert.equal(start,offset);assert(bytes>999&&bytes<5000000);assert.equal(cover,previews[i%keys.length].cover);
    assert(cover>0&&cover<n);count+=n;
    const b=raw.subarray(start,start+bytes);assert.equal(hash(b),digest);assert(cs.includes(digest));
    const {tileW:W,tileH:H,across:A}=pages.motion;
    const m=await sharp(b).ensureAlpha().raw().toBuffer({resolveWithObject:true});
    assert.equal(m.info.width,A*(W+4));assert.equal(m.info.height,Math.ceil(n/A)*(H+4));
    assert.equal(m.info.channels,4);peak=Math.max(peak,m.info.size);
    const frames=new Set();
    for(let j=0;j<n;j++){
      let painted=0,ink=0;const sum=crypto.createHash('sha1');
      const x0=2+j%A*(W+4),y0=2+Math.floor(j/A)*(H+4),stride=m.info.width;
      for(let y=0;y<H;y++){
        const a=((y+y0)*stride+x0)*4;
        if(y%5===0)sum.update(m.data.subarray(a,a+W*4));
        for(let x=0;x<W;x+=3){
          const o=a+4*x;if(m.data[o+3]<125)continue;
          assert(x>1&&x<W-2&&y>1,'edge '+id+' '+j+' '+x+' '+y);
          painted++;
          if(m.data[o]>m.data[o+2]+23 && m.data[o+1]<118)ink++;
        }
      }
      assert(painted>W*H*.032 && ink>W*H*.003,'blank '+id+' '+j);
      frames.add(sum.digest('hex'));
    }
    assert(frames.size>n*.52,'little movement '+id+' '+frames.size+'/'+n);
    least=Math.min(least,frames.size/n);
    offset+=bytes;
 }
 assert.equal(offset,raw.length);
 const seq=(key)=>cs.split(key+' = new int[] {')[1].split('}')[0].split(',').map(Number);
 for(const [key,fn] of [['Counts',p=>p.n],['Starts',p=>p.start],['Covers',p=>p.cover],['Millis',p=>p.ms]])
  assert.deepEqual(seq(key),previews.map(fn));
 assert(cs.includes('MotionBytes = '+raw.length+';'));
 console.log(JSON.stringify({items:previews.length,frames:count,minUniqueRatio:least,archive:raw.length,peakBytes:peak}));
})().catch(e=>{console.error(e);process.exitCode=1});
