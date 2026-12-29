'use strict';

// Private, optional GLB interchange. Run "node export.cjs [lite|lab] [--check]".
// --check performs the entire round trip in memory without writing a GLB.
const fs = require('node:fs');
const { join, dirname } = require('node:path');
const { createHash } = require('node:crypto');
const assert = require('node:assert/strict');
const { buildSync } = require('esbuild');

const args = process.argv.slice(2);
const level = args.filter(arg => arg !== '--check');
assert(level.length <= 1 && ['lite', 'lab'].includes(level[0] || 'lite'),
  'Usage: node export.cjs [lite|lab] [--check]');
const quality = level[0] === 'lab' ? 'Lab' : 'Lite';
const pack = join(__dirname, '../../art-review/Amadeus-Kurisu');
const source = 'mesh/Kurisu-' + quality + '.glb';
const destination = join(__dirname, 'runtime', 'Kurisu-Rig-' + quality + '.glb');

// The binary, texture-free exporter only uses readAsArrayBuffer. Its
// onloadend callback is installed synchronously after the call to read.
globalThis.FileReader ??= class {
  async readAsArrayBuffer(blob) {
    this.result = await blob.arrayBuffer();
    this.onloadend();
  }
};

// Bundle loader, model and exporter together to use a single Three instance.
const threeDir = dirname(dirname(require.resolve('three')));
const deps = require('./package.json');
assert.equal(require(join(threeDir, 'package.json')).version, deps.dependencies.three);
assert.equal(require('esbuild/package.json').version, deps.devDependencies.esbuild);
const bundle = buildSync({
  stdin: {
    resolveDir: __dirname,
    contents: `
      export { rigModel } from './src/rig.js';
      export { Skeleton, Vector3 } from 'three';
      export { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
      export { GLTFExporter } from 'three/addons/exporters/GLTFExporter.js';
    `,
  },
  nodePaths: [dirname(threeDir)],
  format: 'cjs', platform: 'node', bundle: true, write: false,
}).outputFiles[0].text;
const api = { exports: {} };
new Function('module', 'exports', 'require', bundle)(api, api.exports, require);
const { rigModel, Skeleton, Vector3, GLTFLoader, GLTFExporter } = api.exports;

function collect(root, test) {
  const result = [];
  root.traverse(node => { if (test(node)) result.push(node); });
  return result;
}

// glTF only identifies joints through skins. The runtime's compact palettes
// omit rigid attachments such as wrists. Preserve them on import and make
// Pelvis, not a strand's first influence, the common root of the joint tree.
function prepare({ root, bones }) {
  root.updateMatrixWorld(true);
  assert.equal(bones[0].name, 'Pelvis');
  assert.equal(new Set(bones.map(b => b.name)).size, bones.length, 'Duplicate joint name');
  assert.deepEqual(new Set(collect(bones[0], n => n.isBone)), new Set(bones));
  const rest = new Skeleton(bones);
  const skins = collect(root, n => n.isSkinnedMesh);
  const remapped = new Set();
  for (const mesh of skins) {
    const { skinIndex: index, skinWeight: weight } = mesh.geometry.attributes;
    assert(!remapped.has(index), 'Shared mutable joint indices on ' + mesh.name);
    remapped.add(index);
    const palette = mesh.skeleton.bones.map(b => bones.indexOf(b));
    assert(palette.every(i => i >= 0), 'Unknown bone in ' + mesh.name);
    // Preserve the original bind space even if the initial IK pose has a
    // slightly bent knee. The exporter will multiply these by identity.
    const inverses = rest.boneInverses.slice();
    palette.forEach((joint, i) => {
      inverses[joint] = mesh.skeleton.boneInverses[i].clone().multiply(mesh.bindMatrix);
    });
    for (let i = 0; i < index.array.length; i++) {
      const joint = palette[index.array[i]];
      assert(joint !== undefined, 'Unknown joint index in ' + mesh.name);
      index.array[i] = joint;
      // A residual such as 1 - a - b can miss zero by one float ULP.
      // Reject actual invalid blends before GLTFLoader can normalize them.
      const w = weight.array[i];
      assert(w >= -1e-7 && w <= 1 + 1e-7, 'Invalid blend in ' + mesh.name);
      weight.array[i] = Math.max(0, Math.min(1, w));
    }
    // The skirt and sleeves must not inherit the spine a second time.
    root.add(mesh);
    mesh.position.set(0, 0, 0);
    mesh.quaternion.identity();
    mesh.scale.setScalar(1);
    mesh.updateMatrix();
    mesh.bind(new Skeleton(bones, inverses), mesh.bindMatrix.identity());
  }
  // glTF 2.0 does not encode Object3D.visible. The only hidden part is a
  // collapsed mouth strip with zero area, which is safe to draw at rest.
  for (const node of collect(root, n => !n.visible)) {
    assert.equal(node.userData.sourceName, 'Mouth interior');
    node.userData.visibleAtRest = false;
  }
}

function validate(root) {
  root.updateMatrixWorld(true);
  const bones = [], targets = [], skinned = [];
  let meshes = 0, vertices = 0, weighted = 0;
  root.traverse(node => {
    assert(node.matrixWorld.elements.every(Number.isFinite) &&
      Math.abs(node.matrixWorld.determinant()) > 1e-8, 'Bad transform on ' + node.name);
    if (node.isBone) bones.push(node.name);
    if (!node.isMesh) return;
    meshes++;
    const geometry = node.geometry;
    const { position, skinWeight, skinIndex } = geometry.attributes;
    assert(position.array.every(Number.isFinite), 'Invalid position in ' + node.name);
    vertices += position.count;
    if (node.morphTargetInfluences?.length) {
      const deltas = geometry.morphAttributes.position;
      const weights = node.morphTargetInfluences;
      assert.equal(weights.length, deltas.length);
      assert(weights.every(v => v >= 0 && v <= 1), 'Invalid morph weight on ' + node.name);
      for (const attr of deltas) {
        assert(attr.count === position.count && attr.array.every(Number.isFinite),
          'Invalid morph shape on ' + node.name);
      }
      targets.push([node.morphTargetDictionary, [...weights]]);
    }
    if (!node.isSkinnedMesh) return;
    skinned.push(node.name);
    assert.equal(skinWeight.count, position.count);
    assert.equal(skinIndex.count, position.count);
    assert.equal(skinWeight.itemSize, 4);
    assert.equal(skinIndex.itemSize, 4);
    assert(node.skeleton.boneInverses.every(m => m.elements.every(Number.isFinite) &&
      Math.abs(m.determinant()) > 1e-8), 'Invalid inverse bind matrix');
    for (let i = 0; i < position.count; i++) {
      let sum = 0;
      for (let j = 0; j < 4; j++) {
        const w = skinWeight.getComponent(i, j), k = skinIndex.getComponent(i, j);
        assert(w >= 0 && w <= 1 && Number.isInteger(k) && node.skeleton.bones[k]?.isBone,
          'Invalid joint or weight in ' + node.name);
        sum += w;
      }
      assert(Math.abs(sum - 1) < 1e-5, 'Unnormalized skin weight in ' + node.name);
    }
    weighted += position.count;
  });
  return { meshes, vertices, bones: bones.sort(), targets, skinned: skinned.sort(), weighted };
}

// Check the actual JSON, since the Three loader ignores skin.skeleton and
// can silently prefer a node's weight override to the mesh's initial values.
function checkJSON({ nodes, skins, meshes }, bones) {
  const pelvis = nodes.findIndex(n => n.name === 'Pelvis');
  const descendants = new Set([pelvis]);
  for (const id of descendants) for (const child of nodes[id].children ?? []) descendants.add(child);
  for (const skin of skins) {
    assert.equal(skin.skeleton, pelvis, 'Invalid glTF skeleton root');
    assert(skin.joints.every(id => descendants.has(id)), 'Joint outside Pelvis hierarchy');
    assert.deepEqual(skin.joints.map(id => nodes[id].name), bones.map(b => b.name));
  }
  for (const node of nodes) {
    if (node.mesh === undefined) continue;
    const mesh = meshes[node.mesh];
    for (const w of [mesh.weights, node.weights]) {
      if (!w) continue;
      assert(w.every(x => Number.isFinite(x) && x >= 0 && x <= 1), 'Invalid GLB weight ' + node.name);
      assert(mesh.primitives.every(p => p.targets?.length === w.length), 'GLB weight count ' + node.name);
    }
  }
}

// Snapshot actual world vertices, including rigidly attached shoes and every
// primitive of the coat. Comparing local buffers misses parent-transform bugs.
function capture(meshes) {
  const v = new Vector3(), rest = new Vector3();
  const points = meshes.map(m => {
    const xyz = new Float32Array(m.geometry.attributes.position.count * 3);
    for (let i = 0; i < xyz.length / 3; i++) {
      m.getVertexPosition(i, v).applyMatrix4(m.matrixWorld).toArray(xyz, 3 * i);
    }
    return xyz;
  });
  return (current = meshes) => {
    assert.equal(current.length, points.length);
    let distance = 0;
    current.forEach((m, k) => {
      const xyz = points[k];
      assert.equal(m.geometry.attributes.position.count * 3, xyz.length);
      for (let i = 0; i < xyz.length / 3; i++) {
        m.getVertexPosition(i, v).applyMatrix4(m.matrixWorld);
        distance = Math.max(distance, v.distanceTo(rest.fromArray(xyz, i * 3)));
      }
    });
    assert(Number.isFinite(distance), 'Invalid posed vertex');
    return distance;
  };
}

function checkHair(root) {
  const mm = {};
  for (const name of ['HairBack', 'HairCurl']) {
    const joint = root.getObjectByName(name);
    assert(joint?.isBone, 'Missing ' + name);
    const moves = capture(collect(root, n => n.isSkinnedMesh));
    const original = joint.quaternion.clone();
    joint.rotateX(0.14);
    root.updateMatrixWorld(true);
    mm[name] = Math.round(moves() * 1000);
    assert(mm[name] > 1, 'No vertex responds to ' + name);
    joint.quaternion.copy(original);
    root.updateMatrixWorld(true);
  }
  return mm;
}

function checkLegs(root, feet) {
  if (!feet) return;
  const mm = {};
  const hems = collect(root, n => n.isSkinnedMesh && n.name.startsWith('Body_Coat'));
  assert(hems.length, 'Missing skinned coat hem');
  for (const side of ['R', 'L']) {
    const hip = root.getObjectByName('Hip_' + side);
    const knee = root.getObjectByName('Knee_' + side);
    const ankle = root.getObjectByName(feet[side].name);
    assert(hip?.isBone && knee?.isBone && ankle?.isBone && ankle.name === 'Ankle_' + side);
    assert(knee.parent === hip && ankle.parent === knee, 'Broken leg chain ' + side);
    const leg = root.getObjectByName('Body_Stocking_' + side);
    const sole = root.getObjectByName('Body_Slipper_sole_' + side);
    const foot = root.getObjectByName('Body_Stocking_foot_' + side);
    assert(leg?.isSkinnedMesh && sole?.isMesh && foot?.isMesh, 'Missing leg or footwear ' + side);
    const legDelta = capture([leg]), soleDelta = capture([sole]), footDelta = capture([foot]);
    const hemDelta = capture(hems);
    const opposite = capture([root.getObjectByName('Body_Slipper_sole_' + (side === 'R' ? 'L' : 'R'))]);
    const saved = [hip, knee, ankle].map(b => b.quaternion.clone());
    hip.rotateX(0.17);
    root.updateMatrixWorld(true);
    const hem = hemDelta();
    assert(hem > 0.0001, 'No hem influence from ' + hip.name);
    knee.rotateX(-0.10);
    root.updateMatrixWorld(true);
    const stocking = legDelta(), shoe = soleDelta();
    assert(stocking > 0.03 && shoe > 0.03 && footDelta() > 0.03, 'Detached leg or shoe ' + side);
    const turn = capture([sole]);
    ankle.rotateX(0.15);
    root.updateMatrixWorld(true);
    assert(turn() > 0.005, 'Sole does not follow ankle ' + side);
    assert(opposite() < 1e-5, 'Opposite foot moved with ' + hip.name);
    [hip, knee, ankle].forEach((b, i) => b.quaternion.copy(saved[i]));
    root.updateMatrixWorld(true);
    assert(Math.max(soleDelta(), legDelta(), hemDelta(), footDelta()) < 1e-5, 'Leg reset failed');
    mm[side] = { stocking: Math.round(stocking * 1000), sole: Math.round(shoe * 1000),
      hem: Math.round(hem * 1000) };
  }
  return mm;
}

function checkPose(root) {
  const inside = collect(root, n => n.userData.sourceName === 'Mouth interior')[0];
  assert(inside?.userData.visibleAtRest === false);
  const { position } = inside.geometry.attributes;
  const a = new Vector3(), b = new Vector3();
  for (let i = 0; i < position.count; i += 2) {
    assert(a.fromBufferAttribute(position, i).equals(b.fromBufferAttribute(position, i + 1)),
      'Mouth strip must be closed at rest');
  }
  inside.morphTargetInfluences[inside.morphTargetDictionary.aa] = 1;
  let gap = 0;
  for (let i = 0; i < position.count; i += 2) {
    gap = Math.max(gap, inside.getVertexPosition(i, a).distanceTo(inside.getVertexPosition(i + 1, b)));
  }
  assert(gap > 0.003, 'Mouth morph did not open');
  inside.morphTargetInfluences.fill(0);
  const movement = {};
  for (const side of ['R', 'L']) {
    const shoulder = root.getObjectByName('Shoulder_' + side);
    const elbow = root.getObjectByName('Elbow_' + side);
    const wrist = root.getObjectByName('Wrist_' + side);
    const sleeve = root.getObjectByName('Body_Sleeve_' + side);
    assert(shoulder?.isBone && elbow?.isBone && wrist?.isBone && sleeve?.isSkinnedMesh);
    assert(elbow.parent === shoulder && wrist.parent === elbow, 'Broken arm chain ' + side);
    const rest = wrist.getWorldPosition(new Vector3());
    const original = shoulder.quaternion.clone();
    shoulder.rotateZ(side === 'R' ? -0.25 : 0.25);
    root.updateMatrixWorld(true);
    assert(wrist.getWorldPosition(a).distanceTo(rest) > 0.05);
    const base = sleeve.geometry.attributes.position;
    let distance = 0;
    for (let i = 0; i < base.count; i++) {
      sleeve.getVertexPosition(i, a).applyMatrix4(sleeve.matrixWorld);
      distance = Math.max(distance, a.distanceTo(b.fromBufferAttribute(base, i)));
    }
    assert(distance > 0.05 && distance < 0.20, 'Invalid sleeve motion ' + side);
    movement[side] = Math.round(distance * 1000);
    shoulder.quaternion.copy(original);
    root.updateMatrixWorld(true);
  }
  return movement;
}

async function main() {
  const bytes = fs.readFileSync(join(pack, source));
  const manifest = JSON.parse(fs.readFileSync(join(pack, 'manifest.json'), 'utf8'));
  assert.equal(createHash('sha256').update(bytes).digest('hex'),
    manifest.files.find(entry => entry.path === source)?.sha256, 'Source mesh hash mismatch');
  const loader = new GLTFLoader();
  const model = rigModel(await loader.parseAsync(
    bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength), ''));
  model.root.updateMatrixWorld(true);
  const bindDelta = capture(collect(model.root, n => n.isSkinnedMesh));
  prepare(model);
  const before = validate(model.root);
  assert(before.targets.length > 0 && before.targets.length === model.face.morphs.length);
  const data = await new GLTFExporter().parseAsync(model.root, {
    binary: true, onlyVisible: false, trs: true,
  });
  const imported = await loader.parseAsync(data, '');
  checkJSON(imported.parser.json, model.bones);
  const after = validate(imported.scene);
  assert.deepEqual(after, before, 'Model properties changed during the GLB round trip');
  assert(!collect(imported.scene, n => !n.visible).length);
  assert.equal(imported.animations.length, 0);
  const bindErrorMM = bindDelta(collect(imported.scene, n => n.isSkinnedMesh)) * 1000;
  assert(bindErrorMM < 0.01, 'Rest pose changed by ' + bindErrorMM + ' mm');
  const sleeveMotionMM = checkPose(imported.scene);
  const hairMotionMM = checkHair(imported.scene);
  const legMotionMM = checkLegs(imported.scene, model.legs?.feet);
  const checkOnly = args.includes('--check');
  if (!checkOnly) {
    fs.mkdirSync(dirname(destination), { recursive: true });
    fs.writeFileSync(destination, Buffer.from(data));
  }
  console.log(JSON.stringify({
    output: checkOnly ? null : destination, quality, bytes: data.byteLength,
    meshes: after.meshes, vertices: after.vertices, bones: after.bones.length,
    skinnedMeshes: after.skinned.length, weightedVertices: after.weighted,
    morphMeshes: after.targets.length, bindErrorMM, sleeveMotionMM, hairMotionMM, legMotionMM,
  }));
}

main().catch(error => { console.error(error); process.exitCode = 1; });
