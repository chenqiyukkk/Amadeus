
// Applied only by retake11.cjs for the desktop motion bundle.
// Restore the independent wrist introduced by rigLeft before the ID-less
// gait pass. Its initial rotation in the base GLTF is the identity.
function installTransitions(model,wear){
 const solve=install10(model,wear)
 let hand
 return function(p){
  if(!p.id && p.targets && p.targets.mode!=='stance'){
    hand ||= model.root.getObjectByName('Wrist_L')
    hand.quaternion.identity()
    hand.updateMatrixWorld(true)
  }
  // Reuse the carry envelope on all transitions out of the same grip.
  // The hand IK and the animation curve remain specific to each action.
  const coat=(p.id==='return_file'||p.id==='store')?{...p,id:'offer'}:p
  solve(coat)
 }
}

