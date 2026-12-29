import {boots} from './boots.js';
import {classicSuit} from './classic.js';
import * as T from 'three';
const vert=`
#include <common>
#include <skinning_pars_vertex>
varying vec3 pt,n;
varying float depthLayer;
uniform float outline;
uniform float bladeSwing;
uniform int kind;
varying vec2 tailor;
void main(){
 tailor=uv;
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 if(kind==25)transformed.x+=bladeSwing*(1.-smoothstep(.908,1.143,position.y));
 #include <skinning_vertex>
 depthLayer=(modelMatrix*vec4(transformed,1.)).z;
 pt=position*1000.;
 n=normalize(normalMatrix*objectNormal);
 vec4 v=modelViewMatrix*vec4(transformed,1.);
 v.xyz+=n*outline;
 gl_Position=projectionMatrix*v;
}`;
const frag=`
varying vec3 pt,n;
varying float depthLayer;
uniform float outline;
uniform int kind;
uniform sampler2D fingerSilhouette;
uniform vec4 contactField;
uniform vec4 tension;
uniform float maskSleeve;
uniform float bladeShadow;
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

// An arc drawn in the rest pose: follow a parabolic centreline and
// taper at both ends. Sharing that arc for ink and shadow keeps the
// strokes registered while the skeleton twists.
float arc(vec2 pos,vec2 a,vec2 b,float sag,float w){
  vec2 v=b-a, m=pos-a;
  float t=clamp(dot(m,v)/dot(v,v),0.,1.);
  float u=4.*t*(1.-t);
  float d=abs(dot(m,vec2(-v.y,v.x))/length(v)-sag*u);
  return smoothstep(0.,.06,u)*(1.-smoothstep(-.41,.42,d-w*u));
}
#define ARC(a,b,c,d,e,f) arc(p,vec2(a,b),vec2(c,d),e,f)
float stripe(float x,float w){return 1.-smoothstep(w-.42,w+.42,abs(x));}
float satin(float l){return .96+.04*smoothstep(-.63,.88,l);}
void main(){
 if(kind==27&&maskSleeve>.5){gl_FragColor=vec4(0.);return;}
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
   vec3 oxford=vec3(.947,.94,.956),soft=vec3(.708,.701,.76),pearl=vec3(.892,.873,.863);
   vec3 tan=vec3(.733,.613,.478),sepia=vec3(.489,.385,.298),mocha=vec3(.307,.238,.19);
   vec3 coal=vec3(.125,.115,.141),black=vec3(.073,.065,.086),copper=vec3(.724,.634,.429);
   vec3 ink=vec3(.149,.115,.122);
   if(kind==20){
     float shade=.72*(1.-smoothstep(-.18,.09,l))*(1.-.62*smoothstep(1245.,1303.,y));
     float deep=0.,lit=0.,crease=0.;
     if(z>0.){
       float pull=pt.x<0.?tension.x:tension.y;
       float drift=sign(pt.x);
       // Layer the cast shadow of the points above the shoulder darts.
       p.y-=pull*smoothstep(35.,111.,x)*smoothstep(930.,1100.,y)*15.;
       float a=p.y;
       p.y+=drift*2.;
       float ridge=1291.+1.22*abs(x-34.-1.5*drift);
       float face=1.-smoothstep(0.,1.7,ridge-a);
       shade=max(shade,.86*face*(1.-smoothstep(43.,66.,x))*smoothstep(.1,30.,z));
       shade=max(shade,ARC(9.,1314.,43.,1296.,-4.,3.3)*.53);
       crease+=.46*ARC(48.,1336.,117.,1308.,-1.,.54);
       float cuff=ARC(120.,1304.,100.,1196.,2.,2.5);
       float pit=ARC(109.,1263.,93.,1176.,1.,4.2);
       shade=max(shade,max(cuff,pit));
       // A fine armhole seam and shallow pinch that opens with the arm.
       shade=max(shade,(.38+.38*pull)*ARC(125.,1231.,101.,1194.-pull*10.,1.8,2.4+pull));
       lit+=.51*ARC(124.,1238.,101.,1198.,.7,2.);
       crease+=.32*ARC(121.,1303.,101.,1227.,2.,.68);
       crease+=.58*ARC(110.,1259.,98.,1191.,1.,.64);
       lit+=ARC(105.,1262.,88.,1196.,-1.,4.);
       // The placket pulls diagonally towards the opposite side seam.
       // Start with one plane across the chest, then add two unequal darts.
       float q=pt.x;
       float y0=1192.+.049*q-.0049*(x-44.)*(x-44.)+2.5*sin(.047*q+.41);
       float y1=1124.+.0086*(x-49.)*(x-49.)-.040*q+3.4*sin(.073*q-.7);
       y1-=pull*x*.13;
       y0+=drift*3.8+3.*sin(x*.036)-4.*pull;
       y1+=6.3*(1.-smoothstep(14.,49.,x))+7.*smoothstep(41.,96.,x);
       float band=smoothstep(y1-1.8,y1+1.4,a)*(1.-smoothstep(y0-1.5,y0+1.5,a));
       float falloff=.602+.19*smoothstep(-74.,64.,q)+.059*smoothstep(1152.,1177.,a);
       float center=1.-smoothstep(12.,49.,x);
       shade=max(shade,band*falloff*(1.-.20*center));
       // Broad lights track the woven plane. Keep a single pinch on
       // each side; the silhouette already carries the volume.
       lit+=.47*ARC(86.,1181.,24.,1205.,8.,5.);
       crease+=.77*ARC(116.,1306.,96.,1201.,3.,.77);
       // Tension follows the lifted arm. Leave the middle of the shirt
       // quiet, with a shallow diagonal break below the pocket.
       shade=max(shade,(.70-.09*drift)*ARC(108.,1180.,76.,1044.,-5.,7.));
       crease+=.30*ARC(106.,1161.,79.,1059.,-4.,.64);
       p.x=q;
       shade=max(shade,.67*ARC(-15.,1155.,-36.,1088.,-2.,3.1));
       shade=max(shade,.69*ARC(14.,1155.,58.,1076.,-.8,3.5));
       crease+=.23*ARC(23.,1131.,54.,1087.,-.8,.62);
       lit+=.52*ARC(64.,1070.,32.,1126.,3.,5.);
       p.x=x;
       // A little diagonal slack above the waistband. Offset one side.
       p.y+=drift*(4.+.06*x)-pull*x*.11;
       shade=max(shade,.72*ARC(81.,1061.,92.,938.,-8.,7.));
       shade=max(shade,(.45-.27*drift)*ARC(84.,984.,14.,937.,4.,3.4));
       shade=max(shade,(.80+.10*drift)*ARC(90.,949.,16.,910.,-.8,4.5));
       shade=max(shade,(.49+.29*drift)*ARC(49.,972.,0.,951.,3.,3.9));
       shade=max(shade,(.60-.18*drift)*ARC(99.,927.,31.,901.,1.,6.));
       crease+=.67*ARC(88.,949.,27.,911.,-2.,.84);
       crease+=.39*ARC(34.,925.,66.,960.,2.,.71);
       lit+=ARC(36.,936.,89.,963.,-2.,5.);
       lit+=ARC(74.,979.,19.,946.,3.,5.);
       float edge=905.+.045*x+.05*pt.x;
       shade=max(shade,.73*(1.-smoothstep(edge,edge+6.,y)));
       // Blade shadow, placket and button stitching follow the tie.
       float blade=14.8-.019*(y-1150.)+3.*sin(.018*(y-1000.))*(1.-smoothstep(1120.,1260.,y))*drift;
       blade=min(blade,2.+.66*(y-907.));
       blade+=bladeShadow*drift*(1.-smoothstep(908.,1143.,y));
       float under=1.-smoothstep(blade+1.,blade+3.,x-2.8*drift);
       shade=max(shade,.70*under);
       deep+=.25*under;
       crease+=.36*stripe(pt.x-13.6,.57)*(1.-smoothstep(1220.,1284.,y));
     }
     if(z<0.){
       p=vec2(x,y+.06*pt.x);
       float arm=ARC(117.,1306.,87.,1201.,3.,5.);
       shade=max(shade,max(arm,.72*ARC(64.,1337.,123.,1287.,-4.,3.4)));
       crease+=.73*ARC(127.,1302.,102.,1229.,1.,.85);
       crease+=.42*ARC(118.,1285.,55.,1328.,2.,.78);
       lit+=.85*ARC(100.,1288.,76.,1226.,1.,6.);
     }
     shade*=1.-.81*(1.-smoothstep(.4,34.,abs(z)))*smoothstep(1271.,1316.,y);
     col=mix(oxford,soft,clamp(shade,0.,1.));
     col+=vec3(.048,.043,.034)*min(lit,1.)*(1.-shade);
     col=mix(col,vec3(.39,.345,.407),clamp(deep+.69*crease,0.,1.));
     col*=satin(l);
   }else if(kind==21){
     float u=min(tailor.x,1.-tailor.x),s=tailor.y;
     float ridge=.069+.021*cos(s*5.7)+.011*sin(s*10.);
     float shade=.95*(1.-smoothstep(.01,.09,l));
     shade=max(shade,1.-smoothstep(.010,.016,abs(u-ridge)));
     shade=max(shade,.52*stripe(u-.008,.004));
     col=mix(tan,sepia,shade);
     if(!gl_FrontFacing)col=mix(mocha,sepia,.56);
     if(u<.035)col=mix(sepia,vec3(.757,.636,.50),smoothstep(.001,.014,u));
     if(u<.004||abs(u-.035)<.0017||s<.009)col=ink;
     if(s<.177)col=vec3(.176,.134,.135);
     if(s<.155&&s>.098||s<.062&&s>.026)col=pearl*.91;
     if(z<0.&&s>=.177){
        // Stretched from the armholes. Let the back fall into a loose
        // shallow V above the ribbed band; thin reflective edge near the hem.
        float d=sign(pt.x);
        p.y+=.034*pt.x;
        float across=y+.026*pt.x;
        float yoke=1024.+.0021*x*x-.15*x;
        float tuck=837.+.11*x+.012*x*x;
        float crown=878.+.03*x+.0072*x*x;
        float weight=smoothstep(-.5,1.6,across-tuck)*(1.-smoothstep(-1.,1.,across-crown));
        weight*=1.-smoothstep(57.,70.,x);
        float fold=ARC(111.,1083.,69.,832.,-7.,12.);
        float hem=ARC(127.,949.,98.,796.,-4.,10.);
        float line=ARC(108.,1024.,78.,851.,-7.,1.08);
        float band=.24*stripe(y-yoke,1.6)+.76*stripe(y-yoke,.58);
        col=mix(col,sepia,.65*max(fold,hem)+.70*weight);
        col=mix(col,mocha,.77*max(line,band));
        col=mix(col,vec3(.845,.728,.57),.57*ARC(97.,979.,64.,864.,-2.,6.));
        col*=1.-.088*(1.-smoothstep(16.,108.,x))*smoothstep(885.,1047.,y);
        col*=1.-.04*ARC(99.,1051.,36.,962.,4.,4.);
        col+=.024*ARC(26.,879.,63.,905.,.4,6.);
     }
     if(s>.891)col=mix(col,mocha,.39);
     if(s>.982)col=mocha;
     if(s>.05&&s<.987&&u<.001)col=ink;
   }else if(kind==22){
     float v=y-.00035*x*x-.021*pt.x;
     col=mix(vec3(.616,.574,.612),pearl,smoothstep(-.22,.30,l));
     if(z>24.){
       if(abs(x-56.)<5.1)col=black;
       if(abs(x-56.)<3.2)col=mix(coal,vec3(.19,.16,.18),smoothstep(870.,901.,v));
       vec2 k=vec2(x,abs(v-885.))-vec2(18.,12.);
       float d=length(max(k,0.))+min(max(k.x,k.y),0.);
       if(d<6.7)col=ink;
       if(d<5.4)col=mix(vec3(.613,.465,.295),vec3(.944,.829,.589),smoothstep(872.,899.,v));
       if(d<3.5)col=vec3(.817,.702,.468)+.034*sin(.08*pt.x+2.9);
       if(d<3.1)col+=.089*(1.-smoothstep(2.,12.,abs(pt.x+.71*(v-884.)+6.)));
       if(d<3.1&&v>895.)col+=.071;
     }
     if(v<870.||v>904.)col=ink;
   }else if(kind==23||kind==24){
     col=mix(black,coal,smoothstep(-.043,.09,l));
     float hue=1.-smoothstep(.0,.4,abs(l-.54));
     col+=vec3(.035,.028,.033)*hue;
     if(z>0.){
       p.y+=pt.x*.054;
       float f=.75*ARC(10.,805.,102.,851.,-7.,4.5)+.27*ARC(43.,848.,104.,836.,-4.,2.5);
       col=mix(col,vec3(.069,.059,.078),clamp(f,0.,1.));
       col+=.038*ARC(97.,858.,105.,822.,-2.,3.5);
       if(abs(pt.x)<1.9&&y>807.)col=black;
     }
     if(kind==24){
       float y0=y-.09*(x-60.)-.057*z;
       if(y0<798.)col=mix(col,vec3(.221,.20,.226),.34);
       if(abs(y0-798.)<1.2||y0<777.)col=black;
     }
   }else if(kind==25){
     p=vec2(pt.x,y);
     float cx=1.+2.7*sin((y-1000.)*.018)*(1.-smoothstep(1120.,1260.,y));
     float blade=abs(pt.x-cx);
     float top=smoothstep(1178.,1185.,y+.049*blade*blade);
     vec3 cloth=mix(vec3(.392,.085,.111),vec3(.623,.153,.171),top);
     float tuck=ARC(-1.,1286.,3.,1236.,-1.1,2.8);
     float shine=ARC(-6.,1288.,-4.,1188.,-1.4,2.0);
     col=cloth*(.85+.16*smoothstep(-.36,.64,l));
     col*=1.-.36*tuck;
     col+=vec3(.127,.074,.056)*shine;
     col+=vec3(.060,.031,.032)*ARC(-11.,1153.,-12.,952.,-.2,2.);
     col*=1.-.24*(1.-smoothstep(-.18,.15,l));
     if(y>1280.+.032*blade*blade)col*=.52;
     if(y<923.+1.14*blade)col*=.88;
   }else if(kind==26){
     col=vec3(.208,.206,.286);
     if(z>22.){
       float stud=length(vec2(pt.x,y-1355.8));
       col=mix(vec3(.179,.175,.265),vec3(.304,.302,.427),smoothstep(1350.,1359.,y)*.55+.45);
       if(y<1345.)col=mix(soft,oxford,.42);
       col=mix(col,vec3(.619,.608,.682),.56);
       if(y>1366.||y<1347.&&y>1344.||abs(y-1365.)<.78)col=ink;
       if(stud<5.58)col=ink;
       
       
       
     }
   }else if(kind==27){
     float arm=tailor.x;
     float v=tailor.y;
     float seamY=1225.+.11*arm-.075*z;
     float bend=pt.x<0.?tension.z:tension.w;
     float turn=pt.x<0.?tension.x:tension.y;
     if(v>=seamY){
       float shade=.66*(1.-smoothstep(-.09,.20,l));
       p=vec2(arm,v);
       shade=max(shade,.34*smoothstep(-38.,1.,z)*ARC(-11.,1297.,17.,1225.,-1.,1.6));
       p=vec2(z,v);
       float edge=ARC(-56.,1231.,-42.,1288.,-3.,2.2);
       shade=max(shade,.65*edge);
       col=mix(soft,oxford,1.-shade);
       col*=1.-.50*ARC(-57.,1226.,-38.,1296.,-4.,.82);
       p=vec2(arm,v);
       col*=1.-.29*smoothstep(-38.,1.,z)*ARC(-12.,1297.,16.,1223.,-1.,.69);
       col=mix(col,ink,.80*stripe(v-seamY,.96));
     }else{
       float diffuse=(.87-.50*bend)*(1.-smoothstep(-.13,.24,l));
       float shadow=diffuse;
       float line=0.,bright=0.,core=0.;
       p=vec2(arm,v);
       p.y-=turn*.19*arm;
       p.x+=sign(pt.x)*3.8;
       float front=smoothstep(-40.,-6.,z);
       // The folded jacket lip. A long triangular pinch fans out from
       // the fastening; its rear edge curls under the arm.
       shadow=max(shadow,ARC(-28.,1163.,15.,1202.,-2.,5.7));
       line+=ARC(-27.,1168.,16.,1203.,-3.,.79);
       bright+=ARC(-27.,1172.,10.,1207.,-2.,3.);
       shadow=max(shadow,ARC(-16.,1172.,27.,1170.,7.,4.));
       line+=.53*ARC(-20.,1173.,18.,1174.,6.,.64);
       bright+=ARC(-12.,1217.,22.,1224.,1.,4.)*.75;
       float strap=v-.22*arm+.055*z;
       shadow=max(shadow,1.-smoothstep(9.,16.,abs(strap-1162.)));
       core+=.62*stripe(strap-1162.,12.);
       shadow=max(shadow,ARC(-25.,1155.,30.,1056.,-2.,6.));
       line+=.89*ARC(-19.,1151.,29.,1058.,1.,.70);
       bright+=.86*ARC(-8.,1155.,28.,1089.,.4,3.5);
       p.y+=bend*(arm*.39+9.)*smoothstep(975.,1050.,v);
       shadow=max(shadow,(.11+.79*bend)*ARC(27.,1114.,-22.,1066.,5.,4.3+4.*bend));
       shadow=max(shadow,ARC(-33.,1042.,12.,1004.,-5.,4.+bend*3.));
       bright+=.41*ARC(-26.,1040.,23.,1025.,2.,5.);
       line+=(.05+.66*bend)*ARC(27.,1117.,-18.,1071.,6.,.81);
       line+=.82*ARC(-24.,1042.,9.,1008.,-3.,.88);
       shadow=max(shadow,ARC(-20.,1110.,-26.,890.,7.,7.));
       shadow=max(shadow,.65*ARC(-13.,1039.,19.,897.,4.,5.));
       line+=.49*ARC(-14.,1035.,18.,904.,4.,.56);
       bright+=.64*ARC(22.,1034.,13.,947.,-5.,4.);
       float bottom=v-step(.0,pt.x)*17.-.18*(x-153.);
       shadow=max(shadow,.94*(1.-smoothstep(888.,895.,bottom-.015*arm*arm)));
       // Continue across the elbow onto the reverse of the cloth. The
       // forearm rolls out of view as the performer reaches for the tie.
       p=vec2(arm-2.*sign(pt.x),v-.23*arm*bend);
       float back=diffuse;
       back=max(back,.84*ARC(21.,1149.,-30.,1083.,5.,5.+bend*3.));
       back=max(back,.85*ARC(-27.,1051.,26.,1019.,-3.,3.8+bend*2.8));
       back=max(back,.91*ARC(-21.,1092.,-13.,910.,-6.,6.));
       back=max(back,.84*ARC(29.,937.,-5.,883.,4.,4.));
       float bLine=.67*ARC(-28.,1056.,22.,1019.,-3.,.83)
         +.61*ARC(19.,1146.,-20.,1082.,5.,.71);
       float bLit=ARC(-21.,1062.,22.,1025.,-3.,4.)+.72*ARC(21.,1062.,11.,924.,-3.,4.);
       shadow=mix(back,shadow,front); bright=mix(bLit,bright,front); line=mix(bLine,line,front);
       // Soften the shading across the hinge when bent; the elbow's
       // stacked twist bones make hard light thresholds break up there.
       float joint=(.28+.72*bend)*(1.-smoothstep(23.,93.,abs(v-1036.)));
       p=vec2(z,v);
       float cuffFold=smoothstep(8.,23.,abs(arm));
       shadow*=1.-.58*joint;
       // A single side ridge follows the forearm. Turn down the frontal
       // paint on the side so two independent folds never form a cross.
       float longFold=ARC(-56.,1049.,-9.,892.,-2.,5.5);
       float panelSide=cuffFold*(1.-smoothstep(1025.,1080.,v));
       shadow=mix(shadow,max(.76*diffuse,.82*longFold),panelSide);
       bright=mix(bright,.57*ARC(1.,933.,-31.,1061.,-3.,4.),panelSide);
       line*=1.-.74*joint;
       line=mix(line,.58*ARC(-54.,1049.,-7.,897.,-2.,.63),panelSide);
       col=mix(tan,sepia,min(1.,shadow));
       col+=min(1.,bright)*vec3(.104,.086,.078)*(1.-shadow);
       col=mix(col,mocha,min(.91,core+line*(1.-.39*bend)));
       col*=satin(l);
       float side=smoothstep(13.,29.,arm);
       float lipA=ARC(-60.,1193.,14.,1175.,8.,6.);
       float lipB=ARC(-60.,1194.,15.,1177.,8.,.75);
       float pinch=ARC(-62.,1183.,-6.,1172.,2.,2.);
       col=mix(col,sepia,side*max(.80*pinch,.67*lipA));
       col=mix(col,mocha,.78*side*lipB);
       col+=side*.069*ARC(-41.,1205.,15.,1226.,-3.,4.8);
       if(z<-29.){
         p=vec2(arm,v);
         float dart=ARC(22.,1203.,-19.,1171.,-1.,5.);
         float rear=1.-smoothstep(-65.,-33.,z);
         col=mix(col,sepia,.76*rear*dart);
         col=mix(col,mocha,.69*rear*ARC(19.,1202.,-18.,1172.,-1.5,.72));
       }
       col=mix(col,mocha,.37*stripe(v-seamY+2.6,2.1));
       col=mix(col,ink,.94*stripe(v-seamY,1.08));
       if(abs(strap-1162.)<10.4){
          col=mix(vec3(.11,.094,.09),vec3(.195,.165,.146),smoothstep(-.07,.76,l));
          if(abs(strap-1162.)>8.7)col=vec3(.083,.06,.052);
          if(z>-20.){
             vec2 q=vec2(1.15*(arm-11.5),strap-1162.);
             vec2 k=abs(q)-vec2(7.6,5.1);
             float d=length(max(k,0.))+min(max(k.x,k.y),0.);
             vec3 steel=mix(vec3(.54,.48,.43),vec3(.95,.89,.80),smoothstep(-4.,4.,q.y+.42*q.x));
             col=mix(col,black,stripe(d-1.9,2.25));
             col=mix(col,steel,stripe(d-1.9,1.14));
             if(q.x>-9.&&q.x<-.25&&abs(q.y)<.86)col=steel;
          }
       }
       if(bottom<884.)col=coal;
       if(bottom<881.&&bottom>870.)col=pearl*satin(l);
       if(bottom<861.)col=pearl*.96;
       if(bottom<855.)col=black;
     }
   }else if(kind==36){
     float v=tailor.y;
     col=mix(soft,oxford,.27+.46*smoothstep(-.16,.46,l));
     if(v<.30)col=mix(col,soft,.55);
     if(v<.286)col=vec3(.263,.265,.402);
     if(v<.058||v>.956||abs(v-.283)<.014)col=ink;
   }else if(kind==37){
     col=mix(vec3(.422,.322,.211),vec3(.859,.746,.483),smoothstep(-.38,.61,l));
     if(l>.86)col=vec3(.986,.912,.716);
     if(z<68.5)col=ink;
   }else if(kind==28){
     col=mix(vec3(.171,.132,.136),vec3(.255,.208,.21),smoothstep(.13,.63,l));
     col*=.86+.14*smoothstep(.07,.91,l);
     if(y>715.+.09*x)col*=.66;
     if(y<192.+.32*x)col*=.7;
     if(y<440.&&y>412.&&z>0.)col*=.957;
   }else if(kind==30){
      float u=tailor.x,v=tailor.y;
      float facing=1.-smoothstep(1304.,1374.,y);
      col=mix(vec3(.635,.617,.690),vec3(.942,.933,.956),facing);
      col+=vec3(.052,.053,.052)*ARC(20.,1316.,37.,1354.,4.2,5.8);
      float hem=1298.+1.27*abs(x-33.)+.021*max(x-35.,0.)*max(x-35.,0.);
      float piping=min(.66*(y-hem),(x-14.6+.057*(y-1332.)));
      vec3 trim=mix(vec3(.17,.166,.27),vec3(.274,.281,.425),.5+.50*facing);
      col=mix(col,trim,1.-smoothstep(3.7,4.5,piping));
      col=mix(col,ink,.62*stripe(piping-4.4,.59));
      col+=vec3(.051,.043,.067)*stripe(piping-2.6,.63);
      col*=1.-.099*stripe(piping-6.2,.46);
      col+=.042*stripe(piping-7.4,.56);
      col*=1.-.087*ARC(35.,1310.,44.,1338.,-1.2,1.9);
      col+=.055*ARC(18.,1368.,28.,1321.,2.3,2.2);
      if(u<.024||u>.983||v>.995||v<.031)col=ink;
   }else if(kind==31){
      col=mix(ink,vec3(.405,.389,.449),smoothstep(.06,.22,tailor.x));
   }else if(kind==32){
      col=mix(vec3(.374,.057,.076),vec3(.623,.147,.167),smoothstep(.19,.65,tailor.x));
      if(tailor.x>.89||tailor.x<.078&&y>1316.)col=ink;
      if(y>1324.+x*.87)col*=.64;
   }else if(kind==33){
      p=vec2(pt.x,y);
      col=mix(vec3(.371,.059,.078),vec3(.625,.138,.175),smoothstep(.1,.68,l));
      col+=vec3(.096,.046,.037)*ARC(-8.,1296.,6.,1302.,.68,3.3);
      col*=1.-.24*ARC(-3.,1284.,1.,1297.,-.4,1.4);
      if(y<1285.-.04*x*x||y>1306.-.024*x*x)col=vec3(.229,.053,.084);
   }else if(kind==34){
      float edge=min(tailor.x,1.-tailor.x);
      col=oxford;
      col=mix(col,soft,.81*(1.-smoothstep(1184.,1192.,y)));
      float rim=y-.04*x+.0014*(x-45.)*(x-45.);
      if(rim>1239.&&rim<1246.)col=vec3(.295,.287,.436);
      if(rim>1237.7&&rim<1239.||y>1250.8||edge<.023)col=mix(col,ink,y<1237.5?.48:.88);
      col*=1.-.20*ARC(26.,1214.,55.,1194.,-4.,.66);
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
   col=mix(vec3(.680,.510,.459),vec3(.785,.634,.567),smoothstep(-.65,.29,l));
   float shade=smoothstep(1371.+.58*abs(pt.x-2.),1374.+.58*abs(pt.x-2.),y);
   col=mix(col,vec3(.618,.461,.410),shade*.78);
   col=mix(col,vec3(.682,.516,.461),smoothstep(17.,37.,abs(pt.x))*.67);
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
 if(contactField.w>0. && (kind==20||kind==25||kind==27||kind==30||kind==32||kind==34)){
    vec2 pixel=gl_FragCoord.xy*contactField.xy;
    vec2 offset=contactField.zw*vec2(-.003,.0067);
    float a=texture2D(fingerSilhouette,pixel+offset*.76).a;
    float b=texture2D(fingerSilhouette,pixel+offset*.38).a;
    float c=texture2D(fingerSilhouette,pixel+offset).a;
    // The fingertips lie behind the foreground forearm during
    // a folded pose. Feather the contact towards the receiving biceps.
    float strength=kind==27?(.12+.88*smoothstep(1040.,1112.,tailor.y)):1.;
    col*=1.-vec3(.192,.192,.154)*(.45*a+.38*b+.17*c)*strength;
 }
 // Keep the away-side leg distinct on the two passes across camera.
 if(kind==28||kind==4||kind==5||kind==8||kind==10){
    float nearSide=smoothstep(-.073,.059,depthLayer);
    float ink=kind==8||kind==10?.62:1.;
    col*=1.+ink*mix(-.238,.103,nearSide);
    col.b+=.012*(1.-nearSide);
 }
 gl_FragColor=vec4(col,1.);
}`;
function mat(kind,outline=0){
 return new T.ShaderMaterial({vertexShader:vert,fragmentShader:frag,uniforms:{kind:{value:kind},outline:{value:outline}},side:outline?T.BackSide:T.DoubleSide,toneMapped:false});
}
export function dress(root,legs,{classic=false,base,spine}={}){
 if(classic)classicSuit(root,legs,base,spine);
 boots(legs,classic);
 const cache=new Map();
 const flex=new T.Vector4();
 const swing={value:0},cast={value:0};
 const joints=classic?['Shoulder_R','Shoulder_L','Elbow_R','Elbow_L'].map(name=>root.getObjectByName(name)):null;
 const refresh=()=>{
   // The free end lags the shoulders; the knot and upper blade stay fixed
   // even during hand contact. The projected shadow uses the same offset.
   const twist=(joints[0].rotation.x-joints[1].rotation.x);
   cast.value=5*Math.tanh(.95*twist)+(root.userData.bladeDrift||0);
   swing.value=cast.value*.001;
   joints.forEach((j,i)=>flex.setComponent(i,j?T.MathUtils.smoothstep(2*Math.acos(Math.min(1,Math.abs(j.quaternion.w))),.10,1.58):0));
 };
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
   if(kind===20||kind===27){m.material.uniforms.tension={value:flex};m.onBeforeRender=refresh;}
   if(kind===20)m.material.uniforms.bladeShadow=cast;
   if(kind===25){m.material.uniforms.bladeSwing=swing;m.onBeforeRender=refresh;}
   if(kind===27){
     // In the separate hand matte, write a transparent occluder at the
     // sleeve depth. Fingers behind a crossed arm cannot cast onto it.
     m.layers.enable(5);
     m.material.uniforms.maskSleeve={value:0};
     m.onBeforeRender=(_r,_s,camera)=>{
       refresh();
       m.material.uniforms.maskSleeve.value=camera.layers.mask===(1<<5)?1:0;
     };
   }
   if([7,9,15,30,31,32,34,37].includes(kind)||/Nail|welt|Coat_lapel|Coat_top_collar|Coat_placket/.test(name))continue;
   const ink=pigment(kind,[6,11,12,13,14].includes(kind)||/Button/.test(name)?.00073:kind===3?.00076:kind===17?.00098:kind===19?.00046:.00108);
   if(kind===25)ink.uniforms.bladeSwing=swing;
   const shell=m.isSkinnedMesh?new T.SkinnedMesh(m.geometry,ink):new T.Mesh(m.geometry,ink);
   if(m.isSkinnedMesh){shell.bind(m.skeleton,m.bindMatrix);shell.frustumCulled=false}
   m.add(shell);
 }
}





