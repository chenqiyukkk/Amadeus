// Additional fabric joints. A front facing cannot take the full humerus
// rotation: its lower third hangs on the waist and the underarm opens first.
// Coefficients are stored as ordinary four-weight skinning for Blender too.
// Pattern coordinates use millimetres, joint transforms use metres.
import * as T from 'three';
import {s,gauss as G,abs,min} from './sew10.js';

const textileLight=String.raw`
varying vec3 drapeWorld;
uniform vec4 drapeLift, drapeFold, drapeAir;
uniform vec4 drapeElbowR, drapeElbowL, drapeWristR, drapeWristL;
// The cast is evaluated in 3-D. Project a short tapered segment along the
// key light, shorten it just before the cuff, and lose the shadow when
// the sleeve lifts off the cloth. A narrow core reads at desktop size.
float clothCast(vec4 start,vec4 end){
    if(start.w<.1)return 0.;
    vec3 a=start.xyz-drapeWorld,b=end.xyz-drapeWorld;
    vec2 light=vec2(-.20,.42);
    vec2 p=a.xy-light*a.z, v=(b.xy-light*b.z)-p;
    float t=clamp(-dot(p,v)/max(.3,dot(v,v)),0.,.99);
    float r=mix(start.w,end.w,t);
    float gap=mix(a.z,b.z,t)-r;
    float tip=1.-smoothstep(.84,1.,t);
    float fade=(1.-smoothstep(19.,95.,gap))*smoothstep(-39.,-8.,gap);
    float d=length(p+t*v);
    float edge=clamp(.9+max(0.,gap)*.063,1.,4.1);
    float core=1.-smoothstep(r-edge,r+edge,d);
    return tip*fade*(.78*core+.22*(1.-smoothstep(r-2.,r+edge*2.5,d)));
}
float sleeveCast(){
    return max(clothCast(drapeElbowR,drapeWristR),clothCast(drapeElbowL,drapeWristL));
}
`;

// Coarser cloth takes fewer, longer creases. Use the very same load from
// the skeleton on wool and poplin, including the release at the armpit.
const outerPull=String.raw`
 if((kind==64||kind==70)&&z>0.){
   float raise=p.x<0.?drapeLift.x:drapeLift.y;
   float carry=p.x<0.?drapeLift.z:drapeLift.w;
   float press=p.x<0.?drapeFold.x:drapeFold.y;
   vec2 cutBias=vec2(x,y-6.*raise*smoothstep(45.,110.,x));
   float support=smoothstep(22.,85.,z)*(wool?.72:1.);
   float dartA=dart(cutBias,vec2(126.,1220.),vec2(65.,1121.+24.*raise),3.6,9.);
   float dartB=dart(cutBias,vec2(89.,1128.),vec2(64.,1009.),-2.4,6.8);
   float bridge=dart(vec2(p.x,y),vec2(-106.,1060.),vec2(71.,1014.),8.6,8.1);
   float lightA=dart(cutBias,vec2(117.,1221.),vec2(68.,1128.+21.*raise),2.7,5.9);
   float lightB=dart(vec2(p.x,y),vec2(-86.,1048.),vec2(66.,1008.),8.9,3.8);
   shade=max(shade,support*max(.82*raise*dartA,max(.67*carry*dartB,.57*press*bridge)));
   glow+=support*(.59*raise*lightA+.47*press*lightB);
 }
`;
function paint(m,uniforms){
  if(!m?.isShaderMaterial||m.uniforms.drapeLift)return;
  const key='#include <skinning_vertex>';
  if(!m.vertexShader.includes(key))throw Error('Missing cloth skinning pass');
  m.vertexShader='varying vec3 drapeWorld;\n'+m.vertexShader.replace(key,
    key+'\n drapeWorld=(modelMatrix*vec4(transformed,1.)).xyz*1000.;');
  m.fragmentShader=m.fragmentShader.replace('void main(){',textileLight+'\nvoid main(){')
    .replace('gl_FragColor=vec4(col,1.);',
      'float underArm=sleeveCast();\n col*=1.-vec3(.191,.185,.146)*underArm;\n gl_FragColor=vec4(col,1.);');
  if([64,70].includes(m.uniforms.kind?.value)){
    m.fragmentShader=m.fragmentShader.replace('if(trim>0.5){',outerPull+'\n if(trim>0.5){');
  }
  Object.assign(m.uniforms,uniforms);
  m.needsUpdate=true;
}

function rig(model){
  const {root,base,spine}=model;
  const blocks=[];
  const bones=[];
  const controls={};
  for(const k of ['Lift','Fold','Air','ElbowR','ElbowL','WristR','WristL']){
    controls['drape'+k]={value:new T.Vector4(0,0,0,0)};
  }
  root.updateMatrixWorld(true);
  for(const sign of [-1,1]){
    const side=sign===1?'L':'R';
    const by=n=>root.getObjectByName(n+'_'+side);
    const add=(part,father,x,y,z)=>{
      const b=new T.Bone();
      b.name='Drape11_'+part+'_'+side;
      const v=new T.Vector3(sign*x*.001,y*.001,z*.001);
      b.position.copy(father.worldToLocal(root.localToWorld(v)));
      father.add(b);b.updateMatrixWorld(true);bones.push(b);return b;
    };
    const joints=[
      add('Bias',spine,90,1184,52),add('Edge',spine,127,1153,7),
      add('Tuck',spine,78,1038,45),add('Tail',base,121,838,-56)
    ];
    const elbow=by('Elbow'),hand=by('Wrist'),socket=by('Shoulder');
    const a=new T.Vector3(),b=new T.Vector3(),c=new T.Vector3();
    const i=sign===1?1:0;
    const A=controls['drapeElbow'+side].value,B=controls['drapeWrist'+side].value;
    const lift=controls.drapeLift.value,fold=controls.drapeFold.value,air=controls.drapeAir.value;
    let origin;
    blocks.push(p=>{
      if(!origin)origin=joints.map(o=>o.position.clone());
      // The reference frame of the load is the clavicle. Both arms perform
      // independently, even when the actor is facing away from the camera.
      const active=p?.id!=null||p?.targets!=null;
      elbow.getWorldPosition(a);hand.getWorldPosition(b);
      A.set(a.x*1000,a.y*1000,a.z*1000,active?39:0);
      B.set(b.x*1000,b.y*1000,b.z*1000,active?33:0);
      spine.worldToLocal(a);spine.worldToLocal(b);
      spine.worldToLocal(socket.getWorldPosition(c));
      a.sub(c).multiplyScalar(1000);b.sub(c).multiplyScalar(1000);
      const flare=active?s(31,157,sign*a.x):0;
      const forward=active?s(25,159,a.z):0;
      const reach=active?s(18,91,sign*a.x)*s(-209,-91,a.y):0;
      const close=active?s(61,193,-sign*b.x)*s(312,149,b.z)*s(-345,-206,b.y):0;
      const high=active?s(-252,42,b.y):0;
      const pull=.62*flare+.38*reach;
      const wind=(p?.targets?.tie||0)/9;
      const turn=(p?.targets?.twist||0)*(-3.4);
      // A hand reaches the knot before the wrist reaches the centre line.
      // Gate on the collar corridor and lose contact again if the wrist
      // passes across to the opposite sleeve, as in an arm fold.
      const across=-sign*b.x;
      const pin=active?s(-182,-13,b.y)*s(279,168,b.z)*s(-66,43,across)*s(125,79,across):0;
      lift.setComponent(i,pull);lift.setComponent(i+2,forward);
      fold.setComponent(i,close);fold.setComponent(i+2,pin);
      air.setComponent(i,.67*wind+.33*turn);air.setComponent(i+2,high);
      const shift=(k,x,y,z)=>{
        const joint=joints[k];joint.position.copy(origin[k]);
        joint.position.x+=x*.001;joint.position.y+=y*.001;joint.position.z+=z*.001;
      };
      // Front bias feeds into the armscye. The underarm gore opens along
      // its own grain instead of hauling up the full width of the lapel.
      shift(0,sign*(1.26*pull+.38*forward),8.3*pull-2.1*close,1.7*high+.86*forward);
      shift(1,sign*(44*flare+4.6*reach+1.6*forward),10.7*pull+1.7*close,7.4*flare+7.9*forward);
      shift(2,sign*(1.18*pull+1.55*close),8.7*pull-5.5*close+3*pin,1.68*pull+2.3*close);
      // Free ends of the jacket follow the delayed, signed blade motion
      // from the same turn. The lifting arm also shortens its own panel.
      const lag=.70*wind+.30*turn;
      shift(3,sign*(5.3*pull+2.1*forward+4.1*lag*lag)+5.2*lag,
          10.3*pull+3.4*high+7.*lag*lag-3.9*lag*sign,
          -6.9*lag*lag+7.6*lag*sign-2.2*pull);
    });
  }
  const skin=(mesh,style)=>{
    const {geometry:g,skeleton:original}=mesh;
    if(!original)throw Error('Missing garment binding '+mesh.name);
    const skeleton=new T.Skeleton([...original.bones,...bones],
      [...original.boneInverses,...bones.map(b=>b.matrixWorld.clone().invert())]);
    const p=g.attributes.position,uv=g.attributes.uv;
    // The original pocket and placket can share a palette. Keep local
    // arrays private so changes to one piece never reskin another piece.
    const w=g.attributes.skinWeight.clone(),idx=g.attributes.skinIndex.clone();
    for(let i=0;i<p.count;i++){
      const X=p.getX(i)*1000,x=abs(X),y=p.getY(i)*1000,z=p.getZ(i)*1000;
      const group=original.bones.length+(X>0?4:0);
      const put=(id,v)=>{
        if(v<1e-6)return;
        let slot=-1;
        for(let j=0;j<4;j++)if(w.getComponent(i,j)<1e-6)slot=j;
        if(slot<0)return;
        const r=min(v,.93);
        // Continuous redistribution, including where the spine and pelvis
        // weights cross. A hard choice between them would kink the facing.
        for(let j=0;j<4;j++)w.setComponent(i,j,w.getComponent(i,j)*(1-r));
        w.setComponent(i,slot,r);idx.setComponent(i,slot,id);
      };
      if(style==='cotton'){
        const panel=s(55,96,x)*s(912,968,y)*(1-s(1245,1310,y));
        const front=s(0,54,z);
        const rib=G(x+.13*(y-1121)-84,14);
        const bias=(.40+.27*rib)*panel*s(1057,1147,y)*s(76,88,x);
        const valley=G(y-918-.51*x+(X>0?-4:6),11);
        const turn=s(24,61,x)*s(911,947,y)*s(1107,1006,y);
        put(group,bias);put(group+2,turn*(.24+.41*valley+.15*front));
      }else if(style==='shell'||style==='edge'){
        if(y>=951){
          const u=style==='edge'?0:min(uv.getX(i),1-uv.getX(i));
          const low=s(961,1139,y),stop=s(1218,1128,y);
          const dist=G(u-.134,.093);
          const fill=(.058+.686*dist)*low*stop;
          const waist=s(951,1014,y)*s(1094,1022,y)*s(12,63,z);
          put(group+1,fill);
          const bias=s(71,111,x)*s(1095,1162,y)*s(1230,1156,y);
          put(group,.32*bias*(1-dist));
          put(group+2,.26*waist);
        }else if(y<906){
          const live=s(854,719,y);
          const edge=s(-62,14,z);
          put(group+3,live*(.71+.26*edge)*s(0,111,x));
        }
      }else if(style==='tail'){
        // The heavier fabrics keep their top and front closures fixed.
        // Only the free portion of the coat can swing beyond the hips.
        const low=s(787,624,y);
        put(group+3,.72*low*s(8,85,x));
        const side=s(69,111,x)*s(-29,49,z);
        put(group,.43*side*s(1034,1125,y)*s(1200,1147,y));
        put(group+2,.44*side*s(946,1027,y)*s(1147,1061,y));
      }
    }
    g.setAttribute('skinWeight',w);g.setAttribute('skinIndex',idx);
    mesh.traverse(c=>{
      if(c.geometry===g&&c.skeleton===original)c.bind(skeleton,c.bindMatrix);
    });
  };
  return {skin,controls,update:t=>{for(const f of blocks)f(t)}};
}

export function fitDrape(model,wear){
  const {root}=model;
  const {skin,controls,update}=rig(model);
  const item=(name,style)=>{
    const obj=root.getObjectByName(name);
    if(!obj)return;
    if(style)skin(obj,style);
    paint(obj.material,controls);
  };
  item('Oxford','cotton');item('Pocket welt');item('Silk blade');
  if(wear==='classic'){
    item('Draped shell','shell');
    for(const n of ['L','R'])item('Jacket | inner facing '+n,'edge');
  }
  if(wear==='winter'||wear==='labcoat'){
    item(wear+' | Princess coat shell','tail');
    // The hidden hem and the narrow overlapping placket share their shell
    // deformation so neither can emerge at the outside of a fast turn.
    for(const part of ['Turned hem','Overlapping placket','Bellows pocket R','Bellows pocket L']){
      const obj=root.getObjectByName(wear+' | '+part);
      if(obj)skin(obj,'tail');
    }
  }
  return update;
}