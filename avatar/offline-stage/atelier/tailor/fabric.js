import {boots} from './boots.js';
import * as T from 'three';
const vert=`
#include <common>
#include <skinning_pars_vertex>
varying vec3 pt,n;
uniform float outline;
void main(){
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 #include <skinning_vertex>
 pt=position*1000.;
 n=normalize(normalMatrix*objectNormal);
 vec4 v=modelViewMatrix*vec4(transformed,1.);
 v.xyz+=n*outline;
 gl_Position=projectionMatrix*v;
}`;
const frag=`
varying vec3 pt,n;
uniform float outline;
uniform int kind;
float wedge(vec2 p,vec2 a,vec2 b,vec2 c){
 vec2 e=b-a,f=c-a,g=p-a;
 float det=e.x*f.y-e.y*f.x;
 vec2 q=vec2(g.x*f.y-g.y*f.x,e.x*g.y-e.y*g.x)/det;
 return step(0.,min(min(q.x,q.y),1.-q.x-q.y));
}
#define W(a,b,c,d,e,f) wedge(p,vec2(a,b),vec2(c,d),vec2(e,f))
float seam(vec2 p,vec2 a,vec2 b){
 vec2 e=b-a;
 return length(p-a-e*clamp(dot(p-a,e)/dot(e,e),0.,1.));
}
void main(){
 if(kind==4&&pt.y<87.)discard;
 if(outline>0.&&kind==1&&pt.z>25.&&abs(pt.x)<44.&&pt.y>1142.)discard;
 if(outline>0.){gl_FragColor=vec4(vec3(.16,.14,.155),1.);return;}
 vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);
 float l=dot(N,normalize(vec3(-.46,.45,.88)));
 vec2 p=vec2(abs(pt.x),pt.y);
 float x=p.x,y=p.y,z=pt.z;
 vec3 gray=vec3(.645,.661,.682),paper=vec3(.922,.925,.929);
 vec3 col=mix(gray,paper,step(.04,l));
 if(kind==1){
   if(z>10.){
     float fold=W(134.,1240.,88.,1131.,37.,1153.)+W(134.,1240.,88.,1131.,126.,1006.)
       +W(88.,1131.,37.,1153.,110.,1009.)+W(37.,1153.,53.,1094.,110.,1009.)
       +W(115.,1085.,148.,825.,87.,1024.)+W(10.,1154.,39.,1104.,17.,1148.)
       +W(123.,967.,96.,941.,115.,823.)+W(104.,944.,134.,753.,117.,941.)
       +W(110.,845.,138.,397.,160.,413.)+W(110.,845.,95.,394.,139.,397.)
       +W(37.,810.,47.,398.,64.,398.)+W(98.,729.,54.,533.,66.,611.);
     col=mix(col,gray,clamp(fold,0.,1.));
     if(pt.x>0. && x<12.&&y<1165.)col=mix(col,gray,step(x,3.+.008*(1165.-y)));
   }else{
     p.x=abs(z);
     float f=W(90.,1160.,66.,1030.,120.,866.)+W(96.,927.,133.,404.,85.,620.)+W(31.,800.,78.,395.,56.,396.);
     col=mix(col,gray,clamp(f,0.,1.));
   }
   if(x>85.&&z<12.){
     p=vec2(z,y);
     float side=W(27.,1238.,-46.,1041.,21.,1103.)+W(-46.,1041.,-61.,917.,21.,1103.)
     +W(19.,1104.,-17.,975.,18.,1017.)+W(-66.,915.,53.,1002.,-29.,985.)
     +W(-38.,940.,17.,573.,69.,394.)+W(-50.,840.,-82.,398.,-95.,398.);
     col=mix(paper,gray,clamp(side,0.,1.));
   }
 }else if(kind==2){
   p.x-=125.+.112*max(0.,1064.-y);
   float f=W(-29.,1290.,-3.,1152.,-12.,1193.)+W(-30.,1220.,-6.,1112.,-40.,1144.)
    +W(-40.,1144.,-6.,1112.,-19.,1033.)+W(29.,1143.,8.,1043.,21.,1090.)
    +W(-35.,1062.,5.,973.,-30.,1008.)+W(-30.,1008.,5.,973.,-33.,853.)
    +W(31.,1045.,8.,944.,24.,979.)+W(-28.,923.,25.,846.,-12.,893.);
   float edge=abs(p.x);
   if(edge>18.){
      p.x=z+23.;
      float side=W(35.,1276.,-3.,1135.,21.,1182.)+W(-33.,1220.,-6.,1094.,-24.,1148.)
        +W(-27.,1102.,10.,1026.,-36.,1063.)+W(-35.,1073.,10.,1026.,-32.,895.)
        +W(28.,1065.,7.,974.,19.,1005.)+W(-36.,985.,26.,851.,-26.,899.);
      f=mix(f,side,smoothstep(18.,26.,edge));
   }
   col=mix(col,gray,step(.5,f));
   if(edge>24.&&y>1088.&&y<1166.&&z>13.-.55*(y-1088.)&&z<20.-.38*(y-1088.))col=gray;
   if(edge>23.&&y>1237.&&z<6.&&z>-13.-.34*(y-1237.))col=gray;
 }else if(kind==3)col=mix(vec3(.66,.49,.438),vec3(.951,.881,.825),step(-.13,l)*step(y,1389.));
 else if(kind==4){col=mix(vec3(.148,.121,.139),vec3(.266,.218,.23),step(.19,l));}
 else if(kind==5){
   col=mix(vec3(.125,.097,.113),vec3(.227,.185,.182),step(.23,l));
   if(y< -27.&&y> -33.&&z>75.&&l>.45)col=vec3(.35,.295,.27);
   if(y>0.&&abs(pt.x)<1.5&&z>25.)col=vec3(.46,.397,.37);
   if(y>0.&&z>24.&&pt.x>6.&&pt.x<8.)col=vec3(.17,.11,.13);
   if(y>4.&&z<10.&&z>-.42*y-7.)col=vec3(.18,.141,.147);
   if(y>20.&&N.y>.6)col=vec3(.128,.095,.105);
 }else if(kind==10)col=vec3(.302,.233,.205);
 else if(kind==6){
   col=mix(vec3(.341,.067,.095),vec3(.535,.127,.158),step(.16,l));
   if(y>1294.+abs(pt.x-1.)*3.1&&y<1323.-abs(pt.x-1.)*1.7)col=vec3(.298,.051,.079);
   if(y<1317.&&y>1286.&&abs(pt.x-1.)<.11*(y-1286.))col=vec3(.391,.074,.102);
 }else if(kind==11){
   float u=pt.x-1.8;
   col=mix(vec3(.318,.048,.081),vec3(.51,.107,.137),smoothstep(-9.,-7.,u));
   if(y<1322.-.51*abs(u)||y>1343.+u*.39)col=vec3(.363,.063,.099);
   if(y>1350.+u*.39)col=vec3(.338,.062,.092);
 }else if(kind==12){
   col=mix(vec3(.604,.448,.396),vec3(.708,.544,.494),smoothstep(-.55,.21,l));
   if(y>1395.+.52*abs(pt.x-2.))col=vec3(.564,.395,.349);
   if(y<1353.)col=vec3(.68,.677,.702);
 }else if(kind==13){
   col=vec3(.944,.94,.948);
   if(y>1358.+.33*x)col=vec3(.808,.803,.823);
 }else if(kind==14){
   col=vec3(.788,.779,.798);
 }else if(kind==15){
   col=paper;
   if(y>1348.-1.45*x&&y<1356.)col=vec3(.68,.677,.702);
   if(y>1285.+1.61*(x-8.)&&x>10.&&y<1333.)col=vec3(.702,.695,.72);
 }
 else if(kind==16){
   float edge=(y-1165.)*.69;
   if(x>min(43.,edge-6.)&&y>1194.)discard;
   col=paper;
 }else if(kind==7)col=vec3(.246,.222,.245);
 else if(kind==8)col=vec3(.109,.086,.106);
 else if(kind==9)col=vec3(.693,.688,.717);
 if((kind==0||kind==1||kind==9||kind==16)&&z>27.&&y>1138.&&y<1370.&&x<82.){
    vec2 v=vec2(x,y);
    float line=min(seam(v,vec2(40.,1356.),vec2(74.,1296.)),seam(v,vec2(74.,1296.),vec2(49.,1291.)));
    line=min(line,seam(v,vec2(49.,1291.),vec2(76.,1270.)));
    line=min(line,seam(v,vec2(76.,1270.),pt.x<0.?vec2(5.,1167.):vec2(9.,1165.)));
    if(pt.x>0.) line=min(line,seam(v,vec2(9.,1165.),vec2(10.,1156.)));
    if(line<.51) col=vec3(.207,.187,.204);
 }
 gl_FragColor=vec4(col,1.);
}`;
function mat(kind,outline=0){
 return new T.ShaderMaterial({vertexShader:vert,fragmentShader:frag,uniforms:{kind:{value:kind},outline:{value:outline}},side:outline?T.BackSide:T.DoubleSide,toneMapped:false});
}
export function dress(root,legs){
 boots(legs);
 const cache=new Map();
 function pigment(kind,outline=0){
   const key=kind+':'+outline;
   if(!cache.has(key)) cache.set(key,mat(kind,outline));
   return cache.get(key);
 }
 const meshes=[];
 root.traverseVisible(m=>{if(m.isMesh)meshes.push(m)});
 for(const m of meshes){
   const name=m.userData.sourceName||m.name;
   const dye=m.material.name;
   if(/Slipper|Stocking_foot|Coat_gorge|Coat_top_collar|Coat_lapel_fold|Coat_placket_stitch|Button_thread|Button_eye|Button_shadow/.test(name)){m.visible=false;continue}
   if(/Coat_(lapel|neck)_roll/.test(name)){
     m.geometry=m.geometry.clone();
     const points=m.geometry.attributes.position;
     for(let j=0;j<points.count;j++){
       const y=points.getY(j);
       const join=1-T.MathUtils.smoothstep(Math.abs(y-1.300),.003,.014);
       const neck=name.includes('neck');
       const offset=(neck?.0035:.0017)*T.MathUtils.smoothstep(y,1.179,1.225);
       const align=neck?-.00038:.00038;
       points.setX(j,points.getX(j)+Math.sign(points.getX(j))*align*join);
       points.setZ(j,points.getZ(j)+offset+join*.002);
       if(neck) points.setY(j,y-.0025*join);
     }
   }
   const kind=/Coat_lapel_[RL]/.test(name)?16:/Tie_knot/.test(name)?11:/Body_Neck/.test(name)?12:
     /Body_Collar_[RL]$/.test(name)?13:/Shirt_stand/.test(name)?14:/Shirt_front/.test(name)?15:
     /Boot_heel|Boot_sole/.test(name)?8:
     /Boot_welt/.test(name)?10:/Boot/.test(name)?5:
     /Coat_shell/.test(name)?1:/Sleeve_[RL]$/.test(name)?2:
     /Skin|Nails/.test(dye)?3:/Stocking/.test(dye)?4:
     /Tie/.test(dye)?6:/Stitch|Piping|Buttons_shadow/.test(dye)?7:
     /Fold|cuffs/.test(dye)?9:0;
   m.material=pigment(kind);
   if([7,9,15].includes(kind)||/Nail|welt|Coat_lapel|Coat_top_collar|Coat_placket/.test(name))continue;
   const ink=pigment(kind,[6,11,12,13,14].includes(kind)||/Button/.test(name)?.00053:kind===3?.00083:.00132);
   const shell=m.isSkinnedMesh?new T.SkinnedMesh(m.geometry,ink):new T.Mesh(m.geometry,ink);
   if(m.isSkinnedMesh){shell.bind(m.skeleton,m.bindMatrix);shell.frustumCulled=false}
   m.add(shell);
 }
}