"""Render the actual saved Blender layers without saving any changes."""
import bpy,sys
from pathlib import Path
sc=bpy.context.scene
p=Path(__file__).resolve().parents[2]/'audit'/'Workshop'
p.mkdir(parents=True,exist_ok=True)
is_take='Motion' in bpy.data.filepath
bpy.context.preferences.filepaths.save_version=0
sc.render.image_settings.file_format='PNG'
sc.render.resolution_percentage=66
sc.display.render_aa='8'
# The review PNGs record the camera, scene and frame, never absolute paths or wall time.
sc.render.use_stamp_filename=False
sc.render.use_stamp_date=False
sc.render.use_stamp_render_time=False
for i,f in ([(0,157),(0,230),(0,302),(1,302),(2,157),(3,230),(4,157)] if is_take else [(j,1) for j in range(5)]+[(0,91),(0,181),(0,361)]):
    for j,v in enumerate(sc.view_layers):v.use=i==j
    bpy.context.window.view_layer=sc.view_layers[i]
    sc.frame_set(f)
    sc.render.filepath=str(p/(('Take' if is_take else 'Turn')+f'-{i}-{f:03}.png'))
    print('Workshop',sc.render.filepath,flush=True)
    bpy.ops.render.render(write_still=True,layer=sc.view_layers[i].name)
