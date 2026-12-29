'use strict';
// Bake only preview data: static garment ink, small expression regions and
// five editable model-space head poses. No external requests or display windows.
const {fs,path,stage,work,project,dep,check,cache,report,text,json,signature}=require('./shared.cjs');
const {chromium}=dep('playwright-core');
const eyes=[{},{smile:.84},{blink:.54},{blink:1},{wink:1,smile:.72},{wink:-1,smile:.86},
  {surprise:.91},{brow:-.69},{glance:-.9},{glance:.9},{down:.82},{down:-.86},
  {blink:1,smile:.79},{squint:.84,smile:.72},{wink:.56,smile:.54},{wink:-.56,smile:.54}];
const lips=[{},{smile:.46},{smile:.87},{open:.33,smile:.25},{open:.76,smile:.81},{smile:-.64},{open:.94,smile:-.42},{open:.9,surprise:1,smile:-.32}];
const angles=[0,-22,22,-44,44,-64,64,-82.8,82.8];
function sampleGuides(vertex){
  const list=[];
  for(const [axis,steps] of [['Hair pitch',[-14,17,34]],['Hair roll',[-14,14]]]){
    for(const value of steps){
      const x=value*Math.PI/180,c=Math.cos(x),s=Math.sin(x),pitch=axis==='Hair pitch';
      const torso=pitch?[1,0,0,0,c,s,0,-s,c]:[c,s,0,-s,c,0,0,0,1];
      const gravity=pitch?[x,0,0,0]:[0,x,0,0];
      list.push({axis,value,torso,gravity});
    }
  }
  list.push({axis:'Fringe lag',value:.30,swing:[.30,0,0,0],signed:true});
  if(/\bgroom\.x/.test(vertex)){
    ['Fringe press','Temple press','Lock lift','Tip lift'].forEach((axis,i)=>{
      list.push({axis,value:1,groom:[0,1,2,3].map(j=>Number(i===j)),signed:true});
    });
  }
  return list;
}
for(const yaw of [-44,44,-82.8,82.8]){
  eyes.push({yaw,glance:Math.sign(yaw)*.92});lips.push({yaw});
}
eyes.push({blush:.65},{blush:.6,wink:1,smile:.75},{blush:1,brow:.39},{blink:1,smile:.83,blush:.84});
for(const yaw of [-22,22,-64,64]){
  eyes.push({yaw,glance:Math.sign(yaw)*(Math.abs(yaw)>30?.93:.73)});lips.push({yaw});
}
const atlases=[
  {name:'Eyes',w:884,h:418,cols:4,rows:7,rect:[.239,.221,.761,.645],inside:[.248,.247,.752,.619],states:eyes},
  {name:'Mouth',w:564,h:284,cols:4,rows:4,rect:[.333,.578,.667,.9],inside:[.347,.619,.653,.881],states:lips}
];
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
    .replace(frontMask,match=>match+'\n  natural*=1.-smoothstep(.46,.93,abs(atan(comb.x+7.,comb.z-22.)));');
}
function layout(o){
  // Project each triangle onto its most frontal material-space plane.
  // Signed axes are one based. The UV calculation in assemble.py uses the
  // same six right-handed frames and the same inset within each tile.
  const density=({1:1670,2:2020,3:1800,4:1072,5:2280,6:2900,7:1700,8:1550,9:1350,10:1800,11:3050,12:2150,
      13:2900,14:1550,15:2300,16:3200,17:1800,18:4000,19:1350,20:1890,21:2020,22:3630,23:2010,24:1700,
      25:2490,26:4200,27:2380,28:1130,29:1970,30:3900,32:3500,33:3650,34:3150})[o.kind]||1650;
  const edge=5,d=o.hi.map((a,i)=>Math.max(a-o.lo[i],1e-6));
  const [x,y,z]=d.map(a=>Math.min(1910,Math.max(26,Math.ceil(a*density)))+edge*2);
  const center=d.map((a,i)=>a*.5+o.lo[i]);
  const tiles=[
    [1,2,3,0,0,x,y],[-1,2,-3,x,0,x,y],
    [-3,2,1,2*x,0,z,y],[3,2,-1,2*x+z,0,z,y],
    [1,-3,2,0,y,x,z],[1,3,-2,x,y,x,z]];
  return {d,center,edge,w:2*(x+z),h:y+z,tiles};
}
const palettes=['ebecee','eeeef0','edeef0','edddcf','282125','3c3030','771c2a','45343c','211a21','bdbdc6','241e20','731627','ccaaa0','e1dce7','b0abb8','edeaf1','eeeef0',
  '414c27','ebeaf3','2a2325','dfdfea','be9f79','d6cabf','201d24','201c24','89182a','3c3d5d','b99470','3d3234','decfc2','b9bbd5','dad9dc','9c2030','901a2a','e8e7ec'];
const colour=k=>palettes[k].match(/../g).map(h=>parseInt(h,16)/255);
async function launchPage(page,rig,info){
  const file=f=>path.join(stage,f),b64=f=>fs.readFileSync(f).toString('base64');
  const originalInk=text(file('paint.glsl')),ink=staticInk(originalInk);
  const q=await page.evaluate(async config=>{
    const canvas=document.createElement('canvas');
    const gl=canvas.getContext('webgl2',{alpha:false,preserveDrawingBuffer:true,antialias:false,depth:true});
    if(!gl)throw Error('WebGL 2 support required for baking the Blender maps');
    const bytes=s=>Uint8Array.from(atob(s),c=>c.charCodeAt(0));
    const binary=a=>{
      const b=new Uint8Array(a.buffer,a.byteOffset,a.byteLength),x=[];
      for(let i=0;i<b.length;i+=24576)x.push(String.fromCharCode(...b.subarray(i,i+24576)));
      return btoa(x.join(''));
    };
    const error=label=>{const e=gl.getError();if(e!==gl.NO_ERROR)throw Error(label+' WebGL error '+e)};
    const source='#version 300 es\nprecision highp float;\nprecision highp int;\n';
    const vsHead=source+'#define varying out\n';
    const fsHead=source+'#define varying in\n#define texture2D texture\nout vec4 pigment;\n#define gl_FragColor pigment\n';
    const shader=(type,code)=>{
      const s=gl.createShader(type);
      gl.shaderSource(s,code);gl.compileShader(s);
      if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(s));
      return s;
    };
    const program=(vs,fs,feedback=[])=>{
      const p=gl.createProgram();
      for(const [kind,src] of [[gl.VERTEX_SHADER,vsHead+vs],[gl.FRAGMENT_SHADER,fsHead+fs]]){
        const s=shader(kind,src);gl.attachShader(p,s);gl.deleteShader(s);
      }
      if(feedback.length)gl.transformFeedbackVaryings(p,feedback,gl.INTERLEAVED_ATTRIBS);
      gl.linkProgram(p);
      if(!gl.getProgramParameter(p,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(p));
      return p;
    };
    const bind=(p,name,data,size,stride=0,offset=0)=>{
      const a=gl.getAttribLocation(p,name);
      if(a<0)return;
      gl.enableVertexAttribArray(a);
      gl.vertexAttribPointer(a,size,gl.FLOAT,false,stride,offset);
    };
    const array=(data,kind=gl.ARRAY_BUFFER)=>{
      const b=gl.createBuffer();
      gl.bindBuffer(kind,b);gl.bufferData(kind,data,gl.STATIC_DRAW);return b;
    };
    const loc=(p,k)=>gl.getUniformLocation(p,k),set=(p,k,x)=>gl.uniform1f(loc(p,k),x);
    const shape=program(
      'in vec3 position,normal;in vec2 uv;uniform mat4 modelViewMatrix,projectionMatrix;uniform mat3 normalMatrix;out vec3 rigPoint;\n'+
      config.vertex.replace(/vec4\s+view\s*=\s*modelViewMatrix/,'rigPoint=local;\n   vec4 view=modelViewMatrix'),
      'void main(){gl_FragColor=vec4(1.);}', ['rigPoint']);
    const portrait=program(
      'in vec3 pos,cap;in vec2 uv;uniform vec4 rect;uniform bool roundCap;varying vec3 comb,ref,norm;varying vec2 st;\n'+
      'void main(){comb=roundCap?cap:pos;ref=pos;st=uv;norm=vec3(0.,0.,1.);vec2 q=(uv-rect.xy)/(rect.zw-rect.xy);gl_Position=vec4(2.*q.x-1.,1.-2.*q.y,0.,1.);}',config.ink);
    const cloth=program(
      'in vec3 pos,normal;in vec2 uv;varying vec3 pt,n;varying vec2 tailor;uniform vec3 center,d,u,v,axis;\n'+
      'void main(){pt=pos*1000.;n=normal;tailor=uv;vec3 s=2.*(pos-center)/d;gl_Position=vec4(dot(s,u),dot(s,v),-.95*dot(s,axis),1.);}',config.cloth);
    const head=new Float32Array(bytes(config.volume).buffer),meta=config.meta;
    const geo=meta.find(o=>o.kind===0),index=[];
    for(let j=0;j<geo.nv;j++)for(let i=0;i<geo.nu;i++){
      const a=j*(geo.nu+1)+i,b=a+geo.nu+1;index.push(a,b,a+1,a+1,b,b+1);
    }
    const attachments=[];
    gl.useProgram(portrait);
    for(const [i,name] of ['sheet','sideSheet'].entries()){
      const img=new Image();img.src='data:image/png;base64,'+config[name];await img.decode();
      const t=gl.createTexture();attachments.push(t);
      gl.activeTexture(gl.TEXTURE0+i);gl.bindTexture(gl.TEXTURE_2D,t);
      gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,true);gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);
      gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,img);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);gl.generateMipmap(gl.TEXTURE_2D);
      gl.uniform1i(loc(portrait,name),i);
    }
    const newBuffer=()=>{const vao=gl.createVertexArray();gl.bindVertexArray(vao);return vao};
    const portraitVAO=newBuffer(),headBuf=array(head);
    bind(portrait,'pos',headBuf,3,20,geo.offset);bind(portrait,'uv',headBuf,2,20,geo.offset+12);
    const faceIndex=array(new Uint32Array(index),gl.ELEMENT_ARRAY_BUFFER);
    const shapeVAO=newBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER,headBuf);
    bind(shape,'position',headBuf,3,20);bind(shape,'uv',headBuf,2,20,12);
    const raw=gl.createBuffer(),num=head.length/5;
    gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER,raw);gl.bufferData(gl.TRANSFORM_FEEDBACK_BUFFER,num*12,gl.DYNAMIC_READ);
    const ident=[1,0,0,0,1,0,0,0,1];
    const crownPoints=new Float32Array(num*3);
    let capBuffer;
    const smooth=(a,b,x)=>{const v=Math.max(0,Math.min(1,(x-a)/(b-a)));return v*v*(3-2*v)};
    const registerSide=(degrees,dest)=>{
      for(let v=0,o=0,i=0;v<num;v++,o+=5,i+=3){
        const x=head[o],y=head[o+1],z=head[o+2];
        if(degrees===0){crownPoints[i]=x;crownPoints[i+1]=y;crownPoints[i+2]=z;continue}
        if((x+7)*degrees>=0||y>460)continue;
        const a=Math.abs(Math.atan2((x+7)*1.15,z-22));
        const w=smooth(.25,.71,a)*(1-smooth(2.13,2.73,a))*(1-smooth(309,460,y));
        crownPoints[i]+=w*(dest[i]/.00036-x);
        crownPoints[i+1]+=w*((.213-dest[i+1])/.00036-y);
        crownPoints[i+2]+=w*((dest[i+2]+.010)/.00036-z);
      }
    };
    window.sampleShape=({degrees=0,guide=null})=>{
      gl.bindVertexArray(shapeVAO);gl.useProgram(shape);
      gl.uniformMatrix3fv(loc(shape,'torso'),false,guide?.torso||ident);
      for(const field of ['gravity','swing','groom'])gl.uniform4fv(loc(shape,field),guide?.[field]||[0,0,0,0]);
      set(shape,'yaw',degrees*Math.PI/180);set(shape,'turn',degrees*Math.PI/180);set(shape,'wardrobe',1);
      gl.enable(gl.RASTERIZER_DISCARD);
      gl.bindBufferBase(gl.TRANSFORM_FEEDBACK_BUFFER,0,raw);
      gl.beginTransformFeedback(gl.POINTS);
      for(const o of meta){
        gl.uniform1i(loc(shape,'part'),parseInt(o.name));gl.uniform1i(loc(shape,'form'),o.kind);
        gl.uniform1i(loc(shape,'lining'),o.name.startsWith('17')?1:0);set(shape,'side',o.side);
        gl.drawArrays(gl.POINTS,o.offset/20,(o.nu+1)*(o.nv+1));
      }
      gl.endTransformFeedback();gl.disable(gl.RASTERIZER_DISCARD);
      gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER,raw);
      const dest=new Float32Array(num*3);
      gl.getBufferSubData(gl.TRANSFORM_FEEDBACK_BUFFER,0,dest);gl.bindBufferBase(gl.TRANSFORM_FEEDBACK_BUFFER,0,null);
      gl.bindVertexArray(null);error('Profile '+degrees);
      if(!dest.every(Number.isFinite)||Math.abs(dest[1])<.07)throw Error('Invalid neutral points');
      if(!guide&&(degrees===0||Math.abs(degrees)>80))registerSide(degrees,dest);
      return binary(dest);
    };
    window.expressionAtlas=({w,h,cols,rows,rect,states})=>{
      canvas.width=w*cols;canvas.height=h*rows;
      gl.bindVertexArray(portraitVAO);gl.useProgram(portrait);
      gl.uniform1i(loc(portrait,'roundCap'),0);
      gl.disable(gl.DEPTH_TEST);gl.clearColor(.95,.868,.82,1);gl.clear(gl.COLOR_BUFFER_BIT);
      gl.uniform4fv(loc(portrait,'rect'),rect);gl.uniform1i(loc(portrait,'form'),0);gl.uniform1i(loc(portrait,'part'),1);
      for(const [i,f] of states.entries()){
        gl.viewport(i%cols*w,Math.floor(i/cols)*h,w,h);
        gl.uniform4fv(loc(portrait,'express'),f.express||[f.wink||0,f.open||0,f.smile||0,f.blush||0]);
        gl.uniform4fv(loc(portrait,'affect'),f.affect||[f.surprise||0,f.brow||0,f.squint||0,f.down||0]);
        set(portrait,'blink',f.blink||0);set(portrait,'glance',f.glance||0);
        set(portrait,'yaw',(f.yaw||0)*Math.PI/180);
        gl.drawElements(gl.TRIANGLES,index.length,gl.UNSIGNED_INT,0);
      }
      gl.bindVertexArray(null);error('Face atlas');
      return canvas.toDataURL().split(',')[1];
    };
    window.rootAtlas=({id,w,h})=>{
      const g=meta[id],part=parseInt(g.name);
      canvas.width=w;canvas.height=h;
      const vao=newBuffer(),quad=[];
      gl.useProgram(portrait);
      gl.bindBuffer(gl.ARRAY_BUFFER,headBuf);
      bind(portrait,'pos',headBuf,3,20,g.offset);bind(portrait,'uv',headBuf,2,20,g.offset+12);
      if(!capBuffer)capBuffer=array(crownPoints);
      gl.bindBuffer(gl.ARRAY_BUFFER,capBuffer);
      bind(portrait,'cap',capBuffer,3,12,g.offset/20*12);
      gl.uniform1i(loc(portrait,'roundCap'),1);
      for(let j=0;j<g.nv;j++)for(let i=0;i<g.nu;i++){
        const a=j*(g.nu+1)+i,b=a+g.nu+1;quad.push(a,b,a+1,a+1,b,b+1);
      }
      const ids=array(new Uint32Array(quad),gl.ELEMENT_ARRAY_BUFFER);
      gl.disable(gl.DEPTH_TEST);gl.disable(gl.CULL_FACE);gl.clearColor(.41,.18,.13,1);gl.clear(gl.COLOR_BUFFER_BIT);
      gl.uniform4fv(loc(portrait,'rect'),[0,0,1,1]);gl.uniform1i(loc(portrait,'form'),g.kind);gl.uniform1i(loc(portrait,'part'),part);
      for(const name of ['express','affect','shadowFrame'])gl.uniform4fv(loc(portrait,name),[0,0,0,0]);
      for(const name of ['blink','glance','yaw'])set(portrait,name,0);
      set(portrait,'side',g.side);
      gl.viewport(0,0,w,h);gl.drawElements(gl.TRIANGLES,quad.length,gl.UNSIGNED_INT,0);
      gl.bindVertexArray(null);gl.deleteVertexArray(vao);gl.deleteBuffer(ids);error('Crown '+part);
      return canvas.toDataURL().split(',')[1];
    };
    const axis=i=>[1,2,3].map(k=>Math.abs(i)===k?Math.sign(i):0);
    window.garments=list=>list.map(({o,p,n,t,g,palette,layout})=>{
      const {w,h,tiles,d,edge,center}=layout;
      canvas.width=w;canvas.height=h;
      const vao=newBuffer();gl.useProgram(cloth);
      const b0=array(bytes(p));bind(cloth,'pos',b0,3);
      const b1=array(bytes(n));bind(cloth,'normal',b1,3);
      const b2=array(bytes(t));bind(cloth,'uv',b2,2);
      const b3=array(bytes(g),gl.ELEMENT_ARRAY_BUFFER);
      gl.uniform3fv(loc(cloth,'center'),center);gl.uniform3fv(loc(cloth,'d'),d);gl.uniform1i(loc(cloth,'kind'),o.kind);
      gl.clearColor(...palette,1);gl.clearDepth(1);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
      gl.enable(gl.DEPTH_TEST);gl.depthFunc(gl.LEQUAL);gl.disable(gl.CULL_FACE);
      for(const [u,v,z,X,Y,W,H] of tiles){
        gl.viewport(X+edge,Y+edge,W-2*edge,H-2*edge);
        gl.uniform3fv(loc(cloth,'u'),axis(u));gl.uniform3fv(loc(cloth,'v'),axis(v));gl.uniform3fv(loc(cloth,'axis'),axis(z));
        gl.drawElements(gl.TRIANGLES,o.triangles.count,gl.UNSIGNED_INT,0);
      }
      gl.bindVertexArray(null);error('Cloth '+o.name);
      gl.deleteVertexArray(vao);for(const b of [b0,b1,b2,b3])gl.deleteBuffer(b);
      return canvas.toDataURL().split(',')[1];
    });
    error('Material setup');
    const ext=gl.getExtension('WEBGL_debug_renderer_info');
    return {renderer:ext?gl.getParameter(ext.UNMASKED_RENDERER_WEBGL):'WebGL2',vertices:num,count:meta.length};
  },{
    vertex:text(file('vertex.glsl')),ink,cloth:text(cache('cloth.glsl')),
    volume:b64(file('volume.bin')),meta:json(file('volume.json')),
    sheet:b64(path.join(project,'art-review/Kurisu-2D/portrait/front.png')),sideSheet:b64(path.join(project,'art-review/Kurisu-2D/art/head.png'))
  });
  console.log('Preview paint',q.renderer,q.count,'parts',q.vertices,'vertices');
  info.vertices=q.vertices;
  const positions=fs.openSync(cache('profiles.bin'),'w');
  try{
    for(const a of angles){
      const data=Buffer.from(await page.evaluate(degrees=>sampleShape({degrees}),a),'base64');
      check(data.length===q.vertices*12,'Missing silhouette');fs.writeFileSync(positions,data);
    }
    info.guides=sampleGuides(text(file('vertex.glsl')));
    for(const probe of info.guides){
      const data=Buffer.from(await page.evaluate(guide=>sampleShape({guide}),probe),'base64');
      check(data.length===q.vertices*12,'Missing hair guide '+probe.axis);fs.writeFileSync(positions,data);
    }
  }finally{fs.closeSync(positions)}
  for(const spec of atlases){
    const data=Buffer.from(await page.evaluate(p=>expressionAtlas(p),spec),'base64');
    check(data.length>8000,'Invalid expression '+spec.name);fs.writeFileSync(cache(spec.name+'.png'),data);
  }
  info.crown={};
  if(ink!==originalInk){
    const raw=fs.readFileSync(file('volume.bin'));
    for(const [id,g] of json(file('volume.json')).entries()){
      if(![1,2,3].includes(g.kind))continue;
      let lo=Infinity,hi=-Infinity;
      for(let p=g.offset+4,i=0;i<(g.nu+1)*(g.nv+1);i++,p+=20){
        const y=raw.readFloatLE(p);lo=Math.min(lo,y);hi=Math.max(hi,y);
      }
      if(lo>278)continue;
      const spec=g.kind===1?{id,w:1536,h:1200}:g.kind===2?{id,w:1536,h:1800}:
        {id,w:Math.max(144,Math.min(380,g.nu*11)),h:Math.min(1560,Math.max(432,Math.round((hi-lo)*1.8)))};
      const data=Buffer.from(await page.evaluate(p=>rootAtlas(p),spec),'base64');
      check(data.length>1024,'Invalid crown '+g.name);
      const label='root-'+id+'.png';
      fs.writeFileSync(cache(label),data);info.crown[g.name]=label;
    }
  }
  if(process.argv.includes('--head-only'))return;
  const geo=fs.readFileSync(cache('body.bin'));
  const grab=({offset,count})=>geo.subarray(offset,offset+count*4).toString('base64');
  let batch=[],bytes=0;
  const flush=async()=>{
    if(!batch.length)return;
    const maps=await page.evaluate(x=>garments(x),batch);
    for(const [i,map] of maps.entries()){
      check(map&&map.length>160,'Missing garment ink '+batch[i].o.name);
      fs.writeFileSync(cache(batch[i].file),Buffer.from(map,'base64'));
    }
    batch=[];bytes=0;
  };
  for(const [i,o] of rig.meshes.entries()){
    const pack=layout(o),file='ink-'+i+'.png',palette=colour(o.kind);
    const size=o.triangles.count*4+o.position.count*4*8/3;
    if(batch.length>10||size+bytes>1750000)await flush();
    info.maps.push({layout:pack,file,palette});
    batch.push({o,p:grab(o.position),n:grab(o.normal),t:grab(o.uv),g:grab(o.triangles),layout:pack,file,palette});
    bytes+=size;
  }
  await flush();
}
async function main(){
  const rig=json(cache('rig.json')),inputs=signature();
  check(rig.inputs.hash===inputs.hash,'Run extract.cjs against the current rig first.');
  const dir=cache('.tmp');fs.mkdirSync(dir,{recursive:true});
  const info={hash:inputs.hash,atlases,angles,maps:[]};
  const env={...process.env,TEMP:dir,TMP:dir,TMPDIR:dir,PLAYWRIGHT_BROWSERS_PATH:dir};
  const browser=await chromium.launch({channel:process.env.RIG_BROWSER||'chrome',headless:true,env,args:['--disable-background-networking','--mute-audio','--num-raster-threads=1','--renderer-process-limit=1','--disable-extensions','--disable-sync']});
  try{
    const page=await browser.newPage({offline:true}),errors=[];
    page.on('pageerror',e=>errors.push(e.message));
    page.on('console',m=>{if(m.type()==='error')errors.push(m.text())});
    await launchPage(page,rig,info);
    check(!errors.length,'Preview shader error '+errors.join('\n'));
  }finally{await browser.close()}
  check(signature().hash===inputs.hash,'Source changed during pigment baking.');
  report(cache('pigment.json'),info);
  console.log('Packed preview inputs',info.maps.length,'garments and trims,',atlases.length,'expression sheets,',angles.length,'head shapes');
}
module.exports={main};
if(require.main===module)main().catch(e=>{console.error(e);process.exitCode=1});
