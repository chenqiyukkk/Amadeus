import * as T from 'three';

// From each actual pose, generate a local orthographic hair depth map.
// The head and its strands are never replaced by a camera-facing sprite.
// The map follows the neck, so the contact edge remains stable when walking.
export function fringePass(scene,camera,actor,joint,renderer,vs,params) {
  const dim=832,span=.380;
  const target=new T.WebGLRenderTarget(dim,dim,{minFilter:T.NearestFilter,magFilter:T.NearestFilter});
  target.depthTexture=new T.DepthTexture(dim,dim,T.UnsignedIntType);
  const ortho=new T.OrthographicCamera(-span/2,span/2,span/2,-span/2,camera.near,camera.far);
  ortho.position.copy(camera.position);
  ortho.layers.set(2);
  const cast=[];
  for(const o of actor.children){
     const u=o.material.uniforms,kind=u.form.value;
     if(u.stroke.value!==0||!(kind===1||kind===2||kind===3||kind===5))continue;
     const mat=new T.ShaderMaterial({uniforms:u,vertexShader:vs,fragmentShader:'void main(){ gl_FragColor=vec4(0.); }',colorWrite:false,side:T.DoubleSide});
     cast.push({o,ink:o.material,mat});o.layers.enable(2);
  }
  const p=new T.Vector3();
  return (sample,ppu)=>{
    joint.getWorldPosition(p);p.y+=.088;
    ortho.position.x=p.x;ortho.position.y=p.y;
    params.shadowFrame.value.set(1/(sample*ppu*span),.5+(camera.left-p.x)/span,.5+(camera.bottom-p.y)/span,1/span);
    const previous=renderer.getRenderTarget();
    try{
       cast.forEach(c=>{c.o.material=c.mat});
       renderer.setRenderTarget(target);
       renderer.render(scene,ortho);
    }finally{
       renderer.setRenderTarget(previous);
       cast.forEach(c=>{c.o.material=c.ink});
    }
    params.hairDepth.value=target.depthTexture;
  };
}
