'use strict';
// Play the local proof films in an isolated browser, including keyboard
// access and the non-autoplay path for reduced-motion users.
const {pathToFileURL,fileURLToPath}=require('node:url');
const {join}=require('node:path');
const {execFileSync}=require('node:child_process');
const {mkdirSync,existsSync}=require('node:fs');
const assert=require('node:assert/strict');
const run=require('../avatar/tests/chromium.cjs');
const out=join(__dirname,'test-output','movement-review');
const url=pathToFileURL(join(__dirname,'movement-review.html'));
const first=process.argv.includes('--first');
run(async browser=>{
  mkdirSync(out,{recursive:true});
  const page=await browser.newPage({offline:true,serviceWorkers:'block',reducedMotion:'reduce',
    viewport:{width:1540,height:984}});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('request',r=>{if(!r.url().startsWith('file:'))errors.push(r.url())});
  await page.goto(url.href);
  const data=await page.locator('nav button').evaluateAll(buttons=>buttons.map(b=>({
    name:b.textContent,href:new URL(b.dataset.file,location.href).href,fps:+b.dataset.rate
  })));
  assert.equal(data.length,5);
  for(const [i,item] of data.entries()){
    if(first&&i)break;
    const path=fileURLToPath(item.href);
    assert(existsSync(path),item.name+' missing');
    const meta=JSON.parse(execFileSync('ffprobe',['-v','error','-show_entries',
      'stream=codec_type,codec_name,r_frame_rate,nb_frames,duration','-of','json',path],{windowsHide:true})).streams;
    assert.equal(meta.length,1);
    assert.deepEqual([meta[0].codec_type,meta[0].codec_name,meta[0].r_frame_rate],['video','h264',item.fps+'/1']);
    const count=+meta[0].nb_frames;
    assert(count>75&&Math.abs(+meta[0].duration-count/item.fps)<.001);
    if(i)await page.locator('nav button').nth(i).click();
    await page.waitForFunction(()=>player.error||player.readyState>=2);
    const status=()=>page.evaluate(()=>{
      const v=document.querySelector('video');
      return {error:v.error?.message||'',paused:v.paused,mute:v.muted,href:v.currentSrc,
        open:document.querySelector('#file').href,rate:v.playbackRate,frame:Math.floor(v.currentTime*fps+.001),
        fallback:!document.getElementById('fallback').hidden,source:document.querySelector('nav [aria-pressed=true]').textContent};
    });
    const initial=await status();
    assert(!initial.error&&!initial.fallback,JSON.stringify(initial));
    assert(initial.paused&&initial.mute);
    assert.equal(initial.href,item.href);assert.equal(initial.open,item.href);assert.equal(initial.source,item.name);
    await page.locator('[data-speed=".25"]').click();assert.equal((await status()).rate,.25);
    await page.locator('#after').click();
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,1);
    await page.keyboard.press('ArrowRight');
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,2);
    await page.keyboard.press('ArrowLeft');
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,1);
    await page.locator('#before').click();
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,0);
    await page.locator('[data-speed="1"]').click();
    await page.locator('#position').focus();
    await page.keyboard.press('End');
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,count-1);
    await page.keyboard.press('Home');
    await page.waitForFunction(()=>!player.seeking);
    assert.equal((await status()).frame,0);
    await page.locator('#play').click();
    await page.waitForFunction(()=>!player.paused&&player.currentTime>.045);
    await page.locator('#play').click();
    assert.equal((await status()).paused,true);
    if(!i){
      await page.evaluate(()=>{player.currentTime=1.78});
      await page.waitForFunction(()=>player.readyState>1&&!player.seeking);
      await page.locator('h1').click();
      await page.keyboard.press('ArrowLeft');
      await page.waitForFunction(()=>!player.seeking);
      assert.equal((await status()).frame,Math.floor(1.78*item.fps)-1);
      const checkControls=async(fullscreen=false)=>{
        const layout=await page.evaluate(()=>{
          const rect=s=>document.querySelector(s).getBoundingClientRect();
          return {wide:document.documentElement.scrollWidth-innerWidth,
            gap:rect('.timeline').top-rect('video').bottom,
            below:rect('.toolbar').bottom-innerHeight,
            actual:document.fullscreenElement===document.querySelector('section')};
        });
        assert(layout.wide<=0,'horizontal overflow: '+layout.wide);
        assert(layout.gap>=-.5,'timeline overlaps the image: '+layout.gap);
        assert.equal(layout.actual,fullscreen);
        if(fullscreen)assert(layout.below<=1,'controls outside fullscreen panel: '+layout.below);
      };
      const expand=page.locator('#expand');
      if(await page.evaluate(()=>document.fullscreenEnabled)){
        const frame=(await status()).frame;
        await expand.click();
        await page.waitForFunction(()=>document.fullscreenElement&&document.querySelector('#expand').textContent==='退出全屏');
        await checkControls(true);
        await expand.click();
        await page.waitForFunction(()=>!document.fullscreenElement&&document.querySelector('#expand').textContent==='全屏');
        assert.equal((await status()).frame,frame);
        console.log('PASS fullscreen, exit, same paused frame');
      }else assert(await expand.isHidden());
      await page.mouse.move(0,0);
      for(const [w,h] of [[1540,984],[960,755],[390,780]]){
        await page.setViewportSize({width:w,height:h});
        await checkControls();
        await page.screenshot({path:join(out,'controls-'+w+'.png'),fullPage:true});
      }
      await page.setViewportSize({width:1540,height:984});
    }
    console.log('PASS '+item.name+' '+count+' frames '+item.fps+' Hz');
  }
  await page.emulateMedia({reducedMotion:'no-preference'});
  await page.locator('nav button').first().click();
  await page.waitForFunction(()=>!player.paused&&player.currentTime>.08);
  assert.deepEqual(errors,[]);
  await page.close();
}).catch(e=>{console.error(e);process.exitCode=1});
