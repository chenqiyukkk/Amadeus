
'use strict';
// A static local index. All previews come from actual Blender Workbench renders.
const {fs,path,cache,json,plan}=require('./shared.cjs');
const html=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const pad=n=>String(n).padStart(2,'0');
function createIndex(){
  const table=json(cache('timeline.json')),cards=json(cache('icons.json')),menu=json(plan);
  const collection={};
  for(const [k,v] of Object.entries(cards)){
    const sections=table.filter(t=>t.key===k);
    const {number,seconds}=sections[0];
    const label=menu.find(m=>m.id===k);
    const title=label?label.label:v.title.split(' · ').slice(1).join(' · ').split(' / ')[0];
    const group=number<=48?'互动':number<=52?'待机':number<=56?'文件交接':'左右行走';
    const category=label?label.group:group;
    const img=fs.readFileSync(cache(path.join('icons',k+'.png'))).toString('base64');
    const spans=sections.map(t=>'<span>'+t.start+'–'+t.end+'</span>').join('');
    (collection[group]||=[]).push(
      '<article id="'+html(k)+'"><div class="pose"><img width="228" height="228" alt="'+html(title)+'" src="data:image/png;base64,'+img+'">'+
      '<small>'+pad(number)+'</small><em>'+html(category)+'</em></div><div class="body"><h3>'+html(title)+'</h3><p>'+html(k)+'<b>'+seconds+' s</b></p>'+
      '<div class="range">'+spans+'</div></div></article>');
  }
  const sections=Object.entries(collection);
  const links=sections.map(([name,cards],i)=>'<a href="#g'+i+'">'+html(name)+' <strong>'+cards.length+'</strong></a>').join('');
  const content=sections.map(([name,cards],i)=>'<section id="g'+i+'"><header><h2>'+html(name)+'</h2><a href="#top">回到顶部 ↑</a></header><div class="deck">'+cards.join('')+'</div></section>').join('');
  const css=[
    'html{background:#f4f2ed;color:#292425;font:16px/1.55 "Microsoft YaHei UI","PingFang SC",sans-serif;font-variant-numeric:tabular-nums}',
    'body{max-width:1220px;margin:auto;padding:44px 5vw 64px}h1,h2,h3,p{margin:0}h1{font-size:clamp(30px,5vw,54px);font-weight:650;letter-spacing:.025em}',
    'h2{font-size:24px}h3{font-size:17px}a{color:#87392e;text-decoration:none}a:hover{text-decoration:underline}',
    'address{font:600 13px/1.6 Consolas,monospace;letter-spacing:.18em;color:#963e32}nav,header{display:flex;align-items:center;flex-wrap:wrap;gap:12px}nav{margin-top:24px}',
    'header{justify-content:space-between;margin:38px 0 12px;padding:0 0 9px;border-bottom:1px solid #c7bfb4}header a{font-size:13px}',
    'nav a{font-weight:600;padding:7px 16px;color:white;background:#73342d;border-radius:7px}strong{opacity:.75;padding-left:5px;font:500 14px Consolas,monospace}',
    'main>p{color:#5a5551;margin:8px 0 0;max-width:860px} .deck{display:grid;grid-template-columns:repeat(auto-fill,minmax(172px,1fr));gap:13px}',
    'article{overflow:hidden;background:#fff;border-radius:10px;border:1px solid #d8d4ce;break-inside:avoid}article:target{outline:3px solid #b24031}',
    '.pose{position:relative;background:#e0e2df}img{display:block;width:100%;height:auto}small,em{position:absolute;top:8px;font:normal 12px/1.4 Consolas,sans-serif;color:#605550}small{left:11px;font-size:15px}em{right:11px}',
    '.body{padding:10px 13px 12px}.body p{font:12px/1.8 Consolas,monospace;color:#605853;display:flex;justify-content:space-between;gap:3px}b{font-weight:normal;white-space:nowrap}',
    '.range{display:flex;flex-wrap:wrap;gap:4px 10px;margin-top:5px;font:600 15px/1.35 Consolas,monospace;color:#882f25}.range span:before{content:"F ";font-size:11px;color:#93645c}',
    'footer{border-top:1px solid #c7bfb4;margin-top:32px;padding-top:16px;color:#67605b;font-size:14px}',
    '@media(max-width:520px){body{padding:24px 4vw}.deck,nav{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}nav a{text-align:center}.body{padding:7px}.body p{font-size:11px}}',
    '@media print{body{padding:0}nav,header a{display:none}.deck{grid-template-columns:repeat(5,1fr);gap:6px}.range{font-size:12px}.body p{font-size:10px}.body{padding:6px}.pose em{display:none}}'
  ].join('\n');
  const doc='<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">'+
    '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; img-src data:; style-src \'unsafe-inline\'">'+
    '<title>Amadeus · Blender 动作索引</title><style>'+css+'</style><body id="top"><main><address>AMADEUS / BLENDER 4.5</address>'+
    '<h1>动作索引</h1><p>打开 Atelier-Full-Rig.blend，在时间轴输入卡片底部的起帧，按空格预演。按 Ctrl+F 查找动作名。鼠标放在时间轴上按 P 可框选循环范围，按 Alt+P 取消。</p>'+
    '<p>共 '+Object.keys(cards).length+' 个动作、'+table.length+' 段。拾起动作在三种交接方式前各用一次。右上角视图层可切换经典常服和白大褂。</p>'+
    '<nav>'+links+'</nav>'+content+'</main><footer>缩略图来自 Blender 工作台的实际预演帧，便于识别姿态。桌面成片使用独立的离线 GLSL 描线、材质和连续表情。</footer></body></html>\n';
  fs.writeFileSync(cache('Actions.html'),doc);
}
module.exports={createIndex};
if(require.main===module)createIndex();
