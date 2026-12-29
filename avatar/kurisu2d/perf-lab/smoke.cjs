'use strict';
// Exercise the optional offline demo and both sides after repacking. The click
// events are confined to an isolated page, with no global desktop input.
const fs = require('node:fs'), path = require('node:path');
const assert = require('node:assert/strict');
const { pathToFileURL } = require('node:url');
const run = require('../../tests/chromium.cjs');
const entry = pathToFileURL(path.join(__dirname,'dist','baked','interaction.html')).href;
run(async browser=>{
  const page=await browser.newPage({viewport:{width:1920,height:1080},deviceScaleFactor:2,
    reducedMotion:'no-preference',offline:true,serviceWorkers:'block'});
  const errors=[], samples=[];
  page.on('pageerror',err=>errors.push(err.message));
  page.on('requestfailed',r=>errors.push(r.url()));
  await page.goto(entry,{waitUntil:'load'});
  await page.waitForURL(/index\.html\?demo=interaction&view=full$/);
  await page.waitForFunction(()=>document.body.dataset.ready==='true');
  async function sample(label){
    const row=await page.evaluate(()=>{
      const d=document.body.dataset, actor=document.querySelector('#actor'), hand=actor.__wrist;
      return {t:Math.round(performance.now()),art:d.art,action:d.action,hand:d.hand,frames:+d.frames,
        reaction:d.reaction,walk:d.walk, size:[actor.width,actor.height],
        sprite:hand&&[hand.kind,hand.frame,hand.flex],error:!document.querySelector('#error').hidden};
    });
    assert.equal(row.art,'full');assert.equal(row.error,false);assert.equal(row.walk,'false');
    assert.deepEqual(row.size,[887,2160]);
    samples.push({label,...row});return row;
  }
  await sample('ready');
  await page.mouse.click(960,145);
  await page.waitForFunction(()=>document.body.dataset.reaction==='tap');
  await sample('tap');
  await page.mouse.move(10,10);
  await page.waitForFunction(()=>document.body.dataset.reaction==='none');
  for (const [label,action] of [['抬手','raise_hand'],['挥手','wave']]) {
    const sides=new Set();
    for(let i=0;i<2;i++){
      await page.getByRole('button',{name:label,exact:true}).click();
      await page.waitForFunction(a=>document.body.dataset.action===a,action);
      await page.waitForTimeout(1050);
      const up=await sample(label);
      assert.equal(up.action,action);assert(up.sprite[2]>.6);
      assert(['left','right'].includes(up.hand));sides.add(up.hand);
      await page.waitForFunction(()=>document.body.dataset.action==='none');
      const down=await sample('rest');
      assert(down.frames>up.frames);
    }
    assert.equal(sides.size,2,label+' did not use both arms');
  }
  assert.deepEqual(errors,[]);
  const report={pass:true,entry:'dist/baked/interaction.html',engine:browser.version(),samples};
  fs.writeFileSync(path.join(__dirname,'smoke.json'),JSON.stringify(report,null,2)+'\n');
  console.log(samples.map(x=>[x.label,x.hand,x.frames].join(' ')).join(' | '));
}).catch(e=>{console.error(e);process.exitCode=1});
