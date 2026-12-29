"""Build the clothing layers on the retained 09 head and its view controls."""
import bpy, numpy as np, json, re, math, hashlib, gc, os, sys
from mathutils import Vector, Matrix, Quaternion
from pathlib import Path
P=Path(__file__).resolve().parent
out=P.parents[1]
rig=P.parent/'rig'
texture=rig/'swatch'
scene=bpy.context.scene
scene.frame_set(1)
arm=next(o for o in scene.objects if o.type=='ARMATURE')
axis=arm.parent
head=bpy.data.objects['Neck • pivot']
parts=json.loads((P/'volume.json').read_text(encoding='utf8'))
angles=json.loads((P/'stations.json').read_text())
assert len(parts)==89 and len(angles)==78
names=[m['name'] for m in parts]
assert all(bpy.data.objects[k].parent==head for k in names)
def get_json(name):return json.loads((rig/('form10-'+name+'.json')).read_text(encoding='utf-8'))
ref=get_json('classic')
bones={b['name']:b for b in ref['bones']}
# Remove only the previous outfit collections. The portrait retains its
# own shape keys, local transform, texture coordinates and artwork.
for g in list(bpy.data.collections):
    if g.name in ('01 | Classic','02 | Shirt','03 | Lab coat','04 | Winter'):
        for obj in list(g.objects):
            assert obj.type=='MESH' and obj.parent==arm
            bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.collections.remove(g)
for mesh in list(bpy.data.meshes):
    if mesh.users==0:bpy.data.meshes.remove(mesh)
for m in list(bpy.data.materials):
    if m.users==0:bpy.data.materials.remove(m)
def group(name,color,parent=None):
    g=bpy.data.collections.new(name)
    g.color_tag=color
    (parent or scene.collection).children.link(g)
    return g
def transfer(obj,dest):
    if obj.name not in dest.objects:dest.objects.link(obj)
    for c in list(obj.users_collection):
        if c!=dest:c.objects.unlink(obj)
rigset=arm.users_collection[0]
rigset.name='00  骨架与转台  /  Rig';rigset.color_tag='COLOR_04'
arm.name='Atelier 11 | Rig'
arm.data.name='Atelier 11 | 84 joints'
arm.show_in_front=False;arm.data.display_type='STICK'
transfer(axis,rigset)
headset=group('01  头部  /  Atelier 09','COLOR_01')
for key in names:transfer(bpy.data.objects[key],headset)
transfer(head,headset)
hands=group('02  手与颈部  /  Hands + neck','COLOR_02')
form=group('03  试衣底模  /  Fitting body','COLOR_05')
layers=group('04  共用衣物  /  Separates','COLOR_03')
groups={name:group(tag,'COLOR_03',layers) for name,tag in [
 ('Shirt','01  衬衫与胸袋'),('Collar','02  领口与扣件'),('Tie','03  领结与系带'),
 ('Belt','04  腰带与裤耳'),('Shorts','05  短裤与翻边'),('Tights','06  长袜'),('Shoes','07  靴筒与鞋底')]}
looks=['classic','shirt','labcoat','winter']
labels=['经典外套','单衬衫','白大褂','冬装','试衣底模']
specific={k:group('%02d  %s  /  %s'%(i+5,labels[i],k.title()),['COLOR_02','COLOR_05','COLOR_04','COLOR_06'][i]) for i,k in enumerate(looks)}
camset=group('09  机位  /  Cameras','COLOR_07')
for ob in list(scene.objects):
    if ob.type=='CAMERA':transfer(ob,camset)
bpy.context.view_layer.objects.active=arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb=arm.data.edit_bones
for b in list(eb):
    if b.name not in bones:
        if not b.name.startswith('Drape_'):raise ValueError('Unexpected obsolete joint '+b.name)
        eb.remove(b)
for name,b in bones.items():
    point=Vector(b['p'])
    if name not in eb:
        q=eb.new(name)
        q.head=point
        q.tail=point+Vector((0,.014 if 'Hinge' in name else .022,0))
        q.roll=0.
        q.use_connect=False
        q.parent=eb[b['parent']]
    else:
        q=eb[name]
        if (q.head-point).length>1e-6:
            delta=point-q.head;q.head=point;q.tail+=delta
bpy.ops.object.mode_set(mode='OBJECT')
assert len(arm.data.bones)==len(bones)
for name in ['Arms10_R_Hinge00','Arms10_L_Hinge12']:
    m=arm.data.bones[name].matrix_local.to_3x3()
    
    assert all(abs(m[i][j]-float(i==j))<5e-5 for i in range(3) for j in range(3))
for b in arm.data.bones:
    b.use_deform=True
arm['Anatomy']='Shared spine, pelvis, upper arms, forearms, knees and fingers. Hinge and patella joints are driven in the baked take.'
arm['Looks']='Use the five view layers in the top right of Blender to change looks.'
def linear(n):
    t=n/255
    return t/12.92 if t<.04045 else ((t+.055)/1.055)**2.4
textures={};mats={}
def textile(label,color,spec):
    key=spec['file'] if spec else 'solid-'+color
    if key in mats:return mats[key]
    mat=bpy.data.materials.new('11 | '+(label if spec else color))
    rgba=tuple(linear(int(color[i:i+2],16)) for i in range(0,6,2))+(1.,)
    mat.diffuse_color=rgba
    mat.use_nodes=True
    nodes=mat.node_tree.nodes;links=mat.node_tree.links
    nodes.clear()
    output=nodes.new('ShaderNodeOutputMaterial')
    sh=nodes.new('ShaderNodeEmission')
    sh.inputs['Color'].default_value=rgba
    sh.location=(-210,60)
    links.new(sh.outputs[0],output.inputs['Surface'])
    if spec:
        pic=bpy.data.images.load(str(texture/spec['file']),check_existing=True)
        pic.name='11 | '+key;pic.pack()
        tex=nodes.new('ShaderNodeTexImage')
        tex.location=(-545,65);tex.image=pic
        tex.extension='EXTEND';tex.interpolation='Linear'
        links.new(tex.outputs['Color'],sh.inputs['Color'])
        tex.select=True;nodes.active=tex;textures[key]=pic.name
    mats[key]=mat
    return mat
def uv_map(mesh,p,spec):
    if not spec:return
    c=spec['cols'];r=spec['rows']
    vert=np.array(p['faces'],dtype=np.int32)
    i=vert//c;j=vert%c
    valid=i<r
    u=j.astype('f')/float(c if spec['wrap'] else c-1)
    if spec['wrap']:
        seam=np.any(j==c-1,axis=1)
        u[seam[:,None] & (j==0)]=1.
    v=i.astype('f')/(r-1)
    u[~valid]=.5
    v[~valid]=np.where(vert[~valid]==r*c,0.,1.)
    layer=mesh.uv_layers.new(name='Atelier 11 | Print')
    uv=np.stack((u,v),axis=2).astype('f').ravel()
    assert uv.size==len(mesh.loops)*2
    layer.data.foreach_set('uv',uv)
def owner(p,wear):
    n=p['name'];tag=p['category']
    if p['anatomy']:return form
    if n.startswith('Body_'):return hands
    if n.startswith('Boot10_'):return groups['Shoes']
    if n.startswith('Hosiery_'):return groups['Tights']
    if n.startswith(('Sleeve10_',wear+' | ','Jacket | ')) or n in ('Draped shell','Silk blade'):return specific[wear]
    if n in ['Oxford','Pocket welt']:return groups['Shirt']
    if tag in groups:return groups[tag]
    raise ValueError('No garment group for '+n)
def make(p,wear,charts,palette):
    n=p['name'];g=owner(p,wear)
    spec=charts.get(n)
    label=n if n!='Silk blade' or wear=='classic' else 'Silk blade | '+wear
    mesh=bpy.data.meshes.new('11 | '+label)
    mesh.from_pydata(p['points'],[],p['faces'])
    mesh.polygons.foreach_set('use_smooth',np.ones(len(mesh.polygons),dtype=bool))
    uv_map(mesh,p,spec)
    color=palette[max(set(p['paint']),key=p['paint'].count)]
    mesh.materials.append(textile(label,color,spec))
    mesh.update()
    obj=bpy.data.objects.new(label,mesh)
    g.objects.link(obj);obj.parent=arm;obj['Pattern']=n;obj['Atelier']='11'
    obj['Fitting']='Shared' if g!=specific[wear] else wear
    for k,w in p['weights'].items():
        assert k in bones
        vg=obj.vertex_groups.new(name=k)
        for amount,ids in w.items():
           vg.add(ids,float(amount),'REPLACE')
    mod=obj.modifiers.new('Bind','ARMATURE');mod.object=arm
    if p.get('fitting'):
        obj.shape_key_add(name='Basis',from_mix=False)
        front=obj.shape_key_add(name='Fitting collar',from_mix=False)
        for k,v in p['fitting'].items():front.data[int(k)].co=v
        front.value=1
        foot=obj.shape_key_add(name='Flat foot',from_mix=False)
        for k,v in p['flatFoot'].items():foot.data[int(k)].co=v
        foot.value=1
        obj['Last']='The two boot heels have an additional 24 mm rise. Set Flat foot to 0 when fitting those shoes.'
        obj['Fitting']='The optional blue inspection suit has a high-neck allowance. Set Fitting collar to 0 for the actual neck socket.'
    return obj
def signature(p):
    return hashlib.sha256(json.dumps([p['points'],p['faces'],p['weights'],p.get('fitting'),p.get('flatFoot')],separators=(',',':')).encode()).hexdigest()
common={}
proof={}
for i,wear in enumerate(looks):
    data=ref if i==0 else get_json(wear)
    assert data['bones']==ref['bones']
    charts=json.loads((texture/(wear+'.json')).read_text())
    count=0
    for p in data['parts']:
        n=p['name'];g=owner(p,wear)
        if g!=specific[wear]:
            if not i:common[n]=signature(p)
            else:
                assert common[n]==signature(p),n
                continue
        obj=make(p,wear,charts,data['palette'])
        count+=1
    expected=set(common)
    if not expected.issubset(set(o['name'] for o in data['parts'])):raise ValueError('Incomplete common base')
    proof[wear]=dict(identified=len(data['parts']),newMeshes=count,uniqueGarments=len(specific[wear].objects))
    print('Wardrobe',wear,proof[wear],flush=True)
    del data
    gc.collect()
# Give the hands a resting space by the jacket, keeping the original
# edit-bone positions and the take's separate animation intact.
poseRef=json.loads((out/'audit'/'stance.json').read_text())
def fittingMatrix(name):
    v=poseRef[name]
    r=Quaternion(v[3:7]).to_matrix() @ Matrix.Diagonal(Vector(v[7:10]))
    return Matrix.Translation(Vector(v[:3])) @ (r @ arm.data.bones[name].matrix_local.to_3x3()).to_4x4()
for b in arm.data.bones:
    pb=arm.pose.bones[b.name]
    for c in pb.constraints:c.mute=True
    pb.rotation_mode='QUATERNION'
    rest=b.matrix_local.copy()
    if b.parent:rest=fittingMatrix(b.parent.name) @ b.parent.matrix_local.inverted() @ rest
    m=rest.inverted() @ fittingMatrix(b.name)
    pb.location=m.translation;pb.rotation_quaternion=m.to_quaternion();pb.scale=m.to_scale()
bpy.context.view_layer.update()
stanceError=max((pb.matrix.translation-fittingMatrix(pb.name).translation).length for pb in arm.pose.bones)
assert stanceError<.00005,stanceError
scene.name='Atelier 11 | Studio'
scene.frame_start=1;scene.frame_end=720;scene.render.fps=60;scene.render.fps_base=1
scene.timeline_markers.clear()
for i in range(0,360,45):scene.timeline_markers.new('%03d°'%i,frame=1+i*2)
scene['Pose']='11 | 12 s at 60 fps | 1 front | 181 profile | 361 back | 541 profile'
scene['Appearance']='Neutral workshop textures in Blender. Use the accompanying films to inspect animated ink, eye and fabric shading.'
scene['Views']='Use the view layer menu to switch between Classic, Shirt, Laboratory, Winter and Fitting. All share the same armature.'
scene.render.filepath='//audit/inspection-'
scene.render.engine='BLENDER_WORKBENCH'
scene.render.resolution_x=1080;scene.render.resolution_y=1620;scene.render.resolution_percentage=100
scene.camera=bpy.data.objects['Review • full figure']
cam=scene.camera
cam.location.z=.805857142857;cam.data.ortho_scale=1.714285714286
cam.data.sensor_fit='AUTO';cam.data.passepartout_alpha=1
def shade(sh):
    sh.light='FLAT';sh.color_type='TEXTURE'
    sh.show_shadows=False;sh.show_cavity=False
    sh.show_specular_highlight=False
    sh.show_object_outline=True
    sh.object_outline_color=(.082,.061,.081)
    if hasattr(sh,'show_backface_culling'):sh.show_backface_culling=False
shade(scene.display.shading)
scene.render.film_transparent=False
if not scene.world:scene.world=bpy.data.worlds.new('Atelier daylight')
scene.world.color=(.75,.808,.814)
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type!='VIEW_3D':continue
        space=area.spaces.active
        space.shading.type='SOLID';shade(space.shading)
        space.overlay.show_overlays=False
        rv=space.region_3d
        rv.view_perspective='CAMERA';rv.view_camera_zoom=10;rv.view_camera_offset=(0,0)
        rv.view_location=(0,0,.817);rv.view_distance=2.38
for i,tag in enumerate(labels):
    layer=scene.view_layers[0] if i==0 else scene.view_layers.new(tag)
    layer.name='%02d  %s'%(i+1,tag)
    layer.use=i==0
    top=layer.layer_collection.children
    for k,w in enumerate(looks):top[specific[w].name].exclude=i!=k
    top[form.name].exclude=i!=4
    top[layers.name].exclude=i==4
    layer.objects.active=arm
    layer.update()
    assert (form.objects[0].name in layer.objects)==(i==4)
    assert ('Oxford' in layer.objects)==(i!=4)
    assert len([o for o in layer.objects if o.type=='ARMATURE'])==1
    if i!=4:
        assert all(o.name in layer.objects for o in specific[looks[i]].objects)
        assert sum(o.type=='MESH' and o.get('Atelier')=='11' for o in layer.objects)==proof[looks[i]]['identified']-1
if bpy.context.window:bpy.context.window.view_layer=scene.view_layers[0]
scene.frame_set(1)
txt=bpy.data.texts.new('READ ME · 第十一版')
txt.write("""Atelier 11    /    全身与换装

用右上角视图层选择经典外套、单衬衫、白大褂、冬装或试衣底模。衣物均分开，可在集合中单独隐藏。
试衣底模的 Fitting collar 形态键控制试衣服的高领，设为 0 可检查颈部实际接合位置。
Flat foot 设为 1 查看平脚，设为 0 对应这套短靴的鞋楦。改鞋底高度后，行走的支点需要重新校正。
人物躯干、双臂、双腿和脚掌在一张网格上。保留第九版的脸、头发和手部基础网格，袖子与下摆另行绑定。眼睛、头发动态和线稿在随附成片里检查。
Atelier11 是 60 fps 的转台工程。第 1、181、361、541 帧对应四个正交方向。
Motion11 是 30 fps 的 450 帧表演。选择视图层不会切换时间线。
使用同套动作试穿其它衣物能帮助检查尺寸。正式成片用经典套装，袖口和外套遮挡仍需按动作确认。""")
bpy.context.preferences.filepaths.save_version=0
file=out/'Atelier11.blend'
# Unpack only inside this revision, even when a studio project is moved across drives.
# The 09 head images remain byte-for-byte unchanged.
(rig/'portrait').mkdir(exist_ok=True)
used_files=set()
for img in bpy.data.images:
    if not img.packed_file:
        assert img.users==0,img.name
        continue
    assert len(img.packed_files)==1
    garment=img.name.startswith('11 | ')
    kind='swatch' if garment else 'portrait'
    fn=Path(img.filepath).name
    disk=rig/kind/fn
    assert disk not in used_files
    used_files.add(disk)
    if garment:assert disk.read_bytes()==img.packed_file.data
    else:disk.write_bytes(img.packed_file.data)
    uri='//production/rig/'+kind+'/'+fn
    img.filepath_raw=uri
    img.packed_files[0].filepath=uri
assert len(used_files)==249,len(used_files)
# Two appended, fully local datablocks still carry an obsolete import hint.
for local in (arm.data,rigset):
    if local.library_weak_reference:
        assert local.library is None
        local.library_weak_reference.filepath=''
bpy.ops.wm.save_as_mainfile(filepath=str(file),compress=True,relative_remap=False)
bpy.ops.wm.open_mainfile(filepath=str(file),load_ui=False)
scene=bpy.context.scene
assert len(scene.view_layers)==5
assert all(bpy.data.images[v].packed_file for v in textures.values())
slices=[]
for surf in parts:
    p=bpy.data.objects[surf['name']]
    a=surf['offset']//20
    n=(surf['nu']+1)*(surf['nv']+1)
    assert len(p.data.vertices)==n and len(p.data.shape_keys.key_blocks)==len(angles)
    slices.append((p,slice(a,a+n),n))
def keyname(d):return 'Basis' if d==0 else ('R' if d<=180 else 'L')+f' {min(d,360-d):05.1f}°'
err=0.
for j,d in enumerate(angles):
    scene.frame_set(int(1+2*d))
    geo=np.fromfile(P/'controls'/f'{d}.bin',dtype='<i2').reshape(-1,3)/16
    for ob,sl,n in slices:
        key=ob.data.shape_keys.key_blocks[keyname(d)]
        assert not j or abs(key.value-1)<.0001
        val=np.empty(3*n,dtype='f')
        key.data.foreach_get('co',val)
        pts=geo[sl]*.00036;pts[:,1]=1.606-pts[:,1];pts[:,2]=-.011-pts[:,2]
        err=max(err,float(np.max(abs(pts[:,[0,2,1]]-val.reshape(-1,3)))))
assert err<.000001
report=dict(inspectedViews=len(angles),retainedHeadParts=len(slices),maxHeadErrorMetres=err,
        stanceMaxErrorMetres=stanceError,rigBones=len(bones),wardrobe=proof,viewLayers=[v.name for v in scene.view_layers],
        shared=sorted(common),baseSHA256=common['Anatomy_Torso_Arms_Legs'],garmentTextures=len(textures),
        independentBody='Anatomy_Torso_Arms_Legs',fps=scene.render.fps,endFrame=scene.frame_end)
(out/'audit'/'BlenderFit.json').write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf-8')
print('Verified',report['retainedHeadParts'],report['inspectedViews'],report['maxHeadErrorMetres'],len(textures),flush=True)
