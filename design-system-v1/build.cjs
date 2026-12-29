'use strict';
const fs=require('node:fs'),path=require('node:path');
const read=name=>fs.readFileSync(path.join(__dirname,name),'utf8').replace(/\r\n/g,'\n');
const dir=path.join(__dirname,'dist');
const css=['tokens.css','controls.css'].map(read).join('\n');
const body=['icons.js','panels.js','controls.js','native.js'].map(read).join('\n');
const js=read('geometry.js')+'\n;(()=>{\n"use strict";\nconst sheet='+JSON.stringify(css)+';\n'+body+'\n})();\n';
new (require('node:vm').Script)(js);
fs.mkdirSync(dir,{recursive:true});
for(const [name,data] of Object.entries({'amadeus-glass.inject.js':js,'surface.html':read('surface.html')})) {
  fs.writeFileSync(path.join(dir,name),data);
  console.log('dist/'+name,Buffer.byteLength(data),'bytes');
}
