import {boots} from './boots.js';
import {classicSuit} from './classic.js';
import * as T from 'three';
const vert=`
#include <common>
#include <skinning_pars_vertex>
varying vec3 pt,n;
uniform float outline;
varying vec2 tailor;
void main(){
 tailor=uv;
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
varying vec2 tailor;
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
 if(kind==4&&(pt.y<51.||pt.y>457.))discard;
 if(kind==28&&pt.y<52.)discard;
 if(outline>0.&&kind==1&&pt.z>25.&&abs(pt.x)<44.&&pt.y>1142.)discard;
 if(outline>0.){gl_FragColor=vec4(vec3(.16,.14,.155),1.);return;}
 vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);
 float l=dot(N,normalize(vec3(-.46,.45,.88)));
 vec2 p=vec2(abs(pt.x),pt.y);
 float x=p.x,y=p.y,z=pt.z;
 vec3 gray=vec3(.656,.668,.689),paper=vec3(.916,.920,.923);
 vec3 col=mix(gray,paper,smoothstep(-.021,.024,l));
 if(kind==1&&y<1145.) col=mix(col,paper,.97*(1.-smoothstep(900.,1145.,y)));
 if(kind>=20){
   vec3 oxford=vec3(.925,.918,.943),soft=vec3(.698,.694,.745),pearl=vec3(.892,.873,.863);
   vec3 tan=vec3(.748,.623,.478),sepia=vec3(.522,.401,.29),mocha=vec3(.307,.238,.19);
   vec3 coal=vec3(.125,.115,.141),black=vec3(.073,.065,.086),copper=vec3(.724,.634,.429);
   vec3 ink=vec3(.149,.115,.122);
   if(kind==20){
     float shade=1.-smoothstep(-.045,.019,l);
     if(z>0.){
       float f=W(13.,1194.,98.,1184.,65.,1136.)+W(19.,1189.,49.,1138.,15.,1151.)
        +W(85.,1188.,84.,1107.,65.,1144.)+W(90.,970.,80.,1005.,33.,941.)
        +W(83.,990.,51.,973.,25.,962.)+W(38.,1169.,25.,1129.,30.,1153.)
        +W(67.,1190.,100.,1289.,96.,1164.)+W(8.,1319.,54.,1262.,24.,1272.);
       float rad=1230.-.0088*(x-58.)*(x-58.);
       shade=max(shade,step(y,rad)*step(1145.+.51*max(0.,48.-x)+.0082*max(0.,x-48.)*max(0.,x-48.),y)*(1.-smoothstep(89.,102.,x)));
       shade=max(shade,.91*step(.5,f));
       if(x<15.&&y<1307.)shade=max(shade,.87);
     }
     col=mix(oxford,soft,shade);
     col*=.975+.034*smoothstep(-.64,1.,l);
     if(z>5. && x>43.)col*=1.-.06*step(y,950.+.16*x);
   }else if(kind==21){
     float u=min(tailor.x,1.-tailor.x),s=tailor.y;
     float shade=step(l,.06);
     float ridge=.076+.027*cos(s*5.7)+.016*sin(s*10.);
     if(u>ridge&&u<ridge+.035)shade=1.;
     col=mix(tan,sepia,shade);
     if(!gl_FrontFacing)col=mix(mocha,sepia,.56);
     if(u<.035)col=mix(tan,vec3(.817,.699,.543),step(.009,u));
     if(u<.004||abs(u-.035)<.0021||s<.009)col=ink;
     if(s<.177)col=vec3(.176,.134,.135);
     if(s<.155&&s>.098||s<.062&&s>.026)col=pearl*.91;
     if(s>.891)col=mix(col,mocha,.39);
     if(s>.982)col=mocha;
     if(s>.05&&s<.987&&u<.001)col=ink;
   }else if(kind==22){
     col=mix(vec3(.573,.53,.55),pearl,step(.03,l));
     if(z>24.){
       if(abs(x-56.)<4.3)col=coal;
       if(x<24.)col=mix(vec3(.673,.528,.316),vec3(.887,.792,.556),step(.28,l));
       if(x<21.&&y>872.&&y<901.)col=vec3(.829,.734,.526)+.033*sin(.08*pt.x+2.9);
       if(abs(x-23.)<1.3)col=mocha;
       if(abs(y-899.)<1.1&&x<20.)col=vec3(.91,.83,.648);
       if(y>872.&&y<901.&&x<20.)col+=.062*(1.-smoothstep(2.,12.,abs(pt.x+.71*(y-884.)+6.)));
     }
     if(y<870.+3.*x*x/10000.)col=ink;
   }else if(kind==23||kind==24){
     col=mix(black,coal,smoothstep(-.043,.09,l));
     float hue=1.-smoothstep(.0,.4,abs(l-.54));
     col+=vec3(.035,.028,.033)*hue;
     if(z>0.){
       float f=W(6.,807.,96.,842.,39.,802.)+W(15.,821.,117.,829.,33.,813.)
               +W(111.,846.,97.,808.,70.,837.)+W(98.,860.,45.,826.,79.,832.);
       col=mix(col,vec3(.079,.067,.083),clamp(f,0.,1.));
       if(abs(pt.x)<1.9&&y>807.)col=black;
     }
     if(kind==24){
       float y0=y-.09*(x-60.)-.057*z;
       if(y0<798.)col=mix(col,vec3(.221,.20,.226),.34);
       if(abs(y0-798.)<1.2||y0<777.)col=black;
     }
   }else if(kind==25){
     col=mix(vec3(.326,.056,.085),vec3(.476,.098,.144),step(.01,l));
     if(y>1229.-.047*x*x)col=vec3(.652,.142,.182);
     if(pt.x< -3.6&&pt.x> -7.8&&y<1259.)col*=1.14;
     if(x>13.||abs(pt.x-1.)<.12*(y-1246.))col*=.70;
     if(y>1286.+3.*x)col=vec3(.299,.036,.061);
   }else if(kind==26){
     col=vec3(.208,.206,.286);
     if(z>22.){
       float stud=length(vec2(pt.x,y-1356.));
       col=vec3(.293,.304,.44);
       if(y<1345.)col=mix(soft,oxford,.42);
       if(y>1365.||y<1347.&&y>1344.||abs(y-1363.)<.78)col=ink;
       if(stud<5.55)col=ink;
       if(stud<4.49)col=mix(copper,vec3(.934,.845,.598),smoothstep(1351.,1359.,y));
       if(stud<4.2&&y-1356.>pt.x+1.4)col=vec3(1.,.935,.748);
     }
   }else if(kind==27){
     float arm=x-121.-.036*(1223.-y);
     float edge=1237.-.59*arm+4.*sin(.041*z);
     if(y>=edge){
       col=mix(soft,oxford,smoothstep(.011,.131,l));
       if(arm<-3.&&z>0.&&y<1261.-1.17*arm)col=soft;
     }else{
       float fold=step(l,.04);
       p=vec2(arm,y);
       float f=W(-35.,1224.,25.,1209.,-17.,1210.)+W(34.,1193.,-14.,1177.,31.,1186.)
         +W(-21.,1112.,31.,1157.,-8.,1089.)+W(-34.,1128.,6.,1109.,-31.,1036.)
         +W(26.,1066.,-4.,953.,3.,1017.)+W(-28.,976.,-16.,873.,-35.,924.);
       col=mix(tan,sepia,max(fold,step(.05,f)));
       col=mix(col,mocha,.5*step(y,edge-24.)*step(edge-35.,y));
       if(y>edge-3.)col=mocha;
       float v=y-.108*arm+.055*z;
       if(v>1151.&&v<1173.){col=mix(vec3(.192,.147,.139),mocha,step(.18,l));
          if(v<1153.||v>1170.)col=ink;
          if(z>-3.&&abs(arm-6.)<10.&&abs(v-1162.)<7.){
            col=vec3(.728,.659,.593);
            if(abs(arm-6.)<7.&&abs(v-1162.)<5.)col=mocha;
          }
       }
       float bottom=y-step(.0,pt.x)*17.-.18*(x-153.);
       if(bottom<882.)col=coal;
       if(bottom<878.&&bottom>869.)col=pearl;
       if(bottom<862.)col=pearl*.86;
       if(bottom<855.)col=black;
     }
   }else if(kind==28){
     col=mix(vec3(.171,.132,.136),vec3(.255,.208,.21),smoothstep(.13,.63,l));
     col*=.86+.14*smoothstep(.07,.91,l);
     if(y>715.+.09*x)col*=.66;
     if(y<192.+.32*x)col*=.7;
     if(y<440.&&y>412.&&z>0.)col*=.957;
   }else if(kind==30){
      float u=tailor.x,v=tailor.y;
      col=mix(vec3(.819,.817,.872),vec3(.58,.584,.664),smoothstep(1306.,1375.,y));
      float hem=1304.+1.49*abs(x-28.);
      if(y<hem+7.)col=mix(col,oxford,.97);
      if(y<hem+4.||x<14.4-.058*(y-1341.))col=vec3(.265,.271,.395);
      if(abs(y-hem-4.)<.58||abs(x-14.4+.058*(y-1341.))<.46&&y>1324.)col=ink;
      float edge=min(u,1.-u);
      if(edge<.022||v>.98||v<.047)col=ink;
   }else if(kind==32){
      col=vec3(.652,.129,.17);
      if(tailor.x>.90||tailor.x<.079&&y>1316.)col=ink;
   }else if(kind==33){
      col=mix(vec3(.377,.053,.085),vec3(.668,.133,.174),smoothstep(-.3,.83,l));
      if(y>1290.&&pt.x<.42*(y-1294.)&&pt.x> -6.)col+=vec3(.085,.037,.04);
      if(y<1285.-.04*x*x||y>1306.-.024*x*x)col=vec3(.229,.053,.084);
   }else if(kind==34){
      col=y>1221.-.70*abs(pt.x-46.)?oxford:soft;
      if(tailor.y>.52)col=oxford;
      if(y>1240.5+.031*x&&y<1247.+.031*x)col=vec3(.295,.287,.436);
      if(y>1237.5&&y<1239.||y>1251.||tailor.x<.012||tailor.x>.988)col=ink;
      if(y<1237.5&&(tailor.x<.015||tailor.x>.985))col=soft*.76;
      if(y<1230.-.0088*(x-58.)*(x-58.))col=mix(col,soft,.81);
   }else col=mix(soft,pearl,step(.1,l));
 }else if(kind==1){
   if(z>10.){
     float fold=W(99.,1205.,47.,1131.,82.,1045.)+W(99.,1205.,82.,1045.,127.,1032.)
       +W(16.,1156.,29.,1096.,31.,1121.)
       +W(115.,1085.,148.,825.,87.,1024.)+W(10.,1154.,39.,1104.,17.,1148.)
       +W(123.,967.,96.,941.,115.,823.)+W(104.,944.,134.,753.,117.,941.)
       +W(125.,691.,137.,398.,145.,403.)+W(117.,692.,111.,391.,132.,397.)
       +W(76.,983.,103.,972.,99.,958.);
     // A button pulls towards the seam on just one side of the coat.
     if(pt.x<0.)fold+=W(3.,1015.,18.,995.,11.,986.)+W(4.,850.,22.,818.,15.,798.);
     if(pt.x>0.)fold+=W(102.,1031.,92.,1127.,81.,1045.)+W(106.,819.,99.,776.,112.,824.);
     col=mix(col,gray,clamp(fold,0.,1.));
     if(y<1165.){
       if(pt.x>0. && x<2.2+.22*sin(y*.023)) col=mix(col,gray,.78);
       if(abs(pt.x-1.5*sin(y*.012))<.79) col=vec3(.204,.193,.19);
     }
   }else{
     p.x=abs(z);
     float f=W(90.,1160.,66.,1030.,120.,866.)+W(96.,927.,133.,404.,85.,620.)+W(31.,800.,78.,395.,56.,396.);
     col=mix(col,gray,clamp(f,0.,1.));
   }
   // Side folds follow a taper from underarm to waist in garment space.
   if(x>60.&&y>810.&&y<1220.&&z>7.){
     float cut=clamp(124.-.46*abs(y-1032.),16.,120.);
     if(z<cut)col=paper;
   }
   if(x>85.&&z<12.){
     p=vec2(z,y);
     float side=W(27.,1238.,-46.,1041.,21.,1103.)+W(-46.,1041.,-61.,917.,21.,1103.)
     +W(19.,1104.,-17.,975.,18.,1017.)+W(-66.,915.,53.,1002.,-29.,985.)
     +W(-24.,791.,59.,389.,77.,393.)+W(-55.,770.,-82.,398.,-94.,398.);
     col=mix(paper,gray,clamp(side,0.,1.)*.46);
   }
   // A single broad underarm fold. Anchor the shadow to the same
   // fabric vertices as the pocket so it stays still while walking.
   if(y>1026.&&y<1283.&&x>51.&&z>12.){
     float width=abs(x-70.);
     float u=z-.34*width;
     float inner=25.+.196*(y-1026.);
     float outer=57.+.159*(y-1026.)-max(0.,y-1171.)*.61;
     if(y>1029.&&u>14.&&y<1267.&&x>72.)col=paper;
     if(u>=inner&&u<=outer+21.&&y>1026.+.289*(u-inner)&&x>65.)col=gray;
   }
 }else if(kind==2){
   col=paper;
   p.x-=125.+.112*max(0.,1064.-y);
   float f=W(-29.,1290.,-3.,1152.,-12.,1193.)+W(-30.,1220.,-6.,1112.,-40.,1144.)
    +W(-40.,1144.,-6.,1112.,-19.,1033.)+W(29.,1143.,8.,1043.,21.,1090.)
    +W(-35.,1062.,5.,973.,-30.,1008.)+W(-30.,1008.,5.,973.,-33.,853.)
    +W(31.,1045.,8.,944.,24.,979.)+W(-28.,923.,25.,846.,-12.,893.);
   if(pt.x<0.){
      f+=W(-25.,1251.,-24.,1117.,-15.,1187.)+W(-10.,1082.,29.,1034.,6.,1052.);
      f+=W(-26.,942.,-1.,921.,-32.,978.)+W(-19.,867.,7.,890.,18.,860.);
   }else{
      f+=W(15.,1291.,11.,1197.,21.,1247.)+W(29.,1133.,-16.,1073.,3.,1085.);
      f+=W(21.,1021.,-5.,975.,1.,981.)+W(21.,909.,-18.,878.,9.,914.);
   }
   float edge=abs(p.x);
   if(edge>18.){
      p.x=z+23.;
      float side=W(44.,1309.,6.,1098.,29.,1129.)+W(-24.,1247.,-12.,1133.,-27.,1094.)
        +W(-39.,1048.,4.,1096.,-17.,1086.)+W(-28.,1043.,0.,1074.,-16.,988.)
        +W(42.,1106.,18.,988.,26.,1025.)+W(-17.,926.,30.,858.,-7.,899.);
      f=mix(f,side,smoothstep(18.,26.,edge));
   }
   col=mix(col,gray,step(.5,f));
   if(edge>23.&&y>1036.&&y<1128.&&z>21.-.45*(y-1036.)&&z<22.-.24*(y-1036.))col=gray;
   if(edge>24.&&y>1194.&&z< -8.&&z> -13.-.07*(y-1194.))col=gray;
   if(y>930.&&y<1118.&&edge>16.){
      p=vec2(z+16.,y);
      float dart=W(-46.,1066.,-8.,1089.,-33.,1048.)+W(-44.,1065.,-34.,1022.,-26.,1059.)
          +W(-33.,1058.,-24.,998.,-12.,1044.)+W(44.,1094.,6.,1043.,35.,1059.)
          +W(37.,1050.,18.,912.,29.,954.);
      col=mix(paper,gray,clamp(dart,0.,1.));
   }
   if(y>=1118.){
      float slope=.17*(y-1118.);
      float seam=14.-.27*(y-1118.);
      col=paper;
      if(z>seam&&z<seam+12.-.066*(y-1118.)&&edge>18.)col=gray;
      if(edge<19.+slope*.26&&y<1274.&&p.x<-9.&&z>16.)col=gray;
   }
   if(y<900.){
     float cuffY=y-(pt.x>0.?17.:0.);
     if(cuffY<885.+.19*(x-130.))col=gray;
     if(cuffY<867.+.37*(x-130.))col=paper;
     if(cuffY<857.+.044*(x-130.))col=gray;
     if(cuffY<849.+.16*(x-130.))col=paper;
   }
 }else if(kind==3)col=mix(vec3(.66,.49,.438),vec3(.951,.881,.825),step(-.13,l)*step(y,1389.));
 else if(kind==4){col=mix(vec3(.086,.067,.073),vec3(.176,.146,.147),step(.024,l)*step(y,357.-.123*pt.x-.38*pt.z));}
 else if(kind==19){
   col=mix(vec3(.116,.094,.100),vec3(.167,.137,.145),smoothstep(-.32,.26,l));
 }else if(kind==17){
   col=mix(vec3(.186,.229,.112),vec3(.264,.319,.161),smoothstep(-.32,-.07,l));
   float line=-67.+8.4*pow(min(1.,abs(pt.x)/36.),2.);
   col*=.96+.04*smoothstep(-39.,19.,y);
   if(y<line+1.)col=mix(col,vec3(.112,.123,.074),.81);
   if(y>13.&&z<23.)col*=.91;
   if(z<-8.&&y<8.)col*=.79;
   if(z>98.&&y< -52.)col*=.98;
   if(y< -67.)col=vec3(.207,.245,.13);
 }else if(kind==18){
   float dist=min(length(vec2(pt.x+5.5,y-1161.)),min(length(vec2(pt.x+5.5,y-1011.5)),length(vec2(pt.x+6.4,y-849.))));
   col=mix(vec3(.928,.937,.958),vec3(.177,.154,.181),smoothstep(4.31,6.11,dist));
   if(N.z<.2)col*=.54;
 }else if(kind==5){
   col=mix(vec3(.125,.097,.113),vec3(.227,.185,.182),step(.23,l));
   if(y< -27.&&y> -33.&&z>75.&&l>.45)col=vec3(.35,.295,.27);
   if(y>0.&&y<58.&&abs(pt.x)<1.5&&z>25.)col=vec3(.46,.397,.37);
   if(y>0.&&y<58.&&z>24.&&pt.x>6.&&pt.x<8.)col=vec3(.17,.11,.13);
   if(y>4.&&z<10.&&z>-.42*y-7.)col=vec3(.18,.141,.147);
   if(y>20.&&N.y>.6)col=vec3(.128,.095,.105);
   float zip=abs(pt.x);
   if(y>-16.&&y<64.&&z>28.){
     if(zip<5.4)col=vec3(.126,.092,.104);
     if(zip<2.6)col=vec3(.375,.323,.31);
     if(zip<2.1&&mod(y+sign(pt.x)*.88,3.7)<1.45)col=vec3(.612,.558,.538);
     if(zip<3.9&&y>49.&&y<61.)col=mix(vec3(.631,.575,.564),vec3(.178,.152,.138),step(zip,1.8)*step(y,57.));
   }
   if(z>17.&&y>31.&&zip>5.){
     if(y>68.-zip*.93)col=vec3(.29,.224,.225);
     if(abs(y-68.+zip*.93)<1.4)col=vec3(.12,.088,.094);
   }
   if(y< -21.&&y> -31.&&z>71.&&l>.43)col=mix(vec3(.242,.183,.18),vec3(.37,.277,.258),smoothstep(.47,.88,l));
 }else if(kind==10)col=vec3(.133,.112,.113);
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
   col=mix(vec3(.631,.498,.440),vec3(.752,.612,.564),smoothstep(-.55,.21,l));
   if(y>1374.+.65*abs(pt.x-2.))col=vec3(.561,.417,.370);
   if(y<1353.)col=vec3(.68,.677,.702);
 }else if(kind==13){
   col=vec3(.944,.94,.948);
   if(y>1323.+.83*abs(x-21.))col=mix(vec3(.625,.624,.664),vec3(.756,.752,.779),1.-smoothstep(1325.,1372.,y));
 }else if(kind==14){
   col=vec3(.661,.667,.694);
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
    col=mix(col,vec3(.165,.149,.167),1.-smoothstep(.33,.83,line));
 }
 if((kind==0||kind==1||kind==2||kind==13||kind==16) && z>5.)
   col*=.982+.026*smoothstep(-.36,.64,l)+.011*cos(x*.031);
 gl_FragColor=vec4(col,1.);
}`;
function mat(kind,outline=0){
 return new T.ShaderMaterial({vertexShader:vert,fragmentShader:frag,uniforms:{kind:{value:kind},outline:{value:outline}},side:outline?T.BackSide:T.DoubleSide,toneMapped:false});
}
export function dress(root,legs,{classic=false,base,spine}={}){
 if(classic)classicSuit(root,legs,base,spine);
 boots(legs,classic);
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
     // Retain the centre line but halve the thickness of the existing rim.
     const attr=m.geometry.attributes.position;
     const w=new Map();
     for(let i=0;i<attr.count;i++){
       const id=Math.round(1000*attr.getY(i));const x=attr.getX(i);
       const r=w.get(id)||[x,x];w.set(id,[Math.min(r[0],x),Math.max(r[1],x)]);
     }
     m.geometry=m.geometry.clone();
     const points=m.geometry.attributes.position;
     for(let j=0;j<points.count;j++){
       const y=points.getY(j);
       const join=1-T.MathUtils.smoothstep(Math.abs(y-1.300),.003,.014);
       const neck=name.includes('neck');
       const offset=(neck?.0035:.0017)*T.MathUtils.smoothstep(y,1.179,1.225);
       const align=neck?-.00038:.00038;
       const range=w.get(Math.round(y*1000)),avg=(range[0]+range[1])*.5;
       const x0=points.getX(j),x1=range[1]-range[0]<.004 ? .38*x0+.62*avg:x0;
       points.setX(j,x1+Math.sign(x0)*align*join);
       points.setZ(j,points.getZ(j)+offset+join*.002);
       if(neck) points.setY(j,y-.0025*join);
     }
   }
   const kind=m.userData.paint||(/Coat_lapel_[RL]/.test(name)?16:/Tie_knot/.test(name)?11:/Body_Neck/.test(name)?12:
     /Body_Collar_[RL]$/.test(name)?13:/Shirt_stand/.test(name)?14:/Shirt_front/.test(name)?15:
     /Body_Button_[123]$/.test(name)?18:
     !classic&&/Boot_cuff|Boot_upper/.test(name)?19:
     !classic&&/Boot_sole|Boot_welt/.test(name)?17:
     /Boot_heel|Boot_sole/.test(name)?8:
     /Boot_welt/.test(name)?10:/Boot_vamp/.test(name)?17:/Boot_cuff/.test(name)?5:/Boot/.test(name)?5:
     /Coat_shell/.test(name)?1:/Sleeve_[RL]$/.test(name)?2:
     /Skin|Nails/.test(dye)?3:/Stocking/.test(dye)?4:
     /Tie/.test(dye)?6:/Stitch|Piping|Buttons_shadow/.test(dye)?7:
     /Fold|cuffs/.test(dye)?9:0);
   if(m.isSkinnedMesh&&m.skeleton.bones.length===4&&/Coat_|Pocket_|Button_/.test(name)){
     const weights=m.geometry.attributes.skinWeight,pos=m.geometry.attributes.position;
     for(let j=0;j<weights.count;j++){
       const t=T.MathUtils.smoothstep(pos.getY(j),.375,.736);
       const factor=.67+.25*t;
       const a=weights.getZ(j)*factor,b=weights.getW(j)*factor;
       weights.setXYZW(j,1-weights.getY(j)-a-b,weights.getY(j),a,b);
     }
   }
   if(kind===4||kind===28){
     m.geometry=m.geometry.clone();
     const p=m.geometry.attributes.position,sgn=/_R$/.test(name)?-1:1;
     for(let j=0;j<p.count;j++){
        const x=p.getX(j),y=p.getY(j),z=p.getZ(j);
        if(y>.431||y<.056)continue;
        const dial=T.MathUtils.smoothstep(y,.089,.387),heel=sgn>0?.007:-.013;
        const center=sgn>0?.063+.004*dial:-.067-.004*dial;
        const fit=(m,v)=>Math.exp(-(((y-m)/v)**2));
        const v=1+(classic?.052:.163)*fit(.156,.094)+.086*fit(.271,.114)-.024*fit(.106,.021);
        const side=heel+(sgn>0?.008:.014)*dial;
        p.setXYZ(j,center+(x-center)*v,y,side+(z-side)*(1+.08*fit(.226,.105)));
     }
     m.geometry.computeVertexNormals();
   }
   m.material=pigment(kind);
   if([7,9,15,30,32,34].includes(kind)||/Nail|welt|Coat_lapel|Coat_top_collar|Coat_placket/.test(name))continue;
   const ink=pigment(kind,[6,11,12,13,14].includes(kind)||/Button/.test(name)?.00073:kind===3?.00076:kind===17?.00098:kind===19?.00046:.00108);
   const shell=m.isSkinnedMesh?new T.SkinnedMesh(m.geometry,ink):new T.Mesh(m.geometry,ink);
   if(m.isSkinnedMesh){shell.bind(m.skeleton,m.bindMatrix);shell.frustumCulled=false}
   m.add(shell);
 }
}
