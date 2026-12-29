// Atelier 11 • cut, eased and bound sleeves on the shared arm rig.
// Dimensions in millimetres, +Z faces the camera, X away from the sternum.
// No animation clips, hand joints, original materials or global shaders changed.
import * as T from 'three';
const {PI,sin,cos,min,max,exp,abs}=Math;
const E=T.MathUtils.smoothstep, V=(...v)=>new T.Vector3(...v);
const bell=(d,r)=>exp(-((d/r)**2));
const radius=32;  // arc length on a neutral cylindrical sleeve
const theme={
  form:['#667589','#505d6d','#434e62','#181319',90],
  poplin:['#f1f0f4','#c0bfcf','#a6a5b8','#3c3440',20],
  sand:['#bb9c7a','#846950','#614636','#382829',27],
  strap:['#2b2425','#1b171a','#171216','#181316',44],
  buckle:['#d8d2d0','#90887f','#6b625e','#211a19',45],
  rib:['#e9e4e1','#b4acb0','#85828c','#342a32',29],
  ink:['#24212b','#16141f','#0e0e16','#16141c',29],
  lining:['#645567','#39313e','#221e26','#29242c',29],
  shirt:['#f1f0f4','#c0bfcf','#a6a5b8','#3c3440',60],
  white:['#eeecf2','#c8c6d2','#9692a3','#423942',61],
  lab:['#e9f0ef','#b1bcc1','#949da9','#32313a',66],
  felt:['#caaa84','#90705c','#71503e','#402921',77],
  wool:['#e5ca9c','#ae8760','#826041','#4e3229',79],
  pearl:['#dad9df','#a4a2b0','#797681','#4c4753',63],
  cuff:['#e8efee','#b0bbc2','#949da9','#37333d',69],
  horn:['#50382c','#2d211e','#231d19','#2d211a',74]
};
const tint=hex=>new T.Color().setHex(parseInt(hex.slice(1),16),T.LinearSRGBColorSpace);
const vs=`
#include <common>
#include <skinning_pars_vertex>
uniform float outline;
uniform int kind;
uniform vec4 motion,touch;
varying vec3 normalView,p,radial;
varying vec2 st;
void main(){
 #include <beginnormal_vertex>
 #include <skinbase_vertex>
 #include <skinnormal_vertex>
 #include <begin_vertex>
 st=uv;p=position*1000.;
 vec3 dir=vec3(sign(position.x)*sin(uv.x/32.),0.,cos(uv.x/32.));
 if(kind==27||kind==60||kind==66||kind==77||kind==20){
    vec2 polar=vec2(sin(uv.x/32.),cos(uv.x/32.));
    float mid=dot(polar,motion.zw),bend=motion.x;
    float y=uv.y-1064.;
    float offset=dot(polar,vec2(motion.w,-motion.z));
    // Compressed cloth turns inward between two folded planes. Keep the
    // outer edge continuous, suppressing the dart away from the bend.
    float t=y+offset*14.;
    float roll=1.53*exp(-pow(abs(t-11.)*.10,2.))-.91*exp(-pow(abs(t+2.)*.11,2.))+
               1.63*exp(-pow(abs(t+27.)*.083,2.));
    float ridge=(1.-smoothstep(.12,.94,mid))*smoothstep(-.99,-.38,mid);
    float pressure=touch.w*smoothstep(.73,.992,dot(polar,touch.xy))*
        (1.-smoothstep(5.,33.,abs(p.y-touch.z)));
    float gather=1.-smoothstep(3.,25.,abs(uv.y-1196.));
    float pull=gather*(1.38*motion.y+.68*motion.x)*smoothstep(-.31,.82,polar.x);
    float slope=dot(polar,vec2(.29,.68));
    float drift=sin((uv.y-868.)*.0155)*smoothstep(861.,914.,uv.y)*(1.-smoothstep(993.,1052.,uv.y));
    float wind=slope*drift*(1.28*motion.y+.75*motion.x);
    transformed+=dir*(.001*(bend*roll*ridge-2.67*pressure-pull+wind));
 }
 #include <skinning_vertex>

 normalView=normalize(normalMatrix*objectNormal);
 // Smooth radial direction for broad areas of light. The surface normal
 // still drives contour ink, trim, and the finer shapes of each fold.
 vec3 R=vec3(sign(position.x)*sin(uv.x/32.),0.,cos(uv.x/32.));
 #ifdef USE_SKINNING
 R=(skinMatrix*vec4(R,0.)).xyz;
 #endif
 radial=normalize(normalMatrix*R);
 vec4 q=modelViewMatrix*vec4(transformed,1.);
 q.xyz+=outline*normalView;gl_Position=projectionMatrix*q;
}`;
const fs=`
uniform int kind;
uniform vec3 tone,shadow,core,contour;
uniform vec4 motion,touch;
uniform float outline,maskSleeve;
uniform sampler2D fingerSilhouette;
uniform vec4 contactField;
varying vec3 normalView,p,radial;
varying vec2 st;
float line(float d,float w){
 float aa=clamp(.58*fwidth(d),.28,1.18);return 1.-smoothstep(w-aa,w+aa,abs(d));
}
// A stroke follows the pattern space around the arm, not a projection from
// the front. Both ends taper, including where a line crosses the silhouette.
float crease(vec2 q,vec2 a,vec2 b,float sag,float width){
 vec2 v=b-a,u=q-a;
 float t=clamp(dot(u,v)/dot(v,v),0.,1.),h=4.*t*(1.-t);
 float d=dot(u,vec2(-v.y,v.x))/length(v)-sag*h;
 return line(d,width*h)*smoothstep(.0,.16,h);
}
// One broad fold of light with distinct straight and curved edges. Ends
// taper into the surface. The location of the widest section changes
// under compression; a continuous transition prevents glints while turning.
float fold(vec2 p, vec2 a, vec2 b,float bow,float peak,float width,float sense){
 vec2 axis=b-a;
 vec2 v=p-a;
 float len=length(axis);
 vec2 e=axis/len;
 float t=clamp(dot(e,v)/len,0.,1.);
 float away=dot(vec2(-e.y,e.x),v)-4.*bow*t*(1.-t);
 float w=width*min(t/peak,(1.-t)/(1.-peak));
 float aa=clamp(.59*fwidth(away),.33,1.36);
 return (1.-smoothstep(w-aa,w+aa,abs(away-sense*w)))*smoothstep(.0,.84,w);
}
#define D(a,b,c,d,e,f,g,h) fold(q,vec2(a,b),vec2(c,d),e,f,g,h)
#define C(a,b,c,d,e,f) crease(q,vec2(a,b),vec2(c,d),e,f)
void main(){
 if(maskSleeve>.5){gl_FragColor=vec4(0.);return;}
 if(outline>0.){gl_FragColor=vec4(contour,1.);return;}
 vec3 N=normalize(normalView)*(gl_FrontFacing?1.:-1.);
 float L=dot(N,normalize(vec3(-.45,.50,.91)));
 float b=motion.x,r=motion.y;
 float y=p.y,side=sign(p.x),a=st.x/32.;
 float dt=side>0.?18.:0.;
 vec2 q=st;
 float under=1.-smoothstep(-.12,.06,L);
 float creaseShade=0.,glow=0.,pen=0.,fill=.74*under;
 vec3 color=tone;
 if(kind==90){
   q.y=y;
   fill=.72*under;
   creaseShade+=.38*C(-24.,1089.,14.,1053.,-3.,3.)*b;
   pen+=.46*C(-17.,1086.,9.,1056.,-4.,.47)*b;
   glow+=C(1.,1026.,18.,912.,2.,8.)*.4;
 }else if(kind==27||kind==60||kind==66||kind==77||kind==20){
   bool jacket=kind==27;
   float sidecut=side*(jacket?1.:.67);
   float rear=smoothstep(42.,58.,st.x);
   float swing=mix(sidecut,-sidecut,rear);
   float turn=50.26548-abs(st.x-50.26548);
   float hinge=1.-smoothstep(18.,89.,abs(st.y-1064.));
   float foldIn=smoothstep(.37,.68,-sin(a))*(1.-smoothstep(1137.,1243.,y));
   float toCuff=1.-smoothstep(885.,1058.,st.y);
   float lay=smoothstep(.04,.91,b);
   float flow=smoothstep(.07,.78,r);
   float close=touch.w;
   vec3 axis=normalize(radial);
   // When the forearm stands upright, favour its outward-facing plane.
   // A purely overhead key would turn the entire sleeve dark as the wrist rolls.
   float lifted=smoothstep(.06,.41,motion.z)*smoothstep(.37,.90,b);
   float plane=dot(axis,vec3(-.14,1.-.67*lifted,.41+.54*lifted))+.047*sin(a*2.+.017*(y-1030.));
   float shade=(1.-smoothstep(-.11,-.01,plane))*(1.-smoothstep(1125.,1216.,y));
   float bendLight=lay*(1.-smoothstep(1078.,1141.,y));
   float inward=(.88-.52*flow-.22*lay)*foldIn;
   float natural=(jacket?.87:.85)*under*(1.-.31*b*hinge);
   // Restrict cast shadow breakup to the active fold; preserve the large
   // uninterrupted planes of the standing jacket in front and profile.
   fill=max(inward,mix(natural, max(.86*shade,.40*natural),bendLight));
   float g=0.,deep=0.;
   if(jacket){
     // The rolled lip catches light above a diagonal fold that fans out
     // from the top of the armband. The other face has a smaller return.
     q=vec2(turn,st.y);
     float slant=3.1*swing-3.4*flow+2.8*rear;
     float yaw=2.3*flow+1.3*swing;
     float origin=-9.6-2.1*swing+1.4*rear;
     float end=21.25+yaw+1.6*rear;
     float endY=1204.8+slant;
     float tuck=D(origin-3.,1171.,end,endY,-.36,.34,6.08,-.34);
     float root=D(-23.,1173.,14.+yaw,1187.+slant*.59,1.15,.52,4.44,.26);
     float slit=C(origin+1.,1177.,end-1.,endY-.8,-.57,.63);
     float hem=st.y-1222.8;
     float knot=st.y-1165.;
     float rim=1183.+1.2*swing+6.1*cos(a*2.1-.93+flow*.45);
     float held=(1.-smoothstep(rim-.7,rim+.7,st.y))*smoothstep(1167.,1178.,st.y);
     float underside=smoothstep(.14,.83,sin(a))*smoothstep(1171.,1175.,st.y)*(1.-smoothstep(1179.5,1183.3,st.y));
     float shadeEdge=1181.86+2.81*cos(a*3.67+.8)+.81*sin(a*6.8);
     float sideTurn=smoothstep(1171.,1174.,st.y)*(1.-smoothstep(shadeEdge-.34,shadeEdge+.64,st.y));
     g=max(g,.61*underside);
     g=max(g,max(.92*held,max(.72*sideTurn,max(.98*tuck,.9*root))));
     deep=max(deep,.69*max(root,.65*tuck));
     g=max(g,1.-smoothstep(10.5,14.+3.*sin(a),abs(knot+.9)));
     deep=max(deep,1.-smoothstep(10.,12.8,abs(knot+.2)));
     pen+=.44*slit+.78*line(hem+.7,.55);
     glow+=.65*C(origin+1.,1187.,end+4.,endY+2.,-1.7,3.3);
     glow+=.22*line(hem+3.8,1.6);
     glow+=.23*D(-9.,1213.,35.,1219.,.54,.51,4.,0.);
     // A single hanging fold under the band broadens at the elbow.
     float tether=1148.+.9*swing;
     float angle=39.2+2.5*swing-5.9*rear-8.*lay;
     float farY=1056.+9.*swing+12.*rear+17.*lay+12.*flow;
     float bias=2.2*rear-1.63*swing;
     float slitY=farY+4.;
     float draw=D(-6.+bias,tether+10.,angle,farY,-.7,.64,7.77,.35);
     float drawLine=C(-5.+bias,tether+5.,angle-.95,slitY,-1.7,.61);
     float drawDeep=D(-5.+bias,tether+4.,13.+bias,farY+36.,-.71,.6,3.48,.38);
     float stage=1.-.59*lay-.24*flow;
     g=max(g,draw*(.99-.28*lay));
     g=max(g,.74*D(-24.+bias,1155.,-14.-swing*2.,1078.+19.*flow,1.1,.24,5.57,-.14));
     deep=max(deep,stage*drawDeep*.42);
     pen+=.39*stage*drawLine;
     float shadowSeam=1146.2+.91*swing-2.12*sin(a*2.2+.78);
     g=max(g,.73*smoothstep(shadowSeam-.85,shadowSeam+.65,st.y)*(1.-smoothstep(1155.,1161.,st.y)));
     g=max(g,.72*D(14.+bias,1155.6,30.+bias,1129.+6.6*swing,1.25,.28,4.72,.16));
     glow+=stage*.46*C(1.+bias,tether+3.,angle+5.,slitY,-.16,3.1);
     // The low side of the roll creases back toward the buckle.
     q=st;
     float returnFold=D(24.,1174.,40.+side*1.6,1188.-3.5*flow,1.65,.4,2.9,.22);
     float cuffed=D(84.,1171.,66.-side*1.3,1202.+2.8*flow,-.8,.34,4.08,-.21);
     g=max(g,max(.65*returnFold,.82*cuffed));
     deep=max(deep,.12*returnFold+.18*cuffed);
     glow+=.18*C(17.,1202.,63.,1214.,-1.6,4.21);
     // Short bias grain on the far side of the underarm. Its intensity
     // falls away as the cuff is raised, where the elbow fan takes over.
     float sidePleat=D(48.+side*3.,885.+3.*side,61.+side*5.,1044.+side*12.,.46,.61,5.27,.32);
     g=max(g,.89*(1.-lay)*sidePleat);
   }else{
     // Preserve the shoulder cap's slope when the clavicle moves. Stretch
     // the pleat running out of the axilla, retaining a quiet upper plane.
     float root=1242.+61.*sin(a)-1.3*cos(a);
     float seam=st.y-root;
     float span=smoothstep(-.18,.26,sin(a));
     float breadth=.88+1.15*abs(cos(a));
     g=max(g,.58*line(seam+2.6*breadth,1.47*breadth)*span);
     pen+=.61*line(seam,.56*breadth)*span;
     q=vec2(turn,st.y+2.2*swing);
     g=max(g,.68*D(-22.,1308.,-2.+5.7*flow,1239.+9.1*flow,-1.8,.67,4.3,.17));
     pen+=.31*C(-22.,1303.,-2.+5.7*flow,1240.+9.1*flow,-1.8,.57);
     g=max(g,.90*D(-29.,1137.+flow*25.,20.+swing*3.,1235.-flow*22.,-6.2,.33,9.1,.18));
     g=max(g,.69*D(-21.,1185.,-7.+11.*flow,1270.,-4.,.45,5.7,-.31));
     fill*=1.-.44*smoothstep(1226.,1310.,y);
     if(kind!=20){
        // The thinner shirt has a long cuff dart, the laboratory coat pulls
        // toward its back seam and heavier wool bunches above its turn-up.
        // Keep the outer forearm quiet when its weight moves to the elbow.
        float lab=kind==66?1.:0.,wool=kind==77?1.:0.;
        q=vec2(st.x,st.y-dt*toCuff);
        float cY=873.-5.*lab+11.*wool;
        float base=45.+4.*side-4.*lab+7.*wool;
        float tip=62.+3.*side+7.*lab-8.*wool;
        float extent=1012.+12.*side-10.*lab-36.*wool;
        float tucked=D(base,cY+5.,tip,extent,-1.37,.35,5.13+1.45*wool+.88*lab,-.28);
        float pick=D(base+2.,cY+6.,24.,921.+9.*wool-5.*side,1.81,.26,3.14,.29);
        float panel=1.-smoothstep(.01,.78,lay);
        g=max(g,panel*max(.75*tucked,(.29+.39*wool)*pick));
        glow+=.52*panel*C(base-3.,cY+7.,tip-3.,extent-9.,-1.9,3.44);
        float drag=D(75.,1028.+2.7*side,57.+8.*side,1067.-2.*side,-1.65,.56,4.56,.24);
        g=max(g,(.36+.28*wool+.13*lab)*panel*drag);
        q=vec2(turn,st.y+1.31*swing);
        float joint=D(5.+4.*swing,1278.,42.+side*4.,1228.+12.*flow,-3.9,.32,5.3,-.34);
        g=max(g,(.25+.22*wool+.07*lab+flow*.25)*joint);
     }
   }
   // The elbow crease is tied to the actual bend plane, not a standing
   // seam dragged over the joint. A new fan closes from the inside and
   // a long unbroken edge opens out to cover the outer point of the arm.
   vec2 polar=vec2(sin(a),cos(a)),hingeDir=motion.zw;
   float mid=dot(polar,hingeDir);
   float wing=dot(polar,vec2(hingeDir.y,-hingeDir.x));
   float theta=32.*acos(clamp(mid,-.99995,.99995));
   float signSide=2.6*side+wing*3.1;
   q=vec2(theta,st.y-1064.+signSide);
   float front=21.+4.*wing-6.6*lay;
   float underY=-38.+11.*lay-3.6*wing;
   float nip=D(3.,2.,65.,front,-2.1,.25,8.7,-.43);
   float second=D(4.,1.,61.,underY,1.1,.29,6.3,.39);
   float underarm=D(0.,1.,33.,front*.67,-1.4,.33,4.3,.38);
   g=max(g,lay*max(.99*nip,.79*second));
   deep=max(deep,.64*lay*underarm);
   pen+=.57*lay*C(6.,1.,59.,front-.7,-.45,.79);
   glow+=.62*lay*C(8.,-6.,64.,front-5.,-.45,3.67);
   q=vec2(turn,st.y+signSide);
   float shortTuck=D(-10.,1064.+7.*swing,18.,1029.-9.*swing,-.9,.43,4.8,.39);
   g=max(g,(jacket?.14:.65)*(1.-lay)*shortTuck);
   // The loose sleeve has one broad pendulous plane below the elbow,
   // straight toward the wrist in repose, cupped under the hand in motion.
   q=vec2(turn,st.y-dt*toCuff);
   float bias=swing*2.31+4.*rear;
   float narrow=mix(-9.,5.,rear)+bias;
   float ridge=-12.4+6.11*rear+5.6*lay+1.31*swing+.059*(q.y-915.);
   float shadePlane=(1.-smoothstep(ridge-1.23,ridge+.33,q.x))*smoothstep(865.,897.,q.y)*(1.-smoothstep(1044.,1101.,q.y));
   float slot=D(narrow+5.,1046.,-10.+bias,878.,-2.42,.65,6.3,-.13);
   float stand=1.-smoothstep(.053,.72,lay);
   float turnup=D(6.+4.*swing,1016.,18.+6.*swing,884.,1.11,.48,4.6,.25);
   g=max(g,stand*max(.96*shadePlane,.36*slot));
   g=max(g,stand*(.06+.13*rear)*turnup);
   glow+=.19*stand*C(narrow+8.,1047.,-5.+bias,897.,-2.81,3.77);
   if(jacket){
      float bottom=st.y-dt-869.8-1.75*cos(a);
      g=max(g,.81*(1.-smoothstep(1.2,7.7,bottom)));
      g=max(g,.21*D(30.,911.,-7.,872.,-7.7,.69,4.44,.3));
      pen+=.59*line(bottom,.64);
   }else{
      float edgeY=st.y-dt-(kind==77?884.:kind==66?867.:874.);
      g=max(g,.94*(1.-smoothstep(1.1,7.1,edgeY)));
      g=max(g,(.83-.39*lay)*D(6.,884.,-19.,942.,-.09,.33,6.2,.61));
      g=max(g,(.59-.34*lay)*D(7.,884.,28.,957.,1.9,.27,5.6,-.4));
      glow+=.32*C(9.,893.,21.,946.,1.1,3.5);
      pen+=.38*line(edgeY-.5,.49);
   }
   // Two swathes unfold around a bent sleeve. Their roots follow the actual
   // hinge line through pronation, so a wave exposes a very different plane
   // from the opposite face revealed by folding the arms across the jacket.
   q=vec2(theta,st.y-dt*toCuff);
   float cuff0=jacket?875.:888.;
   float high=1016.+11.*wing+7.*flow;
   float tail=76.+9.*wing-3.*swing;
   float overlap=D(14.,high,tail,cuff0+6.,-4.2,.42,9.13,-.32);
   float chisel=D(32.,1048.+4.*wing,88.,991.+8.*wing,-3.33,.42,7.56,-.18);
   float elbowTurn=D(22.,1059.,88.,1014.,1.17,.51,7.68,.28);
   float tip=D(58.,1039.,85.,969.,.71,.27,5.32,-.29);
   float head=smoothstep(24.,33.,theta-5.2*sin((st.y-895.)*.028))*(1.-smoothstep(47.,54.,theta));
   g=max(g,lifted*max(.88*elbowTurn,.31*tip));
   float rollY=1048.+4.1*wing-12.4*cos(2.*a+.67)+2.5*motion.y;
   g=max(g,.57*lifted*smoothstep(rollY-1.,rollY+1.1,st.y)*(1.-smoothstep(1072.,1107.,st.y))*(.83+.17*head));
   pen+=.34*lifted*C(31.,1053.,78.,1021.,-.86,.59);
   glow+=lifted*.31*C(53.,1022.,86.,965.,-.24,3.1);
   float shortEnd=D(tail-1.,cuff0+2.,tail+22.,cuff0+29.,1.21,.32,3.48,.41);
   g=max(g,lay*max(.90*overlap,max((.79-.59*lifted)*chisel,.51*shortEnd)));
   glow+=lay*.74*C(20.,high,tail+5.,cuff0+20.,-2.85,4.61);
   pen+=lay*.38*C(21.,high-13.,tail-1.,cuff0+6.,-2.34,.61);
   // Opposite fingertips press into the local sleeve. The pressure falls
   // off before release and never transfers across the black leather.
   q=vec2(32.*dot(polar,vec2(touch.y,-touch.x)),y-touch.z);
   float palm=close*smoothstep(.02,.74,dot(polar,touch.xy));
   float pinch=max(D(-9.,-3.,30.,-18.,2.2,.26,5.3,-.3),
                   D(-7.,-.8,17.,20.,1.1,.23,3.9,.27));
   g=max(g,.84*palm*pinch);
   deep=max(deep,.32*palm*D(-12.,-2.,27.,-17.,1.46,.32,2.08,-.52));
   fill=max(fill,g);creaseShade=deep;
 }else if(kind==44){
   fill=.88*under;
   pen=.57*line(abs(st.y)-9.43,.54);
   glow=.40*line(st.y-7.25,.51);
 }else if(kind==45){
   fill=.79*(1.-smoothstep(-.51,.25,L));
   glow=.54*smoothstep(.62,.87,L);
 }else if(kind==63||kind==74){
   fill=.88*under;
   float h=kind==74?1.35:.97;
   float pin=length(vec2(abs(st.x)-h,st.y));
   pen=max(.92*line(pin,.54),.37*line(length(st)-2.34*h,.32));
   glow=.38*smoothstep(.48,.83,L);
 }else if(kind==29||kind==61||kind==69||kind==79){
   fill=.88*under;
   if(kind==29){
      // Rib knit, woven stripe and the visible dark lining share the wrist.
      // Form a thin rolled edge and a second occlusion band on the inside.
      if(tone.r>.75){
        pen=.62*line(st.y-3.6,.49);
        fill=max(fill,.53*smoothstep(31.,34.,st.y));
        glow+=.26*line(st.y-5.9,.83);
      }else if(tone.r>.27){
        fill=max(fill,.36+.49*smoothstep(-2.6,8.5,st.y));
        pen=.36*line(st.y-.6,.79);
      }else{
        glow+=.21*line(st.y-17.,.58);
      }
   }
   if(kind!=29)pen=.47*line(st.y-3.3,.53);
   if(kind==79){
      glow=.29*line(st.y-39.,1.2);
      pen=max(pen,.42*line(st.y-18.8,.56));
   }
   if(kind==61||kind==69){
      float edge=(st.x-29.)+.16*st.y;
      pen=max(pen,.45*line(edge,.55));
      fill=max(fill,.62*line(edge-1.95,1.6));
      glow+=.24*line(edge+1.2,1.);
   }
 }
 color=mix(tone,shadow,clamp(fill,0.,1.));
 color=mix(color,core,clamp(creaseShade,0.,1.));
 color=mix(color,mix(tone,vec3(1.),.43),clamp(.60*glow,0.,1.)*(1.-.86*clamp(fill,0.,1.)));
 color=mix(color,contour,clamp(pen,0.,1.));
 if(contactField.w>0.){
    vec2 point=gl_FragCoord.xy*contactField.xy,d=contactField.zw*vec2(-.003,.0067);
    float oc=.68*texture2D(fingerSilhouette,point+d*.54).a+.32*texture2D(fingerSilhouette,point+d).a;
    color*=1.-vec3(.201,.202,.172)*oc*(.12+.88*smoothstep(1040.,1112.,y));
 }
 gl_FragColor=vec4(color,1.);
}`;

function profile(rows,sub){
 // Cubic station interpolation with tangents measured in pattern height.
 const stations=[];
 for(let i=1;i<rows.length;i++){
   const a=rows[max(i-2,0)],u=rows[i-1],v=rows[i],b=rows[min(i+1,rows.length-1)];
   const dy=v[0]-u[0],n=typeof sub==='function'?sub(dy):sub;
   for(let j=0;j<n;j++){
     const t=j/n;
     stations.push(u.map((x,k)=>x+(v[k]-x)*t*t*(3-2*t)+dy*t*(1-t)*
        ((1-t)*(v[k]-a[k])/(v[0]-a[0])-t*(b[k]-u[k])/(b[0]-u[0]))));
   }
 }
 return [...stations,rows.at(-1)];
}

function armPalette(root,side){
 const shoulder=root.getObjectByName('Shoulder_'+side);
 const elbow=root.getObjectByName('Elbow_'+side);
 const driver=(label,parent,origin)=>{
   const bone=new T.Bone();bone.name='Arms10_'+side+'_'+label;
   bone.position.copy(origin);parent.add(bone);return bone;
 };
 const cap=driver('Clavicle',shoulder.parent,shoulder.position);
 const eye=new T.Quaternion(),yp=V(0,1,0),next=V(),section=V();
 // The hinge is a moving stack of narrow sections. A small outside offset
 // keeps the olecranon convex when the two shafts nearly double back.
 const levels=[54,43,32,23,14,7,0,-7,-14,-23,-32,-43,-54];
 const chain=levels.map((d,i)=>{
   const w=1-E(d,-58,58);
   const bone=driver('Hinge'+String(i).padStart(2,'0'),shoulder,elbow.position);
   return {d:d*.001,w,bone,arc:4*w*(1-w)};
 });
 const motion={value:new T.Vector4(0,0,0,0)};
 root.updateMatrixWorld(true);
 const touch={value:new T.Vector4(0,1,1105,0)};
 // Evaluate the other palm in this sleeve's own frame. Capture the
 // fingertip cluster just in front of the base of the middle finger.
 const outside=side==='R'?-1:1;
 const other=side==='R'?'L':'R';
 let middle,pip;
 const contact=V(),tip=V();
 function compression(){
    middle??=root.getObjectByName('Middle_'+other);
    pip??=root.getObjectByName('MiddleIP_'+other);
    if(!middle||!pip){touch.value.w=0;return;}
    middle.getWorldPosition(contact);pip.getWorldPosition(tip);
    contact.lerp(tip,.60);
    shoulder.worldToLocal(contact).multiplyScalar(1000);
    const y=contact.y+1280;
    const x=outside*contact.x-18;
    const z=contact.z-2.4-.087*(y-1164);
    const d=max(.001,Math.hypot(x*.918,z*.891));
    const load=(1-E(d,44,60))*E(y,1040,1090)*(1-E(y,1200,1233));
    touch.value.set(x*.918/d,z*.891/d,y,load);
 }
 const wrist=root.getObjectByName('Wrist_'+side);
 const bones=[shoulder,cap,...chain.map(c=>c.bone),elbow,wrist];
 const wristY=side==='L'?852:834;
 const palette=new T.Skeleton(bones);
 const angles=q=>2*Math.acos(min(1,abs(q.w)));
 function update(){
    compression();
    const raised=E(angles(shoulder.quaternion),.09,1.36);
    const bent=E(angles(elbow.quaternion),.08,1.99);
    
    cap.position.copy(shoulder.position);
    cap.quaternion.slerpQuaternions(eye,shoulder.quaternion,.15+.46*raised);
    const turn=elbow.quaternion;
    const k=1-turn.w*turn.w;
    next.copy(yp).applyQuaternion(turn);
    // The inward direction is taken from the actual bend plane. A crossed
    // arm rotates this plane almost a quarter-turn compared with a wave.
    const r=max(.0001,Math.hypot(next.x,next.z));
    motion.value.set(bent,raised,(side==='L'?-1:1)*next.x/r,-next.z/r);
    for(const {d,w,bone,arc} of chain){
       bone.quaternion.slerpQuaternions(eye,turn,w);
       bone.scale.set(1+.067*arc*k,1,1+.059*arc*k);
       const off=.0032*arc*k;
       section.copy(yp).applyQuaternion(bone.quaternion);
       bone.position.copy(elbow.position).addScaledVector(yp,d*(1-w)+off)
         .addScaledVector(next,d*w-off).addScaledVector(section,-d);
    }
 }
 // A single palette is shared by the arm, the shirt beneath the jacket,
 // the trim and the lining. The shirt's shoulder cap yields at the yoke.
 function skin(x,y,z,indices,weights,arm){
   let i=0,j=0,w=0;
   if(y>1217){
     j=1;
     w=E(y,1229,1316)*(.84+.13*(1-E(abs(x),100,150)));
   }else if(y<=1001){
     i=bones.length-2;
     if(y<wristY+29){j=bones.length-1;w=arm?1-E(y,wristY-5,wristY+21):.097*(1-E(y,wristY-8,wristY+29));}
   }
   else if(y<1127){
     const d=y-1064;
     let a=0;while(a<levels.length&&d<levels[a])a++;
     i=a===0?0:a+1;j=a+2;
     const hi=a===0?63:levels[a-1],lo=a===levels.length?-63:levels[a];
     w=(hi-d)/(hi-lo);
   }
   indices.push(i,j,0,0);weights.push(1-w,w,0,0);
 }
 return {palette,skin,motion,touch,update};
}

function atelier(root,wear,side,rig){
 const sign=side==='R'?-1:1,dy=side==='L'?18:0;
 const {palette,skin,motion,touch}=rig;
 const cache=new Map();
 function shader(dye,ink){
    const id=dye+'|'+ink;
    if(!cache.has(id)){
       const [tone,shadow,core,contour,kind]=theme[dye];
       const mat=new T.ShaderMaterial({vertexShader:vs,
         fragmentShader:ink?'uniform vec3 contour; void main(){gl_FragColor=vec4(contour,1.);}':fs,
         side:ink?T.BackSide:T.DoubleSide,toneMapped:false,
         uniforms:{motion,touch,kind:{value:kind},tone:{value:tint(tone)},shadow:{value:tint(shadow)},
           core:{value:tint(core)},contour:{value:tint(contour)},outline:{value:ink*.001},
           maskSleeve:{value:0},fingerSilhouette:{value:null},contactField:{value:new T.Vector4()}}});
       mat.name='Sleeve '+dye+(ink?' ink':'');
       cache.set(id,mat);
    }
    return cache.get(id);
 }
 function mesh(name,dye,n,m,point,{ink=.96,closed=true,flip=false}={}){
    const xyz=[],uv=[],si=[],sw=[],idx=[];
    for(let i=0;i<=m;i++)for(let j=0;j<=n;j++){
      const [x,y,z,u,v]=point(j/n,i/m,i,j);
      xyz.push(sign*x*.001,y*.001,z*.001);
      uv.push(u,v);skin(x,y,z,si,sw,dye==='form');
      if(i&&j){
        const k=i*(n+1)+j,b=k-n-1,tri=[b-1,b,k-1,k-1,b,k];
        idx.push(...((sign<0)!==flip?tri.reverse():tri));
      }
    }
    const g=new T.BufferGeometry();
    g.setAttribute('position',new T.Float32BufferAttribute(xyz,3));
    g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
    g.setAttribute('skinIndex',new T.Uint16BufferAttribute(si,4));
    g.setAttribute('skinWeight',new T.Float32BufferAttribute(sw,4));
    g.setIndex(idx);g.computeVertexNormals();
    if(closed){
      const norm=g.attributes.normal,a=V(),b=V();
      for(let i=0;i<=m;i++){
        const j=i*(n+1);
        a.fromBufferAttribute(norm,j).add(b.fromBufferAttribute(norm,j+n)).normalize();
        for(const k of [j,j+n])norm.setXYZ(k,a.x,a.y,a.z);
      }
    }
    const anatomy=dye==='form';
    const part=(parent,w)=>{
      const obj=new T.SkinnedMesh(g,shader(dye,w));
      obj.name=(anatomy?'Anatomy_':'Sleeve10_'+wear+'_')+name+'_'+side+(w?'_Ink':'');
      obj.userData={swatch:w?theme[dye][3]:theme[dye][0],paint:theme[dye][4]};
      if(anatomy)obj.userData.anatomy=true;
      else {
        obj.userData.garment=wear;
        obj.userData.support='Anatomy_Arm_'+side;
      }
      obj.frustumCulled=false;parent.add(obj);obj.bind(palette,new T.Matrix4());
      if(!anatomy&&!w){
        obj.layers.enable(5);
        obj.onBeforeRender=(_renderer,_scene,camera)=>{
          obj.material.uniforms.maskSleeve.value=camera.layers.mask===(1<<5)?1:0;
        };
      }
      return obj;
    };
    const body=part(root,0);if(ink)part(body,ink);
    if(anatomy)body.visible=false;
    return body;
 }
 function tube(name,dye,rows,shape,{n=52,sub=d=>max(1,Math.ceil(d/5)),...opt}={}){
   const lines=profile(rows,sub);
   // Place the UV cut on the underside. Unlike a planar transfer the
   // elbow pattern rolls around the outer seam during pronation.
   return mesh(name,dye,n,lines.length-1,(u,t,i)=>{
     const [y,x,z,w,r]=lines[i],a=(2*u-.5)*PI;
     let [dx,dy,dz,cut=y]=shape(y,sin(a),cos(a),a*radius,lines[i]);
     return [x+sin(a)*w+dx,y+dy,z+cos(a)*r+dz,a*radius,cut];
   },opt);
 }
 return {mesh,tube,sign,dy};
}

function anatomy({tube,dy}){
 // Skin from the existing palm's hidden heel up through the axillary fold.
 // Deltoid, triceps, medial elbow, brachioradialis and both styloids have
 // independent sections. They are never derived by shrinking clothing.
 // The two supplied palms have different hidden extensions (+33/+22 mm).
 // Start beneath the heel and meet the actual perimeter on its taper; the
 // first sections share the palm's wrist blend, avoiding a second silhouette.
 const join=dy?867.9:858.5;
 const rx=dy?12.1:13.34,rz=dy?16.53:17.17;
 tube('Arm','form',[
    [join-8,155.34,-30.31,6.4,9.1],[join-4,155.34,-30.31,rx*.84,rz*.84],
    [join,155.34,-30.3,rx,rz],[join+4,155.13,-30.2,13.42,17.5],
    [874+dy,153.3,-30,14.15,17.83],
    [900+dy*.8,149.9,-29.7,14.7,17.6],[944+dy*.5,145.7,-29.7,16.8,19.8],
    [978+dy*.2,141.7,-29.9,19.6,23.6],[1010,137.2,-29.2,22.6,26.4],
    [1035,134.1,-29.2,23.3,25.5],[1053,132.3,-28.6,22.1,23.7],
    [1066,131.4,-28.7,21.8,23.5],[1082,131.8,-26.8,21.4,22.8],
    [1115,133.2,-22.6,22.7,24.9],[1165,133.0,-17.6,24.7,28.0],
    [1206,129.7,-15.4,25.3,29.4],[1238,124.9,-13.4,27.1,31.6],
    [1266,121.3,-11.4,30.6,34.2],[1281,119.6,-11.2,30.4,32.4],
    [1294,116.8,-10.7,27.7,28.9],[1304,113.1,-10.1,22.6,22.7],
    [1310,110.7,-9.5,13.4,13.4],[1312,109.2,-8.7,.4,.4]
 ],(y,a,h,u)=>{
   const deltoid=2.22*bell(y-1257-18*h,36)*max(a,0);
   const biceps=2.28*bell(y-1154+16*a,44)*max(h,0);
   const triceps=2.43*bell(y-1172-20*a,58)*max(-h,0);
   const epicondyle=(1.57+.46*a)*a*a*bell(y-1067+3*a,9.1);
   const olecranon=2.3*max(0,-h)*bell(y-1063,11);
   const cubital=-1.72*max(0,h)*bell(y-1069+4*a,6.4);
   const radial=1.88*bell(u-16,17)*bell(y-1004-.42*u,36);
   const tendon=.66*bell(y-938,41)*bell(u-23.9,9.1)-.63*bell(y-971,43)*bell(u-2,6.6);
   const saddle=-.69*bell(y-1187+10*h,53)*bell(u-30,7.8);
   const styloid=1.03*h*h*bell(y-join-6+3*h,4.8);
   const volume=deltoid+biceps+triceps+epicondyle+olecranon+cubital+radial+styloid+tendon+saddle;
   return [a*volume,0,h*volume];
 },{n:48,sub:d=>max(2,Math.ceil(d/4)),ink:.62});
}

function cotton({tube,dy},style){
 const inset=style==='classic',shirt=style==='shirt',winter=style==='winter';
 const loose=winter?5.4:style==='labcoat'?2.4:0;
 const stations=[
    [854+dy,154.8,-30.2,19.6,22.6],[870+dy,154.1,-30,22.7,25.5],
    [880+dy,153.5,-29.7,26.1,28.1],[902+dy*.9,150.5,-29.2,27.5,30.1],
    [939+dy*.55,145.6,-29.4,27.7,29.8],[986+dy*.3,139.9,-30,28.9,31.8],
    [1026,135.5,-29,29.8,32.9],[1049,133.6,-28.8,29.4,32.3],
    [1061,133,-28.2,28.4,31.1],[1077,132.8,-26.4,28.1,31.8],
    [1115,133.1,-22.8,29,33.2],[1165,132.3,-17.5,30.4,35.1],
    [1205,129.9,-15.4,31.6,37.6],[1238,126.3,-13.3,33.4,40.3],
    [1264,123.4,-11.5,35.6,42.3],[1281,121.6,-10.8,35.9,40.7],
    [1294,119.4,-10.1,34.1,37.3],[1304,116.3,-9.6,30.7,32.6],
    [1312,111.4,-8.1,25.3,25.8],[1318,106.9,-6.5,16.1,16.7],
    [1321,103.9,-5.8,.3,.3]
 ].map(([y,x,z,w,r])=>{
    const slack=loose*(.75+.25*E(y,865,915))*(1-E(y,1265,1320));
    const gather=inset?(1-E(y,1191,1242))*(1.9+.81*bell(y-1162,22)):0;
    const bias=bell(y-1283,36);
    return [y,x+.48*slack-.87*bias,z,w+slack-gather-1.17*bias,r+slack-gather-.68*bias];
 });
 tube('SetIn',inset?'poplin':shirt?'shirt':winter?'felt':'lab',stations,(y,a,h,u)=>{
    const top=E(y,1230,1310)*(1-E(y,1300,1322));
    const cuff=(1-E(y-dy,878,918));
    const pit=(1.64*bell(y-1247-27*a,12)-1.01*bell(y-1232-28*a,8))*max(0,h);
    const clavicle=(1.26*bell(y-1290-12*a,13)-1.02*bell(y-1277-12*a,9))*bell(u-9,14);
    const radial=(1.7*bell(y-1052+17*a,8)-1.1*bell(y-1066+14*a,7)+1.8*bell(y-1024-13*h,12));
    const sleeve=1.4*bell(y-944-23*a,25)*bell(u-12,9);
    const pinch=(1.7*bell(y-dy-893+11*a,12)-1.2*bell(y-dy-913+11*a,10));
    const roll=style==='winter'?3.1:style==='labcoat'?2.45:1.26;
    const seam=style==='winter'?50:style==='labcoat'?33:40;
    const take=roll*(1-E(y-dy,834+seam,846+seam));
    const volume=pit+clavicle+(radial+sleeve+pinch)*(inset?.21:1)-take;
    return [a*volume,-4.1*a*top+(3*h+3.7*a)*cuff,h*volume];
 },{n:52,sub:d=>max(2,Math.ceil(d/4.85)),ink:inset?.85:.94});
}

// The two layers of jacket cloth emerge from a channel under the leather.
// The allowance lives on a diagonal across the arm, with a tighter rear fold.
// No additional thickness is added to the upper arm or the Oxford beneath it.
const bandSlope=(a,h)=>6.76*a-2.7*h+1.19*a*h;
const cuffSlope=(a,h)=>4.6*a+1.8*h;
function jacket({tube,dy,sign}){
 const rows=[
   [864+dy,153.3,-30.2,24.3,28.1],[869.7+dy,153.6,-30.2,28.6,32.2],
   [876+dy,154,-30.3,32.5,34.6],[888+dy,154.1,-30.1,34.2,35.4],
   [917+dy*.84,150.8,-29.9,33.9,35.6],[957+dy*.58,145.1,-29.5,33.2,35.7],
   [992+dy*.29,140.4,-29.4,33.4,37.4],[1023,136.9,-29.3,34.7,38.1],
   [1047,134.6,-29.1,34.5,37.1],[1066,133.6,-27.7,33.4,36.6],
   [1084,134.4,-26.1,33.6,37.3],[1110,135.6,-22.8,34.6,38.7],
   [1132,135.8,-20.6,35.3,39.9],[1144,135.1,-18.6,34.5,38.4],
   [1152,134.2,-17.7,31.8,36.3],[1157,134,-17.5,30.5,35.5],
   [1165,134,-17.4,30.2,35.1],[1172,134,-17.1,30.5,35.8],
   [1176,134.05,-17.23,31.54,36.67],[1181,135.7,-15.7,37.6,44.2],
   [1189,136.5,-15.3,40.3,48.5],[1195,136.2,-14.9,40.5,49.6],
   [1206,132.9,-14,39.3,47.3],[1216,130.8,-13.4,38.6,45.7],
   [1220,130.1,-13.3,37.3,44.2],[1222.3,129.7,-13.2,36.1,42.2],
   [1223.3,129.6,-13.3,34.5,40.7],[1223.6,129.8,-13.3,32.8,38.2]
 ];
 tube('Flight','sand',rows,(y,a,h,u)=>{
    const lip=E(y,1174,1222),cinch=E(y,1098,1151)*(1-lip),low=1-E(y-dy,884,961);
    const roll=bell(y-1194,20);
    const topScope=18.95*a-4.9*h+sign*1.15*h+4.1*a*a;
    const pressure=(2.6*h+1.1*sign)*roll*E(y,1175,1186);
    // Stand the outside lip up to the sleeve head. At the armpit its
    // short return stays under the front facing rather than rising with it.
    const biasCut=(9.6+7.53*a+1.32*h+2.6*a*a)*E(y,1178,1222);
    const slack=lip*topScope+cinch*bandSlope(a,h)+low*cuffSlope(a,h)+pressure+biasCut;
    const fold=y-1186-.64*(u-2)-sign*1.3;
    const top=E(y,1176,1184)*(1-E(y,1214,1222));
    const dart=(2.02*bell(fold-6.2,7.5)-1.67*bell(fold,4.4))*bell(u-4,19);
    const back=(1.8*bell(y-1189+.56*(u-88)-5.1,6.6)-1.1*bell(y-1189+.56*(u-88),4.5))*bell(u-92,21);
    const tension=(1.45*bell(u-13,18)-1.22*bell(u-51,9)+.92*bell(u-86,14))*roll;
    const strap=E(y,1080,1140)*(1-E(y,1143,1153));
    const pleat=strap*(1.57*bell(u-7+.41*(y-1112)+sign*2,10.3)-1.33*bell(u-16+.41*(y-1112)+sign*2,7.4));
    const joint=y-1064+sign*4.7;
    const elbow=1.24*bell(joint-7+15*a,11)-.97*bell(joint+5+14*a,8.1)
          +1.23*bell(joint+28+12*a,10.6)-.68*bell(joint+38+8*a,8);
    const forearm=(1.41*bell(u+17-.08*(y-910),9.2)-1.06*bell(u+8-.08*(y-910),6.5)
          +1.27*bell(u-75+.12*(y-946),11.4))*bell(y-953,64);
    const gathered=(1.41*bell(y-dy-891+10*a+sign*3,11.4)-.98*bell(y-dy-911+10*a+sign*3,10))*max(0,h);
    const allowance=(.53+2.92*bell(u-107.6,22)*E(-h,.03,.55)+1.26*bell(u-8,17)*E(h,.03,.56))*E(y,1219.5,1223.6);
    const volume=(dart+back+tension)*top+pleat+elbow*(.72+.25*h)+forearm+gathered+allowance;
    return [a*volume,slack,h*volume];
 },{n:64,sub:d=>max(3,Math.ceil(d/3.86)),ink:1.03});
 tube('Band','strap',[
   [1153.7,134,-17.4,31.81,36.78],[1154.6,134,-17.4,33.1,38.35],
   [1156.2,134,-17.4,33.42,38.64],[1164.5,134,-17.4,33.14,38.34],
   [1173.8,134,-17.4,33.42,38.64],[1175.3,134,-17.4,33.1,38.35],
   [1176.1,134,-17.4,32.68,37.57]
 ],(y,a,h)=>[0,bandSlope(a,h),0,y-1165],{n:60,sub:2,ink:.69});
}

function hardware({mesh,sign}){
 // Filleted rectangular frame and separate tongue set on the curved strap.
 const locate=(u,v,lift)=>{
    const angle=.725+.018*sign+u/30.75;
    const a=sin(angle),h=cos(angle);
    return [134+(33.35+lift)*a,1165+bandSlope(a,h)+v,-17.4+(38.67+lift)*h,u,v];
 };
 const layers=[[10.02,7.45,2.31,.26],[10.68,7.91,2.68,.76],[10.51,7.83,2.62,2.33],
    [10.14,7.48,2.36,2.86],[8.92,6.04,1.16,2.86],[8.31,5.62,1.16,2.49],[8.24,5.55,1.16,.47]];
 mesh('Clasp','buckle',28,layers.length-1,(_,t,k,j)=>{
   const [u,v,r,h]=layers[k],c=Math.floor((j%28)/7),a=c*PI*.5+(j%7)*PI/12;
   return locate((c===0||c===3?u-r:r-u)+r*cos(a),(c<2?v-r:r-v)+r*sin(a),h);
 },{ink:.63});
 mesh('Pin','buckle',12,6,(t,u,k,j)=>{
   const a=t*2*PI,d=k===6?.14:k===0?.72:1.;
   return locate(-9.4+10.6*u,.94*cos(a)*d,2.16+sin(a)*.84*d);
 },{ink:.43});
}

function cuffs({tube,mesh,dy},wear){
 const classic=wear==='classic',shirt=wear==='shirt',winter=wear==='winter';
 const y0=834+dy;
 // The small hollow under the cuff remains dark when looking up a sleeve.
 // Turn the inside edge inwards, past the upper end of the palm geometry.
 const contour=(y,a,h)=>[0,cuffSlope(a,h),0,y-y0];
 const edge=(name,dye,rows,w=.69)=>tube(name,dye,rows.map(([d,x,r,z])=>[y0+d,x,-30,r,z]),contour,{n:48,sub:2,ink:w});
 edge('Inset','lining',[
    [-2.8,155.8,21.5,24],[-1.9,155.8,20.1,22.8],[1,155.7,19.3,22.4],
    [8,155.6,17.2,20.1],[12,155.6,8.5,10.4]
 ],0);
 const end=shirt?40:winter?33:classic?14:33;
 edge('Linen',wear==='labcoat'?'cuff':'white',[
    [-3.5,155.8,20.4,22.9],[-2.9,155.8,22.8,25],[-.9,155.8,23.2,25.7],
    [end-2,153.7,24.3,27.5],[end,153.8,24.1,27.4],[end+1,153.8,20.9,24.7]
 ]);
 if(classic){
   edge('Knit','rib',[
     [2.2,155.52,24.67,27.27],[3.1,155.44,25.08,27.81],[5.6,155.4,25.4,28.2],
     [32,153.2,27.2,30.5],[37.4,153.2,27.5,30.4],[39.1,153.1,25.5,27.6]
   ]);
   edge('Stripe','ink',[
     [15.6,154.7,26.56,29.64],[16.2,154.7,26.71,29.73],
     [25.3,153.9,27.31,30.61],[25.8,153.9,27.26,30.57]
   ],.26);
 }
 if(winter)edge('Roll','wool',[
   [15,155.7,23.7,27.2],[16.8,155.7,32.6,35.5],[19,155.8,33.6,36.1],
   [46,155.6,35.5,37.9],[49.5,155.5,35.3,37.9],[51,155.5,30.6,33.7]
 ],.87);
 if(!classic){
   const center=winter?33:shirt?17:14;
   const scale=winter?1.34:1.;
   const layers=[[.31,-.8],[3.61,-.69],[4.14,.21],[3.93,1.17],[3.29,1.59],
     [2.81,1.54],[2.34,1.07],[.09,.97]];
   mesh('Button',winter?'horn':'pearl',24,layers.length-1,(u,t,k)=>{
     const a=2*u*PI,r=layers[k][0]*scale,d=layers[k][1]*scale;
     const x=r*sin(a),y=r*cos(a);
     const angle=.61,w=winter?34.64:23.84,z=winter?36.94:26.64;
     const base=winter?155.7:154.9,h=cos(angle),v=sin(angle);
     return [base+(w+d)*v+h*x,y0+center+cuffSlope(v,h)+y,-30+(z+d)*h-v*x,x,y];
   },{ink:.47,flip:true});
 }
}

export function fitArms({root},wear='classic'){
 // Retire the old all-in-one sleeve in this fresh rig only. The 09 hand,
 // wrist, palm skinning and every pre-existing joint are kept in place.
 const previous=[];
 root.traverse(m=>{
   if(m.isMesh&&(/^(Body_Sleeve_(hem_)?|Body_Cuff_)[RL]$/.test(m.name)||
     / \| (Tailored sleeve|French cuff|Cuff pearl|Sleeve placket|Wool cuff band|Cuff horn) [RL]$/.test(m.name)))previous.push(m);
 });
 previous.forEach(m=>m.removeFromParent());
 const rigged=[];
 for(const side of ['L','R']){
   const palette=armPalette(root,side);
   const tools=atelier(root,wear,side,palette);
   anatomy(tools);
   cotton(tools,wear);
   if(wear==='classic'){jacket(tools);hardware(tools);}
   cuffs(tools,wear);
   rigged.push(palette);
 }
 return ()=>{for(const item of rigged)item.update()};
}
