"""Audit the fitting body before placing any garments over it."""
import json,numpy as np
from pathlib import Path
from scipy.sparse.csgraph import connected_components
from scipy.sparse import coo_matrix
perf=Path(__file__).resolve().parent
out=perf.parents[1]
form=json.loads((perf.parent/'rig/form10-classic.json').read_text(encoding='utf8'))
[o]=[p for p in form['parts'] if p['anatomy']]
p=np.array(o['points'])*1000
f=np.array(o['faces'])
edges=np.concatenate([f[:,[0,1]],f[:,[1,2]],f[:,[2,0]]])
eid=np.repeat(np.arange(3),len(f));tid=np.tile(np.arange(len(f)),3)
e,firsts,inv,n=np.unique(np.sort(edges,axis=1),axis=0,return_index=True,return_counts=True,return_inverse=True)
inv=inv.ravel()
m=coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),shape=(len(p),)*2)
count,labels=connected_components(m,directed=False)
marked=np.bincount(inv,weights=np.sign(edges[:,0]-edges[:,1]))
open=e[n==1]
bdry=coo_matrix((np.ones(len(open)),tuple(open.T)),shape=(len(p),)*2)
_,group=connected_components(bdry,directed=False)
loop=[]
for k in np.unique(group[open]):
    at=p[group==k];loop.append([len(at),*np.round(at.mean(axis=0),3).tolist()])
u,v,w=p[f].transpose((1,0,2))
norm=np.cross(v-u,w-u)
areas=np.linalg.norm(norm,axis=1)
norm/=np.maximum(areas[:,None],1e-12)
paired=tid[np.argsort(inv,kind='stable')[np.repeat(n==2,n)]].reshape(-1,2)
angles=np.arccos(np.clip(np.sum(norm[paired[:,0]]*norm[paired[:,1]],axis=1),-1,1))*180/np.pi
amount=np.zeros(len(p))
for key,entries in o['weights'].items():
 for value,ids in entries.items():amount[ids]+=float(value)
assert abs(amount-1).max()<1e-5
outcome={'part':o['name'],'vertices':len(p),'triangles':len(f),'components':count,
'boundaryLoops_vertices_centroidXYZmm':loop,'duplicateDirectedEdges':int(np.sum(abs(marked)>1)),'nonmanifoldEdges':int((n>2).sum()),
'degenerateTriangles':int((areas<=1e-8).sum()),'minArea_mm2':round(float(areas.min()*.5),6),
'meanDihedralDegrees':round(float(angles.mean()),4),'anglesOver120':int((angles>120).sum()),'weightError':abs(amount-1).max()}
print(outcome)
(out/'audit/BodyTopology.json').write_text(json.dumps(outcome,indent=2))
for i in np.argsort(angles)[-6:]:
 print(round(angles[i],2),np.round(p[f[paired[i,0]]].mean(axis=0),2))
assert count==1 and len(loop)==3 and not np.any(n>2) and not np.any(abs(marked)>1)
