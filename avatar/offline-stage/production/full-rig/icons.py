
"""Render a real representative pose into each Action's native asset preview."""
from pathlib import Path
import bpy, json

# Fraction of the clip where the silhouette or gesture reads clearly.
PEAK=dict(wave=.30,nod=.36,wink=.34,raise_hand=.41,explain=.39,ponder=.60,shake_head=.35,
          shrug=.41,hands_on_hips=.61,cheer=.41,peace=.4,clap=.318,high_five=.49,stretch=.397,
          look_left=.31,look_right=.31,dance=.181,victory=.39,balance=.318,farewell=.41,heart=.47,
          check_time=.56,idea=.585,beckon=.546,point_down=.325,point_up=.416,surprised=.31,welcome=.58,
          present=.54,facepalm=.61,reach=.92,store=.39,return_file=.23,offer=.48,tilt_head=.43,
          blush=.56,yawn=.44,adjust_tie=.4,listen=.51,stop_palm=.44,thumbs_up=.47,fix_hair=.56)
CLOSE={'wink','nod','shake_head','look_left','look_right','tilt_head','blush','sigh','idle_study','laugh','yawn','listen','shush','rub_eye'}
HANDS={'ponder','peace','salute','heart','clap','facepalm','cross_arms','cheer','adjust_tie','check_time','surprised','apologize','high_five','idea','thumbs_up','beckon'}
LARGE={'balance','dance','stretch','welcome','victory','point_left','point_right','present','point_up','raise_hand','shrug','explain','farewell'}
def render_icons(scene,arm,table,cache,log):
    cards=cache/'icons'
    cards.mkdir(exist_ok=True)
    render=scene.render
    names=['engine','filepath','resolution_x','resolution_y','resolution_percentage','film_transparent','use_single_layer']
    previous={key:getattr(render,key) for key in names}
    original_layer=bpy.context.window.view_layer
    layers=[(l,l.use) for l in scene.view_layers]
    current=scene.frame_current
    previous_camera=scene.camera
    aa=scene.display.render_aa
    cam=next(o for o in scene.objects if o.type=='CAMERA' and o.name.startswith('01'))
    saved_z,scale=cam.location.z,cam.data.ortho_scale
    face=next(o for o in scene.objects if o.type=='CAMERA' and o.name.startswith('03'))
    row={}
    for item in table:row.setdefault(item['key'],item)
    library={}
    try:
        classic=scene.view_layers[0];bpy.context.window.view_layer=classic
        for layer,_ in layers:layer.use=layer==classic
        render.engine='BLENDER_WORKBENCH';scene.display.render_aa='5'
        render.dither_intensity=0
        render.resolution_x=render.resolution_y=228;render.resolution_percentage=100
        render.use_single_layer=True;render.film_transparent=False
        for act in sorted(bpy.data.actions,key=lambda a:a.name):
            if 'Clip' not in act:continue
            key=act['Clip']
            t=row[key]
            stride=key.startswith('stride_')
            phase=PEAK.get(key,.5)
            if stride:phase=[0,.498,.423,.55,.484,.423,.521][int(key[-1])]
            frame=round(t['start']+(t['end']-t['start'])*phase)
            scene.camera=face if key in CLOSE else cam
            cam.data.ortho_scale,cam.location.z=(
                 (1.86,.864) if stride or key in {'balance','dance'} else
                 (1.46,1.249) if key in LARGE else
                 (.841,1.299) if key in HANDS else (1.052,1.235))
            if key in {'adjust_tie','check_time','heart'}:cam.location.z=1.246
            scene.frame_set(frame)
            out=cards/(key+'.png');render.filepath=str(out)
            bpy.ops.render.render(write_still=True,layer=classic.name,scene=scene.name)
            with bpy.context.temp_override(id=act):
                if 'FINISHED' not in bpy.ops.ed.lib_id_load_custom_preview(filepath=str(out)):
                    raise RuntimeError('Could not create preview for '+key)
            if not act.preview or not act.preview.is_image_custom or not act.preview.image_size[0]:
                raise RuntimeError('Missing preview for '+key)
            act['Preview frame']=int(frame)
            library[key]=dict(frame=frame,title=act.name,start=t['start'],end=t['end'],camera=scene.camera.name)
    finally:
        for layer,flag in layers:layer.use=flag
        bpy.context.window.view_layer=original_layer
        scene.camera=previous_camera
        cam.location.z=saved_z;cam.data.ortho_scale=scale
        for key,v in previous.items():setattr(render,key,v)
        scene.display.render_aa=aa
        scene.frame_set(current)
    (cache/'icons.json').write_text(json.dumps(library,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    log('Native Action thumbnails',len(library))
