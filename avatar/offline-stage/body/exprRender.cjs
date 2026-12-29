const fs=require('fs'),path=require('path');
process.chdir(__dirname);
const modules=process.env.BODY_MODULES || path.resolve(__dirname,'../../../node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const source=path.resolve('../../kurisu3d');
const dir=path.resolve('work/expression');
fs.mkdirSync(dir,{recursive:true});
process.env.TMP=process.env.TEMP=dir;
const args=process.argv.slice(2);
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{
 const page=await browser.newPage({offline:true});
 await page.addScriptTag({path:path.join(source,'runtime/lab.js')});
 for(const filename of ['scene.js','extraScene.js']){
   const input=fs.readFileSync(filename,'utf8')
     .replace('window.frame=(clip,i)=>','window.frame=(clip,i,part)=>')
     .replace('rig.update(p,0);',"if(part==='eye') p.blink=1; if(part==='mouth'){p.mouth=1;p.round=.14;} rig.update(p,0);")
     .replace('renderer.domElement.toDataURL()',"(function(){const c=document.createElement('canvas');c.width=480;c.height=560;c.getContext('2d').drawImage(renderer.domElement,-240,0);return c.toDataURL()})()");
   const code=require(path.join(modules,'esbuild')).buildSync({
      stdin:{contents:input,resolveDir:__dirname},bundle:true,write:false,nodePaths:[modules],minify:true
   }).outputFiles[0].text;
   await page.addScriptTag({content:code});
   const {counts}=await page.evaluate(()=>window.start());
   for(const [clip,count] of Object.entries(counts)){
     if(!args.includes(clip))continue;
     for(let i=0;i<count;i++)for(const part of ['eye','mouth']){
       const png=await page.evaluate(a=>window.frame(...a).png,[clip,i,part]);
       fs.writeFileSync(path.join(dir,clip+i+part+'.png'),Buffer.from(png.split(',')[1],'base64'));
     }
     console.log(clip,count);
   }
 }
 }finally{await browser.close()}
})();
