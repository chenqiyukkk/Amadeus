"""Actual Blender Workbench stills from the saved scene. No writes to the .blend."""
import bpy, json, sys, os, re, time, math
from pathlib import Path
HERE=Path(__file__).resolve().parent
CACHE=HERE/'.build'
TARGET=CACHE/'candidate.blend' if os.environ.get('RIG_CANDIDATE')=='1' else HERE/'Atelier-Full-Rig.blend'
START=time.monotonic()
def log(*s):print('PROOF %.1fs'%(time.monotonic()-START),*s,flush=True)
def main():
    requests=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    bpy.ops.wm.open_mainfile(filepath=str(TARGET),use_scripts=False,load_ui=True)
    scene=bpy.context.scene
    scene.render.engine=os.environ.get('RIG_ENGINE','BLENDER_WORKBENCH')
    scene.cycles.device='CPU';scene.cycles.samples=int(os.environ.get('RIG_SAMPLES','2'));scene.cycles.use_denoising=False
    scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_percentage=int(os.environ.get('RIG_SIZE','78'))
    scene.render.use_single_layer=True
    scene.render.use_persistent_data=False
    out=HERE/'proof' if not requests else CACHE/'proof'
    out.mkdir(exist_ok=True)
    rig=next(o for o in scene.objects if o.type=='ARMATURE' and 'Body signature' in o)
    table={s.action['Clip']:dict(start=int(s.frame_start),end=int(s.frame_end),title=s.name)
           for s in rig.animation_data.nla_tracks[0].strips}
    cams={o.name[:2]:o for o in scene.objects if o.type=='CAMERA'}
    specs=requests or ['A.idle.0.01','B.idle.0.01',
                       'A.wave.33.01','A.cross_arms.53.01','A.stretch.44.01','A.stride_l6.45.01',
                       'B.heart.5.01','B.check_time.56.01','B.dance.4.01','B.stride_r5.43.01',
                       'A.wink.42.03','A.look_left.36.03','B.laugh.46.03','B.fix_hair.51.03',
                       'A.stride_l6.5.03','B.stride_r6.5.03']
    rows=[]
    for q in specs:
        if not re.fullmatch(r'[AB]\.\w+\.\d+\.0[1-4]',q):raise ValueError(q)
        wear,clip,phase,camera=q.split('.')
        row=table[clip]
        frame=round(row['start']+float('0.'+phase)*(row['end']-row['start']))
        if phase=='100':frame=row['end']
        layer=scene.view_layers[int(wear=='B')]
        bpy.context.window.view_layer=layer
        for item in scene.view_layers:item.use=item==layer
        scene.camera=cams[camera]
        scene.frame_set(frame)
        scene.render.filepath=str(out/(q+'.png'))
        log(q,'frame',frame,'layer',layer.name)
        bpy.ops.render.render(write_still=True,layer=layer.name,scene=scene.name)
        rows.append(dict(clip=clip,wear=wear,camera=camera,file=q+'.png',frame=frame,title=row['title']))
    (out/'proof.json').write_text(json.dumps(dict(blend=TARGET.name,version=bpy.app.version_string,engine=scene.render.engine,frames=rows),ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    log('Done',len(specs),'images')
if __name__=='__main__':main()
