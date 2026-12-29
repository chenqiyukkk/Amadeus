'use strict';
// A single script keeps file:/// offline, and gives all PNG cutouts the same
// origin on Chromium. The input artwork is read-only and remains in its pack.
const fs = require('node:fs');
const { join } = require('node:path');
const { createHash } = require('node:crypto');
const pack = join(__dirname, '../../art-review/Kurisu-2D');
const hashes = JSON.parse(fs.readFileSync(join(pack,'manifest.json'),'utf8').replace(/^\uFEFF/,'')).sha256;
const sources = {
  front:'portrait/front.png',folded:'portrait/folded-arms.png',
  uniform:'references/tv/tv-02-lab-front.png',
  mouth:'art/mouth.png',
  jacket:'art/jacket.png',
};
const images={};
for (const [key,path] of Object.entries(sources)){
  const bytes = fs.readFileSync(join(pack,path));
  const expected=hashes[path];
  if (createHash('sha256').update(bytes).digest('hex')!==expected) throw Error('Source changed '+path);
  images[key]='data:image/png;base64,' + bytes.toString('base64');
}
const trial=process.argv.includes('--trial');
if(trial&&!process.argv.includes('--stage'))throw Error('Trial artwork requires --stage');
const clips=require('./hand-pack.cjs')(images,{trial});
const stage=process.argv.includes('--stage');
// Every frame from standby through profile is built by the same stage.
// The historical quarter and side sheets are references for isolated studies.
const modules=['face','wardrobe','pose-hips','hands','character','motion','attention','gait',
  'turn-head','turn-body','stroll','walk-controller','stage'];
const js=modules.map(name=>fs.readFileSync(join(__dirname,name+'.js'),'utf8'));
const bundle=["'use strict'","(() => {","const sourceImages="+JSON.stringify(images),"const handCels="+JSON.stringify(clips),...js,"})()"].join(';\n');
new Function(bundle); // compile, never execute the DOM renderer in Node
const dir = stage ? join(__dirname,'preview','_stage') : __dirname;
fs.mkdirSync(dir,{recursive:true});
if(dir!==__dirname)for(const name of ['index.html','style.css'])fs.copyFileSync(join(__dirname,name),join(dir,name));
fs.writeFileSync(join(dir,'bundle.js'),bundle);
console.log(Object.keys(images).length+' embedded PNGs, '+Buffer.byteLength(bundle)+' bytes');
