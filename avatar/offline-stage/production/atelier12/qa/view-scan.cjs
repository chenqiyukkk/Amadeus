'use strict';
// Angle sweep diagnostics. Restrict the measurements to the rotating head,
// above collar and torso. Positions are in the 1500 px/m projection.
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp');
const [source,destination]=process.argv.slice(2);
const shots=JSON.parse(fs.readFileSync(path.join(source,'shots.json'),'utf8'));
assert.equal(shots.length,181);sharp.cache(false);sharp.concurrency(1);
const round=x=>Math.round(x*1000)/1000;
async function inspect(id,angle){
 const p=await sharp(path.join(source,id+'.png')).ensureAlpha().raw().toBuffer({resolveWithObject:true});
 const {width:w,height:h,channels:n}=p.info;
 assert.equal(w,520);assert.equal(h,545);assert.equal(n,4);
 const b=p.data;
 const A={angle,id,head:0,face:0,lo:w,hi:0,top:h,mid:0,iris:0,ix:0,iy:0,void:0},rows=[];
 for(let y=0;y<=347;y++){
    let first=w,last=-1,total=0;
    for(let j=y*w*4,x=0;x<w;x++,j+=4){
       if(b[j+3]<128)continue;
       if(first===w)first=x;last=x;
       A.mid+=x;A.head++;total++;
       const r=b[j],g=b[j+1],blue=b[j+2];
       if(r>165&&r>g+7&&g>=blue+1&&r-g<84)A.face++;
       if((x-w/2)*Math.sign(angle||1)>=-130&&y>164&&y<276&&blue>=g+10&&blue>=r+12&&r>15&&blue>38){
          A.iris++;A.ix+=x;A.iy+=y;
       }
    }
    if(total>=5){A.top=Math.min(A.top,y);A.lo=Math.min(A.lo,first);A.hi=Math.max(A.hi,last)}
    if(y>=120&&y<=318)rows.push([first,last]);
    if(y>=185&&y<276)A.void+=Math.max(0,last-first+1-total);
 }
 assert(A.top>=1&&A.lo>3&&A.hi<w-4&&A.head>60000&&A.iris>2,id);
 A.ix=round(A.ix/A.iris);A.iy=round(A.iy/A.iris);A.mid=round(A.mid/A.head);
 A.width=A.hi-A.lo+1;
 return {measure:A,rows,b};
}
(async()=>{
 const stats=[],deltas=[];let prev=null;
 for(const [i,[id,p]] of shots.entries()){
    assert.equal(p.look,i-90);
    const cur=await inspect(id,p.look);stats.push(cur.measure);
    if(prev){
       const d={angle:p.look};
       for(const name of ['mid','head','face','top','width','void']){
          const fact=name==='head'||name==='face'?100/prev.measure[name]:1;
          d[name]=round(Math.abs(cur.measure[name]-prev.measure[name])*fact);
       }
       let avg=0,worst=0,edgePixels=0;
       for(let j=0;j<cur.rows.length;j++)for(let k=0;k<2;k++){
          const x=Math.abs(cur.rows[j][k]-prev.rows[j][k]);
          avg+=x;worst=Math.max(worst,x);
       }
       for(let j=0;j<520*347*4;j+=4)if((cur.b[j+3]>127)!==(prev.b[j+3]>127))edgePixels++;
       d.edgePx=round(avg/(2*cur.rows.length));d.worstRow=worst;d.edgeChangePercent=round(100*edgePixels/cur.measure.head);
       deltas.push(d);
    }
    prev=cur;
 }
 const summary={};
 for(const key of Object.keys(deltas[0]).slice(1)){
   const order=[...deltas].sort((a,b)=>b[key]-a[key]);
   summary[key]={peak:order[0][key],at:order[0].angle,p95:order[8][key],median:order[89][key]};
 }
 const extremes=[-90,-84,-78,-70,-60,-45,-23,0,23,45,60,70,78,84,90].map(i=>i+':'+stats[i+90].void);
 console.log(JSON.stringify(summary));console.log('void in silhouette around eyes',extremes.join(' '));
 fs.writeFileSync(destination,JSON.stringify({unit:'1500 px/m. Steps of one degree. head and face are % of previous area. void counts nonopaque pixels inside silhouette at eye level. Rows sampled above collar.',summary,stats,deltas}));
})().catch(e=>{console.error(e);process.exitCode=1})
