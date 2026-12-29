// Millimetres relative to ankle XZ, with the sole at y=0.
import * as T from 'three';
export function boots(legs){
 for(const [side,ankle] of Object.entries(legs.feet)){
   const sign=side==='R'?-1:1;
   function leather(name,rings){
     const pos=[],idx=[],m=32;
     rings.forEach(([y,w,back,toe,tilt=0,dip=0],i)=>{
       for(let j=0;j<m;j++){
         const theta=2*Math.PI*j/m,c=Math.cos(theta),s=Math.sin(theta);
         const x=s*w*(1+.09*c),z=(back+toe+(toe-back)*c)/2;
         pos.push(x*.001,(y-74+tilt*sign*s-dip*Math.max(c,0)**6)*.001,z*.001);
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
   leather('Boot_heel',[[0,24,-42,5],[3,26,-44,7],[24,29,-45,14]]);
   leather('Boot_sole',[[0,30,48,119],[5,35,28,128],[13,36,15,129],[19,34,-44,128],[23,34,-46,125]]);
   leather('Boot_upper',[[21,34,-45,125],[31,35,-44,123],[39,34,-44,113],[44,33,-44,91],[56,32,-43,54],[68,31,-42,39],[89,29,-38,33],[104,27,-29,28],[111,22,-21,20]]);
   leather('Boot_cuff',[[86,30,-38,34,6],[96,36,-42,39,8,10],[109,36,-43,39,9,12],[151,34,-40,35,10,26],[160,32,-38,33,10,26],[158,24,-27,23,10,26]]);
   leather('Boot_welt',[[19,35,-46,129],[22,35,-46,129]]);
 }
}
