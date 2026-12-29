'use strict';
// Deterministic event interleavings between UI callbacks and a 30fps take.
// Does not open files dragged by the user, launch processes or speak.
const fs=require('fs'),path=require('path'),vm=require('vm'),assert=require('assert/strict');
const body=fs.readFileSync(path.join(__dirname,'../player/sequence.js'),'utf8');
function trial(){
 const names=['idle','idle_breathe','idle_shift','idle_study','reach','offer','store','return_file','wave','nod','cross_arms','listen','ponder','wink','fix_hair','stride_l3','stride_r3','stride_l6','stride_r6'];
 function pack(ppu=1088){const wardrobe={};for(const outfit of ['classic','lab']){
    const clips=wardrobe[outfit]={};
    for(const id of names){
      const seconds=id.startsWith('idle')?3:id.startsWith('stride')?2:1,n=seconds*30;
      const frames=Array.from({length:n+1},(_,i)=>({page:(Math.floor(i/6)+names.indexOf(id)*16)+(outfit==='lab'?1000:0)+ppu*10,
         walk:[(id.includes('_l')?-1:1)*(id.endsWith('6')?6:3)*560*i/n,0,0,0],hand:[0,0],ppu}));
      clips[id]={id,seconds,frames};
    }
 }return {ppu,wardrobe}}
 const book={...pack(),design:4310,height:1.62,quantum:560};
 const handlers={},data={art:'full',outfit:'classic',state:'idle',motion:'home',pickup:'clear',hover:'false',taps:'0',action:'none'};
 const emit=(kind,detail)=>handlers['amadeus:'+kind]({detail});
 const host={document:{hidden:false},window:{},book,durations:{none:0,wave:1,nod:1},fire:()=>{},addEventListener:(e,f)=>handlers[e]=f,
  step:(x,l,r)=>Math.max(0,Math.min(1,(x-l)/(r-l)))};
 const view={w:1920,h:1080,s:.18},store={pin(){},clean(){},cue(){},demand:()=>true,failed:()=>false};
 const factory=vm.runInNewContext(body+'\ntimeline',host);
 const timeline=factory(data,{matches:false},()=>view,()=>false,store);
 const order=[],frames=[];
 function tick(n,dt=1/30){
    while(n-->0){
      const f=timeline.advance({art:data.art},dt);
      if(!f)continue;
      const id=f.id+(f.shortcut?'*':'');
      if(order.at(-1)!==id)order.push(id);
      frames.push({...f,index:+data.frameIndex});
    }
    return frames.at(-1);
 }
 const pickup=(phase,shortcut=false)=>{data.pickup=phase;emit('pickup',{phase,shortcut})};
 const action=(key,state='idle')=>{data.action=key;data.state=state;emit('state',{text:'',action:key,state})};
 return {tick,pickup,action,emit,order,frames,host,data,store,view,pack};
}
for(const gap of [0,7,28,45,56,75]){
 const {tick,pickup,order,data}=trial();
 pickup('preview',true);tick(5);pickup('return',true);tick(gap);
 pickup('preview');tick(120);
 assert.equal(data.grasp,'true','Second file disappeared during handoff, gap='+gap+' '+order.join());
 pickup('store');tick(90);
 assert.deepEqual(order.filter(x=>!x.startsWith('idle')),['reach*','return_file*','reach','store']);
 assert.equal(data.itemVisible,'false');
}
for(const phase of ['clear','store','return']){
 for(const n of [0,9,34,72]){
    const {tick,pickup,order,data,action}=trial();
    pickup('preview');tick(n);pickup(phase);action('wave','speaking');tick(180);
    assert.deepEqual(order.filter(x=>!x.startsWith('idle')),['reach',{clear:'offer',store:'store',return:'return_file'}[phase],'wave']);
    assert.equal(data.itemVisible,'false');
 }
}
{
 const {emit,tick,order,pickup,data}=trial();
 pickup('preview');tick(39);pickup('return');tick(12);pickup('preview');emit('fps',{fps:0,paused:true});
 tick(60);assert.equal(data.itemVisible,'false');assert.equal(order.at(-1),'idle');
}
console.log('PASS consecutive drops, short or held menus, queued gesture and pause');

{
 const {pack,host,view,data,tick,action,store,frames}=trial();
 host.book.compact=pack(768);
 let pinned=-1;
 store.pin=clip=>{pinned=clip.frames[0].ppu};
 assert.equal(tick(1).ppu,768,'1080p full view should use lower-resolution artwork');
 assert.equal(pinned,768);
 action('wave','speaking');tick(7);
 const n=+data.frameIndex;
 let hold=true;store.demand=()=>hold?null:true;
 view.s=.390;
 assert.equal(tick(1).ppu,768,'stale frame must retain the correct registration');
 hold=false;
 assert.equal(tick(1).ppu,1088);
 assert.equal(pinned,1088);assert.equal(data.frameIndex,String(n+1),'resize should not lose a frame');
 view.s=.182;data.art='close';assert.equal(tick(1).ppu,1088);
 data.art='full';data.outfit='lab';assert.equal(tick(1).ppu,768);
 assert.equal(data.wardrobe,'lab');assert.equal(frames.at(-1).id,'wave');
 store.failed=()=>true;store.demand=clip=>clip.frames[0].ppu===768?null:true;
 const point=+data.frameIndex;tick(1);
 assert.equal(tick(1).ppu,1088);
 assert.equal(data.frameIndex,String(point+1),'missing page must fall back to identical large take');
 assert.equal(frames.at(-1).id,'wave');
}
console.log('PASS resolution handoff during action, retained frame, corrupt compact page');
for (const n of [0,3,8,22,33]){
  const {tick,pickup,frames,action}=trial();
  pickup('preview');tick(n);pickup('clear');action('wave','speaking');tick(160);
  for(const id of ['reach','offer','wave']){
    const indices=Array.from(new Set(frames.filter(x=>x.id===id).map(x=>x.index)));
    assert.deepEqual(indices, Array.from({length:31},(_,k)=>k),'dropped frames when receipt arrived at '+n+' on '+id);
  }
}
{
 const {tick,store,action,frames}=trial();
 const next=[];
 store.demand=(clip,i,tail)=>{next.push([clip.id,i,tail.id]);return true};
 action('wave','speaking');tick(8);action('nod','speaking');tick(159);
 const count=new Set(frames.filter(f=>f.id==='wave').map(f=>f.index)).size;
 assert.equal(count,31,'a normal queued gesture cut short the preceding action');
 assert(next.some(([id,i,tail])=>id==='nod'&&i>=26&&tail==='idle_breathe'),'did not prepare the correct following pose');
 assert(next.some(([id,i,tail])=>id==='idle_breathe'&&i>=86&&tail==='idle'),'idle loop did not prepare the next rest');
}
console.log('PASS early receipts, full gesture samples and idle lookahead');
