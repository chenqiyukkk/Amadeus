import * as THREE from 'three';

export function box(canvas, x, y, w, h, width, height) {
  Object.assign(canvas.style, {
    width: (w*100/width)+'%', height: (h*100/height)+'%',
    left: (x*100/width)+'%', top: (y*100/height)+'%',
  });
}

export function room(transparent, full) {
  const floor=document.querySelector('#shadow');
  const lights=document.querySelector('#lights');
  const matte=document.querySelector('#matte');
  const c=lights.getContext('2d');
  let unit, last=-Infinity;
  if(!transparent) {
    document.querySelector('#room').hidden=false;
    matte.src='./runtime/dusk.png';
  }
  function resize(w,h,center,ankles,ppm) {
    if(transparent)return;
    unit=Math.max(w/1672,h/941);
    floor.hidden=!full;
    if(full)box(floor,center,ankles,ppm*.67,ppm*.105,w,h);
    const x=(w-1672*unit)*.45, y=(h-941*unit)*.46;
    const left=Math.round(x+124*unit),top=Math.round(y+345*unit);
    const width=Math.round(576*unit), height=Math.round(380*unit);
    box(lights,left,top,width,height,w,h);
    lights.width=width;
    lights.height=height;
    last=-Infinity;
  }
  function glow(x,y,r,color,a) {
    const g=c.createRadialGradient(x,y,0,x,y,r);
    g.addColorStop(0,'rgba('+color+','+a+')');
    g.addColorStop(1,'rgba('+color+',0)');
    c.fillStyle=g;
    c.fillRect(x-r,y-r,2*r,2*r);
  }
  function update(t) {
    if(transparent||t-last<.105)return;
    last=t;
    c.save();
    c.clearRect(0,0,lights.width,lights.height);
    c.scale(unit,unit); c.translate(-124,-345);
    const beacon=(.5+.5*Math.cos(3.5*t))**6;
    glow(661,399,12,'255,57,18',beacon);
    glow(661,399,3,'255,230,107',beacon);
    glow(258,464,135,'255,171,61',.135+.02*Math.cos(t*.67));
    glow(203,605,47,'52,236,250',.12+.05*Math.cos(2*t));
    for(let j=0;j<31;j++) {
      const x=144+(103*j)%291+12*Math.sin(.23*t+j);
      const y=525+112*Math.sin(t*.122+j*9.7);
      const alpha=.34+.25*Math.sin(t+j*4.2);
      glow(x,y,1+j%3,'255,234,175',alpha);
    }
    for(let j=0;j<3;j++) {
      const u=(j/3+t*.23)%1;
      const x=514+5*Math.sin(t+2*j),y=667-50*u;
      c.beginPath();
      c.moveTo(x,y);
      c.bezierCurveTo(x-13,y-14,x+8,y-24,x-7,y-42);
      c.lineWidth=1.7;
      c.strokeStyle='rgba(255,241,226,'+(.2*Math.sin(Math.PI*u))+')';
      c.stroke();
    }
    c.restore();
  }
  return {resize,update,ready:transparent?Promise.resolve():matte.decode()};
}

// A small three-dimensional data capsule and a camera-facing document glyph.
// Its transform follows the actual hand socket, never a hardcoded screen path.
export function pickupItem(scene) {
  const group=new THREE.Group();
  const jewel=new THREE.Mesh(new THREE.SphereGeometry(.0215,28,20),
    new THREE.MeshBasicMaterial({color:0x3ea5de}));
  const rim=new THREE.Mesh(new THREE.TorusGeometry(.0223,.0011,8,48),
    new THREE.MeshBasicMaterial({color:0xd4fcff}));
  function glyph(shortcut) {
    const c=document.createElement('canvas');
    c.width=c.height=160;
    const g=c.getContext('2d');
    const fill=g.createRadialGradient(60,50,3,80,80,80);
    fill.addColorStop(0,'#62ecff');
    fill.addColorStop(.47,'#1982bc');
    fill.addColorStop(1,'#282e6a');
    g.fillStyle=fill; g.fillRect(0,0,160,160);
    g.fillStyle='#f2fbff';
    g.fill(new Path2D('M48 31 H89 L115 57 V129 H48 Z'));
    g.fillStyle='#3080ab';
    g.fill(new Path2D('M87 31 V59 H115 Z M61 75 H101 V82 H61Z M61 93 H92 V100 H61Z'));
    if(shortcut) {
      g.fillStyle='#ffdd8b';
      g.strokeStyle='#392e41';
      g.lineWidth=3;
      const arrow=new Path2D('M18 133 Q18 100 46 99 V85 L73 108 L47 131 V116 Q25 115 18 133 Z');
      g.stroke(arrow); g.fill(arrow);
    }
    const tex=new THREE.CanvasTexture(c);
    tex.colorSpace=THREE.SRGBColorSpace;
    return tex;
  }
  const textures=[glyph(false),glyph(true)];
  const badge=new THREE.Mesh(new THREE.CircleGeometry(.0205,48),
    new THREE.MeshBasicMaterial({map:textures[0]}));
  badge.position.z=.0218;
  group.add(jewel,badge,rim);
  scene.add(group);
  const origin=new THREE.Vector3(-.318,1.018,.264);
  const hand=new THREE.Vector3();
  return (p,grip)=>{
    group.visible=p.item;
    if(!p.item)return;
    grip.getWorldPosition(hand);
    badge.material.map=textures[+p.shortcut];
    group.position.copy(origin).lerp(hand,THREE.MathUtils.smoothstep(p.grasp,0,.76));
    group.scale.setScalar(1.37-.37*p.grasp);
    group.rotation.z=.1*p.carry;
    badge.material.color.setHex(p.failed?0xff857e:0xffffff);
    rim.material.color.setHex(p.failed?0xff8761:0xbefcff);
  };
}
