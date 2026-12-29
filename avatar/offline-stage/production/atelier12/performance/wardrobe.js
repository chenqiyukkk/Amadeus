// Study 06. Patterns are millimetres in the GLTF bind space. No texture cards.
// Keep the original Oxford, standing collar, tie and the entire lower body.
import * as T from 'three';
const {sin,cos,PI,pow,sqrt,abs,min,max,exp}=Math, smooth=T.MathUtils.smoothstep;
const bell=(v,w)=>exp(-((v/w)**2));
export const wearColors={
  60:'#f5f3f7',61:'#efedf4',62:'#eeeae7',63:'#b8b8c5',
  64:'#edf3f2',65:'#f6faf9',66:'#e9f0ef',67:'#fbffff',
  68:'#b0b8b8',69:'#aeb8ba',70:'#d2b48e',71:'#e0c59e',
  72:'#a28366',73:'#77573e',74:'#4a302b',75:'#986d46',
  76:'#e3c197',77:'#caaa84',78:'#8c684b',79:'#e5ca9c'
};
const vertexShader=`
#include <common>
#include <skinning_pars_vertex>
uniform float outline;
varying vec3 p,n;
varying vec2 cut;
void main(){
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 #include <skinning_vertex>
 n=normalize(normalMatrix*objectNormal);
 p=position*1000.;cut=uv;
 vec4 q=modelViewMatrix*vec4(transformed,1.);
 q.xyz+=outline*n;gl_Position=projectionMatrix*q;
}`;
const fragmentShader=`
uniform vec3 base;
uniform int kind;
uniform float trim;
uniform float outline,maskSleeve;
uniform sampler2D fingerSilhouette;
uniform vec4 contactField;
varying vec3 p,n;
varying vec2 cut;
float line(float d,float w){return 1.-smoothstep(max(0.,w-.53),w+.53,abs(d));}
float dart(vec2 pt,vec2 a,vec2 b,float h,float r){
 vec2 m=pt-a,v=b-a;float f=clamp(dot(v,m)/dot(v,v),0.,1.),q=4.*f*(1.-f);
 float d=dot(m,vec2(-v.y,v.x))/length(v)-h*q;
 return line(d,r*q)*smoothstep(0.,.13,q);
}
#define C(a,b,c,d,e,f) dart(q,vec2(a,b),vec2(c,d),e,f)
void main(){
 if(maskSleeve>.5){gl_FragColor=vec4(0.);return;}
 bool wool=kind>=70;
 vec3 ink=wool?vec3(.202,.132,.116):vec3(.147,.128,.150);
 if(outline>0.){gl_FragColor=vec4(ink,1.);return;}
 vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);
 float l=dot(N,normalize(vec3(-.43,.51,.88)));
 float x=abs(p.x),y=p.y,z=p.z,bias=sign(p.x);
 float edge=min(cut.x,1.-cut.x),lip=min(cut.y,1.-cut.y);
 float shade=.88*(1.-smoothstep(-.075,-.014,l)),pen=0.,glow=0.;
 vec2 q=vec2(x,y);
 if(kind==60||kind==66||kind==77){
   q.x=x-126.-.134*max(1064.-y,0.)+.043*max(y-1064.,0.);
   q.y+=bias*3.;
   float elbow=C(-30.,1017.,31.,1072.,3.,6.)+C(28.,1079.,-27.,1053.,-.8,2.5);
   float wrist=C(-25.,900.,26.,936.,-1.6,6.)+C(19.,915.,-25.,890.,1.,2.);
   float pit=C(-24.,1120.,16.,1208.,-6.,7.)+C(-10.,1164.,-26.,1230.,5.,3.);
   shade=max(shade,.93*max(max(elbow,wrist),pit));
   shade=max(shade,.79*(1.-smoothstep(-22.,-16.,q.x)));
   glow+=C(2.,1272.,25.,1197.,4.,4.)+C(-15.,1010.,31.,1059.,-2.,3.);
   pen+=.49*C(-22.,1015.,24.,1059.,2.,.65)+.6*C(-17.,1103.,7.,1148.,-1.,.5);
   if(kind==77)pen+=.58*line(y-905.-bias*8.,.61);
 } else if(kind==64||kind==70){
   float low=wool?685.:412.;
   float sway=sin(p.y*.009+p.x*.022);
   float seam=7.+(wool?3.:0.);
   if(z>0.){
     pen+=line(p.x-seam,.59)*(1.-smoothstep(1136.,1140.,y));
     pen+=.28*line(p.x-seam-3.,.41)*(1.-smoothstep(1136.,1140.,y));
     float curved=1140.+x*.19+5.*sin(x*.057);
     float waist=1063.+(x-67.)*1.23+9.*bias;
     float overlap=1.-smoothstep(1.,3.4,y-curved);
     float shadow=overlap*smoothstep(waist-2.,waist+1.,y);
     float rib=smoothstep(22.,61.,x)*smoothstep(21.,25.,x+(.26*(y-1145.)));
     shade=max(shade,.82*shadow*rib);
     pen+=.64*C(110.,1295.,110.,1157.,-9.,.69);
     shade=max(shade,.76*C(103.,1276.,107.,1171.,-5.,5.7));
     shade=max(shade,C(109.,1230.,78.,1107.,5.,8.)+C(100.,1164.,77.,1108.,1.,4.));
     shade=max(shade,.77*C(99.,1120.,86.,976.,-3.,8.));
     shade=max(shade,.66*C(95.,947.,134.,low+15.,-6.,11.));
     glow+=C(108.,1191.,76.,1135.,-1.,3.8)+C(84.,933.,100.,low+10.,-6.,7.);
     pen+=.42*C(98.,1170.,72.,1132.,2.,.65)+.45*C(77.,970.,113.,low+97.,-5.,.5);
     if(wool){
       pen+=.62*line(y-1206.-.075*x,.72);
       for(int i=0;i<3;i++){
         float d=1113.-108.*float(i);
         shade=max(shade,.55*dart(vec2(p.x,y),vec2(-45.,d-8.),vec2(45.,d-12.),-1.6,4.));
       }
     }else{
       for(int i=0;i<3;i++){
         float d=1103.-157.*float(i);
         shade=max(shade,.85*dart(vec2(p.x,y),vec2(-7.,d-3.),vec2(-18.,d-36.),1.,3.5));
       }
     }
   }else{
     pen+=.50*line(p.x,.61)+.37*line(x-68.-.05*(930.-y),.5)*smoothstep(935.,1040.,y);
     shade=max(shade,.76*C(62.,1105.,89.,low+8.,3.,12.));
     shade=max(shade,.82*C(0.,low+205.,8.,low+5.,1.,7.));
   }
   pen+=.28*line(y-low-9.+.028*x+2.*sway,.5);
   shade=max(shade,.45*(1.-smoothstep(.0,.01,edge))*smoothstep(1136.,1140.,y));
 }else if(kind==65||kind==71||kind==62||kind==76){
   pen+=.75*(1.-smoothstep(.015,.042,edge));
   shade=max(shade,.59*(1.-smoothstep(.05,.13,edge)));
   glow+=.27*(1.-smoothstep(.04,.15,abs(cut.x-.24)));
 }else if(kind==61||kind==63||kind==69||kind==78||kind==79){
   pen+=.52*line(lip*43.-3.4,.53);
   shade=max(shade,.46*(1.-smoothstep(.0,.12,lip)));
 }else if(kind==67){
   pen+=.90*line(x-6.5,.75)*line(cut.y-.50,.018);
 }else if(kind==75){glow+=.63*line(y-floor(y/108.)*108.-35.,1.);}
 if(trim>0.5){
   vec2 uvDist=min(cut,1.-cut)/max(fwidth(cut),vec2(.00002));
   float outlinePixels=clamp(1.22/max(length(fwidth(p)),.09),.64,2.46);
   float d=min(uvDist.x,uvDist.y);
   pen+=.89*(1.-smoothstep(.0,1.17,d-outlinePixels+.44));
   if(trim>1.5){
     pen+=.31*line(lip*27.-3.1,.51);
     shade=max(shade,.29*(1.-smoothstep(.047,.190,lip)));
   }
 }
 vec3 shadow=wool?base*vec3(.699,.66,.67):base*vec3(.744,.751,.806);
 if(kind>=64&&kind<70)shadow=base*vec3(.703,.763,.784);
 vec3 col=mix(base,shadow,clamp(shade,0.,1.));
 col=mix(col,wool?vec3(.99,.836,.664):vec3(1.),min(glow*.68,.7));
 col=mix(col,ink,clamp(pen,0.,1.));
 col*=.98+.02*smoothstep(-.57,.72,l);
 if(contactField.w>0.){
   vec2 pixel=gl_FragCoord.xy*contactField.xy;
   vec2 d=contactField.zw*vec2(-.003,.0067);
   float oc=.64*texture2D(fingerSilhouette,pixel+d*.56).a+.36*texture2D(fingerSilhouette,pixel+d).a;
   col*=1.-vec3(.189,.174,.161)*oc*smoothstep(1010.,1110.,y);
 }
 gl_FragColor=vec4(col,1.);
}`;
function textile(kind,outline=0,trim=0){
 const base=new T.Color().setHex(parseInt(wearColors[kind].slice(1),16),T.LinearSRGBColorSpace);
 const mat=new T.ShaderMaterial({vertexShader,fragmentShader,side:outline?T.BackSide:T.DoubleSide,
   toneMapped:false,uniforms:{trim:{value:trim},kind:{value:kind},outline:{value:outline},base:{value:base},maskSleeve:{value:0},contactField:{value:new T.Vector4(0,0,0,0)},fingerSilhouette:{value:null}}});
 mat.name='Alt '+kind+(outline?' ink':'');return mat;
}
function value(rows,y){
 const i=rows.findIndex(q=>q[0]>=y);
 if(i<=0)return i<0?rows.at(-1):rows[0];
 const u=rows[i-1],v=rows[i],a=rows[max(0,i-2)],b=rows[min(rows.length-1,i+1)],s=v[0]-u[0],t=(y-u[0])/s;
 return u.map((x,k)=>x+(v[k]-x)*t*t*(3-2*t)+s*t*(1-t)*((1-t)*(v[k]-a[k])/(v[0]-a[0])-t*(b[k]-x)/(b[0]-u[0])));
}
function sample(rows,n=4){
 const lines=[];
 for(let i=1;i<rows.length;i++)for(let j=0;j<n;j++)lines.push(value(rows,rows[i-1][0]+(rows[i][0]-rows[i-1][0])*j/n));
 return [...lines,rows.at(-1)];
}
export function changeOutfit(model,wear='classic'){
 if(wear==='classic'||wear==='lab')return model;
 if(!['shirt','labcoat','winter'].includes(wear))throw Error('Unknown wardrobe '+wear);
 const {root}=model, lookup=s=>root.getObjectByName(s);
 const oxford=lookup('Oxford');
 if(!oxford)throw Error('Alternate garments require suit(gltf,{classic:true}) before createActing');
 if(root.userData.alternate){
   if(root.userData.alternate===wear)return model;
   throw Error('Create a fresh suit before changing outfits');
 }
 root.userData.alternate=wear;
 const winter=wear==='winter',shirt=wear==='shirt',cloth=oxford.skeleton;
 const sleeves=[lookup('Body_Sleeve_R'),lookup('Body_Sleeve_L')];
 const muted=[];
 root.traverseVisible(m=>{
   if(!m.isMesh)return;
   const id=m.material.uniforms?.kind?.value;
   if([21,27,29].includes(id)||id>=38&&id<60||/Draped shell|Sleeve_hem|Body_Cuff_|Body_Sleeve_|^(Jacket|Strap|Buckle|Bicep|Drape[d ]|Coat )/.test(m.name))muted.push(m);
 });
 muted.forEach(m=>m.visible=false);
 const mats=new Map();
 function material(kind,w=0,trim=0,sleeve=false){
    // A sleeve writes the hand matte in layer 5. Never share that mask
    // uniform with the coat's buttons, even when dyed the same colour.
    const id=kind+'-'+w+'-'+trim+'-'+sleeve;
    if(!mats.has(id))mats.set(id,textile(kind,w,trim));
    return mats.get(id);
 }
 // Material-following panels and sleeves share bind indices with the support.
 // The acting module can inject its existing corrective elbow joints unchanged.
 const body=(x,y,z)=>{
   let upper=smooth(y,881,1037);
   const side=smooth(x,-51,51),legs=.68*(1-smooth(y,494,843));
   if(y>1060){
     const roll=smooth(abs(x),84,145)*smooth(y,1151,1310)*.38;
     return [[0,1,4,5],[0,1-roll,x<0?roll:0,x>0?roll:0]];
   }
   return [[0,1,2,3],[1-upper-legs,upper,(1-side)*legs,side*legs]];
 };
 function mesh(name,kind,N,M,at,{source=null,flip=false,w=1.04,closed=false,trim=0}={}){
   const xyz=[],uv=[],idx=[],si=[],sw=[];
   for(let i=0;i<=M;i++)for(let j=0;j<=N;j++){
     const t=i/M,u=j/N,[x,y,z]=at(u,t,i);
     const [indices,weights]=source?arm(y):body(x,y,z);
     xyz.push(x*.001,y*.001,z*.001);uv.push(u,t);si.push(...indices);sw.push(...weights);
     if(i&&j){
       const k=i*(N+1)+j,a=k-N-1;
       const tri=[a-1,a,k-1,k-1,a,k];
       idx.push(...(flip?tri.reverse():tri));
     }
   }
   function arm(y){
     const shoulder=smooth(y,1030,1095),fold=.38*bell(y-1064,25),anchor=smooth(y,1270,1324)*.671;
     return [[0,1,2,3],[anchor,shoulder*(1-fold)-anchor,fold,(1-shoulder)*(1-fold)]];
   }
   const geo=new T.BufferGeometry();
   geo.setAttribute('position',new T.Float32BufferAttribute(xyz,3));
   geo.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
   geo.setAttribute('skinIndex',new T.Uint16BufferAttribute(si,4));
   geo.setAttribute('skinWeight',new T.Float32BufferAttribute(sw,4));
   geo.setIndex(idx);geo.computeVertexNormals();
   if(closed){
     const norm=geo.attributes.normal,a=new T.Vector3(),b=new T.Vector3();
     for(let i=0;i<=M;i++){
       const j=i*(N+1);
       if(Math.hypot(xyz[j*3]-xyz[(j+N)*3],xyz[j*3+2]-xyz[(j+N)*3+2])>.00001)continue;
       a.fromBufferAttribute(norm,j).add(b.fromBufferAttribute(norm,j+N)).normalize();
       for(let k of [j,j+N])norm.setXYZ(k,a.x,a.y,a.z);
     }
   }
   const shell=(parent,width)=>{
     const m=new T.SkinnedMesh(geo,material(kind,width,trim,!!source));
     m.name=wear+' | '+name+(width?' ink':'');
     m.userData={paint:kind,color:wearColors[kind],garment:wear};
     m.frustumCulled=false;
     parent.add(m);m.bind(source?.skeleton||cloth,new T.Matrix4());
     if(source&&!width){
       m.layers.enable(5);
       m.onBeforeRender=(_,s,camera)=>{m.material.uniforms.maskSleeve.value=camera.layers.mask===(1<<5)?1:0};
     }
     return m;
   };
   const obj=shell(root,0);
   if(w>0)shell(obj,.001*w);
   return obj;
 }
 // Turned sections [y, centre X, centre Z, semi-width, semi-depth].
 function ring(name,kind,rows,{N=44,sub=4,shape=(p)=>p,...opt}={}){
   const list=sample(rows,sub);
   return mesh(name,kind,N,list.length-1,(u,t,i)=>{
     const [y,x,z,w,r]=list[i],theta=2*PI*u,s=sin(theta),h=cos(theta);
     return shape([x+s*w,y,z+h*r],s,h,u,t);
   },{...opt,closed:true});
 }
 // Curved pattern strips, including both facing and turned-under edges.
 function panel(name,kind,side,rows,depth=3,options={}){
   const lines=sample(rows,4);
   return mesh(name,kind,18,lines.length-1,(u,t,i)=>{
     let [y,x,z,b,v]=lines[i];
     return [side*(x+u*(b-x)),y,z+u*(v-z)+depth*4*u*(1-u)];
   },{flip:side<0,w:.78,...options});
 }
 function orb(name,kind,x,y,z,rx,ry,rz,opt={}){
   return mesh(name,kind,24,12,(u,t)=>{
      const a=u*2*PI,b=(t-.5)*3.125;
      return [x+rx*sin(a)*cos(b),y+ry*sin(b),z+rz*cos(a)*cos(b)];
   },{closed:true,w:.73,...opt});
 }
 for(const [i,s] of [[0,-1],[1,1]]){
   const side=s>0?'L':'R',source=sleeves[i];
   const dy=s>0?18:0,d=shirt?0:winter?7:3;
   const roll=shirt?38:winter?22:17;
   const wrist=827+dy;
   const stations=[
     [wrist+roll-5,155,-30,24,27],[wrist+roll+2,155,-30,27,30],
     [wrist+roll+18,154,-30,30,33],[917+dy*.5,150,-29,32,35],
     [968,144,-29,29,32],[1018,136,-29,30,34],
     [1056,130,-29,30,35],[1076,128,-28,29,35],[1110,126,-27,28,35],
     [1158,124,-23,30,38],[1211,124,-18,34,43],[1263,123,-16,34,44],
     [1289,121,-15,32,37],[1307,117,-13,25,28],[1319,109,-10,12,14],[1322,107,-9,1,1]
   ].map(([y,x,z,w,r])=>[y,(x+d*.8)*s,z,w+d,r+d*1.07]);
   ring('Tailored sleeve '+side,shirt?60:winter?77:66,stations,{source,N:52,sub:5,shape:([x,y,z],a,h)=>{
     const q=a*s;
     const rib=2.7*bell(y-1060+q*13,9)-2.2*bell(y-1044+q*16,10)+1.9*bell(y-1019-q*15,11);
     const soft=1.8*bell(y-920+dy*.4-q*14,13)-2.3*bell(y-908+dy*.4-q*10,6);
     const tuck=2.1*bell(y-1150+q*43,11)-1.4*bell(y-1162+q*39,9);
     const puff=shirt?3.5*bell(y-wrist-55,15)*(.64+.42*sin(8*q+3*h)):1.;
     const r=(rib+soft+tuck+puff)*(winter?.78:.94);
     return [x+a*r,y+(-5*q+3*h)*bell(y-wrist-roll,37)-6*q*bell(y-1298,28),z+h*r];
   }});
   const bd=shirt?0:winter?2:1;
   ring('French cuff '+side,61,[
     [wrist-4,156*s,-30,20,23],[wrist,156*s,-30,24+bd,26+bd],
     [wrist+6,156*s,-30,24+bd,27+bd],[wrist+roll+2,155*s,-30,26+bd,28+bd],
     [wrist+roll+5,155*s,-30,24+bd,26+bd]],{source,w:.81,shape:([x,y,z],a,h)=>[x,y+3*h-a*s*3,z]});
   if(shirt){
     orb('Cuff pearl '+side,63,171*s,wrist+18,-8,3.7,3.7,2.45,{source});
     panel('Sleeve placket '+side,62,s,[
       [wrist+35,162,-1,174,-7],[wrist+73,161,3,172,-3],[wrist+88,165,3,166,3]
     ],.7,{source,w:.46});
   }else if(winter){
     ring('Wool cuff band '+side,79,[
       [wrist+20,s*155,-30,34,37],[wrist+23,s*155,-30,35,38],
       [wrist+58,s*153,-30,38,40],[wrist+61,s*153,-30,35,37]
     ],{source,w:.76});
     orb('Cuff horn '+side,74,s*176,wrist+42,-.2,5.4,5.4,2.6,{source});
   }
 }
 if(shirt){root.updateMatrixWorld(true);return model}
 // Shell cross-sections [height, radius, back, front, opening half-width].
 // The lower meridians flare as the weighting leaves the pelvis for the hips.
 const hem=winter?685:412;
 const shellRows=(winter?[
   [685,165,-125,139,0],[692,166,-127,141,0],[720,160,-123,139,0],[769,153,-114,131,0],
   [823,149,-105,128,0],[878,142,-99,123,0],[947,133,-91,111,0]
 ]:[
   [412,181,-135,153,0],[421,182,-135,153,0],[448,179,-133,151,0],
   [528,168,-127,144,0],[643,159,-118,137,0],[731,149,-109,128,0],[820,137,-99,118,0],
   [886,128,-91,113,0],[956,118,-80,101,0]
 ]).concat([
   [1004,110,-75,96,0],[1052,111,-77,106,0],[1098,119,-84,119,0],[1134,129,-88,136,0],
   [1142,131,-88,140,2],[1175,138,-90,149,17],[1201,141,-90,149,25],
   [1229,142,-88,137,31],[1261,145,-83,110,36],[1295,148,-78,90,42],
   [1307,142,-73,81,42],[1317,128,-65,78,42],[1331,93,-56,71,42],
   [1349,53,-47,68,38],[1354,41,-43,61,33]
 ].map(([y,r,b,f,g])=>[y,r+(winter?10:0),b-(winter?9:0),f+(winter?7:0),g+(winter?smooth(y,1140,1250)*7:0)]));
 const skirt=sample(shellRows,6);
 function coatPoint(row,a){
   const [y,r,b,f,w]=row,s=sin(a),h=cos(a);
   const x=r*s,z=(f+b+(f-b)*h)/2;
   const loose=1-smooth(y,hem+10,913);
   const fold=6*bell(abs(x)-r*.70,16)-4*bell(abs(x)-r*.79,12)+3*bell(abs(x)-r*.87,10);
   const tuck=2.9*bell(y+.51*abs(x)-1194,13)-2.2*bell(y+.53*abs(x)-1180,11);
   const ridge=4.1*bell(y-.31*abs(x)-1082,15)*smooth(abs(x),49,112);
   const vent=6.3*smooth(-h,.75,.98)*bell(x,12)*loose;
   const grain=(fold+1.55*sin(9*a)+1.8*sin(14*a))*loose;
   return [x+s*grain*.48,y-loose*(.028*abs(x)+2.3*sin(5*a))+vent*.94,z+h*(grain+vent+tuck+ridge)];
 }
 const front=(x,y,off=1)=>{
   const row=value(shellRows,y),a=Math.asin(max(-.997,min(.997,x/row[1])));
   return coatPoint(row,a)[2]+off;
 };
 mesh('Princess coat shell',winter?70:64,100,skirt.length-1,(u,t,i)=>{
    const row=skirt[i],gap=Math.asin(row[4]/row[1]);
    return coatPoint(row,gap+2*(PI-gap)*u);
 },{closed:true,w:1.22});
 // Turn the lower edge back into the garment, including the lining so no
 // cut edge floats in low-angle views. Fold the front overlap over the seam.
 mesh('Turned hem',winter?72:69,100,6,(u,t)=>{
    const row=value(shellRows,hem+23*t*t),a=u*PI*2,p=coatPoint(row,a);
    const b=sin(t*PI*.5)*5; return [p[0]-b*sin(a),p[1]-1.5*sin(PI*t),p[2]-b*cos(a)];
 },{flip:true,w:0,closed:true});
 mesh('Overlapping placket',winter?70:64,8,78,(u,t)=>{
    const y=hem+1+(1136-hem)*t,x=(winter?10:7)+u*3.35;
    return [x,y,front(x,y,1.64+1.2*sin(u*PI))];
 },{w:.29});
 // The original blade stays visible above the button line only.
 // Each lapel follows the fitted front rather than using a planar decal.
 for(const side of [-1,1]){
    const tag=side<0?'R':'L';
    function onChest(name,kind,rows,lift=2,ridge=2,w=.83){
      const list=sample(rows,5);
      mesh(name+' '+tag,kind,20,list.length-1,(u,t,i)=>{
        const [y,inner,outer]=list[i];
        // Roll the facings through the outer cloth at both cut edges.
        // The narrow return disappears underneath the V opening, including
        // in a strict profile. Keep the authored lapel and notch outlines.
        const gap=value(shellRows,y)[4];
        const edge=min(u,1-u);
        const roll=smooth(edge,0,.101);
        const lip=1-smooth(edge,0,.051);
        const cut=inner+(outer-inner)*u;
        const inset=smooth(y,1134,1143)*lip*max(0,gap+3-cut);
        const x=side*(cut+inset);
        const thickness=lift+ridge*4*u*(1-u);
        const settle=smooth(y,1120,1147)*smooth(1355-y,0,17);
        return [x,y,front(x,y,-1.7+roll*(1.7+thickness*(.22+.78*settle)))];
      },{w,flip:side<0,trim:1});
    }
    if(!winter){
      const cross=side<0?-5:1;
      onChest('Notched lapel',65,[
       [1126,cross,cross+.44],[1139,-2,16],[1173,11,43],[1211,24,69],
       [1248,32,91],[1260,33,99],[1270,35,85],[1287,38,59],[1301,39,45],[1304,40,41]
      ],side<0?4.6:2.9,4.3);
      onChest('Turnback collar',65,[
       [1268,39,39.3],[1278,35,57],[1291,36,89],[1297,37,85],
       [1317,38,71],[1336,38,57],[1348,39,45],[1350,40,41]
      ],5.6,4.6);
      // Slanted patch pockets with a separate double-welt flap.
      for(const top of [false,true]){
        mesh((top?'Pocket flap ':'Patch pocket ')+tag,top?65:64,19,14,(u,t)=>{
          const x=(76+u*47+(1-t)*(top?1:9))*side;
          const y=946-33*u-(1-t)*(top?24:121)+2.1*sin(PI*u);
          return [x,y,front(x,y,(top?4.8:1.24)+1.35*sin(u*PI)+1.4*sin(t*PI))];
        },{flip:side<0,w:top?.95:.38,trim:top?2:0});
      }
    }else{
      onChest('Pointed hood facing',71,[
       [1136,1,1.3],[1156,6,15],[1191,18,47],[1232,30,88],
       [1271,39,116],[1295,44,134],[1315,46,120],[1331,47,84],
       [1345,45,59],[1350,44,47]
      ],7.1,6.7);
      onChest('Shoulder storm flap',76,[
       [1204,47,49],[1208,43,114],[1215,43,120],[1258,45,138],[1299,50,139],[1311,47,124],
       [1322,50,87],[1329,53,57]
      ],1.9,3.4,.76);
      for(const flap of [false,true]){
        mesh((flap?'Bellows top ':'Bellows pocket ')+tag,flap?71:70,22,18,(u,t)=>{
          const x=(46+u*77+(1-t)*(flap?3:13))*side;
          const y=881+u*15-(1-t)*(flap?29:126)-8.5*sin(PI*u)*(1-t);
          return [x,y,front(x,y,(flap?9:2)+5*sin(PI*u)*(.5+.5*sin(PI*t)))];
        },{flip:side<0,w:.8,trim:flap?2:0});
      }
      const xx=side*88,yy=867;orb('Pocket horn '+tag,74,xx,yy,front(xx,yy,14.5),4.6,4.6,3);
      // The cotton hood cord has a small loop and a darker leather stopper.
      mesh('Braided hood loop '+tag,73,10,40,(u,t)=>{
        const x=side*(67+7.1*sin(t*PI*2)),y=1257+26*cos(t*PI*2);
        const v=sin(u*PI*2);
        return [x+side*2.2*v*sin(t*PI*2),y+2.2*v*cos(t*PI*2),front(x,y,18+2.2*cos(u*2*PI))];
      },{closed:true,w:.3});
      orb('Loop stopper '+tag,78,side*67,1272,front(67,1272,19),5.1,7.1,4.8);
    }
 }
 if(!winter){
    for(let k=0;k<3;k++){
      const y=1103-157*k,x=-7,z=front(x,y,1.99);
      orb('Porcelain button '+k,67,x,y,z,6.2,6.2,3.7,{w:1.07});
      for(const sign of [-1,1])orb('Button eye '+k+' '+sign,68,x+sign*1.68,y,z+3.42,.78,.84,.49,{w:0});
    }
 }else{
    // Collapsed hood with a rounded upper roll and a separate inner facing.
    const hood=sample([[1152,41,-94,-61,1.5],[1182,83,-94,-42,1.59],[1226,122,-97,9,1.34],
       [1274,148,-94,48,.99],[1308,142,-83,76,.74],[1340,126,-74,88,.64],
       [1361,101,-69,82,.65],[1371,76,-58,70,.72]],5);
    for(const facing of [false,true])mesh(facing?'Hood lining':'Folded hood',facing?72:71,68,hood.length-1,(u,t,i)=>{
       const [y,r,b,f,g]=hood[i],a=g+u*(PI-g)*2,s=sin(a),h=cos(a);
       const wave=6.2*sin(5*a-2.4*t)+2.7*sin(11*a+7.8*t);
       const pad=wave*.74+(facing?-4:0);
       return [(r+pad)*s,y+9*sin(6*a+t)+4.5*h-(facing?2:0),.5*(b+f+(f-b)*h)+pad*h];
    },{flip:facing,w:facing?.4:1.18});
    for(let i=0;i<3;i++){
      const y=1113-108*i;
      for(const side of [-1,1]){
        const tag=' '+i+' '+side;
        const rows=sample([[y-8,38,45],[y-6,30,48],[y,32,49],[y+7,30,48],[y+9,40,45]],3);
        mesh('Leather patch'+tag,74,11,rows.length-1,(u,t,n)=>{
          const [v,a,b]=rows[n],x=side*(a+u*(b-a));return [x,v,front(x,v,3.7+1.4*sin(u*PI))];
        },{flip:side<0,w:.64});
        for(const branch of [-1,1])mesh('Toggle rope'+tag+' '+branch,73,10,18,(u,t)=>{
          const x=side*(35-34*t),v=y+branch*(2+3*t)+2.55*sin(u*2*PI);
          return [x,v,front(x,v,6.2+2.6*cos(u*2*PI)+3*t)];
        },{flip:side>0,w:.55,closed:true});
      }
      ring('Horn toggle '+i,75,[
        [y-17,6,front(6,y-17,12),.7,.7],[y-11,4,front(4,y-11,12),3.6,4.3],
        [y-3,3,front(3,y-3,12),5.1,5.8],[y+7,2,front(2,y+7,12),5.9,6.4],
        [y+11,2,front(2,y+11,12),5.9,6.4],[y+12,2,front(2,y+12,12),4.7,5.8]
      ],{N:22,w:.87});
    }
 }
 root.updateMatrixWorld(true);
 return model;
}

// Keep the head artwork's landmarks untouched. The last length of the
// spiral lock rides on the folded lapel in the torso's coordinate system.
// Shader patch is local to the two heavier shells, including the depth pass.
export function garmentHair(vs,wear){
 if(wear!=='winter'&&wear!=='labcoat')return vs;
 const mark='float correction=wall-panel.z;';
 if(!vs.includes(mark))throw Error('Expected the torso-space hair clearance pass');
 const winter=wear==='winter';
 return vs.replace(mark,`
   if(curl){
     float neck=smoothstep(1.218,1.335,panel.y);
     float facing=1.-smoothstep(.071,.119,width);
     float tip=smoothstep(1.118,1.170,panel.y);
     float crest=${winter?'.034':'.016'}+${winter?'.009':'.003'}*neck;
     float fit=smoothstep(488.,746.,ref.y)*(1.-smoothstep(.105,.149,width));
     float relief=crest*(.77+.23*facing)*tip;
     wall+=relief;
     f=max(f,fit);
   }
   `+mark);
}
