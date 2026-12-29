// Bake occlusion-correct expression alternatives by changing only the face
// uniforms. Sleeves, fingers, lashes and bangs still use the scene depth test.
// The export keeps the full hero frame followed by a temporary patch strip.
export function variants({out,renderer,camera,scene,params,width,height,sample,ppu,plant,id}) {
 const {floor,ceil,min,max}=Math;
 const at=(x,y,w,h)=>{
   const a=max(0,floor(x-w)),b=max(0,floor(y-h));
   return [a,b,min(width,ceil(x+w))-a,min(height,ceil(y+h))-b];
 };
 const {eyeA,eyeB,mouth}=plant;
 const lip=at(mouth[0],mouth[1],.033*ppu,.024*ppu);
 const eyes=at((eyeA[0]+eyeB[0])*.5,(eyeA[1]+eyeB[1])*.5,
   Math.abs(eyeA[0]-eyeB[0])*.5+.044*ppu,Math.abs(eyeA[1]-eyeB[1])*.5+.029*ppu);
 const active=id?.startsWith('idle')||id==='reach';
 const poses=[];
 const blink=params.blink.value,open=params.express.value.y,g=params.glance.value,d=params.affect.value.w;
 // Left and right pupil targets are exposed on held / resting poses.
 if(active){
   poses.push(['left',eyes,()=>params.glance.value=-1.24]);
   poses.push(['right',eyes,()=>params.glance.value=1.24]);
   poses.push(['up',eyes,()=>params.affect.value.w=-1.04]);
   poses.push(['down',eyes,()=>params.affect.value.w=1.16]);
 }
 if(blink<.87){
   poses.push(['lid',eyes,()=>params.blink.value=1]);
   if(active&&blink<.33)poses.push(['half',eyes,()=>params.blink.value=.56]);
 }
 for(const [key,value] of [['shut',0],['small',.29],['mid',.60],['wide',1.]]){
   if(Math.abs(value-open)<.052)continue;
   poses.push([key,lip,()=>params.express.value.y=value]);
 }
 const records=[];
 let offset=0,y0=height+4,rowHeight=0;
 const main=params.shadowFrame.value.clone(),strip=out.height-height;
 renderer.setScissorTest(true);
 const reset=()=>{
   params.blink.value=blink;params.express.value.y=open;params.glance.value=g;params.affect.value.w=d;
 };
 try{
   for(const [key,box,apply] of poses){
     const [x,y,w,h]=box;
     if(w<=0||h<=0||x<0||y<0)throw Error('Patch outside the stage '+key+' '+box);
     if(offset+w>width){offset=0;y0+=rowHeight+4;rowHeight=0;}
     if(y0+h>out.height)throw Error('Patch strip overflow '+key+' height='+(y0+h)+' vs '+out.height);
     reset();apply();
     // Move only the projection's viewport. Skin, contact shadows and
     // hair use precisely the same depth field as the full-size drawing.
     // The two-pixel gutter outside each expression is overscan.
     const dx=(offset-x)*sample,dy=(y-y0)*sample;
     params.shadowFrame.value.y=main.y-dx*main.x;
     params.shadowFrame.value.z=main.z-dy*main.x;
     renderer.setViewport(dx,strip*sample+dy,width*sample,height*sample);
     renderer.setScissor((offset-2)*sample,(out.height-y0-h-2)*sample,(w+4)*sample,(h+4)*sample);
     renderer.render(scene,camera);
     records.push([key,x,y,w,h,offset,y0]);rowHeight=max(rowHeight,h);offset+=w+4;
   }
 }finally{
   renderer.setScissorTest(false);
   renderer.setViewport(0,strip*sample,width*sample,height*sample);
   params.shadowFrame.value.copy(main);reset();
 }
 Object.assign(plant,{patches:records,mPhoneme:open,blink,stage:[width,height,ppu]});
}
