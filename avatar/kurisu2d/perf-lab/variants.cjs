'use strict';
// Default: offline comparison. Serve ../bundle.js for baseline, dist/<name>/bundle.js
// for alternatives, and dist/assets/<key>.png at /assets/<key>.png on the same
// virtual origin. Entry: https://amadeus.invalid/wallpaper.html?view=full&fps=60
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { join } = require('node:path');
const { inflateSync, deflateSync, crc32 } = require('node:zlib');
const { createHash } = require('node:crypto');
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const baseline = fs.readFileSync(join(__dirname, '..', 'bundle.js'), 'utf8');
const header = /^('use strict';\n\(\(\) => \{\n?;\nconst sourceImages=)(\{[^\n]+\})(;\nconst handCels=(\{[^\n]+\});\n)/.exec(baseline);
assert(header, 'Unknown bundle layout');
const images = JSON.parse(header[2]), clips = JSON.parse(header[4]);
const body = baseline.slice(header[0].length);
const wrists = Array.from({ length: 62 }, (_, i) => 'wrist' + i);
const bodyKeys=['front','folded','uniform','mouth','jacket'];
assert.deepEqual(Object.keys(images), [...bodyKeys, ...wrists]);
assert.deepEqual(Object.keys(clips), ['point_up','point_down','offer_up','offer_down','wave_up','wave_down']);
assert.deepEqual([...new Set(Object.values(clips).flat().map(c => c.name))], wrists);
for (const clip of Object.values(clips)) {
  assert.equal(clip.length, 12);
  assert(clip.every((c,i) => c.end > (clip[i-1]?.end || 0)) && clip.at(-1).end === 1);
}

const files = {}, urls = {};
for (const [key, uri] of Object.entries(images)) {
  const prefix = 'data:image/png;base64,';
  const png = Buffer.from(uri.slice(prefix.length), 'base64');
  assert.equal(prefix + png.toString('base64'), uri, key);
  assert.equal(png.subarray(0,8).toString('hex'), '89504e470d0a1a0a');
  files[key] = png;
  urls[key] = 'assets/' + key + '.png';
}

// The reviewed RGBA cells use PNG Up filtering exclusively. Work only on
// those PNGs and reject any unhandled metadata, format or filter change.
function decode(png,width,height) {
  const chunks = [], stride = 4*width+1;
  assert.equal(png.subarray(0,8).toString('hex'), '89504e470d0a1a0a');
  assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20), ...png.subarray(24,29)],
    [width,height,8,6,0,0,0]);
  for (let i=8; i<png.length;) {
    const n = png.readUInt32BE(i);
    assert(i+n+12 <= png.length);
    const type = png.toString('ascii',i+4,i+8);
    assert.equal(crc32(png.subarray(i+4,i+8+n)),png.readUInt32BE(i+8+n),'PNG checksum '+type);
    if (type === 'IDAT') chunks.push(png.subarray(i+8,i+8+n));
    else assert((type==='IHDR' && i===8 && n===13) || (type==='IEND' && i+12===png.length && n===0));
    i += n+12;
  }
  const rows = inflateSync(Buffer.concat(chunks), { maxOutputLength: stride*height });
  assert.equal(rows.length, stride*height);
  for (let row=0; row<rows.length; row+=stride) {
    assert.equal(rows[row],2,'Expected PNG Up filter');
    if (row) for (let p=row+1; p<row+stride; p++) rows[p] += rows[p-stride];
  }
  return rows;
}

// Keep the original renderer's source rectangle ending at y=434, not y=512.
const pixels = new Map();
function bounds(key) {
  const rows = decode(files[key],512,512);
  pixels.set(key,rows);
  let left = 512, right = -1, top = 434;
  for (let y=0; y<434; y++) {
    const row = 2049*y;
    for (let x=0; x<512; x++) {
      if (!rows[row+4*x+4]) continue;
      left = Math.min(left,x); right = Math.max(right,x); top = Math.min(top,y);
    }
    if (y === 420) assert(rows[row+4*256+4] > 0, 'Missing wrist anchor ' + key);
  }
  // Preserve transparent samples near the outline, in addition to page gutters.
  assert(left>=3 && right<=508 && top>=3);
  return { key, sx:left-3, sy:top-3, w:right-left+7, h:434-top+3 };
}

// Keep a wide, transparent gutter between cells. Mipmaps spanning an entire
// atlas can otherwise leak a row from the previous sprite at desktop scale.
const gutter=12,gap=2*gutter;
const pages = [], rects = {};
for (const cell of wrists.map(bounds).sort((a,b) => b.h-a.h || b.w-a.w)) {
  const { key, sx, sy, w, h } = cell;
  assert(sx>=12 && sy>=18 && sx+w<=500,'Original hand margins changed '+key);
  let shelf = pages.flatMap(p=>p.rows).find(r=>r.used+w+gap<=1536);
  if (!shelf) {
    let page = pages.find(p=>p.h+h+gap<=2048);
    if (!page) {
      page = { id:pages.length, w:0, h:0, rows:[] };
      pages.push(page);
    }
    shelf = { id:page.id, y:page.h, used:0, height:h+gap };
    page.rows.push(shelf);
    page.h += shelf.height;
  }
  assert(h+gap<=shelf.height);
  rects[key] = { page:shelf.id, x:shelf.used+gutter, y:shelf.y+gutter, sx, sy, w, h };
  shelf.used += w+gap;
  pages[shelf.id].w = Math.max(pages[shelf.id].w, shelf.used);
}
const sizes = pages.map(({w,h})=>[w,h]);
const cells = Object.values(rects);
for (const [i,a] of cells.entries()) {
  const [w,h] = sizes[a.page];
  assert(a.x>=gutter && a.y>=gutter && a.x+a.w+gutter<=w && a.y+a.h+gutter<=h);
  assert(a.sx>=0 && a.sy>=0 && a.sx+a.w<=512 && a.sy+a.h<=434);
  assert(a.sx<=256 && a.sy<=420 && a.sx+a.w>256 && a.sy+a.h>420);
  for (const b of cells.slice(i+1)) if (a.page===b.page) {
    assert(a.x+a.w+gap<=b.x || b.x+b.w+gap<=a.x || a.y+a.h+gap<=b.y || b.y+b.h+gap<=a.y);
  }
}
const packedPixels = sizes.reduce((n,[w,h])=>n+w*h,0);
const originalPixels = 4*4*518*4*440;
assert(packedPixels < originalPixels * .6);

function chunk(type,data) {
  const out = Buffer.alloc(12+data.length);
  out.writeUInt32BE(data.length,0);
  out.write(type,4,4,'ascii');
  data.copy(out,8);
  out.writeUInt32BE(crc32(out.subarray(4,-4)),out.length-4);
  return out;
}

// Build a lossless page without consulting a browser, scaling the artwork or
// applying premultiplication. Reverse row order keeps the previous row intact.
function bakePage(page) {
  const [width,height] = sizes[page], stride = 4*width+1;
  const rows = Buffer.alloc(stride*height);
  const entries = Object.entries(rects).filter(([,r])=>r.page===page);
  for (const [key,{x,y,sx,sy,w,h}] of entries) {
    const source = pixels.get(key);
    for (let i=0; i<h; i++) {
      const offset = (sy+i)*2049+1+sx*4;
      source.copy(rows,(y+i)*stride+1+x*4,offset,offset+w*4);
    }
  }
  for (let row=rows.length-stride; row>=0; row-=stride) {
    rows[row] = 2;
    if (row) for (let p=row+1; p<row+stride; p++) rows[p] -= rows[p-stride];
  }
  const ihdr = Buffer.from(files.wrist0.subarray(16,29));
  ihdr.writeUInt32BE(width,0);
  ihdr.writeUInt32BE(height,4);
  const png = Buffer.concat([files.wrist0.subarray(0,8),chunk('IHDR',ihdr),
    chunk('IDAT',deflateSync(rows,{level:9})),chunk('IEND',Buffer.alloc(0))]);
  // Reconstruct the full sampled rectangle including the discarded margins.
  const decoded = decode(png,width,height);
  const restored = Buffer.alloc(2049*434);
  for (const [key,{x,y,sx,sy,w,h}] of entries) {
    restored.fill(0);
    for (let row=0; row<restored.length; row+=2049) restored[row]=2;
    for (let i=0; i<h; i++) {
      const offset = (y+i)*stride+1+x*4;
      decoded.copy(restored,(sy+i)*2049+1+sx*4,offset,offset+w*4);
    }
    assert(restored.equals(pixels.get(key).subarray(0,restored.length)),key+' changed in baked page');
    pixels.delete(key);
  }
  return 'data:image/png;base64,'+png.toString('base64');
}

function once(code, needle, replacement) {
  const i = code.indexOf(needle);
  assert(i>=0 && i===code.lastIndexOf(needle), 'Expected exactly one ' + needle.slice(0,65));
  return code.slice(0,i) + replacement + code.slice(i+needle.length);
}

// Only replace atlas creation and the corresponding source/destination rects.
// In particular the original clip selection and wrist transform stay intact.
const oldCache = body.match(/    const sprites=new Map\(\),pages=\[\];[\s\S]+?throw Error\('Incomplete wrist atlas'\);/);
assert(oldCache && oldCache[0].includes('page.width=4*518;page.height=4*440;') &&
  oldCache[0].includes('ctx.drawImage(art[name],0,0,512,434,x,y,512,434)'));
const cache = [
  '    const layout='+JSON.stringify(rects)+';',
  '    const pages='+JSON.stringify(sizes)+'.map(([w,h])=>{',
  "      const layer=document.createElement('canvas');layer.width=w;layer.height=h;",
  "      return layer.getContext('2d');",
  '    });',
  '    const sprites=new Map(),checks=[];',
  '    for(const [name,rect] of Object.entries(layout)){',
  '      const {page,x,y,sx,sy,w,h}=rect,ctx=pages[page];',
  '      ctx.drawImage(art[name],sx,sy,w,h,x,y,w,h);',
  '      sprites.set(name,{layer:ctx.canvas,...rect});',
  '      checks[page]??=[x+256-sx,y+420-sy];',
  '      delete art[name];',
  '    }',
  '    pages.forEach((ctx,i)=>{',
  "      if(!ctx.getImageData(...checks[i],1,1).data[3])throw Error('Incomplete wrist atlas');",
  '    });',
].join('\n');
const atlas = once(once(body, oldCache[0], cache),
  'g.drawImage(img.layer,img.x+12,img.y+18,488,416,-244,-402,488,416);',
  'g.drawImage(img.layer,img.x,img.y,img.w,img.h,img.sx-256,img.sy-420,img.w,img.h);');

// The mouth reads just five small regions. Copy the original surrounding pixels
// too, keeping the interpolation samples on all four edges of each vowel.
const mouthCache = [
  "    const lips=document.createElement('canvas'),pad=8;",
  '    const vowels=structuredClone(originalVowels),cells=Object.values(vowels);',
  '    lips.width=cells.reduce((n,c)=>n+c[2]+2*pad,0);',
  '    lips.height=Math.max(...cells.map(c=>c[3]))+2*pad;',
  "    const ink=lips.getContext('2d',{willReadFrequently:true});",
  '    let offset=0;',
  '    for(const cell of cells){',
  '      const [x,y,w,h]=cell;',
  '      ink.drawImage(mouthImage,x-pad,y-pad,w+2*pad,h+2*pad,offset,0,w+2*pad,h+2*pad);',
  '      cell[0]=offset+pad;cell[1]=pad;offset+=w+2*pad;',
  '    }',
  '    mouthImage=lips;',
].join('\n');
const faceStart = '  window.makeFace = function makeFace(frontImage, mouthImage) {';
let compact = once(atlas, faceStart, faceStart+'\n'+mouthCache);
// Keep a fresh vowel table per face and avoid mutating shared source coordinates.
compact = once(compact, 'const vowels = {', 'const originalVowels = {');
compact = once(compact, 'function mouth(c, front, sheet, p, smile, think) {',
  'function mouth(c, front, sheet, p, smile, think, vowels) {');
compact = once(compact, 'mouth(ctx, frontImage, mouthImage, p, smile, think);',
  'mouth(ctx, frontImage, mouthImage, p, smile, think, vowels);');

// Only the lower 422x1180 region of the uniform participates in the fixed
// lower-body composite. Keep all per-pixel operations at their original scale.
compact = once(compact, 'under.width=uniform.width;under.height=uniform.height;',
  'under.width=422;under.height=1180;under.cropX=287;under.cropY=700;');
compact = once(compact, 'ink.drawImage(uniform,0,0);', 'ink.drawImage(uniform,-287,-700);');
compact = once(compact, 'ink.getImageData(290,700,419,750)', 'ink.getImageData(3,0,419,750)');
compact = once(compact, 'ink.putImageData(src,290,700);', 'ink.putImageData(src,3,0);');
// The jacket side rig also cuts out an image, but uses full-sized coordinates.
compact = once(compact, 'c.drawImage(image,0,0);\n    retouch?.(c);',
  'c.drawImage(image,image.cropX||0,image.cropY||0);\n    retouch?.(c);');
compact = once(compact, 'return g=>g.drawImage(layer,x,y);',
  'return Object.assign(g=>g.drawImage(layer,x,y),{release(){layer.width=layer.height=0}});');
compact = once(compact, '\n  function lower(g) {', [
  '',
  '  under.width=under.height=0;',
  '  coat.release();shins.forEach(part=>part.release());',
  '  delete artwork.uniform;delete artwork.mouth;',
  '  function lower(g) {',
].join('\n'));

// Only change the backing store of the full, physical UHD actor. The field,
// CSS box, CSS translation, view geometry and published anchors remain native.
let adaptive = once(compact, 'if(actor.width!==cw||actor.height!==ch){actor.width=cw;actor.height=ch}', [
  'const scale=full&&w===3840&&h===2160 ? .75 : 1;',
  '    const aw=Math.round(cw*scale),ah=Math.round(ch*scale);',
  '    if(actor.width!==aw||actor.height!==ah){actor.width=aw;actor.height=ah}',
].join('\n'));
adaptive = once(adaptive, 'view={w,h,s,top,height,origin,anchor,pose,ratio:devicePixelRatio};',
  'view={w,h,s,top,height,origin,anchor,pose,ratio:devicePixelRatio,cw,scaleX:aw/cw,scaleY:ah/ch};');
adaptive = once(adaptive, '(cx-origin)*100/actor.width', '(cx-origin)*100/view.cw');
adaptive = once(adaptive, 'g.translate(origin+(w/2-Math.round(w/2)),top);',
  'g.scale(view.scaleX,view.scaleY);g.translate(origin+(w/2-Math.round(w/2)),top);');

// Both variants use only bundle.js and keep the production CSS and viewport.
// The baked path reuses the decoded HTMLImageElements as the three layers.
assert.equal(sizes.length,3);
const bakedImages = Object.fromEntries(bodyKeys.map(k=>[k,images[k]]));
for (const page of pages) bakedImages['wristAtlas'+page.id] = bakePage(page.id);
assert.equal(pixels.size,0);
const bakedCache = [
  '    const layout='+JSON.stringify(rects)+';',
  '    const pages='+JSON.stringify(sizes)+'.map(([w,h],i)=>{',
  "      const image=art['wristAtlas'+i];",
  "      if(!image || image.naturalWidth!==w || image.naturalHeight!==h)throw Error('Incomplete wrist atlas');",
  '      return image;',
  '    });',
  '    const sprites=new Map();',
  '    for(const [name,rect] of Object.entries(layout))sprites.set(name,{layer:pages[rect.page],...rect});',
].join('\n');
const baked = once(compact,cache,bakedCache);
const leanUrls = {};
for (const [key,uri] of Object.entries(bakedImages)) {
  leanUrls[key]='assets/'+key+'.png';
  if (!files[key]) files[key]=Buffer.from(uri.slice('data:image/png;base64,'.length),'base64');
}
assert.equal(once(baked,bakedCache,cache),compact);
const externalHeader = header[1]+JSON.stringify(urls)+header[3];
const builds = {
  external: externalHeader+body, atlas: header[0]+atlas,
  compact: externalHeader+compact, adaptive: externalHeader+adaptive,
  inline: header[0]+compact,
  baked: header[1]+JSON.stringify(bakedImages)+header[3]+baked,
  lean: header[1]+JSON.stringify(leanUrls)+header[3]+baked,
};
const motionStart = body.indexOf('function makePresence(');
const geometryStart = body.indexOf('  function geometry(w,h,pose)');
const tail = body.indexOf('      if(p.item){');
assert(motionStart>0 && geometryStart>motionStart && tail>geometryStart);
for (const [name,code] of Object.entries(builds)) {
  new Function(code); // Syntax only. Never invoke the page in Node.
  assert(code.includes(body.slice(motionStart,geometryStart)), name+' motion/attention/pause changed');
  assert(code.endsWith(body.slice(tail)), name+' stage tail changed');
  const count = name==='baked' ? bodyKeys.length+pages.length :
    ['atlas','inline'].includes(name) ? bodyKeys.length+wrists.length : 0;
  assert.equal((code.match(/data:image\/png;base64,/g)||[]).length,count);
}

// Never follow a redirected output directory or overwrite a linked file.
function directory(path) {
  if (!fs.existsSync(path)) fs.mkdirSync(path);
  assert(fs.lstatSync(path).isDirectory(), 'Unexpected directory link '+path);
  return path;
}
function save(path, bytes) {
  const exists = fs.existsSync(path);
  if (exists) {
    const s = fs.lstatSync(path);
    assert(s.isFile() && s.nlink === 1, 'Unexpected output link '+path);
    if (hash(fs.readFileSync(path)) === hash(bytes)) return;
  }
  fs.writeFileSync(path, bytes, {flag:exists?'w':'wx'});
}
directory(__dirname);
// Build just the shippable atlas, without rewriting historic lab variants.
// The host still requires its independently pinned hash and byte count pair.
if (process.argv.includes('--desktop')) {
  const host=join(__dirname,'../../../desktop');
  assert(fs.lstatSync(host).isDirectory(),'Missing desktop host');
  const file=join(host,'actor-baked.js');
  save(file,builds.baked);
  assert.equal(hash(fs.readFileSync(file)),hash(builds.baked));
  console.log(JSON.stringify({
    original:{bytes:Buffer.byteLength(baseline),sha256:hash(baseline).toUpperCase()},
    atlas:{bytes:Buffer.byteLength(builds.baked),sha256:hash(builds.baked).toUpperCase()}
  }));
  return;
}
const dist = directory(join(__dirname,'dist'));
const assets = directory(join(dist,'assets'));
for (const [key,bytes] of Object.entries(files)) save(join(assets,key+'.png'),bytes);
for (const [name,code] of Object.entries(builds)) save(join(directory(join(dist,name)),'bundle.js'),code);
// The baked candidate can be tested locally without changing any host or
// module entry. The normal index and stylesheet stay byte-for-byte original.
for (const file of ['index.html','style.css']) {
  save(join(dist,'baked',file),fs.readFileSync(join(__dirname,'..',file)));
}
save(join(dist,'baked','interaction.html'),
  once(fs.readFileSync(join(__dirname,'..','interaction.html'),'utf8'),'view=front','view=full'));
const manifest = Object.fromEntries(Object.entries(leanUrls).map(([key,url])=>
  [url,{bytes:files[key].length,sha256:hash(files[key])}]));
save(join(dist,'lean','assets.json'),JSON.stringify(manifest,null,2)+'\n');
console.log(JSON.stringify({baselineSha256:hash(baseline), pngs:Object.keys(images).length, sizes,
  originalPixels,packedPixels,bytes:Object.fromEntries(Object.entries({baseline,...builds}).map(([k,v])=>[k,Buffer.byteLength(v)]))}));
