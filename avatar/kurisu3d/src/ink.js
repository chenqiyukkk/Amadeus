import * as THREE from 'three';

// All shading is evaluated directly on the GLB surfaces. The artwork has no
// complete UV atlas. Use bind-space coordinates for stable bands and blush.
const vertex = `
#include <common>
#include <morphtarget_pars_vertex>
#include <skinning_pars_vertex>
varying vec3 surface;
varying vec3 local;
uniform float expansion;
void main() {
  #include <beginnormal_vertex>
  #include <morphnormal_vertex>
  #include <skinbase_vertex>
  #include <skinnormal_vertex>
  #include <begin_vertex>
  #include <morphtarget_vertex>
  #include <skinning_vertex>
  local = position;
  surface = normalize(normalMatrix * objectNormal);
  vec4 viewPos = modelViewMatrix * vec4(transformed,1.);
  viewPos.xyz += surface * expansion;
  gl_Position = projectionMatrix * viewPos;
}`;
const fragment = `
varying vec3 surface;
varying vec3 local;
uniform vec3 pigment;
uniform float kind;
uniform float expansion;
float band(float x, float a, float b) { return smoothstep(a,b,x); }
float blob(vec2 d) { return exp(-dot(d,d)); }
void main(){
  if(expansion>0.0) {
    gl_FragColor=vec4(pigment,1.);
    return;
  }
  vec3 n = normalize(surface);
  if(!gl_FrontFacing) n = -n;
  vec3 L = normalize(vec3(-.78,.72,.64));
  float light = dot(n,L);
  float edge = 1.0-clamp(n.z,0.,1.);
  float key = band(light,.046,.115);
  float stripe = band(light,.57,.78);
  vec3 lit = vec3(.958,.935,.971);
  vec3 shadow = vec3(.617,.646,.802);
  vec3 col = pigment;
  if (kind < .5) {
    // Unlit inks, eyes, teeth and highlights. Keep the violet iris ramp.
    gl_FragColor = vec4(col,1.);
    return;
  } else if (kind < 1.5) {
    // Skin. Retain a quiet forehead and a warm, diffused cheek transition.
    float keySkin = band(light,-.57,-.13);
    float shape = local.y > 1.37 ? 1. : 0.;
    float chin = (1.-band(local.y,1.374,1.406)) * band(local.y,1.32,1.35);
    float underBangs = shape*band(local.y,1.45,1.52)*band(local.z,.035,.086);
    col *= mix(vec3(.83,.724,.81),vec3(1.039,.99,.995),keySkin);
    col *= 1.-.145*chin-.11*underBangs;
    vec2 cheek = (vec2(abs(local.x),local.y)-vec2(.044,1.439))/vec2(.021,.009);
    col = mix(col,vec3(1.,.46,.49),.13*blob(cheek));
    col += vec3(.024,.012,.001)*stripe;
  } else if (kind < 2.5) {
    // Hair: chestnut local colour, warm sunlight and a narrow blue bounce.
    float t = .68*key+.32*band(light,-.66,.78);
    col = mix(pigment*vec3(.54,.50,.76),pigment*vec3(1.13,1.015,1.115),t);
    float y = local.y + .60*local.x*local.x + .003*sin(99.*local.x+local.y*18.);
    float shine = (1.-band(abs(y-1.534),.001,.009)) * band(light,.09,.53);
    float strand = .42 + .58*smoothstep(-.28,.24,sin(local.x*625.+local.y*111.));
    col += vec3(.14,.063,.042) * strand * shine;
    col += vec3(.067,.024,.025)*stripe;
    col *= 1. - .18*(1.-band(local.y,1.,1.385));
    col += vec3(.12,.033,.018)*edge*edge;
    col *= 1.-.08*band(local.y,1.56,1.60);
  } else {
    // The shirt and coat share a cool shadow family. Tights and the tie keep
    // their deeper local colours. The lower hem recedes into the room light.
    vec3 shade = mix(shadow,lit,.55*key+.45*band(light,-.24,.86));
    float bounce = band(n.y,-1.,.02);
    col *= shade * (.93+.07*bounce);
    col += vec3(.045,.023,.012)*stripe;
    if(kind<3.5){
      col *= mix(vec3(.72,.75,.90),vec3(1.),band(local.y,.4,1.38));
      col *= mix(vec3(1.),vec3(.77,.75,.89),band(local.y,1.29,1.37));
      float placket=band(local.z,.07,.10)*(1.-band(local.y,1.14,1.19));
      float pleat=blob(vec2((local.x-.015)/.020,(local.y-.931)/.21));
      col *= 1.-placket*.095*pleat;
      // Contact shadow at the lower fold and underneath the lapels.
      vec2 q=vec2(abs(local.x),local.y);
      float seam=q.x-.072-(q.y-1.27)*.54;
      float area=band(q.y,1.155,1.18)*(1.-band(q.y,1.26,1.28))*band(local.z,.034,.063);
      col*=1.-.15*area*exp(-abs(seam)*87.);
      col*=1.-.12*blob((q-vec2(.05,1.296))/vec2(.025,.012))*band(local.z,.033,.06);
    }
  }
  float rim = band(edge,.47,.92);
  vec3 rimColor = mix(vec3(1.,.61,.29),vec3(.36,.52,1.),band(n.x,-.5,.45));
  col += rimColor * rim * (.225+.235*max(0.,n.y));
  col *= 1.-.25*band(edge,.87,.99);
  gl_FragColor=vec4(clamp(col,0.,1.),1.);
}`;

function family(name) {
  if (/Piping|Stitching|Buttons_shadow/.test(name)) return 0;
  if (/^(Alabaster|Ear shade|Body_Skin|Body_Nails)/.test(name)) return 1;
  if (/^(Chestnut|Russet|Glaze)/.test(name)) return 2;
  if (/^Body_(Coat|Fold|Shirt|Button|Piping|Stitching)/.test(name)) return 3;
  if (/^Body_/.test(name)) return 4;
  return 0;
}
function material(color, kind, expansion = 0) {
  return new THREE.ShaderMaterial({
    vertexShader: vertex, fragmentShader: fragment,
    uniforms: {
      pigment: { value: color.clone().convertLinearToSRGB() },
      kind: { value: kind }, expansion: { value: expansion },
    },
    side: expansion ? THREE.BackSide : THREE.DoubleSide,
    toneMapped: false,
  });
}

export function stylize(root) {
  const cache = new Map(), ink = new Map(), solids = [];
  root.traverse(node => { if (node.isMesh && node.material.isMeshStandardMaterial) solids.push(node); });
  for (const mesh of solids) {
    const original = mesh.material;
    const kind = family(original.name);
    if (!cache.has(original)) {
      const shader = material(original.color, kind);
      shader.name = original.name;
      cache.set(original, shader);
    }
    mesh.material = cache.get(original);
    if (!kind || /Nails|Stitch|Button|Piping|Ear shade|Fold|Slipper/.test(original.name)) continue;
    const width = kind === 2 ? .00102 : kind === 1 ? .00081 : .00089;
    if (!ink.has(kind)) {
      ink.set(kind, material(new THREE.Color(kind === 2 ? 0x2b1525 : kind === 1 ? 0x612f3d : 0x29223c), kind, width));
    }
    const hull = mesh.isSkinnedMesh ?
      new THREE.SkinnedMesh(mesh.geometry, ink.get(kind)) : new THREE.Mesh(mesh.geometry, ink.get(kind));
    if (mesh.isSkinnedMesh) {
      hull.bind(mesh.skeleton, mesh.bindMatrix);
      hull.frustumCulled = false;
    }
    hull.name = 'Outline';
    hull.morphTargetInfluences = mesh.morphTargetInfluences;
    mesh.add(hull);
  }
}
