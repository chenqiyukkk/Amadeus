import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { rigModel } from './rig.js';
import { stylize } from './ink.js';
import { room, pickupItem, box } from './scene.js';
import { motion, sample } from './motion.js';

const q = new URLSearchParams(location.search);
const quality = q.get('quality') === 'lab' ? 'lab' : 'lite';
const full = q.get('view') === 'full', close = q.get('view') === 'close';
const clear = q.get('bg') === 'transparent';
const data = document.body.dataset;
const canvas = document.querySelector('#actor');
const reduce = matchMedia('(prefers-reduced-motion: reduce)');
const rate = Math.min(60,Math.max(8,Number(q.get('fps'))||30));
const scene = new THREE.Scene();
const camera = new THREE.OrthographicCamera(-1,1,1,-1,.5,5);
camera.position.z = 2.75;
const study = room(clear,full);
const getPose = motion(q.get('captions')!=='0');
const demo = q.get('demo')==='1' ? sample() : null;
let dirty = true, physical, focus, view, rAF, frames = 0;
let due = 0, previous = 0, elapsed = 0, first = true, sizeRatio, renderer;

async function loadSource() {
  const script = document.createElement('script');
  await new Promise((resolve,reject) => {
    script.src = './runtime/' + quality + '.js';
    script.onload = resolve;
    script.onerror = () => reject(Error('Model file missing'));
    document.head.append(script);
  });
  const source = window.__kurisuSource;
  delete window.__kurisuSource;
  script.remove();
  const bytes = Uint8Array.fromBase64 ? Uint8Array.fromBase64(source) :
    Uint8Array.from(atob(source), c => c.charCodeAt(0));
  return new GLTFLoader().parseAsync(bytes.buffer, '');
}

window.addEventListener('amadeus:viewport',({detail:d})=>{
  if(!d || ![d.w,d.h].every(x=>Number.isInteger(x)&&x>0&&x<=16384))return;
  physical = d;
  dirty = true;
});
window.addEventListener('resize',()=>{dirty=true;});

function resize() {
  sizeRatio = devicePixelRatio||1;
  const w = physical?.w || Math.max(1,Math.round(innerWidth*sizeRatio));
  const h = physical?.h || Math.max(1,Math.round(innerHeight*sizeRatio));
  const aspect = w/h;
  const wide = THREE.MathUtils.smoothstep(aspect,.82,1.64);
  const center = Math.round(w*(.5+.132*wide));
  const height = full ? 1.839 : close ? .523 : .775;
  const scale = Math.min(h/height,w/.792);
  const top = full ? .81+h/(2*scale) : 1.6 + Math.min(.105,h/scale*.088);
  const y = Math.max(0,Math.floor((top-1.658)*scale));
  const left = Math.max(0,Math.floor(center-.509*scale));
  const right = Math.min(w,Math.ceil(center+.29*scale));
  const bottom = Math.min(h,Math.ceil((top+.02)*scale));
  const width = Math.max(1,right-left), depth = Math.max(1,bottom-y);
  const maxSide = renderer.capabilities.maxTextureSize;
  const factor = Math.min(1,maxSide/Math.max(width,depth),Math.sqrt(10000000/(width*depth)));
  renderer.setSize(Math.max(1,Math.floor(width*factor)),Math.max(1,Math.floor(depth*factor)),false);
  box(canvas,left,y,width,depth,w,h);
  view = {center, top, scale, left, right, y, bottom, w, h};
  study.resize(w,h,center,top*scale,scale);
  data.viewport=w+'x'+h;
  data.surface=canvas.width+'x'+canvas.height;
  dirty=false;
}

function compose(p,dt) {
  const {center,top,scale,left,right,y,bottom,w,h} = view;
  const action = Math.max(p.lift,p.reach,p.carry,+p.item);
  const expand = full ? 0 : (close ? .36 : 0);
  const target = p.item || p.reach || p.carry ? expand : 0;
  focus = THREE.MathUtils.damp(focus || 0, target, 11, dt);
  const unit = scale/(1+focus);
  const pan = Math.max(0,.493*unit-center)*Math.min(1,action*1.6);
  const x = center+pan;
  camera.left=(left-x)/unit;
  camera.right=(right-x)/unit;
  camera.top=top-y/unit;
  camera.bottom=top-bottom/unit;
  camera.updateProjectionMatrix();
  view.hit = [ (x-unit*.186)/w, (top-1.61)*unit/h, (x+unit*.186)/w, top*unit/h ];
}

if(q.get('preview')==='1')window.addEventListener('click',e=>{
  if(!e.isTrusted||e.button!==0||!view?.hit||location.origin!=='https://amadeus.invalid')return;
  const [x0,y0,x1,y1] = view.hit;
  const x=e.clientX/innerWidth, y=e.clientY/innerHeight;
  if(x>x0&&x<x1&&y>y0&&y<y1)window.chrome?.webview?.postMessage('summon');
});

async function start() {
  const [gltf]=await Promise.all([loadSource(),study.ready]);
  const rig=rigModel(gltf);
  const item=pickupItem(scene);
  const angle = THREE.MathUtils.degToRad(THREE.MathUtils.clamp(Number(q.get('angle'))||0,-180,180));
  rig.root.rotation.y = angle;
  scene.add(rig.root);
  stylize(rig.root);
  renderer=new THREE.WebGLRenderer({canvas,alpha:true,antialias:true,powerPreference:'low-power'});
  renderer.setClearColor(0,0);
  let shaderFailure = false;
  renderer.debug.onShaderError = (gl,program,vertex,fragment)=>{
    shaderFailure=true;
    console.error('Shader compilation:',gl.getProgramInfoLog(program),gl.getShaderInfoLog(vertex),gl.getShaderInfoLog(fragment));
  };
  data.quality=quality;
  data.bones=String(rig.bones.length);
  data.morphs=String(rig.face.morphs.length);
  function draw(ms) {
    const dt = Math.max(.001,Math.min(.125,(ms-previous)/1000));
    previous=ms; elapsed+=dt;
    if(dirty||sizeRatio!==devicePixelRatio)resize();
    if(demo)demo(elapsed);
    const p=getPose(ms*.001,dt,reduce.matches);
    compose(p,dt);
    rig.update(p,dt);
    study.update(reduce.matches?0:elapsed);
    item(p,rig.arms.grip);
    renderer.render(scene,camera);
    if(shaderFailure)throw Error('A required render program did not compile');
    data.frames=String(++frames);
    if(first) {
      data.ready='true';
      data.drawCalls=String(renderer.info.render.calls);
      data.triangles=String(renderer.info.render.triangles);
      first=false;
    }
  }
  function frame(ms) {
    if(document.hidden||renderer.getContext().isContextLost())return;
    const active=demo||data.state!=='idle'||data.action!=='none'||data.pickup!=='clear';
    const limit=Math.min(rate,reduce.matches?12:active?60:15);
    if(ms+1>=due||dirty) {
      const step=1000/limit;
      due=Math.max(due+step,ms+.6*step);
      draw(ms);
    }
    rAF=requestAnimationFrame(frame);
  }
  function resume() {
    cancelAnimationFrame(rAF);
    previous=performance.now(); due=0;
    if(!document.hidden)rAF=requestAnimationFrame(frame);
  }
  document.addEventListener('visibilitychange',resume);
  window.addEventListener('pagehide',()=>cancelAnimationFrame(rAF));
  window.addEventListener('pageshow',resume);
  canvas.addEventListener('webglcontextlost',e=>{e.preventDefault();cancelAnimationFrame(rAF);data.ready='false';});
  canvas.addEventListener('webglcontextrestored',()=>{dirty=first=true;resume();});
  previous=performance.now();
  draw(previous);
  resume();
}
window.__kurisuStartup=start();
