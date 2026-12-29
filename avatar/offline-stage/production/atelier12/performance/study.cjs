const fs=require('fs'),old=process.env.OLD||require('node:path').resolve(__dirname,'../../../review/20261228-Atelier06'),src=require(old+'/Player/scene/meta0.json');
const poses=Object.values(src).map(m=>m.options);
const angles=[0,-35,-45,-50,-55,-60,-65,-70,-75,-80,-85,-90,-95,-100,-105,-110,-120,-135,180,135,110,100,95,90,85,80,75,70,65,60,55,50,45];
const hands=[156,164,174,218,229,241,300,322,370,386,407,416];
const shot=(ids,close=false)=>ids.map(i=>{let {width,height,sample,frame,meter,top,x,...p}=poses[i];let wave=i<196; return {...p,x:wave?.205:0,meter:wave?2860:2210,top:wave?1.58:1.372}});
fs.writeFileSync('study.json',JSON.stringify([{cam:'angles',dir:'face',angles,w:832,h:864,meter:2990,top:1.63,sample:2},{cam:'modules',dir:'hand',poses:shot(hands),w:1240,h:1072,top:1.58,meter:2160,sample:2}]));
module.exports={poses,angles,hands,shot};