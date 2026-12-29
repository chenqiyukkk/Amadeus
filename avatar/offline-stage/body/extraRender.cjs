const fs=require('fs'),path=require('path');
process.chdir(__dirname);
const modules=process.env.BODY_MODULES || path.resolve(__dirname,'../../../node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const source=path.resolve('../../kurisu3d');
const code=require(path.join(modules,'esbuild')).buildSync({
  entryPoints:['extraScene.js'],bundle:true,write:false,nodePaths:[modules],minify:true
}).outputFiles[0].text;
const dir=path.resolve('work/extra');
fs.mkdirSync(dir,{recursive:true});
process.env.TMP=process.env.TEMP=dir;
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{
 const page=await browser.newPage({offline:true});
 page.on('console',m=>{if(m.type()==='error')console.log(m.text())});
 await page.addScriptTag({path:path.join(source,'runtime/lab.js')});
 await page.addScriptTag({content:code});
 const info=await page.evaluate(()=>window.start());
 const probe=process.argv.includes('--probe');
 for(const [clip,count] of Object.entries(info.counts)){
   if(process.argv.length>2&&!probe&&!process.argv.includes(clip))continue;
   const data=[];
   for(const i of probe?[0,...[.2,.33,.5,.66,.8].map(f=>Math.round(f*(count-1))),count-1]:Array.from({length:count},(_,i)=>i)){
     const {png,...meta}=await page.evaluate(([c,i])=>window.frame(c,i),[clip,i]);
     fs.writeFileSync('work/extra/'+clip+i+'.png',Buffer.from(png.split(',')[1],'base64'));
     data.push(meta);
   }
   console.log(clip,count,data[Math.floor(data.length/2)]);
   if(!probe)fs.writeFileSync('work/extra/'+clip+'.json',JSON.stringify({info,data}));
 }
 }finally{await browser.close()}
})();

