"""Amadeus · non-destructive ink study. Run inside Blender 4.5 on the supplied Lab file.
Creates a separate working scene, a neck pivot, corrective keys, layered eyes and a turn strip.
"""
import bpy, math, os, sys, argparse, json
import numpy as np
from pathlib import Path
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from math import pi,sin,cos,exp,sqrt,radians
ap=argparse.ArgumentParser()
ap.add_argument('--out',default='cache')
ap.add_argument('--frames',default='24,12,0,36,48')
ap.add_argument('--height',default=900,type=int)
ap.add_argument('--samples',default=3,type=int)
ap.add_argument('--save',action='store_true')
ap.add_argument('--alt',action='store_true')
args=ap.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
dst=Path(args.out).resolve()
dst.mkdir(exist_ok=True,parents=True)
sc=bpy.context.scene
sc.render.engine='CYCLES'
sc.cycles.device='CPU'
sc.cycles.samples=args.samples
sc.cycles.use_denoising=False
sc.cycles.max_bounces=0
sc.cycles.use_adaptive_sampling=False
sc.cycles.use_animated_seed=False
sc.render.use_persistent_data=True
sc.render.film_transparent=True
sc.render.resolution_x=round(args.height*.8)
sc.render.resolution_y=args.height
sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG'
sc.render.image_settings.color_mode='RGBA'
sc.render.image_settings.color_depth='8'
sc.render.image_settings.compression=12
sc.render.use_compositing=False
sc.render.use_sequencer=False
sc.render.use_freestyle=False
sc.render.fps=24
sc.cycles.filter_width=.92
sc.frame_start,sc.frame_end=1,49
sc.view_settings.view_transform='Standard'
sc.view_settings.look='None'
sc.view_settings.exposure=0
sc.view_settings.gamma=1
sc.world=None
bpy.context.preferences.filepaths.save_version=0
old=list(sc.objects)
def link(obj):
    sc.collection.objects.link(obj)
    return obj
def pivot(name,xyz):
    o=link(bpy.data.objects.new(name,None))
    o.empty_display_size=.043
    o.location=xyz
    return o
body=pivot("01 / shoulders",(0,-.008,1.26))
head=pivot("02 / neck",(0,-.021,1.418))
cam=link(bpy.data.objects.new('Portrait • fixed',bpy.data.cameras.new('Orthographic / 4:5')))
cam.location=(0,-3,1.35)
cam.rotation_euler=(pi/2,0,0)
cam.data.type='ORTHO'
cam.data.ortho_scale=.558
cam.data.clip_start=.1
sc.camera=cam
bpy.context.view_layer.update()
def bind(o,parent):
    o.parent=parent
    o.matrix_parent_inverse=parent.matrix_world.inverted()
def srgb(hexv):
    chan=[int(hexv[i:i+2],16)/255 for i in (0,2,4)]
    return tuple(c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4 for c in chan)+(1,)
def smooth(x):
    x=max(0,min(x,1))
    return x*x*(3.-2*x)
def ink(name,base,dark=None,line='30191c',shine=None,threshold=.08,limb=.095):
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    m.diffuse_color=srgb(base)
    n=m.node_tree.nodes
    n.clear()
    wire=m.node_tree.links.new
    def node(kind,x,y):
        a=n.new('ShaderNode'+kind);a.location=(x,y)
        return a
    out=node('OutputMaterial',750,0)
    paint=node('Emission',510,0)
    wire(paint.outputs[0],out.inputs[0])
    paint.inputs[0].default_value=srgb(base)
    if dark:
        geo=node('NewGeometry',-1270,30)
        mul=node('VectorMath',-1070,220)
        mul.operation='DOT_PRODUCT'
        mul.inputs[1].default_value=(-.38,-.77,.505)
        wire(geo.outputs['Normal'],mul.inputs[0])
        ramp=node('ValToRGB',-820,220)
        cr=ramp.color_ramp
        cr.interpolation='EASE'
        stops=[(0,dark),(threshold,dark),(threshold+.055,base),(.91,base)]
        if shine:stops.extend([(.94,shine),(1,base)])
        for j,(val,c) in enumerate(stops):
            element=cr.elements[j] if j<2 else cr.elements.new(val)
            element.position=val; element.color=srgb(c)
        wire(mul.outputs['Value'],ramp.inputs[0])
        edge=node('LayerWeight',-810,-150)
        rim=node('ValToRGB',-565,-160)
        rim.color_ramp.elements[0].position=1-limb-.016
        rim.color_ramp.elements[1].position=1-limb
        wire(edge.outputs['Facing'],rim.inputs[0])
        stroke=node('MixRGB',-220,0)
        wire(rim.outputs[0],stroke.inputs[0])
        wire(ramp.outputs[0],stroke.inputs[1])
        stroke.inputs[2].default_value=srgb(line)
        wire(stroke.outputs[0],paint.inputs[0])
    return m
skin=ink('Face | rice paper','f4dfd2','efd6c8','412329',threshold=.010,limb=.136)
ear=ink('Ear | warmth','d6a297')
neck=ink('Under chin','e4c1b2','be9084','462523',threshold=.4,limb=.092)
hair=ink('Chestnut | key','682c25','411d20','271417',None,.135,.158)
darkhair=ink('Chestnut | shade','54211f','38161d','211320',None,.13,.154)
trace=ink('Tapered filaments','37161b')
gloss=ink('Soft broken highlight','a05242')
subgloss=ink('Glaze','83392f')
shirt=ink('Linen','e4e3e6','98999f','3b2d32',None,.39,.11)
coat=ink('Chalk','f5f4f2','b4b6bf','302933',None,.38,.11)
seam=ink('Seam','4c444d')
tie=ink('Claret','882032','5e1221','351627',None,.34,.10)
shades=ink('Pleats','dbdce3','90919e','39313a',None,.40,.1)
brow=ink('Brows','3a1c1b')
lash=ink('Wing','130f1a')
crease=ink('Warm line','a37169')
lip=ink('Lip contour','532f35')
tohide=('Eye white','Limbus','Iris','Pupil','Light','Catch','Lash line','Wing','Crease','Lower lid','Brow','Mouth','Nose')
face=next(o for o in old if o.name.startswith('Face'))
# Keep the source collection editable. Existing facial details are left in the file and muted.
for o in old:
    if o.type in ('LIGHT','CAMERA') or o.name.startswith(tohide):
        o.hide_render=True;o.hide_set(True);continue
    if o.type not in ('CURVE','MESH'):continue
    if max((o.matrix_world @ Vector(v)).z for v in o.bound_box)<1.055:
        o.hide_render=True
    bind(o,body if o.name.startswith('Body_') else head)
    if o.name=='Body_Neck':
        # Narrow the collar end to prevent skin from crossing the shirt.
        inv=o.matrix_world.inverted()
        for v in o.data.vertices:
            p=o.matrix_world @ v.co; f=smooth((1.373-p.z)/.032); p.y+=f*.021;p.x*=1-.22*f; v.co=inv@p
        o.data.update()
    for slot in o.material_slots:
        if not slot.material:continue
        k=slot.material.name
        if k.startswith('Ear'):m=ear
        elif k.startswith('Alabaster'):m=skin
        elif k.startswith('Body_Skin'):m=neck
        elif k.startswith('Body_Tie'):m=tie
        elif k.startswith('Body_Shirt'):m=shirt
        elif k.startswith(('Body_Piping','Body_Stitch','Body_Buttons_shadow')):m=seam
        elif k.startswith('Body_Fold'):m=shades
        elif k.startswith('Body_'):m=coat
        elif k=='Glaze':m=subgloss
        elif k=='Russet':m=darkhair
        else:m=hair
        slot.material=m
# Soften the angle formed by the original jaw at the corners.
def convert(o,op):
    t=o.matrix_world.copy(); inv=t.inverted()
    for v in o.data.vertices:
        pt=t @ v.co
        v.co=inv @ Vector(op(*pt))
    o.data.update()
convert(face,lambda x,y,z:(x*(1-.13*exp(-((z-1.426)/.036)**2)),y,z))
for ob in old:
    if ob.name.startswith(('Outer bangs','Wisp','Side lock','Temple veil')):
        convert(ob,lambda x,y,z:(x*(1+.042*exp(-((z-1.46)/.036)**2)),y,z-.007*exp(-((z-1.475)/.021)**2)))
    elif ob.name.startswith('Bangs • long'):
        convert(ob,lambda x,y,z:(x+.001*exp(-((z-1.45)/.05)**2),y,z-.009*exp(-((z-1.45)/.04)**2)))
bpy.context.view_layer.update()
deps=bpy.context.evaluated_depsgraph_get()
def tree_for(ob):
    geo=BVHTree.FromObject(ob,deps)
    inv=ob.matrix_world.inverted(); world=ob.matrix_world.copy()
    origin=inv @ Vector((0,-.55,0))
    direction=(inv.to_3x3() @ Vector((0,1,0))).normalized()
    def surface(x,z):
        p,n,i,d=geo.ray_cast(inv @ Vector((x,-.55,z)),direction)
        if p is not None:return (world@p).y
        return .5
    return surface
depth=tree_for(face)
def eyeXYZ(x,z,offset):
    y=depth(x,z)
    if y>.1:raise ValueError(('Outside face',x,z))
    return (x,y-offset,z)
def mesh(name,vertices,faces,mat,owner=head):
    data=bpy.data.meshes.new(name)
    data.from_pydata(vertices,[],faces);data.update()
    obj=link(bpy.data.objects.new(name,data))
    data.materials.append(mat)
    if owner:bind(obj,owner)
    return obj
def line(name,pp,mat,r=.0005,owner=head):
    c=bpy.data.curves.new(name,'CURVE')
    c.dimensions='3D'; c.bevel_depth=r;c.bevel_resolution=2
    spline=c.splines.new(type='POLY')
    spline.points.add(len(pp)-1)
    for v,p in zip(spline.points,pp):
        v.co=(*p[:3],1)
        v.radius=max(.002,p[3]) if len(p)>3 else 1
    c.materials.append(mat)
    obj=link(bpy.data.objects.new(name,c))
    if owner:bind(obj,owner)
    return obj
def path(name,f,mat,r,n=36,owner=head):
    return line(name,[f(j/n) for j in range(n+1)],mat,r,owner)
def sheet(name,f,mat,nx,ny):
    a=[f(i/nx,j/ny) for j in range(ny+1) for i in range(nx+1)]
    b=[(k,k+1,k+nx+2,k+nx+1) for j in range(ny) for i in range(nx) for k in [j*(nx+1)+i]]
    return mesh(name,a,b,mat)
# Portrait pigment is sampled on the anatomically curved eye surfaces only.
# The lashes, iris boundary, mouth, nose, brows, bangs and face are separate geometry.
portrait=Path(bpy.data.filepath).parents[2]/'Kurisu-2D'/'portrait'/'front.png'
pic=bpy.data.images.load(str(portrait))
pic.pack()
eye=ink('Eye pigment | front.png','dddde6')
nodes=eye.node_tree.nodes
tex=nodes.new('ShaderNodeTexImage')
tex.image=pic;tex.location=(185,-70)
eye.node_tree.links.new(tex.outputs['Color'],next(n for n in nodes if n.type=='EMISSION').inputs[0])
eyes=[]
def animated(obj,props):
    obj.shape_key_add(name='Basis')
    key=obj.shape_key_add(name='Blink')
    for v,pos in zip(key.data,props):
        v.co=Vector(pos[:3])
        if len(pos)>3 and hasattr(v,'radius'):v.radius=max(.002,pos[3])
    eyes.append(key)
for side,label in [(-1,'L'),(1,'R')]:
    def lid(u,v,closed=0,dist=.0006):
        top=1.458+.0048*u+.0041*sin(pi*u)**.65
        low=1.458+.0048*u-.0106*sin(pi*u)**.78
        shut=1.456+.002*u-.0014*sin(pi*u)
        z=(top+(low-top)*v)*(1-closed)+shut*closed
        return eyeXYZ(side*(.0129+.0419*u),z,dist)
    cols,rows=48,14
    o=sheet('Iris & sclera '+label,lid,eye,cols,rows)
    uv=o.data.uv_layers.new(name='Portrait / eyes')
    for l in o.data.loops:
        u=(l.vertex_index%(cols+1))/cols
        v=(l.vertex_index//(cols+1))/rows
        x=512+side*(40+105*u)
        up=404-8*u-6*sin(pi*u)
        dn=405-9*u+23*sin(pi*u)
        uv.data[l.index].uv=(x/pic.size[0],1-(up+(dn-up)*v)/pic.size[1])
    animated(o,[lid(i/cols,j/rows,1) for j in range(rows+1) for i in range(cols+1)])
    def rim(u,closed=0):
        return (*lid(u,0,closed,.00142),(.15+.95*sin(u*pi*.76)**.6)*(1-.48*closed))
    o=path('Lash │ '+label,rim,lash,.00125)
    animated(o,[rim(j/36,1) for j in range(37)])
    def wing(u,closed=0):
        a=lid(1,0,closed,.00135)
        return (*eyeXYZ(a[0]+side*.0049*u,a[2]+.002*u,.0014),.97*(1-u)*(1-.45*closed))
    o=path('Wing │ '+label,wing,lash,.00118)
    animated(o,[wing(j/36,1) for j in range(37)])
    path('Arch │ '+label,lambda u:(*eyeXYZ(side*(.012+.047*u),1.469+.007*u+.0041*sin(pi*u),.0011),sin(u*pi)**.62),brow,.00072)
    path('Crease │ '+label,lambda u:(*eyeXYZ(side*(.018+.034*u),1.464+.004*u+.0037*sin(pi*u),.00072),sin(pi*u)**.6),crease,.00029)
# Minimal graphic nose and a smile that follows the curved face.
path('Nose • cast',lambda u:(*eyeXYZ(-.0009*sin(u*pi),1.441-.015*u,.00045),sin(pi*u)**1.2),crease,.00064)
path('Nose • tip',lambda u:(*eyeXYZ(-.00026+.001*u,1.423-.0039*u,.00046),sin(pi*u)**.9),lip,.00046)
def mouthline(u,v,openness=0):
    a=2*u-1
    return eyeXYZ(.0105*a,1.4035+.002*a*a+(.00025+.00086*v+.0082*v*openness-.0031*openness)*(1-a*a)**.71,.0011)
mouth=sheet('Articulation',mouthline,lip,36,6)
mouth.shape_key_add(name='Basis')
speech=mouth.shape_key_add(name='Vowel')
for j,v in enumerate(speech.data):v.co=mouthline((j%37)/36,(j//37)/6,1)
path('Lip glint',lambda u:(*eyeXYZ(-.003+.006*u,1.402,.00045),sin(pi*u)),ink('Lip reflection','fff4eb'),.00029)
# Jaw correction follows the turn, while retaining a common base topology.
face.shape_key_add(name='Basis')
adjust=face.shape_key_add(name='Profile')
t=face.matrix_world.copy()
it=t.inverted()
for v in adjust.data:
    x,y,z=t@v.co
    v.co=it@Vector((x,y-.00084*exp(-((z-1.386)/.011)**2)*smooth((-y-.05)*35),z))
# A broken band on the true 3D bangs. Ray tests avoid drawing across the air.
hairparts=[o for o in old if o.name.startswith(('Outer bangs','Wisp','Bangs','Crown','Temple veil','Side lock'))]
surfs=[tree_for(o) for o in hairparts]
def hairAt(x,z):
    return min(f(x,z) for f in surfs)
import random
rng=random.Random(127)
for s in (-1,1):
    for k in range(144):
        x=s*rng.uniform(.003,.090)
        z=1.523+.007*sin(87*x)+rng.uniform(-.003,.003)
        if abs(x)<.033 and rng.random()<.46:continue
        d=.001+rng.random()**2*.010
        pp=[]
        for j in range(10):
            a=j/9
            z1=z+d*(1-2*a)
            x1=x+s*d*(a-.5)*.58
            y=hairAt(x1,z1)
            if y>-.024 or (pp and abs(y-pp[-1][1])>.0035):break
            pp.append((x1,y-.00054,z1,sin(pi*a)**.90))
        if len(pp)==10:line('Glint',pp,subgloss if k%3 else gloss,rng.uniform(.00023,.00059))
    for k in range(6):
        pp=[]
        for j in range(31):
            u=j/30
            x=s*(.010+.010*k+.019*sin(u*pi*.8))
            z=1.59-.003*k-.085*u
            y=hairAt(x,z)
            if y>-.05 or (pp and abs(y-pp[-1][1])>.003):break
            pp.append((x,y-.00064,z,sin(pi*u)**1.6))
        if len(pp)>7:line('Line of hair',pp,trace,.00042)
# Thin, camera-independent inverted hulls define the jacket collar, jaw and locks.
def border(col):
    m=ink("Inked reverse • "+col,col)
    n=m.node_tree.nodes; wire=m.node_tree.links.new
    e=next(k for k in n if k.type=='EMISSION')
    out=next(k for k in n if k.type=='OUTPUT_MATERIAL')
    g=n.new('ShaderNodeNewGeometry')
    tr=n.new('ShaderNodeBsdfTransparent')
    mix=n.new('ShaderNodeMixShader')
    g.location=(-200,0);tr.location=(360,-110)
    mix.location=(720,90);out.location=(940,80)
    wire(g.outputs['Backfacing'],mix.inputs[0])
    wire(tr.outputs[0],mix.inputs[1]);wire(e.outputs[0],mix.inputs[2])
    wire(mix.outputs[0],out.inputs[0])
    return m
brown=border('30151b')
graph=border('343141')
jaw=border('4e2d2b')
sc.cycles.transparent_max_bounces=24
for o in old:
    if o.type!='MESH' or o.hide_render:continue
    m=o.active_material
    if m not in (skin,hair,darkhair,coat,tie,shirt):continue
    # Side labels for the eye are independent. Long hair tapers into the torso.
    if o==face or m in (skin,hair,darkhair,coat,tie,shirt):
        h=o.copy()
        h.name='Outline • '+o.name
        sc.collection.objects.link(h)
        h.hide_select=True
        h.display_type='WIRE'
        for ms in h.material_slots:
            ms.link='OBJECT'
            ms.material=jaw if m==skin else brown if m in (hair,darkhair,tie) else graph
        mod=h.modifiers.new('Ink width • world','DISPLACE')
        mod.direction='NORMAL'
        mod.mid_level=0.
        mod.strength=(.00062 if o==face else .00053 if m in (hair,darkhair) else .00059) / max(.001,max(map(abs,h.scale)))
# Let the lower lengths trail the skull. The top stays locked to the scalp.
drapes=[]
for o in old:
    if not o.name.startswith(('Front curl','Curl filament','Side fall','Layer ')):continue
    o.shape_key_add(name='Basis')
    world=o.matrix_world.copy();inv=world.inverted()
    for d in [-1,1]:
        key=o.shape_key_add(name='Drape '+str(d))
        for v in key.data:
            p=world @ v.co
            t=smooth((1.47-p.z)/.23)
            phi=-d*radians(21)*t
            x=p.x;y=p.y+.021
            p.x=cos(phi)*x-sin(phi)*y
            p.y=sin(phi)*x+cos(phi)*y-.021
            if o.name.startswith(('Front curl','Curl filament')):p.y-=.022*t
            else:p.y+=.018*t
            v.co=inv@p
        drapes.append((d,key))
for j in range(49):
    sc.frame_set(j+1)
    theta=(j-24)*3
    th=radians(theta)
    head.rotation_euler=(radians(1.5*(1-cos(th))),radians(-1.1*sin(th)),th)
    body.rotation_euler.z=th*.68
    head.keyframe_insert(data_path='rotation_euler')
    body.keyframe_insert(data_path='rotation_euler')
    adjust.value=smooth(abs(theta)/71)
    adjust.keyframe_insert(data_path='value')
    for d,key in drapes:
        key.value=max(d*theta/72,0);key.keyframe_insert(data_path='value')
sc.frame_set(25)
if args.save:bpy.ops.wm.save_as_mainfile(filepath=str(dst/'Portrait-study.blend'),compress=True,copy=True)
def render(j,mode):
    sc.frame_set(j+1)
    for key in eyes:key.value=mode
    speech.value=mode
    sc.render.filepath=str(dst/(('aux' if mode else 'turn')+('%02d.png'%j)))
    bpy.ops.render.render(write_still=True)
for j in (range(49) if args.frames=='all' else [int(s) for s in args.frames.split(',')]):
    render(j,0)
    if args.alt:render(j,1)
