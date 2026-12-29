'use strict';
const fs=require('node:fs'), path=require('node:path'),{pathToFileURL}=require('node:url');
const out=path.join(__dirname,'proof');
const tmp=path.join(__dirname,'.work');
for(const dir of [tmp,out])fs.mkdirSync(dir,{recursive:true});
process.env.TEMP=process.env.TMP=process.env.TMPDIR=tmp;
const core = process.env.PLAYWRIGHT_CORE||['playwright-core',path.resolve(__dirname,'../node_modules/playwright-core')]
  .find(m=>{try{return !!require.resolve(m);}catch{return false;}});
if(!core)throw Error('Set PLAYWRIGHT_CORE to an installed playwright-core directory.');
const {chromium}=require(core);
const executablePath=process.env.CHROME_PATH||['Google/Chrome/Application/chrome.exe','Microsoft/Edge/Application/msedge.exe']
  .flatMap(n=>[process.env.ProgramFiles,process.env['ProgramFiles(x86)']].filter(Boolean).map(base=>path.join(base,n))).find(fs.existsSync);
async function run(test) {
  const browser=await chromium.launch({headless:true,executablePath,args:['--disable-background-networking','--disable-component-update',
    '--disable-sync','--host-resolver-rules=MAP * ~NOTFOUND','--disable-breakpad','--disable-extensions','--no-default-browser-check']});
  try { await test(browser); } finally { await browser.close(); }
}
const entry=pathToFileURL(path.join(__dirname,'demo.html')).href;
async function open(browser,{width=1600,height=1000,ratio=1,start='guide',...other}={}) {
  const page=await browser.newPage({viewport:{width,height},deviceScaleFactor:ratio,locale:'zh-CN',offline:true,...other});
  page.setDefaultTimeout(5500);
  page.faults=[];
  page.on('pageerror',err=>{page.faults.push(err.message);console.error(err);});
  page.on('console',m=>{if(m.type()==='error'){page.faults.push(m.text());console.error(m.text());}});
  await page.goto(entry+(start?'?start='+start:''));
  await page.waitForSelector('body[data-ready="true"]',{timeout:15000});
  return page;
}
module.exports={run,open,out,tmp,entry};
