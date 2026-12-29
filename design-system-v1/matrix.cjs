'use strict';
// Exercise the delivered file entry through trusted browser input. No screenshot or desktop access.
const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict');
const {run,open,out}=require('./test-browser.cjs');
const pages=['ai','voice','screen','speed','privacy','about'];
function inspect(kind) {
  const panel=document.querySelector('#panel'), root=panel.shadowRoot;
  const dock=document.querySelector('#dock').shadowRoot;
  const rect=e=>e.getBoundingClientRect();
  const ok=(v,m)=>{if(!v)throw Error(kind+' @ '+innerWidth+'x'+innerHeight+' '+m);};
  const box=rect(panel), tray=rect(dock.querySelector('nav'));
  const actor=document.querySelector('#actor'), mid=parseFloat(actor.style.getPropertyValue('--cx'));
  const half=parseFloat(actor.style.getPropertyValue('--h'))*4318/4680*.17;
  const inside=b=>b.width>0 && b.height>0 && b.left>=-.1 && b.top>=-.1 &&
    b.right<=innerWidth+.1 && b.bottom<=innerHeight+.1;
  ok(inside(box)&&inside(tray),'off screen');
  ok(box.right<=mid-half || box.left>=mid+half,'character collision');
  ok(box.bottom<=tray.top-80||box.left>=tray.right+22||box.right<=tray.left-22,'Dock collision');
  const slots=[...dock.querySelectorAll('button.slot')];
  ok(slots.length===5,'slots');
  slots.forEach((button,i)=>{
    const b=rect(button);
    ok(b.width===60&&b.height===66&&Math.abs(b.x-tray.x-tray.width/2-[-156,-96,-36,36,96][i])<.1&&
      Math.abs(b.y-tray.y-tray.height/2+33)<.1,'slot '+i+' dimensions '+JSON.stringify([b,tray]));
    for(const x of [b.left+2,b.right-2,b.left+30]) {
      ok(dock.elementFromPoint(x,b.y+33)?.closest('button')===button,'slot '+i+' hit');
    }
  });
  const frame=root.querySelector('.glass');
  ok(frame?.classList.contains(kind.startsWith('settings')?'settings':kind.split('-')[0]),'mode');
  if(kind.startsWith('settings'))ok(root.querySelector('[aria-current]')?.dataset.value===kind.split('-')[1],'page');
  let scroll=0;
  for(const e of root.querySelectorAll('.glass,.detail,nav,.prefs,.transcript,.tour,.composer,header,footer')) {
    ok(e.clientWidth>0 && e.scrollWidth<=e.clientWidth+1,e.className+' horizontal '+e.scrollWidth+'/'+e.clientWidth);
    if(e.scrollHeight>e.clientHeight+1) {
      ok(['auto','scroll'].includes(getComputedStyle(e).overflowY),e.className+' clipped');
      e.scrollTop=e.scrollHeight;
      ok(e.scrollTop>0&&Math.abs(e.scrollHeight-e.clientHeight-e.scrollTop)<2,e.className+' scroll');
      e.scrollTop=0;scroll++;
    }
  }
  const items=[...root.querySelectorAll('button,textarea')];
  for(const e of items) {
    const b=rect(e);
    ok(b.width>0&&b.height>0&&b.left>=box.left-1&&b.right<=box.right+1,'control '+e.dataset.op);
    ok((e.getAttribute('aria-label')||e.textContent).trim(),'unnamed');
    if(!e.closest('.prefs,.tour,.transcript,nav'))ok(b.top>=box.top-1&&b.bottom<=box.bottom+1,'vertical '+e.dataset.op);
  }
  return {controls:items.length+slots.length,scroll,panel:[Math.round(box.width),Math.round(box.height)]};
}
run(async browser=>{
  const p=await open(browser,{start:'guide',reducedMotion:'reduce'});
  const cdp=await p.context().newCDPSession(p);
  const rows=[];
  let views=0,names=0;
  const click=async selector=>{
    const point=await p.locator(selector).evaluate(b=>{
      b.scrollIntoView({block:'nearest',inline:'nearest'});
      const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2];
    });
    await p.mouse.click(...point);
  };
  const op=id=>click('#panel [data-op="'+id+'"]');
  for(const [w,h] of [[1920,1080],[3200,2000],[3840,2160]])for(const scale of [.75,1,1.25,1.5,2]){
    const width=Math.round(w/scale),height=Math.round(h/scale);
    await cdp.send('Emulation.setDeviceMetricsOverride',{width,height,deviceScaleFactor:scale,mobile:false});
    await p.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
    const actual=await p.evaluate(()=>[innerWidth,innerHeight,devicePixelRatio]);
    assert.deepEqual(actual,[width,height,scale]);
    const row={screen:w+'x'+h,scale,css:[width,height],scroll:0};
    async function check(kind) {
      const info=await p.evaluate(inspect,kind);
      const ax=(await cdp.send('Accessibility.getFullAXTree')).nodes.filter(n=>!n.ignored&&['button','switch','textbox'].includes(n.role?.value));
      assert.equal(ax.length,info.controls,kind+' accessible count');
      assert.ok(ax.every(n=>n.name?.value.trim()),kind+' accessible name');
      names+=ax.length;views++;row.scroll+=info.scroll;
      if(kind==='settings-ai')row.settings=info.panel;
      if(kind==='chat')row.chat=info.panel;
    }
    await check('guide-1');await op('nextStep');await check('guide-2');await op('done');
    await check('chat');await op('fold');await check('folded');
    await click('#dock [data-value="ai"]');
    for(const page of pages) {
      if(page!=='ai')await click('#panel nav [data-value="'+page+'"]');
      await check('settings-'+page);
    }
    await op('guide');
    rows.push(row);console.log(row.screen,scale,'OK');
  }
  assert.equal(views,150);
  assert.ok(rows.find(row=>row.screen==='1920x1080'&&row.scale===2).scroll>0);
  assert.deepEqual(p.faults,[]);
  const report={entry:'demo.html',browser:browser.version(),views,accessibleControlChecks:names,
    checks:['actor and viewport bounds','fixed Dock slot hit tests','no horizontal clipping',
      'vertical scroll reachability','Chromium accessibility names'],rows};
  fs.writeFileSync(path.join(out,'matrix.json'),JSON.stringify(report,null,2)+'\n');
  console.log('PASS',views,'views',names,'accessible controls');
}).catch(err=>{console.error(err);process.exitCode=1;});
