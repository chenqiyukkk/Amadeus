'use strict';
const fs=require('node:fs'),path=require('node:path');
const dir=__dirname,out=path.join(dir,'out');
fs.mkdirSync(out,{recursive:true});
const read=file=>fs.readFileSync(path.join(dir,file),'utf8').replace(/^\uFEFF/,'');
const css='window.OrbitStyles='+JSON.stringify(read('orbit.css'))+';';
const injected=[css,read('pointers.js'),read('layout.js'),read('orbit.js')].join('\n');
fs.writeFileSync(path.join(out,'orbit.inject.js'),injected);
if(process.argv.includes('--host-only')) return;
// Read the supplied project artwork in place. No new art, network dependency
// or writes to the existing avatar, desktop or modelling packages.
const base='../avatar/kurisu2d/';
const pack=path.join(dir,'../art-review/Kurisu-2D');
const hashes=JSON.parse(fs.readFileSync(path.join(pack,'manifest.json'),'utf8').replace(/^\uFEFF/, '')).sha256;
const imgs={};
for(const [key,leaf] of Object.entries({front:'portrait/front.png',folded:'portrait/folded-arms.png',
  uniform:'references/tv/tv-02-lab-front.png',hands:'art/hands.png',mouth:'art/mouth.png'})) {
  const bytes=fs.readFileSync(path.join(pack,leaf));
  if(require('node:crypto').createHash('sha256').update(bytes).digest('hex')!==hashes[leaf])
    throw Error('Unexpected project asset: '+leaf);
  imgs[key]='data:image/png;base64,'+bytes.toString('base64');
}
const modules=['face','hands','character','motion','attention','stage'].map(m=>read(base+m+'.js'));
fs.writeFileSync(path.join(out,'bundle.js'),["'use strict'","(() => {","const sourceImages="+JSON.stringify(imgs),...modules,"})()"].join(';\n'));
const fixtures = JSON.parse(read('native/out/icons.json'));
fs.writeFileSync(path.join(out,'fixture.js'),css+'\nwindow.OrbitFixture='+JSON.stringify(fixtures)+';');
