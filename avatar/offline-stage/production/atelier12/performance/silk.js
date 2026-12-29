// Handle the knot, neck loop and blade together. Restore the underlying
// neutral geometry on release so order-independent renders are possible.
export function silkResponse(root) {
  const cloth=[],seen=new Set();
  root.traverseVisible(m=>{
    if(!m.isMesh||!(/^(Knot$|Tie loop |Silk blade$)/.test(m.name)))return;
    const p=m.geometry.attributes.position;
    if(seen.has(p))return;
    seen.add(p);
    cloth.push({p,pos:p.array.slice(),name:m.name});
  });
  let used=false;
  const s=(a,b,t)=>{const u=Math.max(0,Math.min(1,(t-a)/(b-a)));return u*u*(3-2*u)};
  return function update(id,t){
    const active=id==='adjust_tie'&&t>.255&&t<.906;
    if(!active&&!used)return;
    const pinch=active?s(.265,.358,t)*(1-s(.61,.745,t)):0;
    const grip=active?s(.264,.454,t)*(1-s(.454,.596,t))-.74*s(.479,.61,t)*(1-s(.61,.746,t)):0;
    const smooth=active?s(.298,.55,t)*(1-s(.706,.906,t)):0;
    const settle=active?s(.718,.764,t)*(1-s(.764,.87,t)):0;
    for(const {name,p,pos} of cloth){
      for(let i=0;i<pos.length;i+=3){
        const x=pos[i],y=pos[i+1],z=pos[i+2];
        const blade=name==='Silk blade',knot=name==='Knot';
        const w=knot?1:blade?s(1.21,1.283,y):1-s(1.30,1.342,y);
        const lower=blade?s(1.01,1.116,y)*(1-s(1.15,1.277,y)):0;
        const pull=.0064*grip+.0011*settle+.0009*pinch;
        p.array[i]=x*(1-(knot?.077:.028)*w*pinch)+w*(.0026*grip-.0007*pinch)-lower*.0028*smooth;
        p.array[i+1]=y+w*pull-.0039*lower*smooth+(knot?(.0013*pinch*x/.012):0);
        p.array[i+2]=z+w*.003*pinch+.0016*lower*smooth;
      }
      p.needsUpdate=true;
    }
    used=active;
  };
}