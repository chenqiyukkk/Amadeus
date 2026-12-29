'use strict';
// Register the head of the actual transparent plate to its projected neck.
// Position differences and acceleration are in pixels at a fixed 440 px/m.
// These are diagnostic signals for reviewing drawings, not art-quality scores.
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const sharp=require(process.env.SHARP_PATH||'sharp');
const [src,out,pattern='^stride_']=process.argv.slice(2);
const round=n=>+n.toFixed(3);
const sort=a=>a.sort((a,b)=>a-b);
const percentile=(s,n)=>s[Math.min(s.length-1,Math.floor((s.length-1)*n))];
const metrics=['head','face','hair','center','left','right','span','top','eye','jaw'];
async function trace(dir,cam,pivot,idx,eye){
  const R=cam.meter,U=440/R;
  const [ox,oy]=pivot;
  const l=Math.round(ox-R*.175),t=Math.round(oy-R*.256),w=Math.round(R*.35),h=Math.round(R*.249);
  assert(l>=0&&t>=0&&l+w<=cam.width&&h+t<=cam.height);
  const p=await sharp(path.join(dir,idx+'.png')).extract({left:l,top:t,width:w,height:h}).ensureAlpha().raw().toBuffer();
  let head=0,face=0,hair=0,center=0,top=Infinity,jaw=0;
  const lines=[],extras=[],pupil=[];
  for(let y=0;y<h;y++){
    let lo=w,hi=0,fl=w,fr=0;
    for(let x=0,i=y*w*4;x<w;x++,i+=4){
       if(p[i+3]<128)continue;
       const r=p[i],g=p[i+1],b=p[i+2];
       lo=Math.min(lo,x);hi=x;
       if(Math.abs(x+l-eye[0])<R*.018&&Math.abs(y+t-eye[1])<R*.018&&b>=g+10&&b>=r+12&&r>15&&b>38)pupil.push(x);
       head++;center+=x;
       if(r>165&&r>g+7&&g>=b+1&&r-g<84){face++;fl=Math.min(fl,x);fr=x;}
       if(r>36&&r>g+24&&r<176&&g<98)hair++;
    }
    if(hi-lo>.008*R)top=Math.min(y,top);
    const m=(oy-t-y)/R;
    if(m<.175&&m>.050)lines.push([lo,hi]);
    if(m<.087&&m>.048&&fl<fr)extras.push((fl+fr)/2);
    if(fr-fl>.014*R&&m<.061)jaw++;
  }
  const avg=a=>a.reduce((s,b)=>s+b,0)/a.length;
  assert(head>0&&face>0&&hair>0&&Number.isFinite(top)&&extras.length);
  const left=avg(lines.map(x=>x[0])),right=avg(lines.map(x=>x[1]));
  return {head:round(head*U*U),face:round(face*U*U),hair:round(hair*U*U),center:round((center/head+l-ox)*U),
    left:round((left+l-ox)*U),right:round((right+l-ox)*U),span:round((right-left)*U),
    top:round((oy-t-top)*U),skinMid:round((avg(extras)+l-ox)*U),eye:round(((pupil.length?avg(pupil):eye[0]-l)+l-ox)*U),irisPixels:pupil.length,jaw:round(jaw*U)};
}
(async()=>{
 const clips=[];
 for(const wear of ['classic','lab']){
  if(!fs.existsSync(path.join(src,wear)))continue;
  for(const id of fs.readdirSync(path.join(src,wear))){
    if(!new RegExp(pattern).test(id))continue;
    const dir=path.join(src,wear,id);
    const {cam,clip,frames}=JSON.parse(fs.readFileSync(path.join(dir,'take.json'))),data=[];
    for(let offset=0;offset<clip.poses.length;offset+=4){
      data.push(...await Promise.all(clip.poses.slice(offset,offset+4).map(async(pose,i)=>{
        const j=offset+i;
        return {j,a:round(pose.look),...await trace(dir,cam,frames[j].pivot,j,clip.steps>0?frames[j].eyeA:frames[j].eyeB)};
      })));
    }
    clips.push({wear,id,data});
  }
 }
 assert(clips.length);
 const summary={}; console.log('untracked',clips.flatMap(c=>c.data.filter(x=>!x.irisPixels)).length);
 for(const key of metrics){
   const area=['head','face','hair'].includes(key),delta=[];
   for(const c of clips){
     const scale=area?100/c.data[0][key]:1;
     for(let i=1;i<c.data.length;i++){
       const p=c.data[i],b=c.data[i-1],step=(p[key]-b[key])*scale;
       const v=i>1?Math.abs(step-(b[key]-c.data[i-2][key])*scale):0;
       delta.push({shot:c.wear+'/'+c.id+'/'+i,a:p.a,step:round(Math.abs(step)),acc:round(v)});
     }
   }
   const d=sort(delta.map(x=>x.step)),q=sort(delta.map(x=>x.acc)),largest=k=>delta.sort((a,b)=>b[k]-a[k]).slice(0,5);
   summary[key]={unit:area?'percent of first frame':'px at 440 px/m',p99:percentile(d,.99),acc99:percentile(q,.99),max:largest('step'),peaks:largest('acc')};
   console.log(key,summary[key].p99,d.at(-1),summary[key].max[0].shot,q.at(-1),summary[key].peaks[0].shot);
 }
 fs.writeFileSync(out,JSON.stringify({fps:30,frames:clips.reduce((n,c)=>n+c.data.length,0),summary,clips}));
})().catch(e=>{console.error(e.stack);process.exitCode=1})
