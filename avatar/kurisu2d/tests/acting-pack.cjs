'use strict';
const assert=require('node:assert/strict');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const root=join(__dirname,'..');
const read=name=>readFileSync(join(root,name),'utf8');
const parts=['face','wardrobe','pose-hips','hands','character','motion','attention','gait','turn-head',
  'turn-body','stroll','walk-controller','stage']
  .map(name=>read(name+'.js'));
const desktop=read('../../desktop/Stage.cs');
const reports=[];
for(const [file,name,images] of [['bundle.js','Original',67],['../../desktop/actor-baked.js','Atlas',8]]){
  const bundle=read(file);
  const bytes=Buffer.byteLength(bundle),sha256=createHash('sha256').update(bundle).digest('hex').toUpperCase();
  new Function(bundle);
  assert.equal(bundle.match(/data:image\/png;base64,/g)?.length,images);
  assert(!/makeWalkLayers\(|makeSideArt\(|art\.(?:profile|quarter)\b/.test(bundle),
    'discrete turn sheets must stay out of runtime motion');
  if(name==='Atlas'){
    // At desktop size, a hand texel covers a fraction of a screen pixel.
    // Keep neighbouring rectangles out of Chromium's downsampling footprint.
    const rects=Object.values(JSON.parse(bundle.match(/const layout=(\{[^\n]+\});/)[1]));
    assert.equal(rects.length,62);
    for(const [i,a] of rects.entries()){
      assert(a.sx>=12&&a.sy>=18&&a.sx+a.w<=500,'source trim intersects art');
      for(const b of rects.slice(i+1))if(a.page===b.page){
        assert(a.x+a.w+20<=b.x||b.x+b.w+20<=a.x||a.y+a.h+20<=b.y||b.y+b.h+20<=a.y,
          'the baked atlas needs a wider transparent gutter');
      }
    }
  }
  const source=name==='Original'?parts:parts.slice(5);
  assert(bundle.endsWith(source.join(';\n')+';\n})()'),file+' is out of date');
  if(process.argv.includes('--host')){
    assert(desktop.includes('Reviewed'+name+'="'+sha256+'"'),'desktop digest mismatch '+name);
    assert(desktop.includes((name==='Original'?'original.Length!=':'atlas.Length==')+bytes),'desktop length mismatch '+name);
  }
  reports.push({file,bytes,sha256});
}
console.log(JSON.stringify({pass:true,host:process.argv.includes('--host'),reports}));
