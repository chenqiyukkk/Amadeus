// node integration/check-native-layout.cjs
// Run the real stage geometry and host bridge in an isolated headless Chromium.
// The browser talks over inherited pipes. All requests are fulfilled in memory
// or rejected. No artwork, production browser profile, desktop or network service.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {spawn} = require('node:child_process');
const root = path.resolve(__dirname, '..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const avatar = file => read('avatar/kurisu2d/' + file);
const url = 'https://amadeus.invalid/wallpaper.html?view=full&fps=60';
const files = new Map([
  [url, ['text/html', avatar('index.html')]],
  [new URL('style.css', url).href, ['text/css', avatar('style.css')]],
  [new URL('bundle.js', url).href, ['text/javascript',
    '(() => {const sourceImages = {}; function makeCharacter(){return ()=>{};}\n' +
    ['pose-hips.js','motion.js','attention.js','gait.js','turn-head.js','turn-body.js',
      'stroll.js','walk-controller.js','stage.js'].map(avatar).join(';\n') + '\n})();']]
]);
const injection = [
  'window.chrome ||= {}; window.chrome.webview=new EventTarget();',
  'window.postTest=data=>chrome.webview.dispatchEvent(new MessageEvent("message",{data}));',
  read('desktop/bridge.js'), read('desktop/NativeLayout.js')
].join(';\n');

const browser = ['Microsoft/Edge/Application/msedge.exe', 'Google/Chrome/Application/chrome.exe']
  .flatMap(file => [process.env.ProgramFiles, process.env['ProgramFiles(x86)']].filter(Boolean)
    .map(base => path.join(base, file))).find(file => fs.existsSync(file));
if (!browser) throw Error('A local Chrome or Edge installation is required.');
const profile = fs.mkdtempSync(path.join(__dirname, 'check-native-layout.tmp-'));
const child = spawn(browser, ['--headless=new','--remote-debugging-pipe','--no-first-run',
  '--no-default-browser-check','--disable-extensions','--disable-sync','--disable-background-networking',
  '--disable-component-update','--disable-default-apps','--disable-breakpad','--disable-gpu',
  '--host-resolver-rules=MAP * ~NOTFOUND','--user-data-dir=' + profile,'about:blank'],
  {windowsHide:true, stdio:['ignore','ignore','pipe','pipe','pipe']});
child.stderr.on('data', data => {
  const code = data.toString().match(/(?:ERROR|FATAL):[A-Za-z0-9_./\\-]+\(\d+\)|access(?: is)? denied|sandbox|remote debugging/gi);
  if (code) console.error(code.join(' '));
});
const pending = new Map(), delay = ms => new Promise(resolve => setTimeout(resolve,ms));
const exited = new Promise(resolve => child.once('exit', code => {
  for(const [id,notify] of pending) {notify({error:{message:'Chromium exited ('+code+')'}});pending.delete(id);}
  resolve(code);
}));
let serial = 0, buffer = '', sessionId;
function send(method, params = {}, session = sessionId) {
  return new Promise((resolve, reject) => {
    const id = ++serial;
    const timer = setTimeout(() => reject(Error('Timeout: ' + method)), 12000);
    pending.set(id, msg => {
      clearTimeout(timer);
      if (msg.error) reject(Error(method + ': ' + msg.error.message));
      else resolve(msg.result);
    });
    child.stdio[3].write(JSON.stringify({id, method, params, sessionId:session || undefined}) + '\0');
  });
}
child.stdio[4].setEncoding('utf8');
child.stdio[4].on('data', chunk => {
  buffer += chunk;
  while (buffer.includes('\0')) {
    const end = buffer.indexOf('\0');
    const msg = JSON.parse(buffer.slice(0,end));
    buffer = buffer.slice(end + 1);
    if (pending.has(msg.id)) { pending.get(msg.id)(msg); pending.delete(msg.id); }
    if (msg.method === 'Fetch.requestPaused') {
      const {requestId, request} = msg.params, resource = files.get(request.url);
      if (resource) void send('Fetch.fulfillRequest', {requestId, responseCode:200,
        responseHeaders:[{name:'Content-Type',value:resource[0] + '; charset=utf-8'}],
        body:Buffer.from(resource[1]).toString('base64')});
      else void send('Fetch.failRequest', {requestId,errorReason:'BlockedByClient'});
    }
  }
});
async function evaluate(expression) {
  const {result, exceptionDetails} = await send('Runtime.evaluate', {expression, returnByValue:true, awaitPromise:true});
  if (exceptionDetails) throw Error(exceptionDetails.exception?.description || exceptionDetails.text);
  return result.value;
}
async function waitFor(condition) {
  for (let i = 0; i < 100; ++i) {
    if (await evaluate(condition)) return;
    await delay(40);
  }
  throw Error('Page timeout ' + condition + ': ' + JSON.stringify(await evaluate('({...document.body?.dataset,bridge:typeof postTest,layout:typeof amadeusLayout,anchors:typeof amadeusAvatar})')));
}
async function main() {
  const target = await send('Target.createTarget', {url:'about:blank'});
  ({sessionId} = await send('Target.attachToTarget', {targetId:target.targetId, flatten:true}));
  await send('Page.enable');
  await send('Fetch.enable', {patterns:[{urlPattern:'*'}]});
  await send('Page.addScriptToEvaluateOnNewDocument', {source:injection});
  await send('Page.navigate', {url});
  await waitFor('document.body?.dataset.ready==="true" && !!window.amadeusLayout?.measure()');
  const initial = await evaluate('amadeusLayout.measure()');
  assert.equal(initial.heightPercent,72);
  assert.equal(initial.position,'center');
  assert(initial.safe && Math.abs(initial.actualPercent - 72) < .2);
  assert.equal(await evaluate('amadeusLayout.set(61,"left",[0,0,0,0])'),false);
  assert.equal(await evaluate('amadeusLayout.set(72,"left",[0,0,0,-1])'),false);
  assert.equal(await evaluate('amadeusLayout.set(72,"top",[0,0,0,0])'),false);
  assert.equal(await evaluate('amadeusLayout.set(72,"center",[0,0,0,9999])'),false);
  assert.equal(await evaluate('amadeusLayout.measure().position'),'center');
  let count = 0, centered = 0, portraits = 0;
  for (const [width,height,deviceScaleFactor,edges] of [
    [1920,1080,2,[0,0,0,96]], [1366,768,1,[0,0,0,48]],
    [1365,767,1.25,[0,54,0,0]], [1280,720,1.5,[75,0,0,0]],
    [1024,768,1,[0,0,46,0]], [720,1280,1.5,[0,0,0,72]]
  ]) {
    const w = Math.round(width * deviceScaleFactor), h = Math.round(height * deviceScaleFactor);
    await send('Emulation.setDeviceMetricsOverride', {width,height,deviceScaleFactor,mobile:false});
    await evaluate('postTest({type:"viewport",w:' + w + ',h:' + h + '})');
    await waitFor('amadeusLayout.measure()?.width===' + w + ' && amadeusLayout.measure()?.height===' + h);
    await evaluate('postTest({type:"state",detail:{state:"speaking",action:"raise_hand",text:"测".repeat(54)},ja:"あ".repeat(240)})');
    await evaluate('postTest({type:"mouth",active:true,open:.42})');
    await waitFor('document.body.dataset.audioOpening==="0.420"');
    for (const chrome of [false,true]) for (const percent of [58,72,80]) for (const side of ['left','center','right']) {
      const safe=edges.slice();
      if(chrome){safe[1]+=Math.ceil(32*deviceScaleFactor);safe[3]+=Math.ceil(82*deviceScaleFactor);}
      const args = JSON.stringify([percent,side,safe,chrome]);
      const m = await evaluate('amadeusLayout.set(...' + args + ') && amadeusLayout.measure()');
      assert(m && m.safe, JSON.stringify(m));
      assert.equal(m.position,side);
      assert.deepEqual(m.insets,safe);
      assert(Math.abs(m.actualPercent-percent*(chrome?(h-safe[1]-safe[3])/h:1)) < .3, JSON.stringify(m));
      assert(m.feetY < m.captionZone.top && m.captionZone.bottom <= h-safe[3]);
      assert(m.caption && m.caption.top > m.feetY && m.caption.bottom <= h-edges[3]);
      assert(m.actor.left >= edges[0]-1 && m.actor.right <= w-edges[2]+1);
      assert(m.leftFoot.x < m.centerX && m.rightFoot.x > m.centerX && m.eyes.y < m.feetY);
      assert(side==='left' ? m.centerX<w/2 : side==='right' ? m.centerX>w/2 : Math.abs(m.centerX-w/2)<1);
      assert(await evaluate('Math.abs(amadeusLayout.measure().actor.width/actor.width-amadeusLayout.measure().actor.height/actor.height)<.001'));
      assert(await evaluate('caption.dataset.ja.length===240 && caption.textContent.length>0 && getComputedStyle(caption,"::after").display==="block"'));
      // A real open chat overlaps the old caption band. Its left edge used
      // to become the right edge of the entire layout, shifting even "嗨".
      for (const edge of ['right','left','closed']) {
        const cw=Math.round(w*.29), bottom=h-safe[3]-Math.ceil(16*deviceScaleFactor);
        const left=edge==='right'?w-safe[2]-cw:safe[0];
        const rect=edge==='closed'?{left:0,top:0,right:0,bottom:0}:
          {left,top:bottom-Math.round(h*.32),right:left+cw,bottom};
        const a=await evaluate('postTest('+JSON.stringify({type:'desktop-card',...rect})+');amadeusLayout.measure()');
        const c=a.caption;
        assert(c && Math.abs(c.left+c.width/2-w/2)<1,
          'caption drifts with '+edge+' card '+JSON.stringify({w,center:c?.left+c?.width/2,rect}));
        assert(a.safe && c.top>m.feetY && c.bottom<=h-safe[3] &&
          (c.left>=rect.right-1||c.right<=rect.left+1||c.top>=rect.bottom-1||c.bottom<=rect.top+1),
          'caption touches card, feet or Taskbar '+JSON.stringify({c,rect}));
        ++centered;
      }
      ++count;
      if (side === 'center' && percent === 72)
        console.log(w+'x'+h,'desktopBars='+chrome,'DPR='+deviceScaleFactor,'body='+m.actualPercent+'%','feet='+m.feetY,
          'caption='+m.caption.top+'..'+m.caption.bottom,'workBottom='+(h-safe[3]));
    }
    await evaluate('postTest({type:"mouth",active:false,open:0});postTest({type:"state",detail:{state:"idle",action:"none",text:""}})');
    await waitFor('amadeusLayout.measure().caption===null && document.body.dataset.audioClock==="false"');
    for (const mode of ['front','folded']) {
      await evaluate('postTest('+JSON.stringify({type:'motion',mode})+')');
      await waitFor('document.body.dataset.art==="'+mode+'" && amadeusAvatar.getAnchors()?.art==="'+mode+'"');
      const check=await evaluate('(()=>{amadeusLayout.set(80,"right",'+JSON.stringify(edges)+');'+
        'postTest({type:"state",detail:{state:"speaking",action:"wink",text:"下方的字幕会跟着人物跑吗？"},ja:"動かないわよ。"});'+
        'const c=caption.getBoundingClientRect();return {mid:(c.x+c.width/2)/innerWidth,y:c.top/innerHeight,bottom:c.bottom/innerHeight}})()');
      assert(Math.abs(check.mid-.5)*w<1 && check.y>.72 && check.bottom*h<=h-edges[3]+1,mode+JSON.stringify(check));
      await evaluate('postTest({type:"state",detail:{state:"idle",action:"none",text:""}})');
      if(width===1365) {
        const tapped=await evaluate('(()=>{const {x,y}=amadeusAvatar.getAnchors().eyes;postTest({type:"actor-tap",x,y});return document.body.dataset.contact})()');
        assert.equal(tapped,'face',mode+' receives physical face taps');
        await waitFor('document.body.dataset.contact==="none"');
      }
      ++portraits;
    }
    await evaluate('postTest({type:"motion",mode:"full"})');
    await waitFor('!!amadeusLayout.measure()');
  }
  // Desktop click coordinates are expressed after physical layout, but the
  // actor's hit zones are defined on its original canvas. Exercise the scale.
  await evaluate('amadeusLayout.set(58,"left",[0,0,0,72])');
  const pathProbe=await evaluate(`(()=>{
    const api=amadeusLayout, a=api.measure(), r=api.floor();
    const bad=[api.shift(Infinity),api.shift(NaN),api.shift(r.max+99)];
    api.shift(r.max);
    const b=api.measure();
    api.shift(0);
    const restored=api.measure().centerX===a.centerX;
    api.avoid({left:Math.floor(a.actor.right+50),top:0,right:a.width,bottom:a.height});
    const capped=api.floor().max;
    api.avoid({left:0,top:0,right:0,bottom:0});
    return {bad,restored,moved:b.centerX-a.centerX,safe:b.safe,span:r.max,capped};
  })()`);
  assert(pathProbe.restored && pathProbe.bad.every(v=>v===false) && pathProbe.moved>1 &&
    pathProbe.safe && pathProbe.capped<pathProbe.span,JSON.stringify(pathProbe));
  for (const [offset,expected] of [[-155,'crown'],[0,'face'],[338,'shoulder']]) {
    const contact=await evaluate('(()=>{const m=amadeusLayout.measure(); postTest({type:"actor-tap",'+
      'x:m.eyes.x/m.width,y:(m.eyes.y+('+offset+')*m.bodyHeight/4318)/m.height});return document.body.dataset.contact})()');
    assert.equal(contact,expected,'normalized tap zone');
    await waitFor('document.body.dataset.contact==="none"');
    await delay(180);
  }
  await evaluate('postTest({type:"motion",mode:"collect"})');
  await waitFor('document.body.dataset.motion==="reach" && amadeusLayout.measure().safe');
  await waitFor('document.body.dataset.motion==="store" && amadeusLayout.measure().safe');
  await waitFor('document.body.dataset.motion==="home" && amadeusLayout.measure().safe');
  assert(await evaluate('!window.__amadeusStageFault && document.body.dataset.walk==="false"'));
  console.log('PASS', count, 'layouts,',centered,'centered captions,',portraits,'portraits, physical taps, defaults, invalid settings, bilingual text, mouth and pickup');
}
main().catch(error => { console.error(error); process.exitCode=1; }).finally(async () => {
  if (child.exitCode === null) await send('Browser.close',{},null).catch(()=>{});
  await Promise.race([exited,delay(2000)]);
  if (child.exitCode === null) { child.kill(); await exited; }
  const actual = fs.realpathSync(profile);
  if (path.dirname(actual) !== fs.realpathSync(__dirname) ||
      !/^check-native-layout\.tmp-[a-z0-9]{6}$/i.test(path.basename(actual))) throw Error('Unsafe temporary path');
  fs.rmSync(actual, {recursive:true, force:true, maxRetries:8, retryDelay:150});
});
