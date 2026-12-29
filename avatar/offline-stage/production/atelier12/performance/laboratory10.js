// Off-white poplin. Use the folded lab-coat reference from the supplied
// turnaround. All lines remain in the local cloth coordinates as it moves.
import {s,mix,cos,sin,PI,abs,gauss as B,max} from './sew10.js';
const coatInk=`
   float low=412.;
   float sway=sin(p.y*.009+p.x*.022);
   float split=sign(p.x);
   shade=.73*(1.-smoothstep(-.21,.13,l));
   if(z>0.){
      float left=1.-smoothstep(-6.,8.,p.x);
      float stay=1.-smoothstep(1124.,1141.,y);
      pen+=.76*line(p.x-7.,.64)*stay;
      pen+=.27*line(p.x-9.5,.41)*stay;
      // A broad broken shadow steps out of the turned-under lapel.
      // The lower edge pulls diagonally into each princess seam.
      float dartX=max(0.,x-64.-2.*split);
      float under=1131.-(.46+.04*split)*(x-26.)+3.9*split+.024*dartX*dartX;
      // The upper clay-white plane rolls over the dart near the side seam.
      // Only the left hand facing catches the small reflected notch.
      float notch=max(0.,min((x-72.)/6.7,(87.-x)/8.3));
      under+=left*7.9*notch;
      float waist=931.+.43*(110.-x)+6.*split;
      float dy=max(1127.-y,0.);
      float cut=24.2+(.137+.046*split)*dy+(.54-.086*split)*max(1057.-y+split*5.,0.)+3.7*left;
      cut+=.0014*max(1074.-y,0.)*max(1074.-y,0.);
      float flank=smoothstep(cut-1.1,cut+1.3,x)*(1.-smoothstep(112.,133.,x));
      float back=smoothstep(waist-1.1,waist+1.4,y)*(1.-smoothstep(under-1.3,under+1.2,y));
      float fold=flank*back;
      float pocketPull=C(101.,1265.,83.,1110.,-5.3,6.9);
      shade=max(shade,max(.92*fold,.77*pocketPull));
      shade=max(shade,.60*C(112.,1254.,67.,1132.,9.5,5.3));
      pen+=.71*C(109.,1285.,103.,1176.,-5.4,.71);
      pen+=.31*C(100.,1182.,77.,1138.,1.4,.50);
      float waisted=C(102.,1119.,84.,965.,-3.,6.7);
      shade=max(shade,.57*waisted);
      glow+=.19*C(91.,1261.,85.,1120.,5.,3.29);
      glow+=.19*C(101.,1170.,78.,1113.,-3.,4.7)+.18*C(75.,1125.,90.,1028.,2.2,6.);
      // The heavier pocket bags suspend a clean body of cloth. Save the
      // long triangular turns for the hem, where they break the silhouette.
      float kick=clamp((723.-39.*split-y)/303.,0.,1.);
      float outside=134.+5.*split-13.*(1.-kick)+.015*(647.-y);
      float crease=1.-smoothstep(7.1*kick,7.1*kick+1.4,abs(x-outside));
      shade=max(shade,.74*crease*smoothstep(0.,.21,kick));
      shade=max(shade,.33*C(92.,900.,109.,748.,-3.,4.4));
      pen+=.22*C(92.,944.,112.,769.,-3.2,.58);
      glow+=.24*C(108.,677.,122.,432.,-4.1,4.9);
      if(y>763.&&y<949.){
         float dist=y-947.+(x-76.)*.702-2.*sin((x-76.)*.0668);
         shade=max(shade,.36*(1.-smoothstep(-24.,-20.,dist))*smoothstep(-31.,-25.,dist)*smoothstep(76.,79.,x)*(1.-smoothstep(122.,125.,x)));
      }
      // The closed centre seam deflects just below the first button.
      shade=max(shade,.69*dart(p.xy,vec2(5.,1052.),vec2(18.,1013.),-1.,3.));
      shade=max(shade,.57*dart(p.xy,vec2(-8.,1102.),vec2(-27.,1078.),.45,2.));
      for(int i=0;i<3;i++){
        float Y=1103.-157.*float(i);
        float fall=length(vec2((p.x+4.8)*1.04,(y-Y+3.5)*.89));
        float q0=1.-smoothstep(5.7,7.2,fall);
        shade=max(shade,.81*q0);
        pen+=.56*dart(p.xy,vec2(-21.,Y),vec2(.12,Y),-.36,.77);
        shade=max(shade,.32*dart(p.xy,vec2(-11.,Y-3.),vec2(-33.,Y-15.),-.6,1.7));
      }
   }else{
      float h=smoothstep(875.,1276.,y);
      pen+=.42*line(p.x,.63)+.31*line(x-68.-.047*(930.-y),.5)*h;
      // A broad fold below the crown of the hips; then one inverted vent
      // and two much shorter kicks at the side seams. All on the shell.
      float centre=p.x-4.1-.04*(775.-y);
      float scale=abs(centre)*(.026-.0018*split);
      float crown=797.-31.*scale;
      float inside=771.-6.*scale*scale;
      float wedge=(1.-smoothstep(crown-.91,crown+.98,y))*smoothstep(inside-.96,inside+1.12,y);
      shade=max(shade,.73*wedge*(1.-smoothstep(.85,1.,scale)));
      float lengthwise=clamp((638.-y)/215.,0.,1.);
      float setback=abs(p.x-6.2-7.3*lengthwise);
      float vent=1.-smoothstep(14.*lengthwise,14.*lengthwise+1.9,setback);
      shade=max(shade,.85*vent*smoothstep(0.,.17,lengthwise));
      pen+=.36*C(1.,603.,2.,420.,-.14,.62);
      float swing=clamp((563.+38.*bias-y)/163.,0.,1.);
      float end=1.-smoothstep(7.*swing,7.*swing+1.34,abs(x-126.+4.*bias-7.*swing));
      shade=max(shade,.78*end*smoothstep(.0,.18,swing));
      shade=max(shade,.47*C(102.,1262.,55.,1123.,8.5,8.1));
      shade=max(shade,.35*C(82.,1007.,25.,935.,-3.45,4.5));
      glow+=.16*C(112.,1076.,103.,771.,-11.,10.);
   }
   pen+=.28*line(y-low-9.+.028*x+2.*sway,.48);
   shade=max(shade,.49*(1.-smoothstep(.0,.014,edge))*smoothstep(1136.,1140.,y));
`;
function treatment(mat){
 const src=mat.fragmentShader;
 const a='} else if(kind==64||kind==70){',b='}else if(kind==65||kind==71||kind==62||kind==76){';
 const start=src.indexOf(a),end=src.indexOf(b);
 if(start<0||end<0)throw Error('Missing coat dye');
 const shader=(src.slice(0,start+a.length)+coatInk+src.slice(end))
 .replace('vec3(.703,.763,.784)','vec3(.673,.691,.731)')
 .replace('pen+=.75*(1.-smoothstep(.015,.042,edge));','pen+=.88*(1.-smoothstep(.009,.035,edge));').replace('line(lip*27.-3.1,.51)','line(lip*27.-2.3,.47)');
 mat.fragmentShader=shader.replace('pen+=.90*line(x-6.5,.75)*line(cut.y-.50,.018);',
 `float k=1.-smoothstep(.6,.78,l);
   vec2 centre=vec2(-7.,1103.-157.*floor((1103.-y+78.5)/157.));
   vec2 v=p.xy-centre;
   float delta=length(v);
   pen+=.46*line(delta-5.07,.51);
   shade=max(shade,.59*(1.-smoothstep(3.8,5.7,delta))+.20*k);
   glow+=.89*line(length(v+vec2(1.4,-.9))-3.,.76)*(1.-step(0.,v.x));
   pen+=.88*(1.-smoothstep(.65,1.38,length(vec2(abs(v.x)-1.8,v.y))));
   pen+=.42*line(v.y,.37)*(1.-smoothstep(1.5,2.,abs(v.x)));`);
 mat.needsUpdate=true;
}
export function fitLaboratory({root},wear){
 if(wear!=='labcoat')return;
 const touched=new Set();
 root.traverseVisible(o=>{
    if(!o.name?.startsWith('labcoat | ')||!o.isMesh)return;
    const mat=o.material,g=o.geometry,att=g.attributes.position,uv=g.attributes.uv;
    if(!touched.has(mat)){treatment(mat);touched.add(mat)}
    const n=o.name.split(' | ')[1];
    const tint=/button/i.test(n);
    if(tint&&/eye/.test(n)){o.visible=false;return;}
    for(let i=0;i<att.count;i++){
       let x=att.getX(i)*1000,y=att.getY(i)*1000,z=att.getZ(i)*1000;
       const u=uv.getX(i),v=uv.getY(i);
       if(tint){
          const phase=(v-.5)*PI;
          z+=.28-.93*sin(2*PI*u)*cos(phase);
       }else if(n.startsWith('Notched lapel')||n.startsWith('Turnback collar')){
          const curl=sin(PI*u)*s(1126,1168,y)*s(1354,1310,y);
          z+=1.54*curl; y+=.95*curl;
       }
       if(z>0){
          const X=abs(x),rise=.47*X;
          const tug=s(28,94,X)*B(y+rise-1191,51);
          const crease=B(y+rise-1181,8)-.52*B(y+rise-1192,9.1);
          z+=1.22*tug*crease;
       }
       att.setXYZ(i,.001*x,.001*y,.001*z);
    }
    att.needsUpdate=true;g.computeVertexNormals();
 });
}
