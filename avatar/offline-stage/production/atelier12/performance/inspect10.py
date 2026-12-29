"""Read the saved .blend file, inspect shared geometry in all 5 layers and exercise the foot & neckline keys in memory."""
import bpy,json,hashlib,os
import numpy as np
from pathlib import Path
sc=bpy.context.scene
scene=Path(bpy.data.filepath)
dst=Path(__file__).resolve().parents[2]/'audit'
base=scene.parent
spec=json.loads((base/'audit'/'BlenderFit.json').read_text(encoding='utf8'))
turn=scene.stem.startswith('Atelier')
assert sc.frame_start==1 and sc.frame_end==(720 if turn else 450)
assert sc.render.fps==(60 if turn else 30)
assert sc.render.fps_base==1
arm=bpy.data.objects['Atelier 11 | Rig']
assert len(arm.pose.bones)==84
ident=spec['independentBody']
form=bpy.data.objects[ident]
assert len(form.data.vertices)==30103
geos=[o for o in sc.objects if o.get('Atelier')=='11']
assert len(geos)==sum(v['newMeshes'] for v in spec['wardrobe'].values())
assert all(any(mod.type=='ARMATURE' and mod.object==arm for mod in o.modifiers) for o in geos)
assert all(o.parent==arm for o in geos)
heads=[o for o in sc.objects if o.type=='MESH' and o.parent==bpy.data.objects['Neck • pivot']]
assert len(heads)==89 and all(len(m.data.shape_keys.key_blocks)==78 for m in heads)
art=[img for img in bpy.data.images if img.name.startswith('11 | ')]
assert len(art)==160,(len(art),art[:3])
assert len(bpy.data.images)==249 and not len(bpy.data.libraries)
assert not [n for n in bpy.utils.blend_paths(packed=False) if n]
for img in bpy.data.images:
    uri=img.filepath.replace(chr(92),'/')
    assert uri.startswith('//production/rig/'),uri
    assert img.packed_files[0].filepath.replace(chr(92),'/')==uri,img.name
    assert img.packed_file and len(img.packed_file.data)>0,img.name
    assert hashlib.sha256(img.packed_file.data).digest()==hashlib.sha256(Path(bpy.path.abspath(img.filepath)).read_bytes()).digest(),img.name
def coords(o,dep):
    m=o.evaluated_get(dep).data
    data=np.empty(len(m.vertices)*3,dtype='f')
    m.vertices.foreach_get('co',data)
    assert np.isfinite(data).all()
    return data.reshape((-1,3))
T=[1,91,181,271,361,451,541,631,720] if turn else [1,44,61,79,94,157,230,302,372,411,450]
tested={};ref={}
for k,lab in enumerate(['classic','shirt','labcoat','winter','Fitting']):
    layer=sc.view_layers[k]
    assert layer.name==spec['viewLayers'][k]
    bpy.context.window.view_layer=layer
    parts=[obj for obj in layer.objects if obj.get('Atelier')=='11']
    assert all(o.name in layer.objects for o in heads)
    assert len([o for o in layer.objects if o.type=='ARMATURE'])==1
    names=set(o['Pattern'] for o in parts)
    assert (ident in names)==(k==4)
    assert ('Oxford' in names)==(k!=4)
    if k<4:
        assert len(parts)==spec['wardrobe'][lab]['identified']-1
        assert {o.get('Fitting') for o in parts}=={'Shared',lab}
        assert set(spec['shared'])-{ident}<=names
    else:
        assert all(n==ident or n.startswith('Body_') for n in names)
    report={'partsInView':len(parts),'frames':T,'testedMeshes':0,'sameSharedGeometry':0}
    for f in T:
        sc.frame_set(f)
        layer.update()
        dep=bpy.context.evaluated_depsgraph_get()
        for obj in parts:
            v=coords(obj,dep)
            assert len(v)==len(obj.data.vertices),obj.name
            report['testedMeshes']+=1
            if obj['Pattern'] in spec['shared'] and obj!=form:
                h=hashlib.sha256(v.tobytes()).hexdigest()
                name=(f,obj['Pattern'])
                if name in ref:
                    assert ref[name]==h,name
                    report['sameSharedGeometry']+=1
                else:ref[name]=h
    tested[lab]=report
    print(lab,report,flush=True)
sc.frame_set(1)
def evaluate():
    bpy.context.view_layer.update()
    return coords(form,bpy.context.evaluated_depsgraph_get())
flat=evaluate()
shape=form.data.shape_keys.key_blocks
assert shape['Flat foot'].value==1 and shape['Fitting collar'].value==1
shape['Flat foot'].value=0
shoe=evaluate()
shape['Fitting collar'].value=0
socket=evaluate()
footDiff=np.linalg.norm(flat-shoe,axis=1)>0.000001
neckDiff=np.linalg.norm(socket-shoe,axis=1)>0.000001
assert footDiff.any() and neckDiff.any()
assert not (footDiff&neckDiff).any()
assert np.max(flat[footDiff,2])<.30 and np.min(flat[neckDiff,2])>1.18
shape['Fitting collar'].value=1
shape['Flat foot'].value=1
assert np.allclose(evaluate(),flat,atol=1e-6)
report=dict(source=scene.name,layers=tested,rigBones=len(arm.pose.bones),meshes=len(geos),portraitMeshes=len(heads),
    packedSwatchesChecked=len(art),packed09HeadTextures=len(bpy.data.images)-len(art),footChangedVertices=int(footDiff.sum()),collarChangedVertices=int(neckDiff.sum()),
    restoreKeys=True,scope='Independent view-layer and deformation checks on reopened files. All changes are in memory only.')
(dst/('Inspection-'+scene.stem+'.json')).write_text(json.dumps(report,indent=2))
print('OK',scene.name,footDiff.sum(),neckDiff.sum())
