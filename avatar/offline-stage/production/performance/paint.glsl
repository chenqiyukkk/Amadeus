varying vec3 ref;
varying vec3 comb;
varying vec2 st;
varying vec3 norm;
uniform sampler2D sheet, sideSheet;
uniform float yaw,turn,stroke,side,blink,glance;
uniform int form,lining,part;
// Per-frame facial rig. express = one lid / jaw / corners / colour.
// affect = surprise / inner-brow height / cheek lift / eye elevation.
uniform vec4 express,affect;
const vec3 ink=vec3(.136,.073,.073);
const vec3 lightSkin=vec3(.949,.868,.820);
const vec3 darkHair=vec3(.182,.067,.055);
const vec3 red=vec3(.406,.167,.131);
const vec3 shadowInk=vec3(.304,.152,.123);
float sat(float a){return clamp(a,0.,1.);}
float ellipse(vec2 v,vec2 size){return 1.-smoothstep(.98,1.02,length(v/size));}
float segment(vec2 p,vec2 a,vec2 b,float r){
  vec2 v=b-a;
  float u=sat(dot(p-a,v)/dot(v,v));
  return 1.-smoothstep(r-.4,r+.4,length(p-a-u*v));
}
vec4 src(vec2 q){return texture2D(sheet,vec2(q.x/1024.,1.-q.y/1536.));}
uniform sampler2D hairDepth;
uniform vec4 shadowFrame;
float strand(float offsetX,float offsetY){
  vec2 map=gl_FragCoord.xy*shadowFrame.x+shadowFrame.yz;
  map+=shadowFrame.w*vec2(offsetX,offsetY);
  float upper=texture2D(hairDepth,map).r;
  float dist=gl_FragCoord.z-upper;
  return smoothstep(.00003,.00056,dist);
}
float contact(float y){
  if(shadowFrame.x==0.)return 0.;
  float edge=1.-smoothstep(456.,567.,y);
  if(edge<.001)return 0.;
  float x=.00145+.00063*sin(yaw);
  float j=.00024;float h=.00487;
  float a=strand(x-j,h+j)+strand(x+j,h+j)+strand(x-j,h-j)+strand(x+j,h-j);
  float b=strand(x*.21,h*.29);
  return edge*(.208*a+.168*b);
}
vec3 face(vec2 q){
  float x=q.x-516.,y=q.y,dist=abs(x), theta=abs(yaw), dir=sign(yaw);
  float profile=smoothstep(.36,1.48,theta);
  vec3 col=lightSkin;
  float fringeShade=450.-1.85*dist+11.*sin(.037*dist);
  float fringeShadeEdge=(1.-smoothstep(fringeShade+4.,fringeShade+8.,y))*(1.-smoothstep(42.,78.,dist));
  float contactShadow=contact(y);
  col-=vec3(.087,.142,.143)*max(contactShadow,fringeShadeEdge*(shadowFrame.x>0.?.14:1.));
  col-=vec3(.054,.077,.073)*(1.-.80*profile)*smoothstep(115.,143.,dist)*smoothstep(265.,420.,y)*(1.-smoothstep(454.,510.,y));
  vec4 original=src(q);
  float under=1.-smoothstep(275.,404.,y);
  if(y>434. && y<571. && dist<109. && original.r>.864 && original.b>.734 && original.g>.803 && ref.z>120.) col=mix(col,original.rgb,(.54-.43*profile)*smoothstep(434.,465.,y)*(1.-smoothstep(79.,109.,dist)));
  col*=mix(vec3(1.),vec3(.875,.802,.80),under*.52);
  col-=vec3(.006,.021,.019)*exp(-pow(abs((dist-112.)/57.),2.)-pow(abs((y-461.)/24.),2.));
  if(ref.z<63.)col=mix(vec3(.771,.583,.524),col,smoothstep(-8.,63.,ref.z));
  // Shallow cel shadow along the underside of the jaw. This is a
  // registered plane of the cheek, separate from the front neck shadow.
  float underJaw=630.-.29*(230.-ref.z)-4.*smoothstep(341.,596.,y);
  float bottomPlane=smoothstep(underJaw-1.4,underJaw+.6,y);
  float jawFalloff=1.-smoothstep(159.,237.,ref.z);
  col=mix(col,vec3(.777,.598,.533),bottomPlane*profile*jawFalloff*.686);
  if(ref.z>72.){
    float smile=express.z, shock=affect.x;
    // A small closed-mouth smile at rest, separate from lift in the eyes.
    float repose=(1.-smoothstep(0.,.38,abs(smile)))*(1.-.81*profile)*(1.-smoothstep(.06,.62,shock));
    smile+=.086*repose;
    float cheeks=(.95-.47*profile)*express.w*exp(-pow(abs(dist-106.)/52.,2.)-pow(abs(y-460.)/31.,2.));
    col=mix(col,vec3(.969,.579,.568),.48*cheeks);
    float hatching=(1.-smoothstep(.35,1.02,abs(mod(dist+.42*y,9.4)-4.7)))*(1.-smoothstep(5.,11.,abs(y-459.)));
    col=mix(col,vec3(.875,.402,.401),.57*cheeks*hatching);
    // Work along the cheek instead of compressing a rectangular eye decal.
    // The profile's eye corners converge in depth. The exposed eyelid has a
    // longer outer corner while the painted iris turns almost edge-on.
    bool nearSide=x*dir<0.;
    float gate=smoothstep(.38,1.53,theta);
    float farAngle=nearSide?0.:smoothstep(.15,.91,theta);
    float nearAngle=nearSide?gate:0.;
    float m=nearSide?1.-.098*sin(2.*theta):1.+.031*farAngle;
    float center=nearSide?95.+3.*sin(2.*theta):95.-49.*farAngle;
    float u=(dist-center)/(m*52.);
    u=mix(u,(211.-ref.z)/47.,smoothstep(.54,1.52,theta)*(nearSide?1.:0.));
    if(y>290.&&y<448.&&dist>12.&&u>-1.48&&u<1.41){
      float left=x<0.?1.:0.;
      float closure=max(blink,max(0.,express.x*(left>.5?1.:-1.)));
      float joy=clamp(.62*max(0.,smile)+.86*affect.z,0.,1.);
      float profileEye=smoothstep(.17,1.54,theta)*(nearSide?1.:0.);
      float e=u*(1.+.142*profileEye*smoothstep(-.55,.76,u));
      e+=(.05+.075*profileEye)*profileEye*smoothstep(-.42,.37,u);
      float tilt=mix(2.2,8.4,profileEye)+(nearSide?5.1:-3.4)*sin(2.*theta)-2.*shock;
      float height=mix(382.8,361.1,profileEye)+1.3*left+farAngle*12.-9.2*shock+2.*joy;
      float edge=height-tilt*e+8.8*min(0.,e)*min(0.,e)+2.4*e*e+.89*profileEye*e;
      float base=height+mix(45.2,48.5,profileEye)-tilt*e+12.*shock-4.6*joy;
      float bottom=base-4.1*profileEye*smoothstep(.08,.76,e)-(7.6+9.*profileEye)*e*e-(27.-9.*profileEye)*pow(abs(e),4.)-9.*max(0.,e)-16.4*profileEye*e;
      float opening=max(0.,bottom-edge);
      float close=height+20.-7.*e*e-tilt*e+joy*(15.*e*e-10.);
      float lid=mix(edge,close,closure);
      float lower=mix(bottom,close,closure);
      lower=mix(lower,min(lower,height+50.-27.*(e+.33)),profileEye*smoothstep(-.46,.48,e)*(1.-closure));
      float rim=(1.-smoothstep(.947,1.012,abs(e)))*smoothstep(0.,.95,opening);
      float white=(1.-smoothstep(lower-.5,lower+.55,y))*smoothstep(lid-.3,lid+.6,y)*rim*(1.-smoothstep(.8,.995,closure));
      vec3 sclera=mix(vec3(.629,.627,.675),vec3(.958,.951,.956),smoothstep(6.,14.,y-lid));
      float aim=mix(left>0.?-.051:-.085,-.27,profileEye)-.026*farAngle;
      float irisWidth=mix(.526,.212,profileEye)*(1.+.076*farAngle)*(1.-.058*shock);
      float offset=glance*sign(x)*.130*(1.-.66*profileEye);
      float below=smoothstep(-3.,47.,y-height);
      float ix=(e-aim-offset+.105*profileEye*below)/(irisWidth*(1.-.24*profileEye*below));
      float iy=(y-height-mix(20.7,20.3,profileEye)-3.2*shock-4.45*affect.w)/mix(26.45,34.6,profileEye);
      float inside=1.-smoothstep(.961,1.035,length(vec2(ix,iy)));
      // Use the independently painted violet of each eye on the supplied
      // turn sheet. Reject the lash/skin pixels outside the moving iris.
      // The pupil, catchlights and lower arc travel in the eye's coordinates.
      float radius=length(vec2(ix,iy));
      vec2 beadUV=vec2(left>.5?343.1:447.,left>.5?216.1:213.1);
      beadUV+=vec2(sign(x)*ix*13.25,iy*12.55);
      vec3 pigment=texture2D(sideSheet,vec2(beadUV.x/1536.,1.-beadUV.y/1024.)).rgb;
      float litho=smoothstep(.005,.089,pigment.b-pigment.r)*(1.-smoothstep(.77,.94,pigment.g));
      vec3 iris=mix(vec3(.235,.241,.379),vec3(.595,.609,.785),smoothstep(-.03,.55,iy));
      iris=mix(iris,pigment,litho*.851);
      float pupil=length(vec2(ix/.179,(iy+.022)/.262));
      iris=mix(iris,vec3(.076,.072,.121),.986*(1.-smoothstep(.79,1.053,pupil)));
      float curve=1.-smoothstep(.18,.40,abs(ix));
      iris=mix(iris,vec3(.814,.818,.936),curve*.84*(1.-smoothstep(.067,.214,abs(iy-.526))));
      float sparkle=length(vec2((ix*sign(x)+.433)/.108,(iy-.222)/.116));
      float pebble=length(vec2((ix*sign(x)-.386)/.085,(iy-.125)/.091));
      iris=mix(iris,vec3(.922,.922,.983),.926*(1.-smoothstep(.66,1.13,sparkle)));
      iris=mix(iris,vec3(.834,.833,.943),.611*(1.-smoothstep(.66,1.21,pebble)));
      iris=mix(iris,vec3(.088,.078,.123),.936*smoothstep(.854,.98,radius));
      iris*=.845+.155*smoothstep(3.,18.,y-edge);
      col=mix(col,mix(sclera,iris,inside)*(1.-.071*contactShadow),white);
      float bottomInk=.74*smoothstep(.29,.84,e)+(.31+.27*profileEye)*smoothstep(.29,.56,-e);
      col=mix(col,shadowInk,(1.-smoothstep(.25,1.09,abs(y-lower)))*bottomInk*rim*(1.-closure));
      float arc=1.-smoothstep(.981,1.107,abs(e-.041));
      float width=(2.39+4.32*smoothstep(-.99,.61,e))*(1.+.08*profileEye)*(1.-smoothstep(.77,1.12,e));
      width=mix(width,1.84+.89*smoothstep(-.83,.7,e),closure);
      vec3 lash=vec3(.066,.043,.064);
      col=mix(col,lash,(1.-smoothstep(width-.49,width+.43,abs(y-lid)))*arc);
      float wing=segment(vec2(e*52.,y),vec2(34.,height-.85*tilt),vec2(62.,height-tilt-5.8),4.44*(1.-smoothstep(.68,1.14,e)));
      col=mix(col,lash,wing*(1.-closure));
      float outer=segment(vec2(u*52.,y),vec2(52.,height-tilt-1.),vec2(38.,height+23.-tilt),4.06*(1.-smoothstep(2.,24.,y-height+tilt)));
      float tip=segment(vec2(u*52.,y),vec2(23.,height-tilt*.4),vec2(45.,height-tilt-8.),1.87*(1.-smoothstep(.46,.9,u)));
      col=mix(col,lash,max(outer,tip)*(1.-closure)*smoothstep(.12,.41,e)*(1.-.76*profileEye)*(1.-smoothstep(.41,.96,profileEye)));
      float lashEnd=smoothstep(.74,.92,e)*(1.-smoothstep(1.08,1.27,e))*profileEye;
      float quill=abs(y-height+tilt*e+5.*e-2.);
      col=mix(col,lash,lashEnd*(1.-smoothstep(.15,max(.27,4.2*(1.24-e)/.5),quill))*(1.-closure));
      // Flatten the outer tip of the ink stroke as the far eye vanishes.
      // Its taper meets the upper lash so no round end cap catches the light.
      float taper=1.-smoothstep(.75,1.105,e);
      float wingEdge=segment(vec2(e*52.,y),vec2(58.,height-tilt*1.26-4.6),vec2(25.4,height+25.-tilt*.65),4.71*smoothstep(.36,.82,e)*taper);
      col=mix(col,lash,wingEdge*(1.-closure)*profileEye*smoothstep(.23,.7,e));
      float flit=segment(vec2(e*52.,y),vec2(15.,height-tilt*.36-2.),vec2(31.,height-.66*tilt-8.),1.37*(1.-smoothstep(.33,.59,e)));
      float lowerDash=segment(vec2(e*52.,y),vec2(38.,height+22.-.65*tilt),vec2(42.,height+26.-.65*tilt),1.14);
      float spot=ellipse(vec2(e*52.-33.,y-height-34.+.65*tilt),vec2(1.72,1.83));
      col=mix(col,ink,max(flit,.69*max(spot,lowerDash)*(1.-profileEye))*(1.-closure));
      float bead=ellipse(vec2(52.*e-20.,y-height-29.5+.75*tilt),vec2(1.32,1.22));
      col=mix(col,ink,bead*profileEye*(1.-closure));
      float brow=height-mix(28.,31.,profileEye)-tilt*.9*e+9.*pow(max(0.,.45-.55*e),2.);
      brow-=(1.-.53*e)*affect.y*9.+shock*8.;
      float thick=(1.31+1.71*(1.-smoothstep(-1.,1.,e)))*smoothstep(-1.46,-.86,e)*(1.-smoothstep(.47,1.32,e));
      col=mix(col,ink,(1.-smoothstep(thick*.42,thick+.45,abs(y-brow)))*smoothstep(.02,.55,thick));
      float crease=edge-10.8+1.8*e*e+4.1*closure;
      col=mix(col,shadowInk,.82*(1.-smoothstep(.2,1.12,abs(y-crease)))*smoothstep(-.99,-.5,e)*(1.-smoothstep(.28,.91,e))*(1.-.6*closure));
    }
    if(y>451.&&y<533.&&dist<24.){
      float shade=1.-smoothstep(.176,.443,theta);
      float accent=segment(vec2(x,y),vec2(-3.7,501.),vec2(-3.4,516.),1.26);
      float root=1.-smoothstep(1.,3.,abs(x+3.7-(y-456.)*.037));
      col=mix(col,shadowInk,.72*shade*max(accent,root*(1.-smoothstep(455.,487.,y))));
    }
    float bridge=smoothstep(.269,.475,theta)*(1.-smoothstep(.678,.939,theta));
    if(y>449.&&y<523.&&dist<32.){
      vec2 p=vec2(x*dir,y);
      float line=max(segment(p,vec2(-14.,456.),vec2(-4.,481.),1.05),
                     segment(p,vec2(-5.,486.),vec2(-13.,509.),1.05));
      col=mix(col,shadowInk,line*bridge);
    }
    if(y>506.&&y<602.&&dist<79.){
      // Rounded cavity with a small corner break in the resting lip line.
      // Draw the inside, tongue and tooth band on the moving cheek surface.
      float open=clamp(express.y,0.,1.);
      float sideLip=smoothstep(.14,1.46,theta);
      float wide=mix(23.4,16.6,sideLip)*(1.+.27*smile-.12*shock+.11*open);
      float k=(x*(dir==0.?1.:dir)+sideLip*38.1)/wide;
      float a=abs(k),s=max(0.,1.-k*k);
      float three=sin(2.*theta);
      float ridge=mix(556.-(-2.3+9.5*smile)*k*k,542.-(1.32+4.5*smile)*k-.86*k*k,sideLip)+1.*smile;
      ridge+=three*(1.8*k-.65*k*k);
      ridge-=.6*repose*k*k*(1.-sideLip*.91);
      float taper=(1.-smoothstep(.82,1.11,a))*mix(smoothstep(.055,.26,a),1.,min(1.,sideLip+open*5.));
      float extent=(1.-.14*sideLip)*(1.+.14*shock)*open;
      float high=ridge-8.6*extent*pow(s,.71),low=ridge+21.1*extent*pow(s,.69);
      float cavity=smoothstep(high-.52,high+.16,y)*(1.-smoothstep(low-.25,low+.57,y))*(1.-smoothstep(.93,1.0,a))*smoothstep(.006,.102,open);
      vec3 inside=mix(vec3(.388,.145,.173),vec3(.59,.223,.253),smoothstep(high,low+.2,y));
      inside=mix(inside,vec3(.935,.538,.555),smoothstep(ridge+7.1*extent+4.3*a*a,ridge+7.9*extent+4.3*a*a,y));
      inside=mix(inside,vec3(.984,.918,.882),smoothstep(.07,.52,open)*(1.-smoothstep(.65,.9,a))*(1.-smoothstep(high+3.4*extent,high+4.3*extent,y)));
      col=mix(col,inside,cavity);
      float edge=min(abs(y-high),abs(y-low));
      col=mix(col,vec3(.226,.105,.096),taper*(1.-smoothstep(.57,1.44,edge)));
      col+=vec3(.043,.065,.056)*(1.-smoothstep(.3,1.35,abs(y-low-4.)))*(1.-smoothstep(.12,.47,abs(k)))*(1.-sideLip);
      col-=vec3(.061,.121,.122)*(1.-smoothstep(.52,2.07,abs(y-low-12.)))*(1.-smoothstep(.08,.35,abs(k)))*(1.-sideLip);
    }
  }
  return col;
}
// Angularly registered pigment. The crown and occiput use the same
// parameterization. No view-based fades between drawings.
// Project the root pigment onto a smooth revolving crown. The rays hit a
// single continuous surface even where two tapered strips meet. The lengths
// below the temple keep their strand UVs and their individual colour breaks.
vec3 scalp(float t,vec2 q){
  float y=comb.y;
  float y0=max(.001,y-16.);
  float w=min(259.,sqrt(max(1.,min(y0,234.)*(469.-min(y0,234.)))));
  float r=sqrt(max(1.,min(y0,319.)*(639.-min(y0,319.))));
  w+=25.*smoothstep(57.,279.,y);
  r*=1.-.027*smoothstep(201.,390.,y);
  vec2 axis=vec2(cos(yaw),sin(yaw));
  vec2 ellipse=axis*vec2(w,r);
  float line=dot(vec2(comb.x+7.,comb.z-22.),axis);
  float a=asin(clamp(line/max(2.,length(ellipse)),-.9999,.9999))-atan(ellipse.y,ellipse.x);
  // At the top the polar mesh is shared. Below it the rails separate,
  // so project onto a single smooth envelope rather than folding a
  // painted highlight over every small strand crossing.
  float actual=atan((comb.x+7.)/259.,(comb.z-22.)/(comb.z>=22.?312.:304.));
  float crownPeak=1.-smoothstep(66.,151.,y);
  float adjustment=atan(sin(actual-a),cos(actual-a));
  a+=adjustment*crownPeak*.87;
  float az=abs(a);
  // Frontal and side pigment both come from the supplied painted study.
  vec2 f=vec2(396.+w*sin(a)*.539,7.+y0*.54);
  vec2 s=vec2(1131.-(22.+r*cos(a))*.539,f.y);
  vec3 front=texture2D(sideSheet,vec2(f.x/1536.,1.-f.y/1024.)).rgb;
  vec3 lateral=texture2D(sideSheet,vec2(s.x/1536.,1.-s.y/1024.)).rgb;
  float fit=smoothstep(.014,.087,front.r-front.g)*(1.-smoothstep(.353,.439,front.g));
  float ok=smoothstep(.012,.083,lateral.r-lateral.g)*(1.-smoothstep(.345,.447,lateral.g));
  vec3 base=red*(1.015+.022*sin(14.*a-.002*y)+.018*cos(19.*a+.003*y));
  float tip=1.-smoothstep(216.,285.,y);
  float crown=1.-smoothstep(232.,298.,y);
  vec3 A=mix(base,front,fit*tip);
  vec3 B=mix(base,lateral,ok*crown*(1.-smoothstep(2.37,2.87,az)));
  vec3 col=mix(A,B,smoothstep(.622,.942,az))*.99;
  float glint=clamp((col.g-.189)/.181,0.,1.)*smoothstep(46.,139.,y)*(1.-smoothstep(198.,302.,y));
  col+=vec3(.044,.029,.018)*glint;
  col=mix(red*.99,col,smoothstep(23.,53.,y));
  // Fan the long central shadows into a single tapered V with a short
  // companion flick. The paint is registered to the same crown coordinate.
  float u=smoothstep(214.,465.,y);
  float central=.296-.271*pow(u,1.27);
  float df=clamp(fwidth(az),.002,.015);
  float inner=abs(az-central);
  float end=1.-smoothstep(401.,458.,y);
  float dark=smoothstep(196.,322.,y)*end;
  float region=smoothstep(central-.068*u-.005,central-.024*u+.008,az)*(1.-smoothstep(central+.008,central+.037,az));
  col*=1.-.436*dark*region;
  float line0=1.-smoothstep(.0024,.0067+df*.67,inner);
  // Curve the thinner strokes along the fall of the centre bang.
  float slip=.355-.183*smoothstep(113.,386.,y);
  float gliss=(1.-smoothstep(.001,.006+df*.44,abs(az-slip)))*smoothstep(124.,214.,y)*(1.-smoothstep(307.,383.,y));
  float split=smoothstep(slip-.049,slip-.019,az)*(1.-smoothstep(slip-.012,slip+.01,az));
  col*=1.-.177*split*smoothstep(144.,236.,y)*(1.-smoothstep(253.,357.,y));
  col=mix(col,ink,gliss*.77);
  float pen=smoothstep(183.,301.,y)*(1.-smoothstep(429.,476.,y));
  col=mix(col,ink,pen*line0*.86);
  float groove=abs(az-(.624+.36*smoothstep(135.,421.,y)));
  float spine=abs(az-(1.272+.137*smoothstep(170.,404.,y)));
  float trace=1.-smoothstep(.0018,.006+df*.57,min(groove,spine));
  float stroke=smoothstep(153.,245.,y)*(1.-smoothstep(349.,534.,y));
  col=mix(col,ink,trace*stroke*.90);
  // Interrupted pen lines from the high part down to the occiput.
  // Azimuth keeps their roots attached across the segmented crown.
  float crownTurn=smoothstep(.536,1.32,abs(yaw));
  float h1=smoothstep(132.,285.,y)*(1.-smoothstep(441.,614.,y));
  float h2=smoothstep(168.,312.,y)*(1.-smoothstep(347.,527.,y));
  float ridge1=az-(1.817+.129*smoothstep(110.,462.,y));
  float ridge2=az-(2.084+.074*smoothstep(192.,381.,y));
  float fine=1.-smoothstep(.0013,.0053+df*.60,abs(ridge1));
  float thread=1.-smoothstep(.0002,.0048+df*.60,abs(ridge2));
  float streak=smoothstep(-.013,.001,ridge1)*(1.-smoothstep(.017,.046,ridge1));
  col*=1.-.12*streak*h1*crownTurn;
  col=mix(col,ink,crownTurn*max(fine*.88*h1,thread*.52*h2));
  float n=az-(.611+.301*smoothstep(104.,403.,y));
  float accent=smoothstep(-.044,.024,n)*(1.-smoothstep(.07,.12,n));
  col*=1.-.231*accent*stroke;
  return col;
}
// Offset ink stays on the actual hair. Fine inner contours survive rotation
// because the depth break belongs to the adjacent strand, not a painted decal.
float discontinuity(vec2 q,vec2 v,float z){
 float d=texture2D(hairDepth,q+v).r-z;
 return smoothstep(.00205,.0059,d)*(.51+.49*smoothstep(.022,.052,d));
}
vec3 inkSilhouette(vec3 pigment){
 if(shadowFrame.x<=0.)return pigment;
 vec2 q=gl_FragCoord.xy*shadowFrame.x+shadowFrame.yz;
 float bound=min(min(q.x,1.-q.x),min(q.y,1.-q.y));
 if(bound<.004)return pigment;
 vec2 r=vec2(.000845*shadowFrame.w,0.);
 float z=gl_FragCoord.z;
 float a=discontinuity(q,r,z),b=discontinuity(q,-r,z),c=discontinuity(q,r.yx,z),d=discontinuity(q,-r.yx,z);
 float s=max(max(a,b),max(c,d));
 float g=smoothstep(.005,.083,bound);
 float t=smoothstep(151.,207.,abs(comb.x+6.))*(1.-smoothstep(319.,493.,comb.y))*(1.-smoothstep(.031,.489,abs(yaw)));
 return mix(pigment,ink,g*s*.862*(1.-.62*t));
}
vec3 paintedHair(vec2 q){
  float x=ref.x,y=ref.y,k=st.x,v=st.y;
  vec3 col=red;
  float seam=0.;
  if(form==1){
    float t=(k-.5)*3.630;
    col=scalp(t,q);
    float lateral=smoothstep(.78,1.21,abs(t));
    col*=1.-.074*(1.-smoothstep(.014,.16,1.-v))*lateral;
    seam=(1.-smoothstep(.56,1.19,(1.-v)*max(100.,y)*2.))*(1.-smoothstep(.56,.94,abs(t)));
  }else if(form==2){
    float t=1.815+(6.283185-3.63)*k;
    if(t>3.14159265)t-=6.283185;
    float a=abs(t);
    float s=sin(2.21*t)*.04*sin(.0035*y-2.1)+.025*sin(t*6.+.0031*y);
    float flow=a+s;
    float groove=abs(flow-2.112-.057*cos(.004*y));
    float border=abs(flow-2.45-.038*sin(.006*y));
    float center=abs(flow-2.725-.085*cos(.003*y));
    vec3 base=mix(vec3(.256,.103,.087),red,.53+.24*cos(flow*9.)+.07*sin(flow*21.));
    float shade=1.-smoothstep(.021,.033,groove);
    shade+=.54*(1.-smoothstep(.077,.091,center));
    base*=1.-.261*shade;
    base=mix(base,ink,.93*(1.-smoothstep(.0018,.0065,min(border,min(center,groove)))));
    if(!gl_FrontFacing)base=vec3(.162,.081,.066)+vec3(.036,.015,.015)*sin(k*29.);
    col=mix(scalp(t,q),base,smoothstep(228.+43.*sin(k*35.),512.,y));
    seam=(1.-smoothstep(.00058,.00123,min(k,1.-k)))*smoothstep(413.,493.,y);
  }else{
    bool dark=part==17||part==18||part==21||part==22;
    float edge=k-.74-.053*sin(y*.007+side*1.7+float(part)*.34);
    vec3 base=red*(.923+.068*cos(3.2*k)+.020*cos(.013*y+4.*k));
    float accent=1.-smoothstep(.01,.044,abs(k-.195-.081*sin(.005*y)));
    float penumbra=smoothstep(-.018,.016,edge);
    float inkLine=1.-smoothstep(.005,.019,abs(edge));
    base*=1.-.199*penumbra;
    base+=vec3(.053,.022,.016)*accent*smoothstep(.04,.39,v)*(1.-smoothstep(.47,.97,v));
    if(dark)base*=part==18?.51:(part==21?.74:.767);
    if(part==6||part==7||part==19||part==20){
      base*=.917;
      if(part==7||part==20)base=mix(base,red*.835,.69*smoothstep(485.,670.,y)*(1.-smoothstep(757.,861.,y)));
    }
    if(part==5||form==5||part==6||part==20)base=mix(base,ink,inkLine*.65*smoothstep(.12,.41,v)*(part==20?.39:1.)*(part==5?1.-smoothstep(602.,721.,y):1.));
    if(form==5){
      vec4 tex=src(q); // frontal source pigment
      float mask=tex.a*smoothstep(.071,.181,tex.r-tex.g)*(1.-smoothstep(.265,.452,tex.g));
      base=mix(base,tex.rgb,mask*.91*smoothstep(741.,853.,y));
      float cut=.758-.072*sin(.010*y-1.32);
      float deep=smoothstep(cut-.16,cut-.124,k)*(1.-smoothstep(cut+.021,cut+.057,k));
      float gleam=1.-smoothstep(.005,.038,abs(k-.23-.052*cos(.008*y)));
      float shine=smoothstep(733.,814.,y)*(1.-smoothstep(838.,914.,y));
      vec3 shade=red*(.962+.045*cos(k*4.)-.241*deep-.097*smoothstep(.922,.974,k));
      shade+=vec3(.211,.123,.092)*gleam*shine;
      float inkLine=1.-smoothstep(.005,.024+clamp(fwidth(k),.008,.08)*.48,abs(k-cut));
      base=mix(base,mix(shade,ink,.84*inkLine),smoothstep(.32,1.39,abs(yaw))*smoothstep(490.,676.,y));
    }
    col=base;
    float sideDist=min(k,1.-k);
    float weight=clamp(fwidth(k)*1.27,.009,.107);
    seam=(1.-smoothstep(weight*.38,weight*1.36,sideDist))*smoothstep(.088,.357,v)*(1.-smoothstep(.89,1.0,v));
    if(part==7||part==20)seam*=.32+.56*smoothstep(630.,850.,y);
    if(part==5)seam=max(seam,(1.-smoothstep(.005,.021,k))*smoothstep(.12,.35,v));
    if(part==21||part==22)seam*=.47;
  }
  // Use a common coordinate at intersections so a buried root can emerge
  // from the crown without a square cut across a painted highlight.
  float polar=atan(comb.x+7.,comb.z-21.);
  vec3 rootColor=scalp(polar,vec2(comb.x+516.,comb.y));
  float merge=1.-smoothstep(247.,411.,comb.y);
  if(part==2||part==3||part==15)merge=max(merge,1.-smoothstep(297.,453.,comb.y));
  if(part==5||part==6||part==7||part==20)merge=1.-smoothstep(273.,449.,comb.y);
  if(part==21||part==9||part==23)merge*=.95;
  if(part==2&&abs(polar)<.71)merge*=1.-smoothstep(273.,363.,ref.y);
  if(part==2)merge=max(merge,smoothstep(.68,1.22,abs(polar))*(1.-smoothstep(328.,419.,comb.y)));
  vec3 result=mix(mix(col,ink,seam*.927),rootColor,merge);
  if(part>=24&&part<=29){
    float f=part==24?smoothstep(160.,340.,y):smoothstep(170.,329.,y);
    float a=k-(.26+.32*smoothstep(305.,510.,y));
    float contour=(1.-smoothstep(.003,.017,abs(a)))*smoothstep(.18,.51,v)*(1.-smoothstep(.56,.84,v));
    if(part==24){
      vec3 fibre=mix(red,vec3(.287,.109,.091),smoothstep(.71,.776,k));
      fibre*=.966+.049*cos(k*4.8+1.7*v);
      fibre=mix(fibre,ink,contour*.85);
      result=mix(result,fibre,smoothstep(212.,379.,y));
    }
    float profileW=clamp(fwidth(k),.002,.15);
    float edge=1.-smoothstep(.16*profileW,profileW*1.5,min(k,1.-k));
    result=mix(result,ink,.89*edge*f*(1.-smoothstep(.92,1.,v)));
    if(part==26||part==25||part==27)result*=1.-.07*f;
  }
  if(part==5){
    float pen=(1.-smoothstep(.003,.025,k))*smoothstep(227.,402.,y)*(1.-smoothstep(.86,1.,v));
    result=mix(result,ink,pen);
  }
  if(part==15) {
    float edge=(1.-smoothstep(.004,.027,k))*smoothstep(242.,303.,y)*(1.-smoothstep(355.,397.,y));
    result=mix(result,ink,edge*.62);
  }
  if(part==2){
    float pen=(1.-smoothstep(.65,1.64,(1.-st.y)*comb.y*2.))*(1.-smoothstep(.56,1.04,abs(polar)));
    result=mix(result,ink,.85*pen);
  }
  if(part==5||part==11||part==6||part==20){
    float arc=k-(.20+.085*sin(v*6.4+.53*float(part)));
    float sheen=(1.-smoothstep(.013,.046,abs(arc)))*smoothstep(.23,.55,v)*(1.-smoothstep(.57,.86,v));
    result+=vec3(.039,.018,.013)*sheen;
    float ridge=abs(k-.896+.041*sin(v*5.3+.3));
    float line=(1.-smoothstep(.002,.018,ridge))*smoothstep(.24,.5,v)*(1.-smoothstep(.66,.88,v));
    result=mix(result,darkHair,.62*line);
  }
  if(part==7||part==20){
    float m=smoothstep(550.,673.,y)*(1.-smoothstep(732.,905.,y));
    result=mix(result,vec3(.299,.133,.104),m*.68);
  }
  // The hair is painted in continuous polar space around the temple.
  // Mesh boundaries run under these marks, never across them as hard seams.
  float azimuth=abs(atan(comb.x+5.,comb.z-14.));
  float y0=comb.y;
  float band=smoothstep(.345,.60,azimuth)*(1.-smoothstep(1.58,1.883,azimuth));
  float across=smoothstep(251.,362.,y0)*(1.-smoothstep(539.,753.,y0));
  if(band*across>0.){
    float depth=smoothstep(207.,544.,y0);
    float t=azimuth-.184*depth-.054*sin(y0*.013+.6);
    float shadow=smoothstep(.956,.985,t)*(1.-smoothstep(1.264,1.286,t));
    float secondary=smoothstep(.626,.645,t)*(1.-smoothstep(.702,.724,t));
    float penumbra=smoothstep(1.46,1.62,t);
    vec3 strand=red*(.966+.017*cos(t*31.)+.048*sin(t*8.+1.8*depth));
    float sheen=(1.-smoothstep(.004,.025,abs(t-.796)))*smoothstep(242.,350.,y0)*(1.-smoothstep(478.,597.,y0));
    strand+=vec3(.041,.017,.009)*sheen;
    strand*=1.-.217*shadow-.083*secondary-.15*penumbra;
    float tip=smoothstep(227.,307.,y0)*(1.-smoothstep(382.,653.,y0));
    float line1=1.-smoothstep(.0014,.0059,abs(t-.948));
    float line2=1.-smoothstep(.001,.0054,abs(t-.602));
    float line3=1.-smoothstep(.0017,.007,abs(t-1.286));
    strand=mix(strand,ink,.93*max(max(line1*tip,.78*line2*tip),line3*depth));
    float coat=(part==25||part==26)?.56:part==21||part==22?.68:1.;
    result=mix(result,strand,coat*band*across);
    if(part==5||part==26||part==25)result=mix(result,ink,(1.-smoothstep(.002,.019,k))*tip*.95);
    if(part==2){
      float sweep=(1.-smoothstep(.78,1.31,azimuth))*(1.-smoothstep(.65,1.52,(1.-st.y)*y0*2.));
      result=mix(result,ink,.83*sweep);
    }
  }
  if(part>=35&&part<=39){
    float enter=smoothstep(380.,555.,y);
    float a=k-.57-.047*sin(y*.004-1.62*side);
    float w=clamp(fwidth(k)*.86,.009,.099);
    float stripe=(1.-smoothstep(.008,.041+w*.37,abs(a)))*smoothstep(.07,.27,v);
    float shade=smoothstep(-.12,-.067,a)*(1.-smoothstep(-.02,.018,a));
    float edge=1.-smoothstep(.1*w,1.07*w,min(k,1.-k));
    vec3 pigment=red*(.943+.038*cos(3.7*k+.001*y));
    if(part==35)pigment*=.61;
    if(part==36)pigment*=.77;
    if(part==37)pigment*=.88;
    if(part==38)pigment*=.961;
    if(part==39)pigment*=.92;
    pigment*=1.-.19*shade;
    pigment=mix(pigment,ink,max(edge*.86,stripe*.58)*(1.-smoothstep(.907,1.,v)));
    result=mix(result,pigment,enter);
  }
  // Long strokes continue below the ear. Use distance round the
  // nape for all rear strips, so a fold emerging through its neighbour
  // retains one line instead of inheriting its rectangular UV boundary.
  if(form==2||part==6||part==7||part==18||part==19||part==20||part==28||part==29||part>=35&&part<=39){
     float theta=abs(yaw);
     float three=smoothstep(.24,1.47,theta);
     float z=-comb.z;
     float pull=smoothstep(365.,754.,y0);
     float taper=smoothstep(817.,1306.,y0);
     float depth=z+(.44-.412*three)*(246.-abs(comb.x));
     float a=depth-(58.+34.*smoothstep(196.,423.,y0)-106.*smoothstep(419.,918.,y0)+123.*taper);
     float b=depth-(137.+11.*smoothstep(270.,481.,y0)-18.*pull+74.*taper);
     float c=depth-(186.+16.*smoothstep(340.,554.,y0)+84.*smoothstep(554.,1030.,y0));
     float width=clamp(fwidth(depth),.83,4.5);
     float tip=smoothstep(256.,475.,y0)*(1.-smoothstep(891.,1279.,y0));
     float stroke=1.-smoothstep(.64,1.76+.27*width,min(abs(a),abs(b-.31*pull)));
     float outside=(1.-smoothstep(.44,1.4+.31*width,abs(c)))*smoothstep(326.,604.,y0);
     float distance=clamp((y0-322.)/375.,0.,1.);
     float shadow=smoothstep(-3.,.0,a)*(1.-smoothstep(3.+distance*46.,9.+distance*46.,a));
     float groove=smoothstep(-4.-distance*24.,1.-distance*24.,c)*(1.-smoothstep(.0,3.,c));
     float glint=(1.-smoothstep(.0,3.3,abs(b+9.)))*smoothstep(342.,465.,y0)*(1.-smoothstep(520.,846.,y0));
     vec3 shade=red*(.973-.046*smoothstep(0.,145.,z)+.019*cos(.01*y0+z*.036));
     shade*=1.-.44*shadow-.271*groove-.25*(1.-smoothstep(-.5,18.,depth));
     shade+=glint*vec3(.068,.022,.018);
     shade=mix(shade,ink,max(stroke*tip,outside)*.924);
     float enter=smoothstep(283.,383.,y0)*(1.-smoothstep(947.,1383.,y0));
     float band=smoothstep(-56.,61.,z);
     result=mix(result,shade,(.31+.60*three)*enter*band);
     float underside=smoothstep(506.,846.,y0)*(1.-smoothstep(1251.,1736.,y0));
     float hollow=1.-smoothstep(228.-.27*abs(y0-964.),234.-.27*abs(y0-964.),depth);
     result*=1.-.312*underside*hollow*(.4+.6*three);
  }
  // Keep the glints continuous into the part, while retaining ink at
  // individual bang tips. The common coat carries no facial paint.
  float crown=1.-smoothstep(335.,527.,y0);
  if(form==1||part==8||part==16||part==21||part==10||part==27)
    crown=max(crown,1.-smoothstep(395.,464.,y0));
  if(form==1||form==2||form==3||form==5)
    result=mix(result,rootColor,crown);
  // Ink the two sides of the centre lock using their authored coordinates
  // near the tip. The irregular outer fringe deliberately stays open-ended.
  if(part==21){
     // One contour to follow the underside of the lock down to the nose.
     float a=smoothstep(.62,1.23,abs(yaw))*smoothstep(262.,331.,ref.y);
     float w=clamp(fwidth(st.x),.008,.18);
     float hem=1.-smoothstep(.023,.065+w*.49,1.-st.x);
     float b=st.x-.834+.086*smoothstep(341.,401.,ref.y);
     float pen=(1.-smoothstep(.008,.031+w*.44,abs(b)))*smoothstep(308.,406.,ref.y);
     vec3 color=mix(red*.952,red*.609,smoothstep(-.028,.004,b));
     result=mix(result,mix(color,ink,max(hem,.84*pen)),a*.93);
  }
  if(part==36){
     float fade=smoothstep(242.,342.,y0)*(1.-smoothstep(720.,871.,y0));
     float gap=k-(.185+.040*sin(.008*y0));
     float width=clamp(fwidth(k),.005,.05);
     float hair=1.-smoothstep(.003,.014+width*.43,abs(gap));
     float edge=1.-smoothstep(.008,.034+width*.56,k);
     vec3 band=mix(red*1.052,red*.866,smoothstep(.32,.75,k));
     band*=1.-.112*smoothstep(.44,.51,k);
     band=mix(band,ink,max(.36*hair,.956*edge));
     result=mix(result,band,fade*.904);
  }
  if(part==43){
     float drift=smoothstep(499.,872.,ref.y);
     float root=smoothstep(193.,284.,ref.y);
     float inkWidth=clamp(fwidth(k),.009,.041);
     float outer=1.-smoothstep(.005,.026+inkWidth*.32,min(k,1.-k));
     float cut=.814-.019*sin(.012*y0);
     float shade=smoothstep(cut-.027,cut,k);
     vec3 dye=red*(1.055-.026*k-.139*shade-.095*drift);
     float trail=1.-smoothstep(.005,.018+inkWidth*.41,abs(k-cut));
     dye=mix(dye,ink,max(outer*.936,.49*trail));
     result=mix(result,dye,root);
  }
  if(part==42){
     float hair=smoothstep(223.,331.,y0);
     float stroke=1.-smoothstep(.045,.23,min(1.-st.x,st.x));
     vec3 lock=mix(red*.834,ink,max(stroke*.88,smoothstep(.83,.98,st.y)*.94));
     result=mix(result,lock,hair*.983);
  }
  if(part==41)result=mix(result,red*.742,smoothstep(213.,357.,y0));
  if(part==40){
    float fade=smoothstep(295.,401.,y0);
    float rim=1.-smoothstep(.011,.226,min(k,1.-k));
    result=mix(result,mix(red*.91,ink,max(rim*.896,.39*smoothstep(.86,1.39,abs(yaw)))),fade);
  }
  if(part==2){
    float t=abs(st.x-.5)*3.63;
    float cut=1.-st.y;
    float nib=1.-smoothstep(.0011,.0052,cut);
    float profile=smoothstep(.63,1.41,abs(yaw));
    float fine=1.-smoothstep(.0006,.0048,abs(t-(.257+.133*smoothstep(110.,352.,y0))));
    float valley=smoothstep(121.,298.,y0)*(1.-smoothstep(326.,468.,y0));
    result=mix(result,ink,fine*valley*profile*.8);
    float w=1.-smoothstep(.003,.010,abs(cut-.026*pow(smoothstep(.00,.187,t),.71)));
    float tip=smoothstep(223.,380.,y0)*(1.-smoothstep(.245,.49,t));
    result=mix(result,ink,(.92*nib+.39*w)*tip*(1.-.61*smoothstep(.82,1.36,abs(yaw))));
    float accent=(1.-smoothstep(.009,.026,cut))*(1.-smoothstep(.189,.36,t));
    result*=1.-.184*accent*smoothstep(239.,379.,y0)*(1.-.69*smoothstep(.82,1.36,abs(yaw)));
    float around=smoothstep(.245,.318,t)*(1.-smoothstep(.468,.635,t));
    float fold=(1.-smoothstep(.008,.060,cut))*around*smoothstep(210.,296.,y0);
    float sideWeight=smoothstep(.56,1.35,abs(yaw))*smoothstep(.18,.317,t)*(1.-smoothstep(.82,1.06,t));
    float bevel=1.-smoothstep(.005,.044,cut);
    result=mix(result,ink,.35*bevel*sideWeight);
    float stroke=1.-smoothstep(.0013,.0052,cut);
    result=mix(result,ink,stroke*sideWeight*.82);
    float edgeWeight=clamp(fwidth(cut),.0005,.0045);
    float inked=1.-smoothstep(.0008,.0046+edgeWeight*.29,cut);
    result*=1.-.225*fold;
    result=mix(result,ink,.91*around*inked);
  }
  if(part==30||part==31){
    float root=smoothstep(253.,444.,y0);
    float cut=k-(.79+.073*sin(y0*.009-1.4));
    float width=clamp(fwidth(k),.013,.092);
    float rim=(1.-smoothstep(width*.22,width*1.29,min(k,1.-k)));
    vec3 ribbon=mix(red*1.064,red*.922,smoothstep(.03,.88,k));
    ribbon*=1.-.218*smoothstep(-.015,.021,cut);
    float crease=1.-smoothstep(.008,.023+width*.38,abs(cut));
    ribbon=mix(ribbon,ink,crease*.77*smoothstep(254.,467.,y0));
    float bloom=(1.-smoothstep(.005,.038,abs(k-.185-.079*sin(y0*.008))))*smoothstep(313.,447.,y0)*(1.-smoothstep(531.,748.,y0));
    ribbon+=vec3(.048,.022,.016)*bloom;
    if(part==31)ribbon=red*.931;
    ribbon=mix(ribbon,ink,(part==31?.29:.87)*rim*(1.-smoothstep(.865,.991,v)));
    result=mix(result,ribbon,root);
    float swept=smoothstep(171.,277.,y0)*(1.-smoothstep(513.,774.,y0));
    float border=1.-smoothstep(.002,.017+width*.59,min(k,1.-k));
    if(part==30)result=mix(result,ink,border*swept*.83);
    if(part==30&&k>.63)result*=1.-.139*smoothstep(.7,.84,k)*swept;
    if(part==30){
       float arc=k-(.152+.068*sin(y0*.006+.71));
       float dark=smoothstep(276.,433.,y0)*(1.-smoothstep(572.,738.,y0));
       float pen=1.-smoothstep(.001,.013+width*.32,abs(arc));
       result=mix(result,darkHair,pen*dark*.85);
    }
  }
  if(part==32||part==33||part==34){
     float move=part==34?smoothstep(254.,364.,y0):smoothstep(340.,478.,y0);
     float hard=1.-smoothstep(.006,.054+.62*clamp(fwidth(k),.012,.4),min(k,1.-k));
     vec3 dye=part==33?red*.795:part==34?red*.978:red*.897;
     result=mix(result,mix(dye,ink,hard*(part==33?.68:.827)),move);
  }
  // Keep the broad side curtains continuous at the front, where
  // several shorter rails meet the lower lengths at very shallow angles.
  float natural=1.-smoothstep(.076,.677,abs(yaw));
  float xx=abs(comb.x+6.);
  float fall=smoothstep(128.,263.,y0)*(1.-smoothstep(554.,741.,y0));
  float stripe=194.+28.*smoothstep(148.,353.,y0)-21.*smoothstep(415.,763.,y0);
  float spot=xx-stripe;
  float dl=clamp(fwidth(xx),.75,3.);
  float rim=1.-smoothstep(.52,1.53+.23*dl,abs(spot));
  float fan=smoothstep(141.,201.,xx)*(1.-smoothstep(238.,262.,xx))*fall*natural;
  float hard=smoothstep(.0,3.,spot);
  vec3 panel=red*(1.016-.092*hard+.021*sin(spot*.187));
  result=mix(result,panel,.63*fan);
  result=mix(result,ink,.86*rim*fan);
  if(part==27||part==8||part==16){
     float dart=smoothstep(253.,368.,y0)*natural;
     float edge=1.-smoothstep(.051,.302,min(1.-k,k));
     result=mix(result,mix(red*.81,ink,edge*.92),dart*.97);
  }
  if(form==1||form==3){
     // The drawing has two ink wedges inside the centre bang, joined
     // above a single point. Bind them to the moving hair coordinates.
     float faceOn=1.-smoothstep(.08,1.03,abs(yaw));
     float stripe=abs(ref.x+7.);
     float rise=smoothstep(209.,431.,ref.y);
     float below=1.-smoothstep(451.,494.,ref.y);
     float pigment=faceOn*below*smoothstep(200.,251.,ref.z);
     float ribbon=clamp((ref.y-225.)/217.,0.,1.);
     float split=56.*(1.-ribbon*ribbon);
     float line=split-stripe;
     float edge=1.-smoothstep(.36,2.03,abs(line));
     float tip=6.+9.*sin(3.14159*ribbon);
     float fold=smoothstep(-tip-.67,-tip+.59,line)*(1.-smoothstep(2.,3.52,line));
     float accent=smoothstep(.035,.473,ribbon);
     result*=1.-.271*accent*fold*pigment;
     result=mix(result,ink,.64*pigment*edge*rise);
     // A thin continuation of the brow follows its real projection
     // across the very nearest lock. It fades before the side view.
     float x=abs(comb.x);
     float e=clamp((x-95.)/52.,-1.3,1.3);
     float stroke=354.8+(comb.x<0.?1.3:0.)-1.98*e+9.*pow(max(0.,.45-.55*e),2.);
     stroke+=2.*clamp(.62*express.z+.86*affect.z,0.,1.)-17.2*affect.x-(1.-.53*e)*affect.y*9.;
     float pen=1.-smoothstep(.85,1.87,abs(y0-stroke));
     float area=smoothstep(39.,61.,x)*(1.-smoothstep(125.,163.,x));
     float hemi=1.-smoothstep(.024,.241,abs(yaw));
     result=mix(result,ink,.914*pen*area*hemi*smoothstep(105.,206.,comb.z));
  }
  return result;
}
void main(){
  if(stroke>0.){gl_FragColor=vec4(form==0?vec3(.174,.106,.093):ink,1.);return;}
  vec2 q=vec2(ref.x+516.,ref.y);
  vec3 color;
  if(form==0){
    // A fine undercoat continues behind the ear where the rear scalp
    // and the fringe part. It belongs to the skull and cannot flicker
    // into exposed cheek colour in an edge-on view.
    float scalpEdge=24.+18.*(1.-smoothstep(287.,412.,ref.y));
    float scalp=1.-smoothstep(scalpEdge-2.,scalpEdge+2.,ref.z);
    float rim=1.-smoothstep(408.,449.,ref.y);
    color=mix(face(q),red*.864,scalp*rim);
  }
  else if(form==4){
    float h=(ref.y-424.)/72.;
    vec2 where=vec2(1142.-(ref.z+19.)*.532,227.+h*38.5);
    vec3 ear=texture2D(sideSheet,vec2(where.x/1536.,1.-where.y/1024.)).rgb;
    float edge=smoothstep(.30,.55,ear.r);
    color=mix(vec3(.789,.56,.477),ear,edge);
    if(ear.r<.35 && ear.g<.18)color=mix(color,ink,.42);
    float bury=smoothstep(-4.,31.,ref.z)*(1.-smoothstep(395.,506.,ref.y));
    color*=1.-.137*contact(ref.y)-.074*bury;
  }else color=inkSilhouette(paintedHair(q));
  gl_FragColor=vec4(color,1.);
}
