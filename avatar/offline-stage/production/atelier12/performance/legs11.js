import * as THREE from 'three';

const v = (x, y, z) => new THREE.Vector3(x, y, z);
const smooth = THREE.MathUtils.smoothstep;
const bind = new THREE.Matrix4();

// Atelier 11 • pelvis +78 mm, knee +84 mm. Ankles stay on the original shoe lasts.
// The left slipper is about 20 mm ahead of the right one in the authored pose.
const rest = {
  R: [v(-.061, .878, .013), v(-.071, .545, .001), v(-.067, .074, -.013)],
  L: [v( .057, .878, .013), v( .067, .545, .015), v( .063, .074,  .007)],
};

function joint(name, parent, offset) {
  const bone = new THREE.Bone();
  bone.name = name;
  bone.position.copy(offset);
  parent.add(bone);
  return bone;
}

// The coat shell and its facing have separate glTF primitives. Preserve the
// geometry's original model-space coordinates and assign the same field to
// both surfaces, the piping and the attached trim.
function fit(node, skeleton, field) {
  const parts = [];
  node.traverse(part => { if (part.isMesh) parts.push(part); });
  for (const part of parts) {
    const geometry = part.geometry.clone();
    const p = geometry.attributes.position;
    const indices = new Uint16Array(p.count * 4);
    const weights = new Float32Array(p.count * 4);
    for (let i = 0; i < p.count; i++) {
      const j = i * 4;
      indices[j + 1] = 1;
      indices[j + 2] = 2;
      indices[j + 3] = 3;
      field(weights, j, p.getX(i), p.getY(i), p.getZ(i));
    }
    geometry.setAttribute('skinIndex', new THREE.BufferAttribute(indices, 4));
    geometry.setAttribute('skinWeight', new THREE.BufferAttribute(weights, 4));
    const mesh = new THREE.SkinnedMesh(geometry, part.material);
    mesh.name = part.name;
    mesh.userData = { ...part.userData };
    mesh.frustumCulled = false;
    part.parent.add(mesh);
    mesh.bind(skeleton, bind);
    part.removeFromParent();
  }
}

function stocking(weights, j, x, y) {
  const pelvis = smooth(y, .730, .812);
  const thigh = smooth(y, .414, .508);
  const shoe = 1 - smooth(y, .065, .116);
  weights[j] = pelvis;
  weights[j + 1] = thigh - pelvis;
  weights[j + 2] = 1 - thigh - shoe;
  weights[j + 3] = shoe;
}

function coat(weights, j, x, y, z) {
  // Above the pockets the entire garment still follows the spine. The closed
  // front of the coat needs more clearance at a bent knee than the back does.
  const chest = smooth(y, .765, .989);
  const panel = (1 - smooth(y, .614, .785)) * (.55 + .39 * smooth(z, -.085, .075));
  const left = smooth(x, -.074, .074);
  weights[j] = 1 - chest - panel;
  weights[j + 1] = chest;
  weights[j + 2] = panel * (1 - left);
  weights[j + 3] = panel * left;
}

function chain(base, side) {
  const [h, k, a] = rest[side];
  const upper = k.clone().sub(h), lower = a.clone().sub(k);
  const hip = joint('Hip_' + side, base, h.clone().sub(base.position));
  const knee = joint('Knee_' + side, hip, upper);
  const ankle = joint('Ankle_' + side, knee, lower);
  const u = upper.length(), l = lower.length();
  const thigh = upper.clone().normalize(), shin = lower.clone().normalize();
  const axis = a.clone().sub(h).normalize();
  const originalPole = upper.clone().addScaledVector(axis, -upper.dot(axis)).normalize();
  const target = v(), pole = v(), bend = v(), calf = v();
  const orientation = new THREE.Euler(0, 0, 0, 'YXZ');
  const inverse = new THREE.Quaternion();
  const outward = side === 'R' ? -.10 : .10;

  function solve(goal, inverseBase) {
    if (!goal) {
      hip.quaternion.identity();
      knee.quaternion.identity();
      ankle.quaternion.identity();
      knee.position.copy(upper);
      ankle.position.copy(lower);
      return;
    }
    // Targets are already in root space. Never rotate them by the world's
    // walking heading again. The pelvis is the only parent to compensate.
    target.set(goal.x, goal.y, goal.z);
    const stride = target.distanceTo(a);
    target.sub(base.position).applyQuaternion(inverseBase).sub(hip.position);
    const d = Math.max(1e-7, target.length());
    axis.copy(target).divideScalar(d);
    const yaw = goal.yaw || 0;
    pole.set(outward + Math.sin(.32 * yaw), 0, Math.cos(.32 * yaw));
    pole.applyQuaternion(inverseBase).lerp(originalPole, 1 - smooth(stride, 0, .035));
    pole.addScaledVector(axis, -pole.dot(axis)).normalize();

    // Analytic two-link IK. For a target just past full extension, share the
    // excess proportionally between segments rather than sliding a planted shoe.
    const stretch = Math.max(1, d / (u + l));
    const span = d / stretch;
    const along = (u * u - l * l + span * span) / (2 * span);
    const height = Math.sqrt(Math.max(0, u * u - along * along));
    bend.copy(axis).multiplyScalar(along).addScaledVector(pole, height);
    calf.copy(axis).multiplyScalar(span).sub(bend);
    knee.position.copy(upper).multiplyScalar(stretch);
    ankle.position.copy(lower).multiplyScalar(stretch);
    hip.quaternion.setFromUnitVectors(thigh, bend.normalize());
    inverse.copy(hip.quaternion).invert();
    knee.quaternion.setFromUnitVectors(shin, calf.normalize().applyQuaternion(inverse));
    inverse.multiplyQuaternions(hip.quaternion, knee.quaternion).invert().multiply(inverseBase);
    orientation.set(goal.pitch || 0, yaw, 0, 'YXZ');
    ankle.quaternion.setFromEuler(orientation).premultiply(inverse);
  }
  return { hip, knee, ankle, solve };
}

export function createLegs({ root, base, spine, nodes }) {
  const R = chain(base, 'R'), L = chain(base, 'L');
  const bones = [R.hip, R.knee, R.ankle, L.hip, L.knee, L.ankle];
  root.updateMatrixWorld(true);
  for (const [i, leg] of [R, L].entries()) {
    const palette = new THREE.Skeleton([base, leg.hip, leg.knee, leg.ankle]);
    fit(nodes[57 + i], palette, stocking);
    // The foot, sole, straps and decorative welts form one rigid shoe.
    for (let n = 59 + i; n <= 72; n += 2) leg.ankle.attach(nodes[n]);
  }
  const fabric = new THREE.Skeleton([base, spine, R.hip, L.hip]);
  for (const node of nodes) {
    const name = node.userData.sourceName;
    if (/^Body_(Pocket_|Coat_(shell|side_seam|back_seam|hem|placket_)|Button_(thread_|shadow_|eye_)?3)/.test(name)) {
      fit(node, fabric, coat);
    }
  }
  const inverseBase = new THREE.Quaternion();
  function update(w) {
    inverseBase.copy(base.quaternion).invert();
    R.solve(w?.R, inverseBase);
    L.solve(w?.L, inverseBase);
  }
  return { update, bones, feet: { R: R.ankle, L: L.ankle } };
}
