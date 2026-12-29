const fs=require('fs'),path=require('path');
process.chdir(__dirname);
const modules=process.env.BODY_MODULES || path.resolve(__dirname,'../../../../node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const code=require(path.join(modules,'esbuild')).buildSync({
 entryPoints:['testScene.js'],bundle:true,write:false,nodePaths:[modules],minify:true
}).outputFiles[0].text;
process.env.TMP=process.env.TEMP=__dirname;
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking']});
 try{
 const page=await browser.newPage({offline:true});
 let errors=0;
 page.on('console',m=>{if(m.type()==='error')errors++; if(m.type()!=='warning')console.log(m.text())});
 await page.addScriptTag({path:path.resolve('../../../kurisu3d/runtime/lab.js')});
 await page.addScriptTag({content:code});
 const images=await page.evaluate(()=>window.test());
 if(errors)throw Error('WebGL errors');
 images.forEach((png,i)=>fs.writeFileSync(i===6?'check.png':i===7?'sequence.png':'view'+i+'.png',Buffer.from(png,'base64')));
 }finally{await browser.close()}
})();
