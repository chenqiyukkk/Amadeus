'use strict';
// node prepare.cjs. Map exactly one of dist/{base,atlas,pose}.js to the
// existing /bundle.js URL in the isolated test host. Never replace the host.
const fs = require('node:fs');
const {join} = require('node:path');
const {createHash} = require('node:crypto');
const assert = require('node:assert/strict');
const desktop = join(__dirname, '../../../../desktop');
const policy = fs.readFileSync(join(desktop, 'Stage.cs'), 'utf8');
const original = fs.readFileSync(join(desktop, 'actor-baked.js'));
const digest = data => createHash('sha256').update(data).digest('hex').toUpperCase();
assert(policy.includes('Path.Combine(Program.Home,"actor-baked.js")'));
assert(policy.includes('ReviewedAtlas="'+digest(original)+'"'));
assert(policy.includes('atlas.Length=='+original.length));
const src = original.toString('utf8');
assert(Buffer.from(src).equals(original));
const layout = JSON.parse(src.match(/const layout=(\{[^\n]+\});/)[1]);
const cels = JSON.parse(src.match(/const handCels=(\{[^\n]+\});/)[1]);
const inputs = [['wave',false,.92],['palm',false,.64],['raise',true,.26]];
// Check that the production path below touches a different page each time.
const regions = inputs.map(([kind,down,lift],i) => {
  const clock = .5-Math.sin(Math.asin(1-2*lift)/3);
  const t = down ? 1-(clock-.035)/.94 : (clock-.07)/.89;
  const key = ({wave:'wave',palm:'offer',raise:'point'})[kind]+(down?'_down':'_up');
  const cell = layout[cels[key].find(v=>v.end>t).name];
  assert.equal(cell.page,i);
  return [cell.x,cell.y,cell.w,cell.h];
});

// Take the stateless paint portion only. The arm controller's clocks,
// previous pose, step limiter, side selection and rest cache are never touched.
const paint = src.match(/      const rig=limb\(p,type,amount,carry,down\);[\s\S]+?      cuff\(g\);g\.restore\(\);/)[0];
assert(!/\b(previous|lastType|lastTime|lastCarry|side|data|actor|motion|artwork)\b/.test(paint));
const pose = [
  '    warmPaint=(g,i)=>{',
  '      const [type,down,amount]='+JSON.stringify(inputs)+'[i];',
  '      const carry=0,p={ack:0,accent:0,swing:0};',
  '      const centre=limb(p,type,amount,carry,down);',
  '      g.translate(192,192);g.scale(.4,.4);',
  '      g.translate(-(centre.wx+centre.ex)/2,-(centre.wy+centre.ey)/2);',
  paint,
  '    };',
].join('\n');
const atlas = [
  '    warmPaint=(g,i)=>{',
  '      const [x,y,w,h]='+JSON.stringify(regions)+'[i];',
  '      g.drawImage(art["wristAtlas"+i],x,y,w,h,0,0,w*.3,h*.3);',
  '    };',
].join('\n');

// One idle job per existing frame, three jobs maximum. No extra animation
// clock. Closing the bitmap submits a snapshot without a CPU pixel readback.
// The browser alone decides if a draw is accelerated or a texture stays hot.
const scheduler = String.raw`  let warmIndex=0,warmJob=null;
  function dropWarm(){
    if(warmJob!==null)cancelIdleCallback(warmJob);
    warmJob=null;warmPaint=null;
  }
  function canWarm(){
    return !paused&&!document.hidden&&data.state==='idle'&&data.action==='none'&&
      data.motion==='home'&&data.pickup==='clear'&&data.reaction==='none';
  }
  function queueWarm(){
    if(!canWarm()||typeof requestIdleCallback!=='function'||
        typeof cancelIdleCallback!=='function'||typeof OffscreenCanvas!=='function')return dropWarm();
    if(warmJob!==null)return;
    warmJob=requestIdleCallback(()=>{
      warmJob=null;
      if(!warmPaint||!canWarm())return dropWarm();
      let tile;
      try{
        tile=new OffscreenCanvas(384,384);
        const scratch=tile.getContext('2d');
        if(!scratch)return dropWarm();
        scratch.imageSmoothingQuality='medium';
        warmPaint(scratch,warmIndex);
        tile.transferToImageBitmap().close();
        if(++warmIndex===3)dropWarm();
      }catch{dropWarm()}
      finally{if(tile)tile.width=tile.height=0}
    });
  }`;

function variant(mode,hook) {
  let code = src;
  const edits = [];
  function before(anchor,insert) {
    const i = code.indexOf(anchor);
    assert(i>=0 && i===code.lastIndexOf(anchor),anchor);
    code=code.slice(0,i)+insert+code.slice(i);
    edits.push([i,insert]);
  }
  before('// The portrait is a single painting.', 'let warmPaint=null;\n');
  before("    let previous=0,lastType='raise'",hook+'\n');
  before('  let pending=null;',scheduler+'\n');
  before('      if(pending!==null)cancelAnimationFrame(pending);','      dropWarm();\n');
  before("      if(frames===1)data.ready='true';",'      if(warmPaint)queueWarm();\n');
  // Verify a pure insertion: stripping only our additions recovers the source.
  let clean=code;
  for(const [i,s] of edits.reverse()){
    assert.equal(clean.slice(i,i+s.length),s);
    clean=clean.slice(0,i)+clean.slice(i+s.length);
  }
  assert(clean===src,mode+' changed the renderer');
  new Function(code); // Syntax only.
  return Buffer.from(code);
}

const dist = join(__dirname,'dist');
const builds = {base:original,atlas:variant('atlas',atlas),pose:variant('pose',pose)};
if(!fs.existsSync(dist))fs.mkdirSync(dist);
for(const path of [__dirname,dist])assert(fs.lstatSync(path).isDirectory());
for(const [name,bytes] of Object.entries(builds)){
  const path=join(dist,name+'.js'),exists=fs.existsSync(path);
  if(exists){
    const stat=fs.lstatSync(path);
    assert(stat.isFile()&&stat.nlink===1);
  }
  fs.writeFileSync(path,bytes,{flag:exists?'w':'wx'});
  assert(fs.readFileSync(path).equals(bytes));
  console.log(name,bytes.length,digest(bytes));
}
