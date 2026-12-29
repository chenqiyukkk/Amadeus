'use strict';

// Run with node tests/rig.cjs. Bundle the source and its real loader together
// in memory, so tests and the imported modules use a single copy of Three.
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { dirname, join } = require('node:path');
const { createHash } = require('node:crypto');
const { compileFunction } = require('node:vm');
const { buildSync } = require('esbuild');

const pack = join(__dirname, '../../../art-review/Amadeus-Kurisu');
const manifest = JSON.parse(readFileSync(join(pack, 'manifest.json'), 'utf8'));
const threeDir = dirname(dirname(require.resolve('three')));
const { outputFiles } = buildSync({
  stdin: {
    resolveDir: __dirname,
    contents: `
      export { Vector3, Group, Box3 } from 'three';
      export { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
      export { createArms } from '../src/arms.js';
      export { createFace } from '../src/face.js';
    `,
  },
  nodePaths: [dirname(threeDir)],
  bundle: true, write: false, format: 'cjs', platform: 'node',
});
const fixture = { exports: {} };
compileFunction(outputFiles[0].text, ['module', 'exports', 'require'])(fixture, fixture.exports, require);
const { Vector3, Group, Box3, GLTFLoader, createArms, createFace } = fixture.exports;

function close(value, expected, tolerance, what) {
  assert.ok(Math.abs(value - expected) <= tolerance, what + ': ' + value + ' vs ' + expected);
}

// getVertexPosition applies both morphs and skinning, unlike reading the base
// position buffer or checking only the animation controller's input values.
function inspect(mesh, center) {
  const count = mesh.geometry.attributes.position.count;
  const point = new Vector3(), box = new Box3(), xyz = new Float32Array(count * 3);
  let gap = Infinity;
  for (let i = 0; i < count; i++) {
    mesh.getVertexPosition(i, point).applyMatrix4(mesh.matrixWorld);
    point.toArray(xyz, i * 3);
    box.expandByPoint(point);
    if (center) gap = Math.min(gap, point.distanceTo(center));
  }
  assert.ok(xyz.every(Number.isFinite), 'invalid vertices in ' + mesh.name);
  return { xyz, gap, center: box.getCenter(new Vector3()), size: box.getSize(new Vector3()) };
}

function checkWeights(mesh) {
  const { position, skinIndex, skinWeight } = mesh.geometry.attributes;
  assert.equal(skinIndex.count, position.count);
  assert.equal(skinWeight.count, position.count);
  let mixed = 0;
  for (let i = 0; i < position.count; i++) {
    let sum = 0;
    for (let j = 0; j < 4; j++) {
      const w = skinWeight.getComponent(i, j);
      assert.ok(w >= 0 && w <= 1);
      assert.ok(skinIndex.getComponent(i, j) < mesh.skeleton.bones.length);
      sum += w;
      if (w > .01 && w < .99) mixed++;
    }
    close(sum, 1, 1e-6, mesh.name + ' skin weights');
  }
  assert.ok(mixed > 0, 'missing joint blends in ' + mesh.name);
}

async function check(level) {
  const file = 'mesh/Kurisu-' + level + '.glb';
  const bytes = readFileSync(join(pack, file));
  assert.equal(createHash('sha256').update(bytes).digest('hex'),
    manifest.files.find(f => f.path === file)?.sha256, 'source model changed: ' + file);
  const { scene } = await new GLTFLoader().parseAsync(
    bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength), '');
  assert.equal(scene.children.length, 145);
  for (const node of scene.children) node.userData.sourceName = node.userData.name;
  const arms = createArms(scene);
  const head = new Group();
  for (const node of [...scene.children]) {
    if (node.userData.sourceName && !node.userData.sourceName.startsWith('Body_')) head.add(node);
  }
  scene.add(head);
  const face = createFace(head);
  const parts = new Map();
  scene.traverse(node => parts.set(node.userData.sourceName || node.name, node));
  const named = name => {
    const node = parts.get(name);
    assert.ok(node, 'missing ' + name);
    return node;
  };
  const skins = [];
  scene.traverse(node => { if (node.isSkinnedMesh) skins.push(node); });
  assert.equal(skins.length, 7);
  skins.forEach(checkWeights);
  assert.ok(arms.bones.every(b => b.isBone));
  assert.equal(arms.grip.parent.name, 'Wrist_R');
  for (const side of ['R', 'L']) {
    assert.equal(named('Wrist_' + side).parent.name, 'Elbow_' + side);
    assert.equal(named('Elbow_' + side).parent.name, 'Shoulder_' + side);
    assert.ok(named('Body_Sleeve_' + side).isSkinnedMesh);
    assert.equal(named('Body_Palm_' + side).parent.name, 'Wrist_' + side);
  }
  for (const m of face.morphs) {
    assert.ok(m.geometry.morphTargetsRelative);
    for (const target of m.geometry.morphAttributes.position) {
      assert.equal(target.count, m.geometry.attributes.position.count);
      assert.ok(target.array.every(Number.isFinite), m.name + ' invalid morph ' + target.name);
    }
  }
  function apply(p) {
    face.update(p);
    arms.update(p);
    scene.updateMatrixWorld(true);
    for (const m of skins) {
      m.skeleton.update();
      assert.ok(m.skeleton.boneMatrices.every(Number.isFinite));
    }
    for (const m of face.morphs) {
      const w = m.morphTargetInfluences;
      assert.ok(w.every(x => x >= -1e-7 && x <= 1.000001), m.name + ' invalid expression weight');
      assert.ok(w.reduce((s, x) => s + x, 0) <= 1.000001);
    }
    return arms.grip.getWorldPosition(new Vector3());
  }

  const idle = apply({});
  const tracked = [...skins, ...face.morphs, named('Body_Palm_R'), named('Body_Cuff_R')];
  const rest = new Map(tracked.map(m => [m, { ...inspect(m), visible: m.visible }]));
  for (const m of skins) {
    const base = m.geometry.attributes.position.array;
    assert.ok(rest.get(m).xyz.every((v, i) => Math.abs(v - base[i]) < 1e-6),
      m.name + ' differs from original mesh in the bind pose');
  }
  const inside = named('Mouth interior'), jaw = head.children.find(n => n.userData.sourceName?.startsWith('Face'));
  assert.equal(inside.visible, false);
  let height = Infinity;
  for (const blink of [0, 1 / 3, 2 / 3, 1]) {
    apply({ blink });
    const next = inspect(named('Eye white')).size.y;
    assert.ok(next < height, 'eye aperture should narrow at each lid key');
    height = next;
    for (const m of named('Iris').children) inspect(m);
  }
  apply({ blink: .55, gazeX: .6, gazeY: -.8, thinking: .7, listening: .3, mouth: .4, round: .3 });
  face.morphs.forEach(m => inspect(m));
  apply({ blink: 1, thinking: 1 });
  for (const suffix of ['', '.001']) {
    for (const name of ['Eye white', 'Pupil', 'Limbus']) assert.equal(named(name + suffix).visible, false);
    const iris = named('Iris' + suffix);
    assert.ok(iris.children.length > 1 && iris.children.every(m => !m.visible), 'all iris primitives must close');
    const line = named('Lash line' + suffix);
    assert.ok(inspect(line).center.y < rest.get(line).center.y - .004);
    const brow = named('Brow' + suffix);
    assert.ok(inspect(brow).center.distanceTo(rest.get(brow).center) > .0005);
  }
  apply({ gazeX: 1, mouth: 1, listening: 1 });
  assert.ok(inside.visible);
  const aa = inspect(inside).size;
  assert.ok(aa.y > .009 && inspect(jaw).center.y < rest.get(jaw).center.y - .0005);
  for (const suffix of ['', '.001']) {
    const pupil = named('Pupil' + suffix), brow = named('Brow' + suffix);
    assert.ok(pupil.visible && inspect(pupil).center.x > rest.get(pupil).center.x + .003);
    assert.ok(inspect(brow).center.y > rest.get(brow).center.y + .001);
  }
  apply({ mouth: 1, round: 1 });
  const oh = inspect(inside).size;
  assert.ok(oh.x < aa.x * .8 && oh.y > aa.y, 'rounded vowel must narrow and open');

  const lift = apply({ lift: 1 });
  assert.ok(lift.distanceTo(new Vector3(-.29, 1.415, .115)) < .001);
  const sleeve = named('Body_Sleeve_R');
  assert.ok(inspect(sleeve).center.y > rest.get(sleeve).center.y + .08);
  const a = apply({ lift: 1, wave: -1 }), wrist = named('Wrist_R').quaternion.clone();
  const b = apply({ lift: 1, wave: 1 });
  assert.ok(Math.abs(a.x - b.x) > .04 && wrist.angleTo(named('Wrist_R').quaternion) > .5);
  const reach = apply({ reach: 1 });
  assert.ok(reach.distanceTo(new Vector3(-.32, 1, .26)) < .001);
  const digits = ['Thumb', 'Index', 'Middle', 'Ring', 'Little'];
  const open = digits.map(d => inspect(named('Body_' + d + '_R'), reach).gap);
  apply({ reach: 1, grasp: 1 });
  const gaps = digits.map((d, i) => {
    const gap = inspect(named('Body_' + d + '_R'), reach).gap;
    assert.ok(gap < open[i] && gap > .015 && gap < .03, d + ' grip clearance: ' + gap);
    if (i) assert.equal(named('Body_Nail_' + d + '_R').parent.name, d + 'DIP_R');
    return Math.round(gap * 10000) / 10;
  });
  for (let i = 0; i <= 10; i++) {
    const point = apply({ reach: 1 - i / 10, carry: i / 10, grasp: 1 });
    assert.ok(point.z > .15 && point.x < 0, 'keep item in front of coat');
    if (i === 10) assert.ok(point.distanceTo(new Vector3(-.07, 1.21, .18)) < .001);
  }
  assert.ok(apply({}).distanceTo(idle) < 1e-7);
  for (const [m, before] of rest) {
    assert.equal(m.visible, before.visible);
    const after = inspect(m).xyz;
    assert.ok(after.every((v, i) => Math.abs(v - before.xyz[i]) < 1e-6), m.name + ' did not reset');
  }
  console.log('PASS', level, { bones: arms.bones.length, skins: skins.length, morphMeshes: face.morphs.length, gripGapMm: gaps });
}

(async () => {
  for (const level of ['Lite', 'Lab']) await check(level);
})().catch(error => { console.error(error); process.exitCode = 1; });
