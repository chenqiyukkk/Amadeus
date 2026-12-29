'use strict'
const {chromium}=require(process.env.BODY_MODULES+'/playwright-core')
const {pathToFileURL}=require('url'),path=require('path'),assert=require('node:assert/strict'),fs=require('fs')
const folder=path.resolve(__dirname,'../..'),target=process.argv[2]&&process.argv[2]!=='--layout'?path.resolve(process.argv[2]):folder
const out=path.join(folder,'audit','viewer'+(target===folder?'':'-published'))
const layout=process.argv.includes('--layout')
const fail=[],observed=[]
async function run(){
 const b=await chromium.launch({headless:true,channel:'chrome',args:['--disable-background-networking','--mute-audio']})
 try{
 const p=await b.newPage({viewport:{width:1512,height:949},offline:true})
 p.setDefaultTimeout(9000)
 p.on('pageerror',e=>fail.push(e.message))
 p.on('console',msg=>{if(msg.type()==='error')fail.push(msg.text().slice(0,240))})
 p.on('requestfailed',r=>{if(r.failure().errorText!=='net::ERR_ABORTED')fail.push(r.url().split('/').pop()+' '+r.failure().errorText)})
 p.on('request',e=>{if(!e.url().startsWith('file:'))fail.push('Non-local request '+e.url())})
 await p.goto(pathToFileURL(path.join(target,'index.html')).href,{waitUntil:'domcontentloaded'})
 const el=s=>p.locator('#'+s)
 const click=s=>el(s).click()
 const play=()=>p.waitForFunction(()=>{let v=document.querySelector('video');return v.readyState>1&&!v.seeking&&!v.paused&&v.currentTime>.20})
 const stop=()=>p.waitForFunction(()=>{let v=document.querySelector('video');return v.readyState>1&&!v.seeking&&v.paused})
 const paused=async(i,raw=false)=>{
    await stop()
    await p.waitForFunction(n=>Math.floor(document.querySelector('video').currentTime*30)===n,i)
    assert.equal(+await el('range').inputValue(),i)
    if(raw)await p.waitForFunction(n=>{let im=document.getElementById('still');return !im.hidden&&im.src.endsWith('/'+String(n).padStart(3,'0')+'.png')&&im.complete&&im.naturalWidth>0},i)
 }
 try{
   await play()
   await el('beats').locator('button').nth(1).click();await paused(45,true)
   await p.screenshot({path:out+'.png'})
   assert.equal(await p.locator('nav button').count(),6)
   assert.equal(await p.locator('#clothes button').count(),5)
   assert(await p.evaluate(()=>[...document.querySelectorAll('#clothes img')].every(i=>i.naturalWidth>0)))
   for(const [width,height] of [[1280,720],[1024,768],[768,1024],[390,844],[340,740]]){
     await p.setViewportSize({width,height})
     const dim=await p.evaluate(()=>[document.body.scrollWidth,document.body.scrollHeight,document.getElementById('stage').getBoundingClientRect().height])
     assert(dim[0]<=width,[width,dim])
     if(width===390||width===1280)await p.screenshot({path:out+'-'+width+'.png',fullPage:true})
   }
   if(layout)return
   await p.setViewportSize({width:1512,height:949})
   const inspect=async(filename,count,w,h)=>{
     await p.waitForFunction(name=>{const v=document.querySelector('video');return v.readyState>=2&&!v.seeking&&v.currentSrc.endsWith('/'+name+'.mp4')},filename)
     const meta=await el('v').evaluate(q=>[q.currentSrc.split('/').pop(),q.duration,q.videoWidth,q.videoHeight])
     assert.deepEqual(meta,[filename+'.mp4',count/30,w,h])
     observed.push(meta)
   }
   await inspect('Turntable-360',360,1440,2160)
   for(let [i,name] of ['Base','Shirt','Turntable','Labcoat','Winter'].entries()){
      await p.locator('#clothes button').nth(i).click()
      await inspect(name+'-360',360,i===2?1440:1080,i===2?2160:1800)
      await paused(45,true)
      await click('next');await paused(46,i===2)
      await p.keyboard.press('ArrowLeft');await paused(45,true)
      await click('toggle');await play();await p.waitForFunction(()=>document.querySelector('video').currentTime>1.72)
      await el('beats').locator('button').nth(1).click();await paused(45,true)
   }
   await p.locator('nav button').nth(0).click();await inspect('Turntable-360',360,1440,2160)
   await el('range').fill('359');await paused(359,true)
   await click('next');await paused(0,true)
   await click('prev');await paused(359,true)
   await p.keyboard.press('Home');await paused(0,true)
   await p.locator('[data-view="sleeve"] button').count()
   await el('focus').locator('button').nth(1).click()
   await p.waitForTimeout(300);await p.screenshot({path:out+'-zoom.png'})
   await el('focus').locator('button').nth(2).click()
   await p.waitForTimeout(300);await p.screenshot({path:out+'-legs.png'})
   await el('focus').locator('button').first().click()
   for(let [i,v] of [[1,['Full-15s',450,1080,1800]],[2,['Amadeus-15s',450,1920,1440]],[3,['Wardrobe-360',360,2160,1200]],[4,['Wardrobe-15s',450,2240,1120]],[5,['Compare-10-11',450,1728,1440]]]){
      await p.locator('nav button').nth(i).click()
      await inspect(...v)
      if(i===2)await paused(229)
      const n=i===3?180:229
      await el('beats').locator('button').nth(i===3?4:6).click()
      await paused(n,i===1)
      if(i===1){
        for(let [j,name,raw] of [[1,'Shirt','Outfits/Shirt/Motion'],[3,'Labcoat','Outfits/Laboratory/Motion'],[4,'Winter','Outfits/Winter/Motion'],[2,'Full','Full']]){
          await p.locator('#clothes button').nth(j).click()
          await inspect(name+'-15s',450,1080,1800)
          await paused(n,true)
          assert.equal(await el('still').getAttribute('src'),'Frames/'+raw+'/229.png')
          assert.equal(await el('stillLink').getAttribute('href'),'Frames/'+raw+'/229.png')
        }
        await p.keyboard.press('Shift+ArrowRight');await paused(n+15,true)
        await p.keyboard.press('Shift+ArrowLeft');await paused(n,true)
      }
      await el('speed').selectOption('.25')
      await click('toggle')
      await play()
      await p.waitForFunction(n=>document.querySelector('video').currentTime>n/30+.1,n)
      assert.equal(await el('v').evaluate(v=>v.playbackRate),.25)
      await el('speed').selectOption('.5')
      await el('toggle').focus()
      await p.keyboard.press('Space')
      await stop()
      await el('speed').selectOption('1')
      await el('range').fill(String(n));await paused(n,i===1)
      if(i!==1)await p.screenshot({path:out+'-'+i+'.png'})
   }
   await p.locator('nav button').nth(1).click()
   await inspect('Full-15s',450,1080,1800)
   await el('range').fill('449');await paused(449,true)
   await click('next');await paused(0,true)
   await el('range').fill('156');await paused(156,true)
   await click('fullscreen')
   await p.waitForFunction(()=>document.fullscreenElement?.id==='player')
   await p.evaluate(()=>document.exitFullscreen())
   for(const link of await p.locator('a[href]').evaluateAll(aa=>aa.map(a=>a.getAttribute('href')))){
      assert(link&&fs.existsSync(path.join(target,link)),link)
   }
   assert.deepEqual(fail,[])
 }catch(e){console.error('Report',fail,observed);await p.screenshot({path:out+'-failure.png'});throw e}
 finally{console.log('Layout or completed test',observed,fail)}
 fs.writeFileSync(out+'.json',JSON.stringify({observed,fail,case:'local offline, dimensions, still, frame keys, loop, wardrobe, speed, fullscreen and file links'},null,2))
 }finally{await b.close()}
}
run().catch(e=>{console.error(e);process.exitCode=1})
