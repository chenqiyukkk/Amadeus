// Millimetres relative to ankle XZ, with the sole at y=0.
import * as T from 'three';
export function boots(legs,classic=false){
 for(const [side,ankle] of Object.entries(legs.feet)){
   const sign=side==='R'?-1:1;
   function leather(name,rings){
     const pos=[],idx=[],m=44;
     rings.forEach(([y,w,back,toe,tilt=0,dip=0],i)=>{
       for(let j=0;j<m;j++){
         const theta=2*Math.PI*j/m,c=Math.cos(theta),s=Math.sin(theta);
         const dx=s*w*(1+.09*c),dz=(back+toe+(toe-back)*c)/2;
         const roll=classic?0:1.3*s*s*(1-T.MathUtils.smoothstep(y,4.,11.))+.8*Math.max(0,c)**4;
         const twist=classic?0:-sign*.087;
         const x=dx*Math.cos(twist)+dz*Math.sin(twist),z=dz*Math.cos(twist)-dx*Math.sin(twist);
         pos.push(x*.001,(y-74+roll+tilt*sign*s-dip*Math.max(c,0)**6)*.001,z*.001);
         const a=i*m+j,b=i*m+(j+1)%m;
         if(i)idx.push(a-m,b-m,a,a,b-m,b);
       }
     });
     const end=pos.length/3-m;
     for(let i=1;i<m-1;i++)idx.push(0,i+1,i,end,end+i,end+i+1);
     const geo=new T.BufferGeometry();
     geo.setAttribute('position',new T.Float32BufferAttribute(pos,3));geo.setIndex(idx);geo.computeVertexNormals();
     const obj=new T.Mesh(geo,new T.MeshBasicMaterial());obj.name=obj.material.name=name;
     ankle.add(obj);
   }
   if(classic){
     leather('Boot_heel',[[0,28,-48,6],[4,30,-49,6],[18,30,-48,13],[22,31,-48,20]]);
     leather('Boot_sole',[[0,28,50,125],[3,33,40,130],[9,35,22,131],[12,35,-48,130],[18,34,-48,127]]);
     leather('Boot_upper',[[16,34,-46,128],[23,35,-47,126],[34,34,-47,119],[48,32,-45,98],
        [65,30,-41,64],[84,27,-36,48],[102,27,-34,39],[119,28,-33,37],[132,28,-31,34]]);
     leather('Boot_cuff',[[99,30,-36,37,3,10],[114,33,-38,41,4,13],[146,32,-37,39,6,17],
        [164,35,-41,44,6,22],[171,36,-42,43,6,27],[174,32,-37,39,6,27]]);
     leather('Boot_welt',[[10,35,-47,126],[13,36,-48,131],[16,35,-48,130]]);
     continue;
   }
   // The house shoe has an exposed stocking at the heel. Give the
   // black instep its own mesh, blending into the cuff at ankle height.
   leather('Boot_sole',[[0,23,-39,124],[2.3,28,-43,129],[5,31,-45,130],[8,31,-44,130],[10,29,-41,128]]);
   leather('Boot_upper',[[9,18,-31,105],[16,22,-31,113],[23,22,-30,101],[33,21,-26,67],
        [42,20,-23,43],[52,19,-21,29],[65,17,-19,21],[71,17,-19,17]]);
   leather('Boot_cuff',[[21,17,-26,24],[40,19,-23,27],[58,19,-22,22],[73,18,-20,19],
        [87,17,-18,16],[94,13,-16,14]]);
   leather('Boot_vamp',[[7,30,21,128],[10,33,18,131],[15,34,18,131],[23,35,17,129],
        [33,35,17,122],[40,34,18,114],[47,32,20,103],[52,29,23,89],[57,24,28,75],
        [60,17,33,63],[61,10,38,56],[61.4,4,43,52]]);
   leather('Boot_welt',[[5,30,-45,130],[8,32,-45,131],[11,30,-42,128],[12,25,-39,119]]);
 }
}
