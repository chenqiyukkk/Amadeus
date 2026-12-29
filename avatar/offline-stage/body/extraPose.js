// Adapted from kurisu3d/src/arms.js. The palm normal is reversed for the left hand.
import * as THREE from 'three';

const vec = (x, y, z) => new THREE.Vector3(x, y, z);
const palmSocket = vec(.034, -.040, -.007);

// Solve the two-link reach only when constructing key poses. Interpolate local
// rotations during playback, keeping the same upper/lower arm lengths throughout.
export function pose(shoulder, elbow, wrist, target, fingers, normal, pole, side) {
  if(side==="L")normal.negate();
  const y = fingers.normalize().negate();
  const z = normal.cross(y).normalize();
  const x = y.clone().cross(z);
  const hand = new THREE.Quaternion().setFromRotationMatrix(new THREE.Matrix4().makeBasis(x, y, z));
  const socket = palmSocket.clone(); if(side==="L")socket.x *= -1;
  const goal = target.sub(socket.applyQuaternion(hand));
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


