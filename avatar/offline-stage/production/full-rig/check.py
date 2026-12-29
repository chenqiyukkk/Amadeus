"""Re-open the saved asset and compare actual depsgraph output with the Three rig."""
from pathlib import Path
import bpy, sys, json, time, math, os, hashlib, gc
import numpy as np
from mathutils import Vector,Quaternion
HERE=Path(__file__).resolve().parent
CACHE=HERE/'.build'
TARGET=CACHE/'candidate.blend' if os.environ.get('RIG_CANDIDATE')=='1' else HERE/'Atelier-Full-Rig.blend'
STAGE=(HERE/os.environ.get('RIG_STAGE','../performance')).resolve()
START=time.monotonic()
def log(*values):
    print('CHECK %.2fs'%(time.monotonic()-START),*values,flush=True)
def must(flag,why):
    if not flag:raise RuntimeError(why)
def read(name):
    return json.loads((CACHE/name).read_text(encoding='utf-8'))
def at(scene,f):
    i=math.floor(f)
    scene.frame_set(int(i),subframe=f-i)
    return bpy.context.evaluated_depsgraph_get()
def max_v(d,k,value,**kw):
    if k not in d or d[k]['mm']<value:d[k]=dict(mm=float(value),**kw)
def convert(v):
    return Vector((v[0],-v[2],v[1]))
def head_probe(scene,arm,names):
    """Turn the reference dials with all actions muted, then measure actual
    mesh motion on a vertex with a large registered displacement per key."""
    scene.frame_set(1)
    arm.animation_data.nla_tracks[0].mute=True
    p=arm.pose.bones['Head']
    def update():
        arm.update_tag()
        bpy.context.view_layer.update()
        return bpy.context.evaluated_depsgraph_get()
    def coords(k):
        a=np.empty(len(k.data)*3,dtype=np.float32)
        k.data.foreach_get('co',a)
        return a.reshape(-1,3)
    for n in names:p[n]=0.
    dg=update()
    todo={}
    for o in scene.objects:
        if not o.get('Atelier surface') or not o.data.shape_keys:continue
        keys=o.data.shape_keys.key_blocks
        base=coords(keys[0])
        for k in keys[1:]:
            n=k.name
            if n.endswith('°'):
                if not o['Atelier surface'].startswith('01 '):continue
                axis='Facing';level=float(n[2:-1])*(-1 if n.startswith('L ') else 1)
            else:
                axis,x=n.rsplit('  ',1);level=float(x)
            delta=np.linalg.norm(coords(k)-base,axis=1)
            v=int(np.argmax(delta))
            length=float(delta[v])*1000
            if n in todo and todo[n][0]>length:continue
            todo[n]=(length,o,v,axis,level,o.evaluated_get(dg).data.vertices[v].co.copy())
    result={}
    for key,(expected,o,v,axis,level,start) in todo.items():
        p[axis]=level
        dg=update()
        end=o.evaluated_get(dg).data.vertices[v].co
        measured=(end-start).length*1000
        result[key]=dict(mesh=o.name,vertex=v,expectedMm=expected,measuredMm=measured)
        must(abs(measured-expected)<.03,'Shape driver mismatch '+key+' '+str(result[key]))
        p[axis]=0.
    must(len([k for k in result if k.endswith('°')])==8,'Missing a facing profile')
    must(all(any(k.startswith(a+'  ') for k in result) for a in arm['Hair channels'].split(' | ')),'Unaffected hair guide')
    update()
    return result
def travel_probe(scene,arm,meta,surfaces):
    """Test the real node group at three heights for either walking direction."""
    if not arm['Travel rails']:return {}
    mantle=next(o for o in scene.objects if o.get('Atelier surface','').startswith('03 '))
    data=next(o for o in surfaces if o['name']==mantle['Atelier surface'])
    n=(data['nu']+1)*(data['nv']+1)
    xyz=np.fromfile(STAGE/'volume.bin',dtype='<f4',count=n*5,offset=data['offset']).reshape(n,5)
    ids=[int(np.abs(xyz[:,1]-level).argmin()) for level in (770,1170,1710)]
    names=meta['headControls']
    channels=names[10:]
    sx,sy,sz=meta['headScale']
    p=arm.pose.bones['Head']
    def update():
        arm.update_tag()
        bpy.context.view_layer.update()
        obj=mantle.evaluated_get(bpy.context.evaluated_depsgraph_get())
        return [np.array(obj.data.vertices[i].co) for i in ids]
    def smooth(a,b,v):
        k=max(0,min(1,(v-a)/(b-a)))
        return k*k*(3-2*k)
    result={}
    for shot in ('stride_l6','stride_r6'):
        t=next(t for t in meta['tracks'] if t['id']==shot)
        pose=max(t['controls'],key=lambda a:abs(a[names.index('Tip drift')]))
        for key in channels:p[key]=0.
        p['Facing']=pose[0]
        baseline=update()
        for key,x in zip(channels,pose[10:],strict=True):p[key]=x
        actual=update()
        a,b,c,rise,impulse=pose[10:]
        yaw=math.radians(pose[0])
        rows=[]
        for i,start,end in zip(ids,baseline,actual,strict=True):
            y=float(xyz[i,1])
            root=smooth(454,1180,y);mid=smooth(561,1283,y);tip=smooth(1014,1824,y)
            chain=a+(b-a)*mid
            target=chain+(c-chain)*tip
            lag=root*(target+(chain-target)*.36*.42)
            move=lag+root*impulse*tip*(.18+.42*.89)
            bounce=root*rise*(.28+.53*tip)
            height=.52*lag*lag/(.36*max(45,y-414))-bounce
            expected=np.array([math.cos(yaw)*move*sx,-math.sin(yaw)*move*sz,height*sy])
            value=(end-start)*1000.
            error=float(np.linalg.norm(value-expected))
            rows.append(dict(sourceHeight=y,targetMm=expected.tolist(),measuredMm=value.tolist(),errorMm=error))
            must(error<.03,'Unexpected lag on '+shot+' '+str(rows[-1]))
        result[shot]=rows
    for key in channels+['Facing']:p[key]=0.
    update()
    return result
def check():
    sys.path.insert(0,str(HERE))
    from audit import snapshot
    bpy.ops.wm.open_mainfile(filepath=str(TARGET),use_scripts=False,load_ui=True)
    scene=bpy.context.scene
    meta=read('rig.json')
    surface_data=json.loads((STAGE/'volume.json').read_text(encoding='utf-8'))
    arm,=[o for o in scene.objects if o.type=='ARMATURE' and 'Body signature' in o]
    must(arm['Source']==meta['inputs']['hash'] and arm['Body signature']==meta['inputs']['bodyHash'],'Source mismatch. Rebuild after the current revision is stable.')
    strips=arm.animation_data.nla_tracks[0].strips
    rows=[dict(key=s.action['Clip'],start=int(s.frame_start),end=int(s.frame_end)) for s in strips]
    clips={c['id']:c for c in meta['tracks']}
    stats={'source':meta['inputs']['hash'],'archive':hashlib.sha256(TARGET.read_bytes()).hexdigest(),
           'blender':bpy.app.version_string,'frames':scene.frame_end,'strips':len(rows),
           'actions':len(bpy.data.actions),'sampledPoses':0,'landmarks':0,'points':0,'errors':{},'costumes':{}}
    must(not bpy.data.libraries,'The project has external linked Blender data.')
    must(not [t for t in bpy.data.texts if t.use_module],'Executable text module present')
    maps=[i for i in bpy.data.images if i.type=='IMAGE' and i.users>0]
    stats['packedMaps']=sum(im.packed_file is not None for im in maps)
    names=bpy.utils.blend_paths(absolute=False,packed=True,local=True)
    names.extend(v for im in maps for v in [im.filepath_raw,*(p.filepath for p in im.packed_files)])
    stats['absoluteAssetPaths']=sum(1 for v in names if v and not v.startswith('//') and Path(v).is_absolute())
    must(not stats['absoluteAssetPaths'],'An embedded asset retained an absolute source path')
    stats['sourceGLB']=meta['glb']
    stats['sourceFiles']=meta['inputs']['files']
    stats['headSurfaces']=len(surface_data)
    stats['headSourceVertices']=sum((o['nu']+1)*(o['nv']+1) for o in surface_data)
    stats['joints']=len(arm.pose.bones)
    stats['sourcePoses']=meta['frames']
    stats['bodySignature']=arm['Body signature']
    stats['integrity']=snapshot(arm)
    must(stats['integrity']==dict(bodyAndMaps=arm['Wardrobe digest'],animation=arm['Animation digest']),'Clothing maps or motion differ after save.')
    stats['actionPreviews']=sum(1 for a in bpy.data.actions if a.asset_data and a.preview and a.preview.is_image_custom and a.preview.image_size[0]>=200)
    if '--without-icons' not in sys.argv:must(stats['actionPreviews']==len(clips),'Incomplete asset previews')
    areas=[a for w in bpy.data.workspaces if 'Clips' in w.name for s in w.screens for a in s.areas]
    must(any(a.type=='NLA_EDITOR' for a in areas) and any(a.ui_type=='ASSETS' for a in areas),'Missing native NLA or asset browser')
    view=next(a.spaces.active for a in bpy.context.screen.areas if a.type=='VIEW_3D')
    must(view.shading.type=='SOLID' and view.shading.color_type=='TEXTURE' and not view.overlay.show_overlays,'Incorrect preview display')
    must(scene.render.engine=='BLENDER_WORKBENCH' and scene.camera.name.startswith('01') and scene.frame_current==1,'Frame, camera or engine did not reset')
    must(len(maps)==stats['packedMaps'] and len(maps)>=len(surface_data),'Missing image data')
    must(len(scene.view_layers)==2 and bpy.context.view_layer.name==scene.view_layers[0].name,'Unexpected default view layer')
    must(len(arm.pose.bones)==len(meta['bones']),'Incorrect bone count')
    must(len(bpy.data.actions)==len(clips),'Unexpected action data blocks')
    must(len(scene.timeline_markers)==len(rows)==len(clips)+2,'Missing cue marker')
    must({t.frame for t in scene.timeline_markers}=={r['start'] for r in rows},'Cue timing differs from NLA')
    must(set(clips)=={r['key'] for r in rows},'Incorrect clip sequence')
    must(all(a['end']==b['start'] for a,b in zip(rows,rows[1:])),'Gap or overlap between actions')
    must(len(arm.animation_data.nla_tracks)==1 and len(arm.animation_data.nla_tracks[0].strips)==len(rows),'Missing strip')
    must(not arm.animation_data.action,'Underlying sequence masked by an active Action')
    must(bpy.context.view_layer.objects.active==arm,'The rig must be active on open')
    for strip,row in zip(arm.animation_data.nla_tracks[0].strips,rows,strict=True):
        must(strip.action['Clip']==row['key'] and strip.action_slot,'Unbound NLA action')
        must(abs(strip.frame_start-row['start'])<1e-5 and abs(strip.frame_end-row['end'])<1e-5,'Invalid strip timing')
        must(row['end']-row['start']==math.floor(30*clips[row['key']]['seconds']+.5),'Unexpected clip duration')
    probes=(CACHE/'probes.bin').read_bytes()
    surfaces={o.get('Surface'):o for o in bpy.context.view_layer.objects if o.get('Surface')}
    watched=[(surfaces[s['name']],s['points']) for s in meta['watch']]
    status={}
    log('Opened',len(clips),'actions,',len(arm.pose.bones),'joints,',len(maps),'maps')
    for j,row in enumerate(rows):
        key=row['key'];clip=clips[key]
        for sample in clip['checks']:
            f=row['start']+sample['i']*(row['end']-row['start'])/(clip['n']-1)
            dg=at(scene,f)
            evaluated=arm.evaluated_get(dg)
            local={}
            for name,p in sample['landmarks'].items():
                actual=evaluated.matrix_world @ evaluated.pose.bones[name].matrix.translation
                err=(actual-convert(p)).length*1000
                max_v(stats['errors'],'joints',err,clip=key,time=f,bone=name)
                max_v(local,'joints',err,bone=name)
                stats['landmarks']+=1
            q=sample['verts']
            ref=np.frombuffer(probes,offset=q['offset'],count=q['count'],dtype='<f4').reshape(len(watched),-1,3)
            for z,(ob,indices) in enumerate(watched):
                shown=ob.evaluated_get(dg)
                point=shown.data.vertices
                for k,index in enumerate(indices):
                    p=shown.matrix_world @ point[index].co
                    err=(p-convert(ref[z,k])).length*1000
                    max_v(stats['errors'],'surface',err,clip=key,time=f,mesh=ob.name,vertex=index)
                    max_v(local,'surface',err,mesh=ob.name)
                    stats['points']+=1
            stats['sampledPoses']+=1
            if local['joints']['mm']>.03 or local['surface']['mm']>.12:
                status.setdefault(key,[]).append(dict(time=f,**local))
        if j%18==0:log(j+1,'strips',stats['sampledPoses'],'pose samples')
    # Re-evaluate the second outfit against the independently posed lab rig,
    # including the long coat, cuffs, button, tie and sleeve surfaces.
    bpy.context.window.view_layer=scene.view_layers[1]
    lab={o.get('Surface'):o for o in bpy.context.view_layer.objects if o.get('Surface')}
    details=[(lab[s['name']],s['points']) for s in meta['labWatch']]
    stats['labPoints']=0;stats['labSamples']=0
    for row in rows:
        key=row['key'];clip=clips[key]
        for sample in clip['checks']:
            f=row['start']+sample['i']*(row['end']-row['start'])/(clip['n']-1)
            dg=at(scene,f)
            q=sample['labVerts']
            ref=np.frombuffer(probes,offset=q['offset'],count=q['count'],dtype='<f4').reshape(len(details),-1,3)
            for z,(ob,indices) in enumerate(details):
                shown=ob.evaluated_get(dg);point=shown.data.vertices
                for k,index in enumerate(indices):
                    v=shown.matrix_world @ point[index].co
                    err=(v-convert(ref[z,k])).length*1000
                    max_v(stats['errors'],'lab',err,clip=key,time=f,mesh=ob.name,vertex=index)
                    if err>.12:status.setdefault(key,[]).append(dict(time=f,mesh=ob.name,mm=err))
                    stats['labPoints']+=1
            stats['labSamples']+=1
    log('Lab',stats['labSamples'],'pose samples,',stats['labPoints'],'coat and sleeve checks')
    bpy.context.window.view_layer=scene.view_layers[0]
    stats['outliers']=status
    checks=[]
    for key,phase in [('wave',.45),('wink',.43),('peace',.5),('laugh',.55),('look_left',.35),('look_right',.35),('yawn',.5),('stride_l6',.42),('stride_r6',.54),
                      ('bow',.47),('fix_hair',.451),('fix_hair',.578),('fix_hair',.718),('fix_hair',.89)]:
        row=next(r for r in rows if r['key']==key);clip=clips[key]
        i=round((clip['n']-1)*phase)
        f=row['start']+(row['end']-row['start'])*i/(clip['n']-1)
        dg=at(scene,f)
        face=next(o for o in scene.objects if o.get('Atelier surface','').startswith('01 '))
        actual=face.evaluated_get(dg)
        expected=clip['controls'][i]
        pb=arm.evaluated_get(dg).pose.bones['Head']
        values=[pb[k] for k in meta['headControls']]
        mods=[list(actual.modifiers['Ink • '+name].offset) for name in ['Eyes','Mouth']]
        grids=[arm[n+' grid'] for n in ['Eyes','Mouth']]
        targets=[[(k%w)/w,int(k//w)/h] for k,(w,h) in zip(expected[1:3],grids)]
        checks.append(dict(clip=key,frame=f,controls=values,target=expected,offsets=mods,expectedOffsets=targets))
    stats['face']=checks
    stats['headControls']=meta['headControls']
    stats['hairChannels']=arm['Hair channels'].split(' | ')
    stats['shapeKeys']=sum(len(k.key_blocks)-1 for k in bpy.data.shape_keys)
    if 'groom.x' in (STAGE/'vertex.glsl').read_text(encoding='utf-8'):
        must(set(meta['headControls'][3:10])<=set(stats['hairChannels']),'Missing the hand-contact channels')
    bad=[]
    for block in [*bpy.data.objects,*bpy.data.shape_keys,*bpy.data.node_groups]:
        if block.animation_data:
            for curve in block.animation_data.drivers:
                if not curve.driver.is_valid or not curve.driver.is_simple_expression:
                    bad.append(block.name+' / '+curve.data_path)
    stats['invalidDrivers']=bad
    for layer in scene.view_layers:
        bpy.context.window.view_layer=layer
        dg=at(scene,1)
        present=[o for o in layer.objects if o.type=='MESH']
        names={o.get('Surface') for o in present}
        is_classic=layer==scene.view_layers[0]
        must(('Oxford' in names)==is_classic and ('Body_Coat_shell_1' in names)!=is_classic,'Invalid wardrobe visibility')
        must({o['Atelier surface'] for o in present if 'Atelier surface' in o}=={d['name'] for d in surface_data},'Missing head part')
        stats['costumes'][layer.name]=dict(meshes=len(present),points=sum(len(o.data.vertices) for o in present))
    stats['shapeProbe']=head_probe(scene,arm,meta['headControls'])
    stats['travelProbe']=travel_probe(scene,arm,meta,surface_data)
    if arm['Live sleeve controls']:
        arm.animation_data.nla_tracks[0].mute=True
        scene.frame_set(1)
        arm.pose.bones['Elbow_R'].rotation_quaternion=Quaternion((1,0,0),math.pi*.67)
        arm.update_tag()
        bpy.context.view_layer.update()
        drawn=arm.evaluated_get(bpy.context.evaluated_depsgraph_get())
        folds=[b for b in drawn.pose.bones if b.name.startswith('Drape_R_Fold')]
        folds.sort(key=lambda b:-int(b.name.split('Fold')[1]))
        angles=[math.degrees(b.rotation_quaternion.angle) for b in folds]
        scale=float(drawn.pose.bones['Drape_R_Fold0'].scale[0])
        stats['liveSleeve']=dict(elbow=120.6,creases=angles,expansion=scale)
        must(len(angles)==11 and min(angles)<2 and max(angles)>118 and abs(angles[5]-60.3)<.02 and 1.10<scale<1.11,'Elbow edit no longer drives the sleeve')
        must(all(a<b for a,b in zip(angles,angles[1:])) or all(a>b for a,b in zip(angles,angles[1:])),'Inverted cloth rotation')
    stats['durationSec']=round(time.monotonic()-START,3)
    out=CACHE if os.environ.get('RIG_CANDIDATE')=='1' else HERE
    report=CACHE/'verification.json' if os.environ.get('RIG_CHECK_ONLY')=='1' else out/'Rig-check.json'
    report.write_text(json.dumps(stats,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    log('Errors',stats['errors'],'outlier clips',len(status),'bad drivers',len(bad))
    must(not bad,'Invalid or non-simple control drivers')
    must(not status,'Joint or skinning drift exceeded tolerance. See Rig-check.json.')
    for q in checks:
        must(np.max(np.abs(np.array(q['offsets'])-q['expectedOffsets']))<.0001,'Wrong eye or mouth mapping '+q['clip'])
        must(np.max(np.abs(np.array(q['controls'])-q['target']))<.003,'Wrong head cue '+q['clip'])
    log('PASS',stats['sampledPoses'],'pose samples per outfit,',stats['points']+stats['labPoints'],'mesh point checks')
if __name__=='__main__':check()
