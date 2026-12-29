import * as THREE from 'three';
import { createArms } from './arms.js';
import { createFace } from './face.js';

const { smoothstep, clamp } = THREE.MathUtils;
const bone = (name, parent, x = 0, y = 0, z = 0) => {
  const part = new THREE.Bone();
  part.name = name;
  part.position.set(x, y, z);
  parent.add(part);
  return part;
};

// Hair roots are locked to the head, the middle follows the collar and the
// ends have their own damped joints. The coat-side front curl needs less lag.
function fitStrand(node, skeleton, curl) {
  const geometry = node.geometry.clone();
  const mesh = new THREE.SkinnedMesh(geometry, node.material);
  mesh.userData = { ...node.userData };
  mesh.name = node.name;
  const p = geometry.attributes.position;
  const indices = new Uint16Array(4 * p.count);
  const weights = new Float32Array(4 * p.count);
  for (let i = 0; i < p.count; i++) {
    const y = p.getY(i);
    const root = smoothstep(y, curl ? 1.321 : 1.24, 1.43);
    const tail = (1 - root) * (1 - smoothstep(y, curl ? 1.23 : 1.04, 1.353));
    indices.set([0, 1, 2, 0], i * 4);
    weights.set([root, 1 - root - tail, tail, 0], i * 4);
  }
  geometry.setAttribute('skinIndex', new THREE.BufferAttribute(indices, 4));
  geometry.setAttribute('skinWeight', new THREE.BufferAttribute(weights, 4));
  node.parent.add(mesh);
  mesh.bind(skeleton, new THREE.Matrix4());
  mesh.frustumCulled = false;
  node.removeFromParent();
}

export function rigModel(gltf) {
  const group = gltf.scene;
  const nodes = group.children.slice();
  if (nodes.length !== 145) throw Error('Expected the shared 145-node Kurisu model');
  for (const [i, node] of nodes.entries()) {
    node.userData.sourceName = node.userData.name || gltf.parser.json.nodes[i].name;
  }
  const arms = createArms(group);
  const root = new THREE.Group();
  root.name = 'Kurisu';
  const base = bone('Pelvis', root, 0, .824, 0);
  const spine = bone('Spine', base);
  const headJoint = bone('Head', spine, 0, .569, .021);
  const hair = bone('HairBack', spine, 0, .495, .005);
  const curl = bone('HairCurl', spine, .058, .49, .066);
  const head = new THREE.Group();
  head.name = 'FacialFeatures';
  headJoint.add(head);
  head.position.set(0, -1.393, -.021);
  spine.add(group);
  group.position.y = -.824;
  for (const [i, node] of nodes.entries()) {
    if (i <= 37 || (i >= 47 && i <= 50)) head.add(node);
    // The lower body is independent of the thorax pivot.
    if (i >= 57 && i <= 72) root.add(node);
  }
  root.updateMatrixWorld(true);
  const backChain = new THREE.Skeleton([headJoint, spine, hair]);
  const frontChain = new THREE.Skeleton([headJoint, spine, curl]);
  for (let i = 38; i <= 46; i++) fitStrand(nodes[i], backChain, false);
  for (let i = 51; i <= 52; i++) fitStrand(nodes[i], frontChain, true);
  const face = createFace(head);
  const bones = [base, spine, headJoint, hair, curl, ...arms.bones];
  let lag = 0, speed = 0;

  function update(p = {}, dt = 0) {
    const { breath = 0, sway = 0, pitch = 0, yaw = 0, roll = 0, reach = 0, carry = 0 } = p;
    spine.position.y = breath * .0029;
    spine.rotation.set(.013 * breath + .086 * reach, .078 * reach - .046 * carry, sway - .042 * reach);
    headJoint.rotation.set(pitch, yaw, roll, 'YXZ');
    // Substeps keep the same damping with a 12 Hz desktop cap and a 60 Hz preview.
    const target = clamp(-.35 * roll + .19 * yaw - .12 * sway, -.085, .085);
    for (let t = Math.min(dt, .125); t > 0; t -= 1 / 120) {
      const h = Math.min(t, 1 / 120);
      speed += ((target - lag) * 78 - 10.2 * speed) * h;
      lag += speed * h;
    }
    hair.rotation.set(.08 * pitch - .009 * breath, .17 * yaw, lag + .15 * roll);
    curl.rotation.set(-.06 * pitch - .003 * breath, .1 * yaw, -.54 * lag);
    arms.update(p);
    face.update(p);
    root.updateMatrixWorld(true);
  }
  update();
  return { root, update, arms, face, bones };
}
