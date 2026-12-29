import * as THREE from 'three';

const vec = (x, y, z) => new THREE.Vector3(x, y, z);
const identity = new THREE.Quaternion();
const smooth = THREE.MathUtils.smoothstep;
const unit = value => THREE.MathUtils.clamp(value || 0, 0, 1);
const palmSocket = vec(.034, -.040, -.007);

// Rest landmarks in model space (metres). Both GLBs share these sections.
// Each entry gives the knuckle, middle joint, distal joint, then open-hand spread.
const digits = [
  ['Thumb',  [-.149, .826, -.021], [-.141, .805, -.017], null,                  -.72],
  ['Index',  [-.155, .797, -.020], [-.154, .778, -.024], [-.151, .765, -.027], -.48],
  ['Middle', [-.159, .797, -.031], [-.159, .775, -.035], [-.157, .761, -.039], -.32],
  ['Ring',   [-.160, .797, -.042], [-.161, .777, -.046], [-.160, .764, -.050], -.16],
  ['Little', [-.161, .799, -.052], [-.161, .784, -.055], [-.160, .775, -.057],  .03],
];

// Solve the two-link reach only when constructing key poses. Interpolate local
// rotations during playback, keeping the same upper/lower arm lengths throughout.
function pose(shoulder, elbow, wrist, target, fingers, normal, pole) {
  const y = fingers.normalize().negate();
  const z = normal.cross(y).normalize();
  const x = y.clone().cross(z);
  const hand = new THREE.Quaternion().setFromRotationMatrix(new THREE.Matrix4().makeBasis(x, y, z));
  const goal = target.sub(palmSocket.clone().applyQuaternion(hand));
  const line = goal.clone().sub(shoulder);
  const d = line.length();
  line.normalize();
  const upper = elbow.clone().sub(shoulder), lower = wrist.clone().sub(elbow);
  const along = (upper.lengthSq() - lower.lengthSq() + d * d) / (2 * d);
  const bend = Math.sqrt(Math.max(0, upper.lengthSq() - along * along));
  pole.addScaledVector(line, -pole.dot(line)).normalize();
  const joint = shoulder.clone().addScaledVector(line, along).addScaledVector(pole, bend);
  const a = new THREE.Quaternion().setFromUnitVectors(upper.normalize(), joint.clone().sub(shoulder).normalize());
  const b = new THREE.Quaternion().setFromUnitVectors(
    lower.normalize(), goal.sub(joint).normalize().applyQuaternion(a.clone().invert()),
  );
  const c = a.clone().multiply(b).invert().multiply(hand);
  return [a, b, c];
}

// Preserve materials and primitive transforms, including multi-primitive groups.
// The shader consumes normalized influences and the original model-space artwork.
function skin(root, node, skeleton, weights) {
  const pieces = [];
  node.traverse(part => { if (part.isMesh) pieces.push(part); });
  const inverse = root.matrixWorld.clone().invert();
  for (const part of pieces) {
    const mesh = new THREE.SkinnedMesh();
    THREE.Mesh.prototype.copy.call(mesh, part, false);
    mesh.geometry = part.geometry.clone();
    const positions = mesh.geometry.getAttribute('position');
    const indices = new Uint16Array(positions.count * 4);
    const values = new Float32Array(positions.count * 4);
    const transform = inverse.clone().multiply(part.matrixWorld);
    const point = vec();
    for (let i = 0; i < positions.count; i++) {
      const h = point.fromBufferAttribute(positions, i).applyMatrix4(transform).y;
      const [first, second, t] = weights(h);
      indices[i * 4] = first;
      indices[i * 4 + 1] = second;
      values[i * 4] = 1 - t;
      values[i * 4 + 1] = t;
    }
    mesh.geometry.setAttribute('skinIndex', new THREE.BufferAttribute(indices, 4));
    mesh.geometry.setAttribute('skinWeight', new THREE.BufferAttribute(values, 4));
    mesh.bind(skeleton, part.matrixWorld);
    // Rest bounds no longer contain the waved hand.
    mesh.frustumCulled = false;
    part.parent.add(mesh);
    if (part.children.length) mesh.add(...part.children.slice());
    part.removeFromParent();
  }
}

export function createArms(group) {
  const nodes = new Map(group.children.map(node => [node.userData.sourceName, node]));
  const bones = [];
  const joint = (name, parent, position) => {
    const bone = new THREE.Bone();
    bone.name = name;
    bone.position.copy(position);
    parent.add(bone);
    bones.push(bone);
    return bone;
  };
  const anchor = joint('CoatAnchor', group, vec());
  function arm(side) {
    const right = side === 'R';
    const sign = right ? -1 : 1;
    const part = name => nodes.get('Body_' + name + '_' + side);
    const s = vec(sign * .116, 1.280, -.016);
    const e = vec(sign * .126, 1.064, -.028);
    const w = vec(sign * .156, right ? .834 : .852, -.030);
    const shoulder = joint('Shoulder_' + side, anchor, s);
    const elbow = joint('Elbow_' + side, shoulder, e.clone().sub(s));
    const wrist = joint('Wrist_' + side, elbow, w.clone().sub(e));
    const fold = joint('SleeveFold_' + side, shoulder, elbow.position);
    // Keep nail meshes on the distal phalanges. The left arm counterbalances
    // gestures with a relaxed hand, so it only needs rigid finger attachments.
    const fingers = digits.map(([name, base, mid, end, spread]) => {
      const start = vec(...base);
      if (!right) { start.x *= -1; start.y += .007; }
      const knuckle = joint(name + '_' + side, wrist, start.sub(w));
      const hinge = right && joint(name + 'IP_R', knuckle, vec(...mid).sub(vec(...base)));
      const tip = right && end && joint(name + 'DIP_R', hinge, vec(...end).sub(vec(...mid)));
      return { name, knuckle, hinge, tip, spread, mid, end };
    });
    group.updateWorldMatrix(true, true);
    const skeleton = new THREE.Skeleton([anchor, shoulder, fold, elbow]);
    // Pin the cap to the coat. Half-angle support keeps volume at a bent elbow.
    skin(group, part('Sleeve'), skeleton, h => {
      if (h > 1.19) return [1, 0, smooth(h, 1.222, 1.305)];
      if (h > e.y) return [2, 1, smooth(h, e.y, e.y + .058)];
      return [3, 2, smooth(h, e.y - .058, e.y)];
    });
    elbow.attach(part('Sleeve_hem'));
    elbow.attach(part('Cuff'));
    wrist.attach(part('Palm'));
    for (const { name, knuckle, hinge, tip, mid, end } of fingers) {
      if (!right) {
        knuckle.attach(part(name));
      } else {
        // A narrow joint blend leaves the shafts rigid while curling around an item.
        const phalanges = new THREE.Skeleton(tip ? [knuckle, hinge, tip] : [knuckle, hinge]);
        skin(group, part(name), phalanges, h => {
          if (end && h < (mid[1] + end[1]) / 2)
            return [2, 1, smooth(h, end[1] - .004, end[1] + .004)];
          return [1, 0, smooth(h, mid[1] - .005, mid[1] + .005)];
        });
      }
      if (name !== 'Thumb') (tip || knuckle).attach(part('Nail_' + name));
    }
    return { s, e, w, shoulder, elbow, wrist, fold, fingers };
  }

  const right = arm('R'), left = arm('L');
  const grip = new THREE.Object3D();
  grip.name = 'Grip_R';
  grip.position.copy(palmSocket);
  right.wrist.add(grip);
  const { s, e, w } = right;
  const raised = pose(s, e, w, vec(-.29, 1.415, .115), vec(0, 1, .05), vec(0, 0, 1), vec(-.6, -1.1, .22));
  const extended = pose(s, e, w, vec(-.32, 1, .26), vec(-.2, -.58, .93), vec(.9, -.15, .05), vec(-.3, -.8, -.3));
  const held = pose(s, e, w, vec(-.07, 1.21, .18), vec(.83, .65, .33), vec(.55, -.3, -.95), vec(-.5, -.8, -.1));
  const chain = [right.shoulder, right.elbow, right.wrist];
  const temp = new THREE.Quaternion();

  function update(p) {
    const reach = unit(p.reach), carry = unit(p.carry), grasp = unit(p.grasp);
    const pick = Math.min(1, reach + carry);
    const lift = unit(p.lift) * (1 - pick);
    const wave = THREE.MathUtils.clamp(p.wave || 0, -1, 1) * lift;
    for (let i = 0; i < chain.length; i++) {
      const q = chain[i].quaternion.slerpQuaternions(identity, raised[i], lift);
      if (pick) q.slerp(temp.slerpQuaternions(extended[i], held[i], carry / (reach + carry)), pick);
    }
    right.elbow.rotateZ(wave * .074);
    right.wrist.rotateX(wave * .34);
    right.fold.quaternion.slerpQuaternions(identity, right.elbow.quaternion, .5);
    const counter = lift + pick;
    left.shoulder.rotation.set(.042 * counter, 0, .053 * counter);
    left.elbow.rotation.x = -.075 * counter;
    left.fold.rotation.x = left.elbow.rotation.x / 2;
    const open = (lift + .32 * pick) * (1 - grasp);
    for (const finger of right.fingers) {
      const { knuckle, hinge, tip, spread } = finger;
      const thumb = !tip;
      // The pinky wraps farther than the index; the thumb opposes them.
      const curl = .47 + spread;
      knuckle.rotation.set(spread * open + (thumb ? -.075 : -.18) * grasp,
        thumb ? -.23 * grasp : 0, (thumb ? .46 : .14 + .32 * curl) * grasp - .075 * open);
      hinge.rotation.z = (thumb ? .28 : .79 + .68 * curl) * grasp - .08 * open;
      if (tip) tip.rotation.z = (.36 + .35 * curl) * grasp - .07 * open;
    }
  }
  return { update, grip, bones };
}
