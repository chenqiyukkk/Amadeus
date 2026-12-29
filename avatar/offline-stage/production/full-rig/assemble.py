"""Assemble the editable preview in Blender 4.5 LTS. Run via make.cjs.
The live player, voice stack and desktop are never imported here.
"""
from __future__ import annotations
import bpy
from mathutils import Matrix, Vector
import csv, json, math, os, re, sys, time, hashlib, gc
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent
CACHE = HERE / '.build'
STAGE = (HERE / os.environ.get('RIG_STAGE', '../performance')).resolve()
HEAD = (HERE / os.environ.get('ATELIER_HEAD', str(STAGE / 'Atelier-Head.blend'))).resolve()
SOURCE_RIG = HERE / 'Atelier-Full-Rig.blend'
TARGET = CACHE / 'candidate.blend' if os.environ.get('RIG_CANDIDATE')=='1' else SOURCE_RIG
START = time.monotonic()
def log(*s):
    print('RIG %.2fs' % (time.monotonic() - START), *s, flush=True)
def read(p):
    return json.loads(p.read_text(encoding='utf-8'))
def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()
def need(test, message):
    if not test:
        raise RuntimeError(message)
def vecs(data, n=3, t=np.float32):
    return np.ascontiguousarray(data, dtype=t).reshape(-1,n)
def copy_field(collection, name, components, dtype=np.float32):
    a=np.empty(len(collection)*components,dtype=dtype)
    collection.foreach_get(name,a)
    return a.reshape(-1,components)
def set_field(collection, name, data, dtype=np.float32):
    collection.foreach_set(name,np.ascontiguousarray(data,dtype=dtype).ravel())
def set_smooth(me):
    me.polygons.foreach_set('use_smooth',np.ones(len(me.polygons),dtype=np.bool_))
def linear(rgb):
    return tuple((x/12.92 if x<=.04045 else ((x+.055)/1.055)**2.4) for x in rgb)
def xform(a):
    return a[:,[0,2,1]] * np.array([1,-1,1],dtype=np.float32)
def matrix3(a):
    return np.asarray(a,dtype=np.float64).reshape(3,3)
def read_buf(buf,entry,dtype='<f4'):
    return np.frombuffer(buf,dtype=dtype,count=entry['count'],offset=entry['offset'])
def smooth(x,lo,hi):
    k=np.clip((x-lo)/(hi-lo),0,1)
    return k*k*(3-2*k)
def collection(name,parent):
    c=bpy.data.collections.new(name)
    parent.children.link(c)
    return c
def set_uv(me,name,data):
    uv=me.uv_layers.get(name) or me.uv_layers.new(name=name)
    set_field(uv.data,'uv',data)
    me.uv_layers.active=uv
    uv.active_render=True
    return uv
def mesh(name,position,indices):
    me=bpy.data.meshes.new(name)
    me.vertices.add(len(position));set_field(me.vertices,'co',position)
    me.loops.add(indices.size);set_field(me.loops,'vertex_index',indices,np.int32)
    me.polygons.add(len(indices));set_field(me.polygons,'loop_start',np.arange(0,indices.size,indices.shape[1]),np.int32)
    me.update(calc_edges=True)
    set_smooth(me)
    return me
def armature_mod(obj,rig):
    obj.parent=rig
    obj.matrix_parent_inverse=Matrix.Identity(4)
    obj.matrix_basis=Matrix.Identity(4)
    mod=obj.modifiers.new('01 • Armature','ARMATURE')
    mod.object=rig
    mod.use_vertex_groups=True
    mod.use_bone_envelopes=False
    mod.use_deform_preserve_volume=False
    return mod
def weights(obj,names,idx,w):
    """One vertex group per real joint. Coalesce only identical influences."""
    for key in np.unique(idx):
        arr=(w*(idx==key)).sum(axis=1)
        ids=np.flatnonzero(arr>0)
        if not len(ids):continue
        group=obj.vertex_groups.new(name=names[int(key)])
        ids=ids[np.argsort(arr[ids],kind='stable')]
        values=arr[ids]
        steps=np.r_[0,np.flatnonzero(np.diff(values))+1,len(ids)]
        for a,b in zip(steps[:-1],steps[1:]):
            group.add(ids[a:b].tolist(),float(values[a]),'REPLACE')
def material(name,file,rgb,uv_name):
    image=bpy.data.images.load(str(file),check_existing=True)
    image.name='Ink • '+name
    image.pack()
    image.filepath_raw='//maps/'+file.name
    mat=bpy.data.materials.new(name)
    mat.use_nodes=True;mat.diffuse_color=(*linear(rgb),1.0)
    nt=mat.node_tree;nt.nodes.clear()
    coords=nt.nodes.new('ShaderNodeUVMap');coords.uv_map=uv_name;coords.location=(-710,0)
    tex=nt.nodes.new('ShaderNodeTexImage');tex.image=image;tex.extension='EXTEND';tex.location=(-470,0)
    emit=nt.nodes.new('ShaderNodeEmission');emit.location=(-90,0)
    out=nt.nodes.new('ShaderNodeOutputMaterial');out.location=(160,0)
    nt.links.new(coords.outputs[0],tex.inputs[0]);nt.links.new(tex.outputs[0],emit.inputs[0]);nt.links.new(emit.outputs[0],out.inputs[0])
    nt.nodes.active=tex
    if image.packed_file:image.buffers_free()
    return mat

META=read(CACHE/'rig.json')
PAINT=read(CACHE/'pigment.json')
SURFACES=read(STAGE/'volume.json')
need(PAINT['hash']==META['inputs']['hash'],'Stale material maps. Run make.cjs again.')
need(sha(HEAD)==META['inputs']['files'][META['head']],'The source head changed after sampling.')
for filename in ('volume.bin','volume.json','lens.js','vertex.glsl','paint.glsl'):
    need(sha(STAGE/filename)==META['inputs']['files'][filename],filename+' changed after sampling.')
NAMES=[b['name'] for b in META['bones']]
REST={b['name']:Vector((b['xyz'][0],-b['xyz'][2],b['xyz'][1])) for b in META['bones']}
# A 90 degree rotation about X maps Three's Y up to Blender's Z up.
BASIS=Matrix(((1,0,0),(0,0,-1),(0,1,0)))
BONE_GROUPS={
    'body':('01 · 躯干与头 / Body','THEME04',True),
    'arms':('02 · 双臂 / Arms','THEME03',True),
    'hands':('03 · 手指 / Fingers','THEME02',True),
    'legs':('04 · 双腿 / Legs','THEME09',True),
    'hair':('05 · 发尾 / Hair','THEME06',False),
    'payload':('06 · 手心锚点 / Grip','THEME05',False),
    'cloth':('07 · 衣袖与鞋帮 / Fabric','THEME08',False)}
def bone_group(n):
    if n.startswith(('Shoulder_','Elbow_','Wrist_')):return 'arms'
    if n.startswith(('Hip_','Knee_','Ankle_')):return 'legs'
    if n.startswith(('HairBack','HairCurl')):return 'hair'
    if n.startswith(('Drape_','SleeveFold_','CoatAnchor','BootShaft')):return 'cloth'
    if n=='Grip_R':return 'payload'
    if n.startswith(('Index','Middle','Thumb','Ring','Little')):return 'hands'
    return 'body'
def tail(n,parent):
    vertex=REST[n]
    next_joint={'Shoulder':'Elbow','Elbow':'Wrist','Wrist':'Middle','Hip':'Knee','Knee':'Ankle'}
    if n=='Root':return vertex+Vector((.158,0,0))
    if n=='Head':return vertex+Vector((0,0,.177))
    if n=='Pelvis':return vertex+Vector((.093,0,0))
    if n=='Spine':return REST['Head']
    if n=='HairBack':return vertex+Vector((0,.123,-.304))
    if n=='HairCurl':return vertex+Vector((0,-.06,-.163))
    if n=='CoatAnchor':return vertex+Vector((0,0,.044))
    if bone_group(n) in {'cloth','payload'}:return vertex+Vector((0,0,.022))
    stem,side=n.rsplit('_',1)
    if stem in next_joint:return REST[next_joint[stem]+'_'+side]
    if stem=='Ankle':return vertex+Vector((0,-.125,-.042))
    if stem.endswith('DIP') or stem=='ThumbIP':
        length=.014 if stem=='ThumbIP' else .010
        return vertex+(vertex-REST[parent]).normalized()*length
    if stem.endswith('IP'):return REST[stem[:-2]+'DIP_'+side]
    return REST[stem+'IP_'+side]
def build_armature(col):
    data=bpy.data.armatures.new('Amadeus • 3D joints')
    obj=bpy.data.objects.new('01 · 动作骨架 / Amadeus',data);col.objects.link(obj)
    obj.show_in_front=True
    data.display_type='STICK';data.show_names=False;data.show_axes=False
    bpy.context.view_layer.objects.active=obj;obj.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for spec in META['bones']:
        name=spec['name'];b=data.edit_bones.new(name)
        b.head=REST[name];b.tail=tail(name,spec['parent'])
        if spec['parent']:
            b.parent=data.edit_bones[spec['parent']]
        if bone_group(name) in ('cloth','payload'):
            b.align_roll(Vector((0,-1,0)))
        elif abs((b.tail-b.head).normalized().z)<.93:
            b.align_roll(Vector((0,0,1)))
        else:b.align_roll(Vector((0,-1,0)))
        b.use_connect=False
        b.use_deform=name not in ('Grip_R','Root')
    bpy.ops.object.mode_set(mode='OBJECT')
    collections={k:data.collections.new(name) for k,(name,*_) in BONE_GROUPS.items()}
    for key,c in collections.items():c.is_visible=BONE_GROUPS[key][2]
    axes=[]
    for n in NAMES:
        b=data.bones[n]
        for c in list(b.collections):c.unassign(b)
        key=bone_group(n);collections[key].assign(b)
        b.color.palette=BONE_GROUPS[key][1]
        obj.pose.bones[n].rotation_mode='QUATERNION'
        # Local Three delta D becomes A^-1 D A, where A maps this joint's
        # artist-friendly Blender axes into the source's unrotated bind frame.
        pre=b.matrix_local.to_3x3().transposed() @ BASIS
        if n.startswith('Drape_'):
            need(np.max(np.abs(matrix3(pre)-np.eye(3)))<1e-5,'Scale axes differ on '+n)
        axes.append(matrix3(pre))
    for c in list(data.collections):
        if not len(c.bones):data.collections.remove(c)
    head_controls(obj)
    obj['Source bones']=len(NAMES)-4
    return obj,np.array(axes)
def head_controls(obj):
    pb=obj.pose.bones['Head']
    ranges={s['name']:float(len(s['states'])-1) for s in PAINT['atlases']}
    for key,maximum,minimum,hint in (
      ('Facing',90.,-90.,'水平转头时的轮廓补偿，单位为度'),
      ('Eyes',ranges['Eyes'],0.,'眼部色格编号，0 正常，3 闭眼，4 与 5 单眼'),
      ('Mouth',ranges['Mouth'],0.,'口型色格编号，0 正常，1 微笑，4 张嘴'),
      ('Hair pitch',34.,-14.,'发尾垂落的俯仰补偿，单位为度'),
      ('Hair roll',14.,-14.,'发尾垂落的侧倾补偿，单位为度'),
      ('Fringe lag',.30,-.30,'转头时刘海的水平滞后'),
      ('Fringe press',1.,-.30,'手触额头中央的刘海'),
      ('Temple press',1.,-.30,'手指扫向鬓角'),
      ('Lock lift',1.,-.30,'抬起右侧长发'),
      ('Tip lift',1.,-.30,'长发末端的延迟回弹'),
      ('Nape drift',18.,-18.,'后颈附近的水平惯性，单位为毫米'),
      ('Shoulder drift',35.,-35.,'肩后的水平惯性，单位为毫米'),
      ('Tip drift',57.,-57.,'长发末端的水平惯性，单位为毫米'),
      ('Hair bounce',11.,-11.,'步行带来的竖直弹动，单位为毫米'),
      ('Hair impulse',11.,-11.,'随行走方向改变的额外摆幅，单位为毫米')):
        if key not in pb:pb[key]=0.0
        precision=0 if key in ('Eyes','Mouth') else 1 if maximum>=10 else 3
        pb.id_properties_ui(key).update(min=minimum,max=maximum,description=hint,precision=precision)
    obj['Hair channels']=' | '.join(dict.fromkeys(g['axis'] for g in PAINT.get('guides',[])))
    for s in PAINT['atlases']:
        obj[s['name']+' grid']=[s['cols'],s['rows']]
    obj['Source']=META['inputs']['hash']
    obj['Body signature']=META['inputs']['bodyHash']
def body_uv(pts,tri,L):
    planes=np.array(L['tiles'],dtype=np.int32)
    center=np.array(L['center'],dtype=np.float64);d=np.array(L['d'],dtype=np.float64)
    scaled=(pts-center)/d
    p=pts[tri]
    cross=np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0])
    q=np.argmax(np.abs(cross),axis=1)
    facing=(q+1)*np.where(cross[np.arange(len(q)),q]>=0,1,-1)
    uv=np.zeros((len(tri),3,2),np.float32);edge=L['edge']
    for u,v,n,x,y,w,h in planes:
        mask=facing==n
        if not np.any(mask):continue
        rows=scaled[tri[mask]]
        uv[mask,:,0]=(x+edge+(.5+np.sign(u)*rows[:,:,abs(u)-1])*(w-2*edge))/L['w']
        uv[mask,:,1]=(y+edge+(.5+np.sign(v)*rows[:,:,abs(v)-1])*(h-2*edge))/L['h']
    return uv
def dress(arm,collections):
    data=(CACHE/'body.bin').read_bytes()
    counts={k:0 for k in collections}
    for ix,(spec,paint) in enumerate(zip(META['meshes'],PAINT['maps'],strict=True)):
        get=lambda name,dtype='<f4':read_buf(data,spec[name],dtype)
        raw=get('position').reshape(-1,3)
        idx=get('ids','<u2').reshape(-1,4)
        w=get('weights').reshape(-1,4)
        tri=get('triangles','<u4').reshape(-1,3)
        kind=spec['kind']
        if kind in {4,28,16}:
            # Match the stocking/lapel cut in fabric.js at triangle resolution.
            center=raw[tri].mean(axis=1)*1000
            x,y=np.abs(center[:,0]),center[:,1]
            keep=(y>=51)&(y<=457) if kind==4 else (y>=52) if kind==28 else ~((y>1194)&(x>np.minimum(43,(y-1165)*.69-6)))
            tri=tri[keep]
            used,remap=np.unique(tri.ravel(),return_inverse=True)
            tri=remap.reshape(-1,3)
            raw=raw[used];idx=idx[used];w=w[used]
        need(len(tri)>0,'Empty surface '+spec['name'])
        uv=body_uv(raw,tri,paint['layout'])
        bind=np.array(spec['bind']).reshape(4,4).T
        p=xform(raw @ bind[:3,:3].T + bind[:3,3])
        part=spec['part']
        label={'classic':'A','lab':'B','skin':'S'}[part]+' · '+spec['name']
        me=mesh(label,p,tri)
        set_uv(me,'Cloth',uv)
        me.materials.append(material(label,CACHE/paint['file'],paint['palette'],'Cloth'))
        obj=bpy.data.objects.new(label,me);collections[part].objects.link(obj)
        obj['Surface']=spec['name'];obj['Paint kind']=kind
        weights(obj,NAMES,idx,w)
        armature_mod(obj,arm)
        counts[part]+=len(p)
    log('Bound wardrobe vertices',counts)
    return counts
def driven(block,path,index,rig,spec,expression):
    fc=block.driver_add(path) if index is None else block.driver_add(path,index)
    d=fc.driver;d.type='SCRIPTED'
    for name,data_path in spec.items():
        var=d.variables.new();var.name=name;var.type='SINGLE_PROP'
        var.targets[0].id_type='OBJECT';var.targets[0].id=rig;var.targets[0].data_path=data_path
    d.expression=expression
    return fc
def head_prop(name):
    return 'pose.bones["Head"]["'+name+'"]'
def profile_driver(value,coordinates):
    # Piecewise linear triangular basis. Only the two nearest neighbouring
    # samples contribute, and the last profile stays pinned on larger turns.
    sequence=sorted(abs(x) for x in coordinates if x*value>0)
    index=sequence.index(abs(value))
    before=sequence[index-1] if index else 0
    v='(-a)' if value<0 else 'a'
    up=f'({v}-{before})/{abs(value)-before}'
    down='1' if index+1==len(sequence) else f'({sequence[index+1]}-{v})/{sequence[index+1]-abs(value)}'
    return f'max(0,min({up},{down}))'
def face_surface(ob,basis,d,arm):
    """Split only the UV boundaries of the two drawing regions. They stay
    on the curved 3D face with identical position and profile deltas at seams."""
    old=ob.data
    nu,nv=d['nu'],d['nv']
    i=np.arange(len(basis))
    st=np.c_[i%(nu+1)/nu,i//(nu+1)/nv]
    src=copy_field(old.loops,'vertex_index',1,np.int32).reshape(-1,4)
    center=st[src].mean(axis=1)
    groups=np.zeros(len(src),np.int32)
    for j,s in enumerate(PAINT['atlases'],1):
        x,y,r,b=s['inside']
        groups[(center[:,0]>x)&(center[:,0]<r)&(center[:,1]>y)&(center[:,1]<b)]=j
    # A shared boundary gets a second UV vertex, but no duplicate polygon.
    raw=src+groups[:,None]*len(basis)
    key,remap=np.unique(raw.ravel(),return_inverse=True)
    which=key//len(basis);origin=key%len(basis)
    tri=remap.reshape(-1,4)
    me=mesh(ob.name+' • ink regions',basis[origin],tri)
    mat=old.materials[0]
    me.materials.append(mat)
    ob.data=me
    uv=st[origin].copy();uv[:,1]=1-uv[:,1]
    set_uv(me,'Source UV',uv[tri])
    for j,s in enumerate(PAINT['atlases'],1):
        label=s['name']
        area=which==j
        x,y,r,b=s['rect']
        col,row=s['cols'],s['rows']
        uv[area,0]=(st[origin[area],0]-x)/(r-x)/col
        uv[area,1]=(1-(st[origin[area],1]-y)/(b-y))/row
        me.materials.append(material(label,CACHE/(label+'.png'),(.95,.87,.82),'Cel'))
        vp=ob.vertex_groups.new(name='Ink_'+label)
        vp.add(np.flatnonzero(area).tolist(),1.,'REPLACE')
        warp=ob.modifiers.new('Ink • '+label,'UV_WARP')
        warp.uv_layer='Cel';warp.vertex_group=vp.name
        for channel,formula in enumerate((f'floor(v+0.5)/{col}-floor((v+0.5)/{col})',f'floor((v+0.5)/{col})/{row}')):
            driven(warp,'offset',channel,arm,{'v':head_prop(label)},formula)
    set_uv(me,'Cel',uv[tri])
    set_field(me.polygons,'material_index',groups,np.int32)
    return origin
def load_head(arm,col):
    paths=[d['name'] for d in SURFACES]
    prior={a.as_pointer() for a in bpy.data.actions}
    with bpy.data.libraries.load(str(HEAD),link=False) as (src,dst):
        need(all(n in src.objects for n in paths),'The head and volume.json no longer correspond.')
        dst.objects=paths
    raw=np.fromfile(STAGE/'volume.bin',dtype='<f4').reshape(-1,5)
    angles=PAINT['angles']
    guides=PAINT.get('guides',[])
    samples=np.memmap(CACHE/'profiles.bin',dtype='<f4',mode='r',shape=(len(angles)+len(guides),len(raw),3))
    profile=samples[:len(angles)]
    size=np.array(META['headScale'],dtype=np.float32)
    rails=None
    if 'flow.x' in (STAGE/'vertex.glsl').read_text(encoding='utf-8'):
        from rails import create_group,assign_weights
        rails=create_group(arm,size,driven,head_prop)
    arm['Travel rails']=bool(rails)
    anchor=np.array([0.,1.393+META['headOffset'],.021],dtype=np.float32)
    use=0;maximum=0;shape_count=0;guide_count=0
    for ob,d in zip(dst.objects,SURFACES,strict=True):
        need(ob.type=='MESH' and ob.data.materials[0].use_nodes,'Missing head mesh or maps')
        col.objects.link(ob);ob.parent=None
        ob.matrix_parent_inverse=Matrix.Identity(4);ob.matrix_basis=Matrix.Identity(4)
        ob.animation_data_clear()
        if ob.data.shape_keys:
            ob.data.shape_keys.animation_data_clear()
            ob.shape_key_clear()
        old=ob.data
        count=len(old.vertices)
        start=d['offset']//20
        need(count==(d['nu']+1)*(d['nv']+1) and start==use,'Topology mismatch '+ob.name)
        need('Cel' in old.uv_layers,'Use the packed Atelier-Head.blend, not the unpainted InkHead.blend')
        orig=raw[start:start+count,:3]
        expected=orig*np.array([.00036,-.00036,.00036])[None,:]+np.array([0,1.606,.011])[None,:]
        # In XYZ-up Blender data the horizontal front coordinate is -Z in source space.
        expected=xform(expected)
        delta=copy_field(old.vertices,'co',3)-expected
        maximum=max(maximum,float(np.max(np.abs(delta))))
        # Retain edits to the Basis if the user moved points but kept topology.
        corrections=delta*size[[0,2,1]]
        layers=[xform(q[start:start+count]*size+anchor)+corrections for q in profile]
        use+=count
        if d['kind']==0:origin=face_surface(ob,layers[0],d,arm)
        else:
            origin=np.arange(count)
            set_field(old.vertices,'co',layers[0]);old.update()
            old.uv_layers.active=old.uv_layers['Cel'];old.uv_layers['Cel'].active_render=True
        me=ob.data
        ob['Atelier surface']=d['name'];ob['Atelier source points']=count
        part=int(d['name'].split(' ')[0])
        static=PAINT.get('crown',{}).get(d['name'])
        if static:
            # Leave the imported, front-lit map in slot zero so it remains
            # available to the artist. Only the static preview uses slot one.
            me.materials.append(material('Crown '+d['name'],CACHE/static,(.41,.18,.13),'Cel'))
            set_field(me.polygons,'material_index',np.ones(len(me.polygons)),np.int32)
            ob.active_material_index=1
        diffs=[np.max(np.abs(x-layers[0])) for x in layers[1:]]
        if max(diffs)>.00002:
            ob.shape_key_add(name='Basis',from_mix=False)
            for j,angle in enumerate(angles[1:],1):
                if diffs[j-1]<.00001:continue
                key=ob.shape_key_add(name=('L' if angle<0 else 'R')+' '+str(abs(angle))+'°',from_mix=False)
                set_field(key.data,'co',layers[j][origin])
                driven(key,'value',None,arm,{'a':head_prop('Facing')},profile_driver(angle,angles))
                shape_count+=1
        if d['kind'] not in (0,4):
            # Sample displacement on the actual strand. The response to a
            # touch is separate from the facing profile, so either can be
            # edited or dialled out without changing the other.
            for guide,sample in zip(guides,samples[len(angles):],strict=True):
                axis=guide['axis'];value=guide['value']
                target=xform(sample[start:start+count]*size+anchor)+corrections
                if np.max(np.abs(target-layers[0]))<.000052:continue
                if not me.shape_keys:ob.shape_key_add(name='Basis',from_mix=False)
                key=ob.shape_key_add(name=axis+'  '+str(value),from_mix=False)
                set_field(key.data,'co',target[origin])
                if guide.get('signed'):
                    key.slider_min=-1.
                    expr=f'max(-1,min(1,a/{value}))'
                else:
                    expr=profile_driver(value,[x['value'] for x in guides if x['axis']==axis])
                driven(key,'value',None,arm,{'a':head_prop(axis)},expr)
                guide_count+=1
        # Pin the roots to the cranium. On long strands transition through the
        # neck into the existing HairBack and HairCurl support bones.
        front=part in (11,12)
        back=d['kind']==2 or part in (6,7,18,19,20,28,29,35,37,38,39) or (part>39 and orig[:,1].max()>660)
        lock=part in (5,13,14,17,26,30,31,32,33,36,42,43)
        y=orig[origin,1]
        r=smooth(y,470 if back else 456,830 if back else 806)
        if front:r=smooth(y,459,781)
        elif lock:r=smooth(y,486,820)*.73
        elif not back:r=np.zeros_like(y)
        idx=np.column_stack([np.zeros(len(origin),np.int16),np.ones(len(origin),np.int16)])
        weights(ob,['Head','HairCurl' if front or lock else 'HairBack'],idx,np.column_stack([1-r,r]))
        if rails:assign_weights(ob,orig[origin],part,rails)
        armature_mod(ob,arm)
    need(use==len(raw),'Not all head surfaces were imported.')
    for im in bpy.data.images:
        if im.name.startswith('Unlit'):
            need(im.packed_file,'Source map is external: '+im.name)
            im.filepath_raw='//silk/'+Path(im.filepath).name
    for action in list(bpy.data.actions):
        if action.as_pointer() not in prior:bpy.data.actions.remove(action)
    log('Imported',len(paths),'packed head surfaces, points',use,'profile keys',shape_count,'hair guide keys',guide_count,'max source edit (m)',maximum)
    return dict(surfaces=len(paths),points=use,shapeKeys=shape_count,hairKeys=guide_count,maxSourceEdit=maximum)

def configure_scene(scene,arm,col):
    sc=scene
    sc.name='Amadeus · 动作预演'
    sc.render.resolution_x=840;sc.render.resolution_y=1000;sc.render.resolution_percentage=100
    sc.render.fps=30;sc.render.fps_base=1
    sc.render.engine='BLENDER_WORKBENCH'
    sc.display.render_aa='16'
    sc.cycles.device='CPU';sc.cycles.samples=3;sc.cycles.use_denoising=False
    sc.cycles.max_bounces=0;sc.cycles.use_adaptive_sampling=False
    sc.render.use_persistent_data=False;sc.render.use_single_layer=True
    sc.render.threads_mode='FIXED';sc.render.threads=2
    sc.render.dither_intensity=0
    sc.render.use_file_extension=True;sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA'
    sc.render.filepath='//preview/F'
    sc.render.film_transparent=False
    sc.view_settings.view_transform='Standard';sc.view_settings.look='None'
    sc.view_settings.exposure=0;sc.view_settings.gamma=1
    sc.world=bpy.data.worlds.new('Studio • neutral paper')
    sc.world.use_nodes=True
    sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(*linear([.887,.892,.884]),1)
    sc.world.color=linear([.887,.892,.884])
    sc.unit_settings.system='METRIC';sc.unit_settings.scale_length=1
    sc.sync_mode='FRAME_DROP'
    def camera(name,location,scale,track=None,side=False):
        cam=bpy.data.cameras.new(name)
        cam.type='ORTHO';cam.ortho_scale=scale;cam.clip_start=.01;cam.clip_end=50.
        cam.passepartout_alpha=1
        ob=bpy.data.objects.new(name,cam);col.objects.link(ob)
        ob.location=location
        ob.rotation_euler=(math.pi/2,0,math.pi/2 if side else 0)
        if track:
            link=ob.constraints.new('COPY_LOCATION');link.target=arm;link.subtarget=track
            link.use_x=True;link.use_y=track=='Head';link.use_z=track=='Head'
            link.use_offset=True
        return ob
    sc.camera=camera('01 · 全身跟拍 / Full',(0,-3,.893),1.953,'Root')
    camera('02 · 落脚检查 / Stage',(-.61,-3,.876),3.256)
    camera('03 · 面部跟拍 / Face',(0,-3,.047),.438,'Head')
    camera('04 · 固定侧视 / Side',(3,0,.893),1.953,side=True)
def view_styles(scene,view,text):
    def style(s):
        s.type='SOLID';s.light='FLAT';s.color_type='TEXTURE'
        s.show_object_outline=True
        s.object_outline_color=(.058,.032,.036)
        s.show_cavity=False;s.show_shadows=False;s.show_specular_highlight=False
        s.background_type='WORLD'
    style(scene.display.shading)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                v=area.spaces.active
                v.region_3d.view_perspective='CAMERA'
                v.region_3d.view_camera_zoom=-5.
                v.region_3d.view_location=(0,0,.896);v.region_3d.view_distance=2.63
                v.overlay.show_overlays=False
                v.show_gizmo=False
                style(v.shading)
            elif area.type=='TEXT_EDITOR':
                area.spaces.active.text=text
                area.spaces.active.show_line_numbers=False
                area.spaces.active.show_word_wrap=True
            elif area.type=='DOPESHEET_EDITOR':
                area.spaces.active.show_markers=True
    for workspace in bpy.data.workspaces:
        if workspace.name=='Layout':workspace.name='01 · 预演 / Preview'
        elif workspace.name=='Animation':
            for screen in workspace.screens:
                # In background mode Blender defers editor changes on inactive
                # screens. A real context override makes both editors persist.
                left=min((a for a in screen.areas if a.type=='VIEW_3D'),key=lambda a:a.width,default=None)
                for area in screen.areas:
                    if area.type=='DOPESHEET_EDITOR' and area.ui_type!='TIMELINE':
                        with bpy.context.temp_override(window=bpy.context.window,screen=screen,area=area):
                            area.type='NLA_EDITOR';area.ui_type='NLA_EDITOR'
                            area.spaces.active.show_markers=True
                            area.spaces.active.dopesheet.show_only_selected=True
                    if area==left:
                        with bpy.context.temp_override(window=bpy.context.window,screen=screen,area=area):
                            area.type='FILE_BROWSER';area.ui_type='ASSETS'
                            space=area.spaces.active
                            if space.params:space.params.asset_library_reference='LOCAL'
                    if area.type=='VIEW_3D':
                        v=area.spaces.active;v.overlay.show_overlays=True
                        v.overlay.show_relationship_lines=False;v.show_gizmo=True
                        v.region_3d.view_perspective='ORTHO'
                        v.region_3d.view_rotation=(.70710678,.70710678,0,0)
                        v.region_3d.view_distance=2.35
            workspace.name='02 · 动作 / Clips'
        elif workspace.name=='Scripting':workspace.name='03 · 说明 / Guide'
    bpy.context.view_layer.objects.active=view
def new_project():
    # --factory-startup already supplied an empty user context. Avoid
    # reinitialising extensions or touching preferences outside this process.
    for obj in list(bpy.data.objects):bpy.data.objects.remove(obj,do_unlink=True)
    for col in list(bpy.data.collections):bpy.data.collections.remove(col)
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.preferences.edit.use_global_undo=False
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    owner=collection('00 · 骨架 / Rig',scene.collection)
    head=collection('01 · 立体头模 / Atelier',scene.collection)
    body={
      'skin':collection('02 · 双手与颈 / Hands',scene.collection),
      'classic':collection('03 · 经典常服 / Classic',scene.collection),
      'lab':collection('04 · 白大褂 / Lab',scene.collection)}
    cameras=collection('05 · 机位 / Cameras',scene.collection)
    bpy.context.view_layer.update()
    arm,axes=build_armature(owner)
    log('Created',len(NAMES),'editable joints')
    head_info=load_head(arm,head)
    body_info=dress(arm,body)
    gc.collect()
    configure_scene(scene,arm,cameras)
    first=bpy.context.view_layer;first.name='01 · 经典常服 / Classic'
    second=scene.view_layers.new('02 · 白大褂 / Lab')
    for layer,hidden in ((first,'lab'),(second,'classic')):
        layer.layer_collection.children[body[hidden].name].exclude=True
        layer.objects.active=arm
        arm.select_set(True,view_layer=layer)
    sys.path.insert(0,str(HERE))
    from timeline import create_tracks,guide
    live=os.environ.get('RIG_BAKED_SLEEVES')!='1'
    if live:
        from tailor import cloth_controls
        cloth_controls(arm,NAMES,axes,driven)
    arm['Live sleeve controls']=live
    table,track_info=create_tracks(arm,axes,scene,META,HERE,log,live)
    text=guide(scene,table,live)
    view_styles(scene,arm,text)
    scene.frame_set(1)
    return scene,arm,table,head_info,body_info,track_info,None
def refresh_head():
    from audit import snapshot
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE_RIG),use_scripts=False,load_ui=True)
    scene=bpy.context.scene
    arm,=[o for o in scene.objects if o.type=='ARMATURE' and 'Body signature' in o]
    need(arm['Body signature']==META['inputs']['bodyHash'],'Body or animation sources changed. Run a full rebuild.')
    need(set(arm.pose.bones.keys())==set(NAMES),'Skeleton mismatch. Run a full rebuild.')
    old=[o for o in scene.objects if 'Atelier surface' in o]
    need(old and all(len(o.users_collection)==1 for o in old),'Unexpected head collections')
    collection,={o.users_collection[0] for o in old}
    expected=snapshot(arm)
    before=arm['Source']
    for ob in old:bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.orphans_purge(do_recursive=True)
    head_controls(arm)
    head_info=load_head(arm,collection)
    clips={t['id']:t for t in META['tracks']}
    table=[]
    for s in arm.animation_data.nla_tracks[0].strips:
        t=clips[s.action['Clip']]
        table.append(dict(key=t['id'],title=s.name,number=t['index'],start=int(s.frame_start),
                          end=int(s.frame_end),seconds=t['seconds'],samples=t['n'],fps=t['fps']))
    body_info={}
    for obj in (o for o in scene.objects if 'Surface' in o):
        part={'A':'classic','B':'lab','S':'skin'}[obj.name[0]]
        body_info[part]=body_info.get(part,0)+len(obj.data.vertices)
    actions=[a for a in bpy.data.actions if a.get('Clip')]
    track_info=dict(actions=len(actions),strips=len(table),end=scene.frame_end,curves=sum(len(a.fcurves) for a in actions),
                    keys=sum(len(fc.keyframe_points) for a in actions for fc in a.fcurves))
    bpy.context.view_layer.update()
    need(expected==snapshot(arm),'Refresh changed body geometry, clothing maps or motion curves.')
    (CACHE/'timeline.json').write_text(json.dumps(table,ensure_ascii=False,indent=1),encoding='utf-8')
    log('Head update',before[:12],'→',arm['Source'][:12],'body and motion checksums unchanged')
    return scene,arm,table,head_info,body_info,track_info,expected
def main():
    sys.path.insert(0,str(HERE))
    from audit import snapshot
    from icons import render_icons
    refresh='--refresh-head' in sys.argv
    scene,arm,table,head_info,body_info,track_info,previous=(refresh_head if refresh else new_project)()
    bpy.context.preferences.filepaths.save_version=0
    if '--without-icons' not in sys.argv:
        render_icons(scene,arm,table,CACHE,log)
    verify=snapshot(arm)
    if previous:need(verify==previous,'Body maps or motion curves changed after creating thumbnails.')
    arm['Wardrobe digest']=verify['bodyAndMaps']
    arm['Animation digest']=verify['animation']
    # All maps are actual packed image data. No linked libraries, remote
    # paths, scripted handlers or browser runtime are needed to play the file.
    used=[im for im in bpy.data.images if im.users>0 and im.type=='IMAGE']
    need(all(im.packed_file for im in used),'Some used texture is not packed')
    # Blender keeps a separate source filename in each packed image, and
    # appending a datablock can leave a weak reference for future appends.
    # Map both to the portable production tree even when authored elsewhere.
    for image in used:
        for entry in image.packed_files:entry.filepath=image.filepath_raw
    for pool in (bpy.data.images,bpy.data.materials,bpy.data.meshes):
        for block in pool:
            reference=block.library_weak_reference
            if reference:reference.filepath='//../performance/Atelier-Head.blend'
    for ob in list(bpy.data.objects):
        if ob!=arm and not ob.users_collection:bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.view_layer.update()
    need(arm.animation_data and len(arm.animation_data.nla_tracks[0].strips)==len(table),'NLA sequence missing')
    bpy.ops.wm.save_as_mainfile(filepath=str(TARGET),compress=True,relative_remap=False)
    summary=dict(version=bpy.app.version_string,source=META['inputs']['hash'],file=SOURCE_RIG.name,bytes=TARGET.stat().st_size,
                 armature=arm.name,joints=len(NAMES),body=body_info,head=head_info,animation=track_info,
                 digests=verify,headRefresh=refresh,sourceFrames=META['frames'],layers=[l.name for l in scene.view_layers],
                 packed=sum(im.packed_file is not None for im in bpy.data.images))
    (CACHE/'build.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    log('Saved',TARGET.name,summary['bytes'],'bytes,',summary['packed'],'packed images')
if __name__=='__main__':main()
