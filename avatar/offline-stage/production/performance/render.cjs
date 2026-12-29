const fs=require('fs'),path=require('path');
process.chdir(__dirname);
const project=process.env.AMADEUS_ROOT||path.resolve(__dirname,'../../../..');
const geometry=process.env.AMADEUS_GEOMETRY||__dirname;
const modules=process.env.BODY_MODULES||path.resolve(__dirname,'../node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const runtime=path.join(project,'avatar/kurisu3d/runtime/lab.js');
const code=require(path.join(modules,'esbuild')).buildSync({entryPoints:['lens.js'],bundle:true,write:false,nodePaths:[modules],alias:{bones:path.join(project,'avatar/kurisu3d/src')},minify:true}).outputFiles[0].text;
const mode=process.argv[2]||'test',out=process.argv[3]||'test';
const bin=f=>fs.readFileSync(f).toString('base64'),str=f=>fs.readFileSync(f,'utf8');
function staticInk(shader){
  // A static texture is observed from either side in Blender. The dynamic
  // shader reconstructs longitude from the projected horizontal coordinate,
  // which folds over at each temple if the camera is frozen at 0 degrees.
  // Store the same ellipsoidal longitude on both the cap and the roots.
  const projection=/float\s+a\s*=\s*asin\(clamp\(line\/max\(2\.,length\(ellipse\)\)[^;]*;/;
  const patch=[
    'if(form==1 || form==2 || form==3){',
    '  float longitude=atan((comb.x+7.)/w,(comb.z-22.)/r);',
    '  float viewAngle=-sign(comb.x+7.)*1.44513262;',
    '  vec2 nearAxis=vec2(cos(viewAngle),sin(viewAngle));',
    '  vec2 nearEllipse=nearAxis*vec2(w,r);',
    '  float along=dot(vec2(comb.x+7.,comb.z-22.),nearAxis);',
    '  float nearA=asin(clamp(along/max(2.,length(nearEllipse)),-.9999,.9999))-atan(nearEllipse.y,nearEllipse.x);',
    '  a=mix(a,nearA,smoothstep(.33,.81,abs(longitude)));',
    '  a=mix(a,longitude,smoothstep(2.17,2.61,abs(longitude)));',
    '}'
  ].join('\n');
  // The final stage adds a frontal stripe across overlapping temple locks.
  // When a map is viewed from the side it must fade on the actual scalp,
  // otherwise the same stripe runs horizontally over the exposed ear.
  const frontMask=/float\s+natural\s*=\s*1\.-smoothstep\(\.076,\.677,abs\(yaw\)\);/;
  return shader.replace(projection,match=>match+'\n'+patch)
    .replace(frontMask,match=>match+'\n  natural*=1.-smoothstep(.46,.93,abs(atan(comb.x+7.,comb.z-22.)));')
    .replace('float hemi=1.-smoothstep(.024,.241,abs(yaw));',m=>m+'\n     hemi*=1.-smoothstep(.38,.63,abs(atan(comb.x+7.,comb.z-22.)));');
}
fs.mkdirSync(out,{recursive:true});
(async()=>{
 let browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--disable-background-networking','--mute-audio']});
 try{
  const page=await browser.newPage({offline:true});const errors=[];
  page.on('console',m=>{if(m.type()==='error'){errors.push(m.text());console.log(m.text().slice(0,1200))}});
  page.on('pageerror',e=>errors.push(e.message));
  await page.addScriptTag({path:runtime});await page.addScriptTag({content:code});
  const info=await page.evaluate(data=>createRig(data),{classic:!!process.env.CLASSIC,geometry:bin(path.join(geometry,'volume.bin')),portrait:'data:image/png;base64,'+bin(path.join(project,'art-review/Kurisu-2D/portrait/front.png')),sideImage:'data:image/png;base64,'+bin(path.join(project,'art-review/Kurisu-2D/art/head.png')),meta:JSON.parse(str(path.join(geometry,'volume.json'))),vs:str('vertex.glsl'),fs:mode==='material'?staticInk(str('paint.glsl')):str(process.env.DEBUG_PAINT||'paint.glsl')});
  console.log('Rig origin, components:',info);
  const prev=path.join(out,'projection.json');
  const plant=fs.existsSync(prev)?JSON.parse(str(prev)):{};const snap=async(name,pose)=>{
    const [data,state]=await page.evaluate(d=>[render(d),window.plant],pose);plant[name]=state;
    if(errors.length)throw Error(errors[0].slice(-600));
    fs.writeFileSync(path.join(out,name+'.png'),Buffer.from(data.split(',')[1],'base64'));
  };
  if(mode==='material'){
    for(const [idx,part] of JSON.parse(str(path.join(geometry,'volume.json'))).entries()){
      const width=part.kind===0?2048:part.kind===1||part.kind===2?1536:256;
      const height=part.kind===0||part.kind===1?1200:part.kind===2?1800:part.kind===4?320:960;
      const png=await page.evaluate(d=>bake(...d),[part.name,width,height]);
      fs.writeFileSync(path.join(out,idx+'.png'),Buffer.from(png.split(',')[1],'base64'));
    }
    if(errors.length)throw Error(errors[0]);console.log('baked surface textures');
  }else if(mode==='test'||mode==='sheet'){
    for(const a of [0,35,66,90,-45,-84,...(mode==='sheet'?[15,25,50,73,80,-15,-35,-58,-69,-90]:[])]){
      await snap('head'+a,{yaw:a*.75,look:a,width:606,height:710,sample:2});
    }
    for(const a of [0,45,90,-90])await snap('suit'+a,{frame:'full',yaw:a,look:a*.89,width:470,height:880,sample:2});
    await snap('ink',{width:1024,height:1360,meter:1/.00036,top:1.606,sample:1});
  }else{
    const list=JSON.parse(str(mode));
    for(let i=0;i<list.length;i++){
      const [name,pose]=list[i];if(!plant[name]||!fs.existsSync(path.join(out,name+'.png')))await snap(name,pose);
      if(i%24===0)console.log(i,name);
    }
  }
 fs.writeFileSync(path.join(out,'projection.json'),JSON.stringify(plant));
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
