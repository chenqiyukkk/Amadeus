"""Pack neutral, editable cel maps for the head and render an independent Blender check."""
import bpy, json
from pathlib import Path
dst=Path(__file__).resolve().parent
study=dst/'Atelier-Head.blend'
bpy.ops.wm.open_mainfile(filepath=str(dst/'InkHead.blend'),load_ui=False)
sc=bpy.context.scene
surfaces=json.loads((dst/'volume.json').read_text(encoding='utf8'))
for i,d in enumerate(surfaces):
    ob=bpy.data.objects[d['name']]
    me=ob.data
    nu,nv=d['nu'],d['nv']
    assert len(me.vertices)==(nu+1)*(nv+1)
    uv=me.uv_layers.new(name='Cel')
    for lp in me.loops:
        v=lp.vertex_index
        uv.data[lp.index].uv=((v%(nu+1))/nu,1-(v//(nu+1))/nv)
    me.uv_layers.active=uv
    uv.active_render=True
    pic=bpy.data.images.load(str(dst/'silk'/f'{i}.png'))
    pic.name='Unlit • '+d['name'];pic.pack();pic.filepath_raw='//silk/'+str(i)+'.png'
    for entry in pic.packed_files:entry.filepath=pic.filepath_raw
    mat=bpy.data.materials.new('Ink • '+d['name'])
    mat.use_nodes=True
    mat.diffuse_color=me.materials[0].diffuse_color
    ns=mat.node_tree.nodes;links=mat.node_tree.links;ns.clear()
    tex=ns.new('ShaderNodeTexImage');tex.image=pic;tex.extension='EXTEND';tex.location=(-550,100)
    coords=ns.new('ShaderNodeUVMap');coords.uv_map='Cel';coords.location=(-800,100)
    emission=ns.new('ShaderNodeEmission');emission.location=(-155,100)
    final=ns.new('ShaderNodeOutputMaterial');final.location=(100,100)
    links.new(coords.outputs[0],tex.inputs[0]);links.new(tex.outputs[0],emission.inputs[0]);links.new(emission.outputs[0],final.inputs[0])
    ns.active=tex
    me.materials[0]=mat
sc.frame_set(25)
sc.render.fps=24;sc.render.engine='CYCLES';sc.cycles.samples=4;sc.cycles.use_denoising=False
sc.render.resolution_x=900;sc.render.resolution_y=1000;sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA'
sc.render.filepath='//review/blender-proof.png'
sc.camera.data.ortho_scale=.44
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            v=area.spaces.active
            v.region_3d.view_perspective='CAMERA'
            v.overlay.show_overlays=False
            v.shading.type='SOLID';v.shading.light='FLAT';v.shading.color_type='TEXTURE'
sc['Appearance']='Neutral UV textures. The comparison film uses the dynamic ink, strand and face shaders in lens.js.'
sc['Pose']='Frame 25 = front. Frames 1 to 49 = isolated model sheet, no body.'
(dst/'review').mkdir(exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=str(study),compress=True)
bpy.ops.wm.open_mainfile(filepath=str(study))
packed=[i for i in bpy.data.images if i.name.startswith('Unlit') and i.packed_file]
assert len(packed)==len(surfaces)
print('PACKED',len(packed),'UV sets')
bpy.ops.render.render(write_still=True)
