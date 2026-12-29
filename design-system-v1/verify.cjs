'use strict';
const {run,open,out}=require('./test-browser.cjs');
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const evidence=[];
const pass=note=>{console.log('PASS',note);evidence.push(note);};
const panel=(p,id)=>p.locator('#panel [data-op="'+id+'"]').first();
const slot=(p,n)=>p.locator('#dock .slot').nth(n);
const pick=(p,v)=>p.locator('#panel nav [data-value="'+v+'"]').click();
const mode=(p,m)=>p.waitForSelector('body[data-mode="'+m+'"]');
const shot=async(p,name)=>{
  await p.waitForTimeout(340);
  const buf=await p.screenshot({path:path.join(out,name+'.png'),caret:'hide'});
  console.log(name,buf.readUInt32BE(16),buf.readUInt32BE(20));
};
async function hover(p){
  const slots=p.locator('#dock .slot');
  const boxes=()=>slots.evaluateAll(nodes=>nodes.map(b=>b.getBoundingClientRect().toJSON()));
  const stable=await boxes();
  assert.equal(stable.length,5);
  for(let i=0;i<5;i++){
    const b=slot(p,i);await b.hover();await p.waitForTimeout(310);
    const tile=await b.locator('.tile').boundingBox();
    assert.ok(tile.width>=67&&tile.width<=70);
    assert.deepEqual(await boxes(),stable);
    assert.ok(await b.evaluate(el=>el.getRootNode().elementFromPoint(el.getBoundingClientRect().x+30,el.getBoundingClientRect().y+30)===el));
    const title=await b.locator('.tip').boundingBox();
    assert.ok(title.y+title.height<tile.y);
    const host=await p.locator('#dock').boundingBox();
    assert.ok(title.x>=host.x&&title.x+title.width<=host.x+host.width&&title.y>=host.y);
  }
  const hit=await p.evaluate(()=>{
    const el=document.querySelector('#dock'), r=el.getBoundingClientRect();
    return [[34,8],[223,125],[0,0],[80,66]].map(([x,y])=>document.elementFromPoint(r.x+x,r.y+y)===el);
  });
  assert.ok(hit.every(x=>!x));
  await p.mouse.move(25,25);await p.waitForTimeout(300);
  assert.equal((await slot(p,0).locator('.tile').boundingBox()).width,48);
  await slot(p,0).focus();await p.keyboard.press('ArrowLeft');
  assert.equal(await slot(p,4).evaluate(el=>el.getRootNode().activeElement===el),true);
  await p.keyboard.press('Home');
  assert.equal(await slot(p,0).evaluate(el=>el.getRootNode().activeElement===el),true);
  pass('5 Dock hover targets, stable geometry, tooltips, negative hit tests and arrow keys');
}
async function journey(browser){
  const p=await open(browser,{start:''});
  const input=p.locator('textarea');
  await mode(p,'guide');
  await panel(p,'nextStep').click(); await panel(p,'previousStep').click();
  await panel(p,'skip').click(); await mode(p,'folded');
  await p.reload(); await mode(p,'folded');
  await hover(p);
  await p.keyboard.press('Enter');await mode(p,'chat');
  assert.ok(await input.evaluate(el=>el===el.getRootNode().activeElement));
  pass('First launch, skip, persisted welcome flag, keyboard open and focus');
  await input.fill('未发草稿');
  await input.press('Shift+Enter');assert.equal(await input.inputValue(),'未发草稿\n');
  await input.press('Escape');await mode(p,'folded');await panel(p,'chat').click();
  assert.equal(await input.inputValue(),'');
  await input.fill('测试 sk-0000000000000000000');await input.press('Enter');
  assert.equal(await input.inputValue(),'');assert.ok((await p.locator('.notice').textContent()).includes('未发送'));
  assert.equal(await p.locator('.exchange').count(),0);
  await input.fill('输入法');await input.dispatchEvent('compositionstart');
  await input.press('Enter');await input.press('Escape');
  assert.equal(await p.locator('.exchange').count(),0);
  await input.dispatchEvent('compositionend');
  pass('Shift+Enter, explicit fold, suspected-key suppression and simulated IME composition');
  await input.fill('第一轮');await input.press('Enter');
  await p.waitForSelector('.thinking');await panel(p,'cancel').click();
  await input.fill('こんにちは');await input.press('Enter');await p.waitForSelector('.answer [lang="ja"]');
  assert.equal(await p.locator('.answer').count(),2);
  assert.ok((await p.locator('.answer').first().textContent()).includes('已取消'));
  await panel(p,'history').click();await panel(p,'prev').click();
  assert.equal(await p.locator('.exchange').count(),1);
  assert.ok((await p.locator('.answer').textContent()).includes('已取消'));
  await panel(p,'next').click(); await panel(p,'askClear').click();
  assert.ok(await panel(p,'dismiss').evaluate(el=>el===el.getRootNode().activeElement));
  await p.keyboard.press('Tab');
  assert.ok(await panel(p,'clear').evaluate(el=>el===el.getRootNode().activeElement));
  await p.keyboard.press('Escape');assert.equal(await p.getByRole('alertdialog').count(),0);
  await panel(p,'askClear').click();await panel(p,'clear').click();
  assert.equal(await p.locator('.exchange').count(),0);
  pass('Cancellation, delayed response isolation, bilingual reply, paging and reversible clear prompt');
  await input.fill('草稿');
  await slot(p,4).click();await panel(p,'credentials').click();
  assert.ok((await p.locator('.notice').textContent()).includes('不接收密钥'));
  assert.equal(await p.locator('#panel input,#panel textarea,[contenteditable]').count(),0);
  await pick(p,'voice');await p.locator('[data-value="right"]').click();
  assert.equal(await p.locator('body').getAttribute('data-side'),'left');
  await p.locator('[data-value="center"]').click();
  await p.locator('[data-value="58"]').click();await p.locator('[data-value="ja"]').click();
  assert.equal(await p.locator('[data-value="ja"]').getAttribute('aria-pressed'),'true');
  await pick(p,'screen'); await panel(p,'icons').click();
  assert.match(await p.locator('.notice').textContent(),/未读取/);
  await pick(p,'speed'); await panel(p,'invite').click();await panel(p,'pause').click();
  assert.equal(await panel(p,'pause').getAttribute('aria-checked'),'false');
  await slot(p,3).click();
  assert.equal(await panel(p,'pause').getAttribute('aria-checked'),'true');
  await pick(p,'privacy');await panel(p,'memory').click();
  assert.equal(await panel(p,'memory').getAttribute('aria-checked'),'false');
  await pick(p,'about');await panel(p,'askExit').click();await p.keyboard.press('Escape');
  await panel(p,'back').click();assert.equal(await input.inputValue(),'草稿');
  await slot(p,4).click();await pick(p,'about');await panel(p,'guide').click();
  await panel(p,'nextStep').click();await panel(p,'done').click();
  await mode(p,'chat');
  await slot(p,4).click();await pick(p,'about');await panel(p,'askExit').click();await panel(p,'exit').click();
  await p.waitForSelector('#restore');await p.locator('#restore').click();await mode(p,'folded');
  assert.deepEqual(await p.evaluate(()=>[Object.keys(localStorage),Object.keys(sessionStorage)]),[['amadeus.glass.demo.welcome.v1'],[]]);
  assert.deepEqual(p.faults,[]);
  pass('6 preferences pages, host-only actions, side reversal, pause/resume, no personal storage, guide replay and demo exit');
  await p.close();
}
async function fixture(browser) {
  const p=await browser.newPage({offline:true,viewport:{width:450,height:500},reducedMotion:'reduce'});
  p.setDefaultTimeout(3000);
  await p.setContent('<html lang="zh"><body style="margin:0"><div id="panel" style="width:302px;height:302px"></div><div id="dock" style="width:386px;height:156px;top:330px"></div></body></html>');
  await p.addScriptTag({path:path.join(__dirname,'dist/amadeus-glass.inject.js')});
  await p.evaluate(()=>{
    const opts={onIntent:x=>events.push(x)};
    window.events=[];
    window.state={visible:true,connection:'offline',mode:'chat',record:true,turns:Array.from({length:36},(_,i)=>({
      question:'测试 '+i,answer:'<img src=x onerror=alert(1)>'+('A'.repeat(1200)),source:'验证'
    }))};
    window.ctrl=AmadeusGlass.mount(document.querySelector('#panel'),{...opts,surface:'panel',state});
    window.tray=AmadeusGlass.mount(document.querySelector('#dock'),{...opts,surface:'dock',state});
  });
  await slot(p,0).hover();
  assert.equal((await slot(p,0).locator('.tile').boundingBox()).width,48);
  assert.equal(await p.locator('#dock .hot .tip').evaluate(el=>getComputedStyle(el).opacity),'1');
  assert.equal(await p.locator('.exchange').count(),32);
  assert.equal(await p.locator('.exchange img').count(),0);
  assert.ok(await p.locator('.transcript').evaluate(el=>el.scrollWidth===el.clientWidth));
  await panel(p,'record').evaluate(x=>x.click());
  assert.equal(await p.evaluate(()=>events.length),0);
  await panel(p,'record').click();assert.deepEqual(await p.evaluate(()=>events),[{op:'record'}]);
  await p.evaluate(()=>ctrl.render({...state,recording:true})); await panel(p,'stopRecord').click();
  await p.evaluate(()=>ctrl.render({...state,playing:true},{transcript:'仅填草稿'}));
  assert.equal(await p.locator('textarea').inputValue(),'仅填草稿');
  await panel(p,'interrupt').click();
  await p.evaluate(()=>ctrl.render({...state,visible:false}));
  assert.ok(await p.locator('#panel').isHidden());
  await p.evaluate(()=>ctrl.render(state));assert.equal(await p.locator('textarea').inputValue(),'仅填草稿');
  await p.locator('textarea').press('Enter');
  assert.deepEqual(await p.evaluate(()=>events.map(e=>e.op)),['record','stopRecord','interrupt','submit']);
  await p.evaluate(()=>ctrl.render({...state,connection:'stopped'}));
  await p.locator('textarea').fill('服务不可用');
  assert.ok(await panel(p,'submit').isDisabled());
  await p.evaluate(()=>ctrl.render({...state,material:'solid'}));
  assert.deepEqual(await p.locator('.chat').evaluate(el=>[getComputedStyle(el).backdropFilter,getComputedStyle(el).backgroundColor]),['none','rgb(237, 244, 251)']);
  await p.setViewportSize({width:720,height:630});
  await p.evaluate(()=>{
    document.querySelector('#dock').style.top='455px';
    const el=document.querySelector('#panel');
    function check(mode,page,w,h) {
      el.style.width=w+'px'; el.style.height=h+'px';
      ctrl.render({...state,mode,page});
      const root=el.shadowRoot;
      for(const part of root.querySelectorAll('.glass,header,.composer,.prefs,nav,.detail,.transcript')) {
        const valid=part.clientWidth>0&&part.clientHeight>0&&part.scrollWidth<=part.clientWidth+1&&
          (part.scrollHeight<=part.clientHeight+1||getComputedStyle(part).overflowY==='auto');
        if(!valid)throw Error('Host bounds '+mode+'/'+page+' '+w+'x'+h+' '+part.className);
      }
    }
    check('folded','ai',268,44);
    for(const h of [304,352,412])check('chat','ai',438,h);
    for(const page of ['ai','voice','screen','speed','privacy','about'])check('settings',page,650,436);
  });
  pass('Host-compatible folded 268x44, chat 438x304/352/412, and 650x436 settings x6');
  await p.emulateMedia({forcedColors:'active'});
  assert.ok(await slot(p,0).locator('.lift').isHidden());
  await p.evaluate(()=>{ctrl.unmount();tray.unmount();});
  assert.equal(await p.locator('button').count(),0);
  pass('Reduced motion, forced colors, 32-turn cap, long text, escaping, trusted input, recording handoff, interrupt, draft recovery and teardown');
  await p.close();
}
async function captures(browser){
  const p=await open(browser,{ratio:2});
  await shot(p,'guide-3200');
  await panel(p,'nextStep').click();await panel(p,'done').click();await p.mouse.move(600,730);
  await p.locator('textarea').fill('你好');await p.keyboard.press('Enter');await p.waitForSelector('.answer');
  await p.locator('textarea').fill('晚安，明天见。');await p.keyboard.press('Enter');await p.waitForSelector('.thinking');
  await shot(p,'thinking-3200');
  await p.waitForSelector('.exchange:nth-child(2) .answer');
  assert.ok(await p.locator('.transcript').evaluate(el=>el.scrollHeight<=el.clientHeight+1),'short bilingual chat fits');
  await shot(p,'conversation-3200');
  await panel(p,'history').click();await panel(p,'prev').click();await p.mouse.move(120,80);
  await shot(p,'history-3200');
  await slot(p,1).click();await p.mouse.move(300,620);await shot(p,'settings-3200');
  await pick(p,'ai');await p.mouse.move(300,620);await shot(p,'model-3200');
  await p.close();
  const large=await open(browser,{ratio:2,width:1920,height:1080,start:'folded'});
  await shot(large,'desktop-4k');await slot(large,1).hover();await shot(large,'dock-4k');
  await large.close();
  const small=await open(browser,{width:960,height:540,ratio:2,start:'settings'});
  await pick(small,'privacy');await small.mouse.move(10,30);await shot(small,'compact-1080');
  await small.close();
}
run(async browser=>{
  if(!process.argv.includes('--shots-only')){await journey(browser);await fixture(browser);}
  if(!process.argv.includes('--tests-only'))await captures(browser);
  if(evidence.length)fs.writeFileSync(path.join(out,'interaction.json'),JSON.stringify({browser:browser.version(),checks:evidence},null,2)+'\n');
}).catch(e=>{console.error(e);process.exitCode=1;});
