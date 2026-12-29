import * as THREE from 'three'

// Work in millimetres in the two Kurisu meshes' original local frame. The GLB
// and all deltas sent to Three remain in metres.
const { clamp, smoothstep, lerp } = THREE.MathUtils
const unit = v => clamp(Number.isFinite(v) ? v : 0, 0, 1)

// Build a small, temporary XY index of the actual front triangles. At the
// outside corner of an eye the face turns almost 1 mm in Z per mm in X.
// A flat translation of the eyeball would cut through the cheek on one side.
function faceDepth(geometry) {
  const p = geometry.attributes.position
  const indices = geometry.index?.array
  const cells = new Map()
  const cell = n => Math.floor(n / 4)
  for (let i = 0; i < (indices?.length ?? p.count); i += 3) {
    const a = indices?.[i] ?? i, b = indices?.[i + 1] ?? i + 1, c = indices?.[i + 2] ?? i + 2
    const z = p.getZ(a) * 1000, y = p.getY(a) * 1000
    if (z < 60 || y < 1380 || y > 1510) continue
    const x = p.getX(a) * 1000
    const bx = p.getX(b) * 1000, by = p.getY(b) * 1000
    const cx = p.getX(c) * 1000, cy = p.getY(c) * 1000
    const det = (bx - x) * (cy - y) - (by - y) * (cx - x)
    if (Math.abs(det) < 1e-8) continue
    const tri = {
      x, y, z, ux: (cy - y) / det, uy: (x - cx) / det,
      vx: (y - by) / det, vy: (bx - x) / det,
      uz: p.getZ(b) * 1000 - z, vz: p.getZ(c) * 1000 - z,
    }
    for (let j = cell(Math.min(y, by, cy)); j <= cell(Math.max(y, by, cy)); j++) {
      for (let k = cell(Math.min(x, bx, cx)); k <= cell(Math.max(x, bx, cx)); k++) {
        const id = j * 128 + k
        if (!cells.has(id)) cells.set(id, [])
        cells.get(id).push(tri)
      }
    }
  }
  return (x, y) => {
    const candidates = cells.get(cell(y) * 128 + cell(x))
    for (const t of candidates ?? []) {
      const dx = x - t.x, dy = y - t.y
      const u = t.ux * dx + t.uy * dy, v = t.vx * dx + t.vy * dy
      if (u >= -1e-6 && v >= -1e-6 && u + v <= 1.000001) return t.z + u * t.uz + v * t.vz
    }
    throw new Error('Kurisu face surface does not cover the requested feature')
  }
}

// Use the actual sclera edges, including the noticeably higher outer corner.
function aperture(geometry) {
  const columns = new Map()
  const p = geometry.attributes.position
  for (let i = 0; i < p.count; i++) {
    const x = Math.abs(p.getX(i)) * 1000, y = p.getY(i) * 1000
    const col = columns.get(x) ?? { x, top: y, bottom: y }
    col.top = Math.max(col.top, y)
    col.bottom = Math.min(col.bottom, y)
    columns.set(x, col)
  }
  const edge = [...columns.values()].sort((a, b) => a.x - b.x)
  return x => {
    const r = Math.abs(x)
    let i = 1
    while (i < edge.length - 1 && edge[i].x < r) i++
    const a = edge[i - 1], b = edge[i]
    const w = unit((r - a.x) / (b.x - a.x))
    return {
      top: lerp(a.top, b.top, w), bottom: lerp(a.bottom, b.bottom, w),
      shut: 1456.5 + 0.016 * (r - 34) ** 2 + 0.023 * (r - 34),
    }
  }
}

function shape(mesh, name, project) {
  const g = mesh.geometry, base = g.attributes.position
  const offsets = new Float32Array(base.count * 3)
  for (let i = 0; i < base.count; i++) {
    const x = base.getX(i) * 1000, y = base.getY(i) * 1000, z = base.getZ(i) * 1000
    const point = project(x, y, z, i)
    if (!point) continue
    offsets[3 * i] = (point[0] - x) / 1000
    offsets[3 * i + 1] = (point[1] - y) / 1000
    offsets[3 * i + 2] = (point[2] - z) / 1000
  }
  const attr = new THREE.BufferAttribute(offsets, 3)
  attr.name = name
  g.morphTargetsRelative = true
  ;(g.morphAttributes.position ??= []).push(attr)
}

const gaze = [[0, 0], [-1, 0], [1, 0], [0, -1], [0, 1]]
const depthOrder = { Limbus: 2.8, Iris: 3.45, Pupil: 4.05, Light: 4.65, Catch: 4.65 }

function irisShapes(mesh, name, depth, lid) {
  // Project the visible portion of each original eye layer into the narrowing
  // aperture. Intermediate keys let the lid pass OVER the pupil and glints.
  // All primitives of Iris share the same projection at their seam.
  for (let step = 0; step <= 3; step++) {
    const blink = step / 3
    for (const [gx, gy] of gaze) {
      shape(mesh, 'lid' + step + '_gaze' + gx + '_' + gy, (x, y) => {
        const tx = x + 3.7 * gx
        const { top, bottom, shut } = lid(tx)
        const lo = lerp(bottom + 0.25, shut, blink)
        const hi = lerp(top - 0.15, shut, blink)
        const ty = clamp(y + 2.25 * gy, lo, hi)
        return [tx, ty, depth(tx, ty) + depthOrder[name]]
      })
    }
  }
}

function lidShapes(mesh, name, depth, lid) {
  shape(mesh, 'blink', (x, y, z) => {
    const { top, shut } = lid(x)
    const r = Math.abs(x)
    let ty = shut
    if (name === 'Lash line') {
      ty += (y - top - 1.05 - 0.71 * Math.max(0, r - 58)) * 0.61
    } else if (name === 'Wing') {
      ty += (y - 1470) * 0.18 - 0.45
    } else if (name === 'Crease') {
      ty = y - 2.8 - 1.6 * Math.sin((r - 18) / 37 * Math.PI)
    } else if (name === 'Lower lid') {
      ty -= 0.65
    }
    return [x, ty, z + depth(x, ty) - depth(x, y)]
  })
}

function browShapes(mesh, depth) {
  for (const state of ['thinking', 'listening']) {
    shape(mesh, state, (x, y, z) => {
      const inner = 1 - smoothstep(Math.abs(x), 13, 57)
      const tx = x - (state === 'thinking' ? Math.sign(x) * 1.5 * inner : 0)
      const ty = y + (state === 'listening' ? 1.4 + 1.7 * inner
        : x < 0 ? 0.9 - 3.7 * inner : 1.1 + 3.2 * inner)
      return [tx, ty, z + depth(tx, ty) - depth(x, y)]
    })
  }
}

// The source mouth is a tapered, curved line. Keep it as the upper lip.
// Extend the two vowel shapes independently so rounded vowels can narrow
// horizontally without ever narrowing the resting mouth.
const lipX = t => -0.46 + 11.47 * t
const lipY = t => 1405.8 + 0.12 * t - 1.25 * t ** 4
function vowel(t, round) {
  const q = Math.sqrt(Math.max(0, 1 - t * t))
  const x = round ? -0.46 + 7.2 * t : lipX(t)
  const top = lipY(t) + (round ? 3.1 * q : 1.75 * q + 1.85 * t * t)
  const bottom = top - (round ? 13.4 * q : 10.7 * q ** 1.6)
  return { x, top, bottom }
}

function mouthShapes(mesh, depth) {
  for (const round of [false, true]) {
    shape(mesh, round ? 'oh' : 'aa', (x, y, z) => {
      const t = clamp((x + 0.46) / 11.47, -1, 1)
      const pose = vowel(t, round)
      const ty = y + pose.top - lipY(t)
      return [pose.x, ty, z + depth(pose.x, ty) - depth(x, y) + 0.35]
    })
  }
}

// Match both edges of the mouth at the corners. Keep the neutral shape in
// the interchange file and layer a small response only during interactions.
function smile(mesh, depth) {
  shape(mesh, 'smile', (x, y, z) => {
    const t = clamp((x + .46) / 11.47, -1, 1)
    const ty = y + 3.25 * t * t - .28 + .24 * t
    return [x, ty, z + depth(x, ty) - depth(x, y)]
  })
}

function mouthInterior(depth) {
  // Contiguous bands share a boundary instead of overlapping coplanar decals.
  // Duplicate edge colours give the incisors a clean cel-shaded silhouette.
  const bands = [
    [0, 1, 0x592235, 0x642239],
    [1, 2, 0xffe2d6, 0xfff3e6],
    [2, 3, 0x50182b, 0x81293d],
    [3, 4, 0xdb6872, 0xe5867f],
    [4, 5, 0x86303f, 0x682435],
  ]
  const points = [], colors = [], indices = [], samples = []
  const columns = 40
  for (const [a, b, upper, lower] of bands) {
    const start = samples.length
    for (let i = 0; i <= columns; i++) {
      const t = -Math.cos(i * Math.PI / columns)
      const x = lipX(t), y = lipY(t)
      for (const edge of [a, b]) {
        points.push(x / 1000, y / 1000, (depth(x, y) + 1.03) / 1000)
        colors.push(...new THREE.Color(edge === a ? upper : lower).toArray())
        samples.push({ t, edge })
      }
      if (i > 0) {
        const k = start + (i - 1) * 2
        indices.push(k, k + 1, k + 2, k + 1, k + 3, k + 2)
      }
    }
  }
  const geo = new THREE.BufferGeometry()
  geo.setAttribute('position', new THREE.Float32BufferAttribute(points, 3))
  geo.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3))
  geo.setIndex(indices)
  const inside = new THREE.Mesh(geo, new THREE.MeshBasicMaterial({
    vertexColors: true, side: THREE.DoubleSide, toneMapped: false,
  }))
  inside.name = 'Mouth interior'
  inside.userData.sourceName = inside.name
  for (const round of [false, true]) {
    shape(inside, round ? 'oh' : 'aa', (_, __, ___, i) => {
      const { t, edge } = samples[i]
      const { x, top, bottom } = vowel(t, round)
      const u = 1 - t * t
      const rows = [0, 0.045, 0.045 + (round ? 0.05 : 0.122) * u, 0.92 - 0.28 * u, 0.926, 1]
      const y = lerp(top, bottom, rows[edge])
      return [x, y, depth(x, y) + 1.03]
    })
  }
  return inside
}

export function createFace(head) {
  const parts = []
  for (const node of head.children) {
    const name = (node.userData.sourceName ?? node.name).replace(/\.001$/, '')
    node.traverse(mesh => { if (mesh.isMesh) parts.push({ name, mesh }) })
  }
  const skin = parts.find(part => part.name.startsWith('Face'))?.mesh
  const white = parts.find(part => part.name === 'Eye white')?.mesh
  if (!skin || !white) throw new Error('Kurisu face and sclera meshes are required')
  const depth = faceDepth(skin.geometry), lid = aperture(white.geometry)
  const morphs = [], irises = [], lids = [], brows = []
  const inside = mouthInterior(depth)
  head.add(inside)
  const lips = [inside]
  for (const { mesh, name } of parts) {
    if (mesh === skin) {
      shape(skin, 'jawOpen', (x, y, z) => {
        if (y > 1406 || z < 40) return
        const jaw = (1 - smoothstep(y, 1386, 1406)) * smoothstep(z, 40, 85)
        return [x, y - 2.5 * jaw, z - 0.7 * jaw]
      })
    } else if (Object.hasOwn(depthOrder, name)) {
      irisShapes(mesh, name, depth, lid)
      irises.push(mesh)
    } else if (['Eye white', 'Lash line', 'Wing', 'Crease', 'Lower lid'].includes(name)) {
      lidShapes(mesh, name, depth, lid)
      lids.push({ mesh, name })
    } else if (name === 'Brow') {
      browShapes(mesh, depth)
      brows.push(mesh)
    } else if (name === 'Mouth') {
      mouthShapes(mesh, depth)
      lips.push(mesh)
    } else continue
    morphs.push(mesh)
  }
  for (const mesh of lips) smile(mesh, depth)
  morphs.push(inside)
  for (const mesh of morphs) {
    mesh.updateMorphTargets()
    mesh.geometry.computeBoundingSphere()
  }

  function update(p = {}) {
    const blink = unit(p.blink), mouth = unit(p.mouth), round = unit(p.round)
    const thinking = unit(p.thinking), listening = unit(p.listening)
    const gx = clamp(p.gazeX || 0, -1, 1), gy = clamp(p.gazeY || 0, -1, 1)
    const norm = Math.max(1, Math.abs(gx) + Math.abs(gy))
    const wx = Math.abs(gx) / norm, wy = Math.abs(gy) / norm
    const step = Math.min(2, Math.floor(3 * blink)), blend = 3 * blink - step
    for (const mesh of irises) {
      const w = mesh.morphTargetInfluences
      w.fill(0)
      for (let k = 0; k <= 1; k++) {
        const index = (step + k) * gaze.length, scale = k ? blend : 1 - blend
        w[index] = (1 - wx - wy) * scale
        w[index + (gx < 0 ? 1 : 2)] = wx * scale
        w[index + (gy < 0 ? 3 : 4)] = wy * scale
      }
      mesh.visible = blink < 0.965
    }
    for (const { mesh, name } of lids) {
      mesh.morphTargetInfluences[0] = blink
      if (name === 'Eye white') mesh.visible = blink < 0.965
    }
    for (const mesh of brows) {
      mesh.morphTargetInfluences[0] = thinking
      mesh.morphTargetInfluences[1] = listening * (1 - thinking)
    }
    for (const mesh of lips) {
      mesh.morphTargetInfluences[0] = mouth * (1 - round)
      mesh.morphTargetInfluences[1] = mouth * round
      mesh.morphTargetInfluences[2] = unit(p.smile) * (1 - mouth * .85)
    }
    inside.visible = mouth > 0.035
    skin.morphTargetInfluences[0] = mouth
  }
  update()
  return { update, morphs }
}
