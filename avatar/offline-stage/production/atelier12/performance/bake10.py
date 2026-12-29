"""Bring the identical world-space performance into the inspection rig."""
import bpy,json,math
from pathlib import Path
from mathutils import Quaternion,Matrix,Vector
r=Path(__file__).resolve().parent
out=r.parents[1]
keys=json.loads((out/'audit/keys.json').read_text())
sc=bpy.context.scene
arm=next(o for o in sc.objects if o.type=='ARMATURE')
base=arm.parent
base.animation_data_clear()
base.rotation_euler=(0,0,0)
sc.frame_start=1
sc.frame_end=len(keys)
sc.render.resolution_y=1800;sc.render.resolution_x=1080
sc.camera.location.z=1.658-900/1064;sc.camera.data.ortho_scale=1800/1064
sc.render.fps=30
sc.render.fps_base=1
sc['Pose']='11 | 15s performance | frames 1 to 450 | inspection colours only'
sc['Render']='The film uses the offline anime shaders, hair dynamics and eye layers in performance.'
sc.timeline_markers.clear()
for start,label in [(0,"Rest"),(31,"Step turn"),(139,"Wave"),(196,"Tie"),(264,"Cross arms"),(346,"Reach"),(373,"Hold"),(390,"Offer")]:
    sc.timeline_markers.new(label,frame=start+1)
for i in [31+j for j in (11,27,40,53,65,78,94)]:
    sc.timeline_markers.new('Support %03d'%i,frame=i+1)
for pb in arm.pose.bones:
    pb.rotation_mode='QUATERNION'
    for c in pb.constraints:c.mute=True
def target(name,row):
    v=row['bones'][name]
    return Matrix.Translation(Vector(v[:3])) @ (Quaternion(v[3:7]).to_matrix() @ Matrix.Diagonal(Vector(v[7:10])) @ arm.data.bones[name].matrix_local.to_3x3()).to_4x4()
prev={}
for i,k in enumerate(keys):
    goals={b.name:target(b.name,k) for b in arm.data.bones}
    for b in arm.data.bones:
        rest=b.matrix_local.copy()
        if b.parent:rest=goals[b.parent.name] @ b.parent.matrix_local.inverted() @ rest
        pb=arm.pose.bones[b.name]
        change=rest.inverted() @ goals[b.name]
        q=change.to_quaternion()
        if b.name in prev and prev[b.name].dot(q)<0:q.negate()
        prev[b.name]=q.copy()
        pb.location=change.translation
        pb.rotation_quaternion=q
        pb.scale=change.to_scale()
        for chan in (('location','rotation_quaternion','scale') if 'Hinge' in b.name or b.name.startswith(('Patella_', 'Drape11_')) else ('location','rotation_quaternion')):
            pb.keyframe_insert(data_path=chan,frame=i+1,group=b.name)
a=arm.animation_data.action
a.name='11 | 15s | 6 steps and gestures'
for c in a.fcurves:
    for p in c.keyframe_points:p.interpolation='LINEAR'
# Re-sample the original view corrections with the measured optical angle.
# A single cyclic yaw is insufficient during asymmetric anticipation.
table={}
count=0
for shp in bpy.data.shape_keys:
    ani=shp.animation_data
    if not shp.users or not ani or not ani.action or not ani.action.name.startswith('View | '):continue
    for c in ani.action.fcurves:
        if c.data_path not in table:table[c.data_path]=[c.evaluate(1+2*k['head']) for k in keys]
        pts=c.keyframe_points
        pts.clear();pts.add(len(keys))
        pts.foreach_set('co',[x for i,y in enumerate(table[c.data_path]) for x in (i+1,y)])
        for pt in pts:pt.interpolation='LINEAR'
        c.update()
    count+=1
print('views',count,len(table))
assert count>0
# Transfer the pinch, release and sway of the moving necktie to the rig.
def ease(a,b,y):
    q=max(0.,min(1.,(y-a)/(b-a)))
    return q*q*(3-2*q)
def silk(ob):
    title=ob.get('Pattern')
    blade=title=='Silk blade'
    knot=title=='Knot'
    ob.shape_key_add(name='Basis',from_mix=False)
    shapes=[ob.shape_key_add(name=name,from_mix=False) for name in ['Pinch','Pull','Smooth','Settle','Swing']]
    for i,vert in enumerate(ob.data.vertices):
        x,nz,y=vert.co
        w=1 if knot else (ease(1.21,1.283,y) if blade else 1-ease(1.3,1.342,y))
        lower=ease(1.01,1.116,y)*(1-ease(1.15,1.277,y)) if blade else 0
        terms=[(-x*(.077 if knot else .028)*w-.0007*w,-.003*w,.0009*w+(.0013*x/.012 if knot else 0.)),
               (.0026*w,0.,.0064*w),(-.0028*lower,-.0016*lower,-.0039*lower),
               (0.,0.,.0011*w),(.01*(1-ease(.908,1.143,y)) if blade else 0,0.,0.)]
        for j,q in enumerate(terms):shapes[j].data[i].co=vert.co+Vector(q)
    for j,shape in enumerate(shapes):
        shape.slider_min=-3.;shape.slider_max=3.
        for i,k in enumerate(keys):
            shape.value=k['tie'][j]
            shape.keyframe_insert('value',frame=i+1)
    for curve in ob.data.shape_keys.animation_data.action.fcurves:
        for pt in curve.keyframe_points:pt.interpolation='LINEAR'
for ob in list(sc.objects):
    n=ob.get('Pattern','')
    if n in ['Silk blade','Knot'] or n.startswith('Tie loop '):silk(ob)
# Inspect heel and ball targets outside the wardrobe. Targets are baked guides.
grp=bpy.data.collections.new('11 | Support landmarks');grp.hide_render=True
sc.collection.children.link(grp)
for s in ('R','L'):
    for name,pin in [('Ball',.125),('Heel',-.048)]:
        ob=bpy.data.objects.new(name+'_'+s,None);grp.objects.link(ob)
        ob.empty_display_type='SPHERE';ob.empty_display_size=.007;ob.hide_render=True
        for i,k in enumerate(keys):
            val=k['bones']['Ankle_'+s]
            ob.location=Vector(val[:3])+Quaternion(val[3:7])@Vector((0,-pin,-.074))
            ob.keyframe_insert(data_path='location',frame=i+1)
# A rigid stand-in for the animated sealed letter. Millimetre coordinates.
def material(name,color):
    m=bpy.data.materials.new(name)
    m.diffuse_color=tuple(color)+(1.,)
    return m
paper=material('11 | Ivory',(.965,.912,.784))
wax=material('11 | Wax',(.4,.036,.053))
ink=material('11 | Flap',(.33,.15,.125))
def polygon(name,points,mat,root):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([(x,-z,y) for x,y,z in points],[],[list(range(len(points)))])
    mesh.materials.append(mat)
    obj=bpy.data.objects.new(name,mesh)
    sc.collection.objects.link(obj);obj.parent=root
    return obj
prop=bpy.data.objects.new('11 | Correspondence',None)
sc.collection.objects.link(prop)
prop.rotation_mode='QUATERNION'
polygon('Paper',[(-60,0,0),(60,0,0),(60,78,0),(-60,78,0)],paper,prop)
polygon('Fold',[(-59,77,1),(0,26,1),(59,77,1)],ink,prop)
polygon('Flap',[(-59,78,2),(0,29,2),(59,78,2)],paper,prop)
polygon('Wax',[(11*math.cos(math.pi*i/16),33.5+11*math.sin(math.pi*i/16),4) for i in range(32)],wax,prop)
for j,k in enumerate(keys):
    q=k.get('letter')
    if q is not None:
        prop.location=Vector(q[:3]);prop.rotation_quaternion=Quaternion(q[3:7])
        prop.keyframe_insert('location',frame=j+1)
        prop.keyframe_insert('rotation_quaternion',frame=j+1)
    prop.scale=(q[7] if q else 0.,)*3
    prop.keyframe_insert('scale',frame=j+1)
for c in prop.animation_data.action.fcurves:
    for p in c.keyframe_points:p.interpolation='LINEAR'
sc.frame_set(1)
sc.name='Atelier 11 | Performance'
bpy.context.view_layer.update()
bpy.context.preferences.filepaths.save_version=0
file=out/'Motion11.blend'
bpy.ops.wm.save_as_mainfile(filepath=str(file),compress=True,relative_remap=False)
bpy.ops.wm.open_mainfile(filepath=str(file),load_ui=False)
sc=bpy.context.scene
arm=next(o for o in sc.objects if o.type=='ARMATURE')
err=0.
rot=0.
worst=[0,None]
neck=0.
for i,k in enumerate(keys):
    sc.frame_set(i+1)
    for b in arm.pose.bones:
        m=arm.matrix_world@b.matrix
        goal=target(b.name,k)
        err=max(err,(m.translation-goal.translation).length)
        delta=max(abs(m[u][v]-goal[u][v]) for u in range(3) for v in range(3))
        if delta>rot:rot=delta;worst=[i,b.name]
    targetneck=target('Head',k) @ arm.data.bones['Head'].matrix_local.inverted() @ Vector((0,-.021,1.39558))
    neck=max(neck,(bpy.data.objects['Neck • pivot'].matrix_world.translation-targetneck).length)
report=dict(frames=len(keys),bones=len(arm.pose.bones),angleSurfaces=count,maxBoneErrorMetres=err,maxRotationEntryError=rot,worstFrameAndBone=worst,maxNeckErrorMetres=neck)
print(report)
(out/'audit/BlenderMotion.json').write_text(json.dumps(report,indent=2))
assert err<.00005 and rot<.00005 and neck<.00005
