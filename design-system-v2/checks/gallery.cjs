'use strict';
const fs = require('node:fs'), path = require('node:path'), {pathToFileURL, fileURLToPath} = require('node:url');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '..'), tmp = path.join(root,'.work');
process.env.TEMP = process.env.TMP = process.env.TMPDIR = tmp;
const {chromium} = require(process.env.PLAYWRIGHT_CORE || 'playwright-core');
const executablePath = process.env.CHROME_PATH || ['Google/Chrome/Application/chrome.exe','Microsoft/Edge/Application/msedge.exe']
    .flatMap(file=>[process.env.ProgramFiles,process.env['ProgramFiles(x86)']].filter(Boolean).map(dir=>path.join(dir,file))).find(fs.existsSync);
async function test() {
    const browser = await chromium.launch({executablePath,headless:true,args:[
        '--disable-background-networking','--disable-component-update','--disable-sync','--disable-breakpad',
        '--host-resolver-rules=MAP * ~NOTFOUND','--disable-extensions','--no-default-browser-check']});
    try{
        const page = await browser.newPage({offline:true,locale:'zh-CN',viewport:{width:1440,height:1000}});
        const errors = [];
        page.on('pageerror',error=>errors.push(error.message));
        page.on('requestfailed',request=>errors.push(request.url()));
        page.on('request',request=>{ if(!request.url().startsWith("file:"))errors.push(request.url()); });
        await page.goto(pathToFileURL(path.join(root,'proof','index.html')).href);
        let count=0;
        for (const scene of ['light','busy','host']) {
            await page.locator('[value='+scene+']').check();
            for (const mode of ['clear','off','contrast','frost']) {
                await page.locator('[value='+mode+']').check();
                const result = await page.evaluate(async()=>{
                    const img = id=>document.getElementById(id);
                    await Promise.all(Array.from(document.images, i=>i.decode()));
                    const card = img('panel').getBoundingClientRect();
                    const scene = img('scene').getBoundingClientRect();
                    return {overlap:!img('panel').hidden && (card.left-scene.left)/scene.width < 1908/3200,
                        scene:img('scene').naturalWidth,card:img('panel').naturalWidth,hidden:img('panel').hidden,
                        compare:img('compare').naturalWidth, links:Array.from(document.links,a=>a.href)};
                });
                assert.equal(result.overlap,false);assert.equal(result.scene,3200);assert.equal(result.card,876);
                assert.equal(result.hidden,mode==='off');assert.equal(result.compare,3300);
                for(const url of result.links)assert(fs.existsSync(fileURLToPath(url)),url);
                if(mode==='clear'&&scene!=='host')await page.screenshot({path:path.join(tmp,scene+'-proof.png')});
                count++;
            }
        }
        for(const width of [360,768,1366,1920,3200,3840]) {
            await page.setViewportSize({width,height:840});
            assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth <= window.innerWidth),true);
        }
        assert.deepEqual(errors,[]);
        const log = 'PASS offline gallery. '+count+' scenes/material combinations, all linked files, no outside requests, no actor overlap. Viewport widths 360/768/1366/1920/3200/3840.';
        fs.writeFileSync(path.join(root,'proof','gallery.txt'),log+'\n');console.log(log);
    }finally{await browser.close();}
}
test().catch(error=>{console.error(error);process.exitCode=1;});
