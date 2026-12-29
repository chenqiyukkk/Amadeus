'use strict';
// Select the same moment relative to each live cue, even on a busy machine.
const fs=require('node:fs');
const {execFileSync}=require('node:child_process');
const {join}=require('node:path');
const {createHash}=require('node:crypto');
const assert=require('node:assert/strict');
const root=join(__dirname,'..'),name=process.argv[2]||'Acting';
assert(/^Acting(?:-\d+)?$/.test(name));
const stem=join(root,'preview',name);
const report=JSON.parse(fs.readFileSync(stem+'.json','utf8'));
assert.equal(report.bundleSha256,createHash('sha256').update(fs.readFileSync(join(root,'bundle.js'))).digest('hex'));
const offsets=[240,445,1420,1260,315,1200,1600,1120,850,660];
const pts=report.video.ptsMs;
assert.equal(report.cues.length,offsets.length);
const shots=report.cues.map((cue,i)=>{
  const time=cue.startMs+offsets[i];
  const n=pts.reduce((best,x,i)=>Math.abs(x-time)<Math.abs(pts[best]-time)?i:best,0);
  assert(Math.abs(pts[n]-time)<130);
  return 'eq(n,'+n+')';
});
execFileSync('ffmpeg',['-nostdin','-v','error','-y','-threads','2','-filter_threads','2','-i',stem+'.mp4','-vf',
  "select='"+shots.join('+')+"',scale=380:-1,tile=5x2:padding=2:color=0x142032",'-frames:v','1',
  join(root,'preview','Acting-contact.png')],{windowsHide:true});
console.log(JSON.stringify({sha256:report.bundleSha256,frames:pts.length,contact:shots.length}));
