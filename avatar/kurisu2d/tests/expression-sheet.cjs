'use strict';

const assert = require('node:assert/strict');
const { mkdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const { pathToFileURL } = require('node:url');
process.env.PLAYWRIGHT_CORE ||= require.resolve('playwright-core');
const run = require('../../tests/chromium.cjs');
const root = join(__dirname,'..'), stage = process.argv.includes('--stage');
const preview = join(root,'preview');
const output = join(preview,stage ? '_Dialogue-sheet.png' : 'Dialogue-sheet.png');
const entry = pathToFileURL(join(root,stage ? 'preview/_stage' : '','index.html')).href +
  '?view=front&captions=0';
const scenes = [
  { state:'idle', label:'待机' },
  { state:'listening', label:'聆听' },
  { state:'thinking', label:'思考' },
  { state:'speaking', label:'讲解', mood:'neutral', text:'嗯，先把条件列出来吧。' },
  { state:'speaking', label:'关心', mood:'caring', text:'累了就休息一下，别硬撑。' },
  { state:'speaking', label:'傲娇', mood:'tsundere', text:'才不是特意在等你呢。' },
];

function installSheet(scenes) {
  const actor = document.getElementById('actor'), ctx = actor.getContext('2d');
  const pad = 48, gap = 20, width = 720, portrait = 744, height = portrait+92, head = 132;
  const sheet = document.createElement('canvas');
  sheet.width = 2*pad+3*width+2*gap;
  sheet.height = head+2*height+gap+pad;
  const g = sheet.getContext('2d');
  const face = '"Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC",sans-serif';
  const text = (s,x,y,font,color,align='left') => {
    g.fillStyle = color; g.font = font; g.textAlign = align; g.textBaseline = 'middle';
    g.fillText(s,x,y);
  };
  g.fillStyle = '#0f1c29'; g.fillRect(0,0,sheet.width,sheet.height);
  text('对话表情',pad,head/2,'600 52px '+face,'#f5f8fc');
  text('A M A D E U S',sheet.width-pad,head/2,'600 26px "Segoe UI",sans-serif','#b6d3e3','right');
  const accents = ['#accee0','#adddd8','#c6c2ed','#accee0','#adddd8','#f0b5ad'];
  // Same front portrait transform as stage.js. Keep the camera fixed so
  // natural differences in gaze, head rotation and shoulders stay visible.
  const s = Math.min(actor.height*.946/1514,innerWidth/999);
  const top = Math.round(actor.height-1514*s), origin = Math.round(actor.width/2);
  const sx = origin-480*s, sy = top-24*s, sw = 960*s, sh = 992*s;
  let best, started;

  function lips() {
    // Sample the actual mouth, near (519,557) on the portrait. The crop
    // leaves room for the natural head motion and avoids the surrounding hair.
    const x = Math.round(origin+(519-509)*s), y = Math.round(top+557*s);
    const w = Math.round(104*s), h = Math.round(78*s);
    const data = ctx.getImageData(x-(w>>1),y-(h>>1),w,h).data;
    let ink = 0, rows = 0;
    for (let v=0; v<h; ++v) {
      let count = 0;
      for (let u=0; u<w; ++u) {
        const i = 4*(v*w+u);
        if (data[i+3] > 180 && data[i+1] < 160 && data[i]-data[i+1] > 8) ++count;
      }
      if (count >= 3) { ++rows; ink += count; }
    }
    return { rows, ink };
  }

  window.beginPose = index => {
    best = null;
    started = performance.now();
    const { state,text='' } = scenes[index];
    dispatchEvent(new CustomEvent('amadeus:state',{detail:{state,action:'none',text}}));
  };
  window.considerPose = index => {
    const d = document.body.dataset, scene = scenes[index];
    const blink = Number(d.blink), age = Math.round(performance.now()-started);
    if (d.art !== 'front' || d.state !== scene.state || d.action !== 'none')
      throw Error('Unexpected portrait state '+JSON.stringify(d));
    if (!Number.isFinite(blink) || blink < 0 || blink > 1) throw Error('Invalid data-blink');
    if (!['neutral','caring','tsundere'].includes(d.mood)) throw Error('Invalid data-mood '+d.mood);
    if (blink > .045 || (scene.mood && d.mood !== scene.mood)) return;
    const mouth = lips();
    // Prefer a moderately open vowel over either a closed lip or the widest
    // syllable. Never change the speech envelope or override the expression.
    const talking = scene.state === 'speaking';
    const cost = 5*blink + Math.abs(age-1390)/5500 +
      (talking ? Math.abs(mouth.rows-22)/22 + Math.max(0,100-mouth.ink)/100 : 0);
    if (best && best.cost <= cost) return;
    best = { cost, age, frame:+d.frames, state:d.state, mood:d.mood, blink, mouth };

    const x = pad+(index%3)*(width+gap), y = head+Math.floor(index/3)*(height+gap);
    g.save(); g.translate(x,y);
    const bg = g.createLinearGradient(0,0,0,portrait);
    bg.addColorStop(0,'#344d63'); bg.addColorStop(1,'#48657a');
    g.fillStyle = bg; g.fillRect(0,0,width,portrait);
    g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
    g.drawImage(actor,sx,sy,sw,sh,0,0,width,portrait);
    text('0'+(index+1),32,43,'600 28px "Segoe UI",sans-serif',accents[index]);
    g.fillStyle = '#1c3042'; g.fillRect(0,portrait,width,height-portrait);
    g.fillStyle = accents[index]; g.fillRect(30,portrait+29,5,34);
    text(scene.label,54,portrait+46,'600 34px '+face,'#f9fbff');
    if (scene.text) text('“'+scene.text+'”',156,portrait+47,'28px '+face,'#d7e6ee');
    g.restore();
  };
  window.selectedPose = () => best;
  window.sheetPNG = () => sheet.toDataURL('image/png').split(',')[1];
}

run(async browser => {
  const page = await browser.newPage({ offline:true,serviceWorkers:'block',reducedMotion:'no-preference',
    viewport:{ width:1920,height:1600 },deviceScaleFactor:1 });
  const errors = [];
  page.on('pageerror',e => errors.push(e.message));
  page.on('requestfailed',r => errors.push(r.url()));
  await page.clock.install({time:new Date('2026-12-26T00:00:00Z')});
  await page.clock.pauseAt(new Date('2026-12-26T00:00:04Z'));
  await page.goto(entry);
  for (let i=0; i<200 && !(await page.evaluate(() => document.body.dataset.ready)); ++i)
    await page.waitForTimeout(50);
  assert.equal(page.url(),entry);
  assert.equal(await page.evaluate(() => document.body.dataset.ready),'true',errors.join('\n'));
  await page.evaluate(installSheet,scenes);
  const selected = [];
  for (const [i,scene] of scenes.entries()) {
    await page.evaluate(i => window.beginPose(i),i);
    await page.clock.runFor(1000);
    for (let n=0; n<21; ++n) {
      if (n) await page.clock.runFor(40);
      await page.evaluate(i => window.considerPose(i),i);
    }
    const best = await page.evaluate(() => window.selectedPose());
    assert.ok(best,'No open-eye frame for '+scene.label);
    if (scene.text) assert.ok(best.mouth.rows >= 4,'No visible mouth opening for '+scene.label);
    const { cost,...sample } = best;
    selected.push(sample);
  }
  assert.deepEqual(errors,[]);
  const png = Buffer.from(await page.evaluate(() => window.sheetPNG()),'base64');
  mkdirSync(preview,{recursive:true});
  writeFileSync(output,png);
  console.log(JSON.stringify({ pass:true,output,selected }));
}).catch(error => { console.error(error); process.exitCode = 1; });
