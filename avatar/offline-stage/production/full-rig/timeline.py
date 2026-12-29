"""Native Blender 4.5 actions. No execution of Python is needed when opening the saved file."""
import bpy, json, csv, math, os
from pathlib import Path
import numpy as np

def reduced(values,eps):
    """Keep a common set of times across one rotation or translation."""
    n=len(values)
    mask=np.zeros(n,np.bool_);mask[[0,n-1]]=True
    ranges=[(0,n-1)]
    while ranges:
        a,b=ranges.pop()
        if b-a<2:continue
        f=np.arange(1,b-a,dtype=np.float64)[:,None]/(b-a)
        delta=values[a+1:b]-values[a]-(values[b]-values[a])*f
        row=np.abs(delta).max(axis=1)
        j=int(row.argmax())
        if row[j]>eps:
            m=j+a+1;mask[m]=True
            if m-a>1:ranges.append((a,m))
            if b-m>1:ranges.append((m,b))
    return mask

def create_tracks(arm,axes,scene,meta,here,log,live_cloth=False):
    root=here/'.build'
    data=(root/'motion.bin').read_bytes()
    joints=[s['name'] for s in meta['bones']]
    animation=arm.animation_data_create()
    drive=animation.nla_tracks.new()
    drive.name='01 · 动作预演 / Performances'
    actions={};total_keys=0;total_curves=0
    clips={t['id']:t for t in meta['tracks']}
    def curves(action,path,name,frames,values,default=None,eps=1e-6,stepped=False):
        nonlocal total_keys,total_curves
        if default is not None and np.max(np.abs(values-default))<=eps*.1:return
        mask=np.r_[True,np.any(np.diff(values,axis=0)!=0,axis=1)] if stepped else reduced(values,eps)
        if stepped:mask[-1]=True
        a=frames[mask];v=values[mask]
        for i in range(values.shape[1]):
            if default is not None and np.max(np.abs(values[:,i]-default[i]))<=eps*.1:continue
            curve=action.fcurves.new(path,index=i,action_group=name)
            pts=curve.keyframe_points
            pts.add(len(a))
            xy=np.ascontiguousarray(np.column_stack([a,v[:,i]]),dtype=np.float32)
            pts.foreach_set('co',xy.ravel())
            # CONSTANT and LINEAR have stable RNA values, queried from this Blender build.
            code=bpy.types.Keyframe.bl_rna.properties['interpolation'].enum_items['CONSTANT' if stepped else 'LINEAR'].value
            pts.foreach_set('interpolation',np.full(len(a),code,np.int32))
            curve.update()
            total_keys+=len(a);total_curves+=1
    for t in meta['tracks']:
        ident=t['id'];idx=t['index']
        name=('%02d · '%idx)+t['display']+' / '+ident
        a=bpy.data.actions.new(name);a.use_fake_user=True
        a.slots.new('OBJECT',arm.name)
        n=t['n']
        start=t['samples']['offset']
        raw=np.frombuffer(data,dtype='<f4',offset=start,count=n*len(joints)*10).reshape(n,len(joints),10)
        # Keep the 30 fps schedule. The four 12 fps idle clips retain their
        # original samples on subframes of the 30 fps Blender timeline.
        extent=math.floor(t['seconds']*30+.5)
        f=np.linspace(1,1+extent,n)
        for j,key in enumerate(joints):
            if live_cloth and key.startswith(('Drape_','SleeveFold_','BootShaft_')):continue
            pb=arm.pose.bones[key]
            tr=raw[:,j,:]
            v=tr[:,:3] @ axes[j].T
            q=np.column_stack((tr[:,6],tr[:,3:6]@axes[j].T))
            q/=np.linalg.norm(q,axis=1)[:,None]
            scale=tr[:,7:10]
            curves(a,pb.path_from_id('location'),key,f,v,np.zeros(3),1.4e-6)
            curves(a,pb.path_from_id('rotation_quaternion'),key,f,q,np.array([1.,0,0,0]),1.15e-5)
            curves(a,pb.path_from_id('scale'),key,f,scale,np.ones(3),6e-6)
        control=np.array(t['controls'])
        for i,k in enumerate(meta['headControls']):
            curves(a,'pose.bones["Head"]["'+k+'"]','Head',f,control[:,i:i+1],None,.00002 if i>=5 else .002,stepped=i in (1,2))
        a.use_frame_range=True;a.frame_start=1;a.frame_end=1+extent
        a['Clip']=ident;a['Source fps']=t['fps'];a['Source seconds']=t['seconds']
        a['Anchoring displacement']=t['offset']
        a.asset_mark()
        a.asset_data.description=t['display']+' / '+ident+'  ·  '+str(t['seconds'])+' s'
        actions[ident]=a
        if idx%12==0:log(idx,'actions',total_keys,'keys')
    ordinary=[t['id'] for t in meta['tracks'] if not t['steps'] and t['id'] not in ('offer','store','return_file','reach')]
    order=ordinary+['reach','offer','reach','store','reach','return_file']+[t['id'] for t in meta['tracks'] if t['steps']]
    # One common strip endpoint is intentional. For hand-off strips that
    # endpoint is the held pose, for walking it is the shared landing.
    table=[];cursor=1;first=None
    for i,key in enumerate(order):
        t=clips[key];a=actions[key];name=a.name
        if key=='reach':name='53 · 拾起 → '+clips[order[i+1]]['display']
        stripe=drive.strips.new(name,cursor,a)
        if stripe.action_slot!=a.slots[0]:stripe.action_slot=a.slots[0]
        stripe.name=name
        stripe.extrapolation='NOTHING';stripe.blend_type='REPLACE'
        stripe.use_auto_blend=False;stripe.blend_in=0;stripe.blend_out=0
        stripe.select=first is None
        if first is None:first=stripe
        expected=cursor+int(a.frame_end)-1
        if abs(stripe.frame_start-cursor)>.01 or abs(stripe.frame_end-expected)>.01:
            raise RuntimeError('Strip range mismatch '+name+' '+str((stripe.frame_start,stripe.frame_end,cursor,expected)))
        row=dict(key=key,title=name,number=t['index'],start=cursor,end=expected,seconds=t['seconds'],samples=t['n'],fps=t['fps'])
        table.append(row)
        title='%02d '%t['index']+t['display']
        if key=='reach':title=name
        scene.timeline_markers.new(title,frame=cursor)
        cursor=expected
    scene.frame_start=1;scene.frame_end=cursor
    scene.frame_preview_start=1;scene.frame_preview_end=table[0]['end'];scene.use_preview_range=False
    scene.frame_set(1)
    out=root if os.environ.get('RIG_CANDIDATE')=='1' else here
    with (out/'Timeline.csv').open('w',encoding='utf-8-sig',newline='') as f:
        writer=csv.writer(f);writer.writerow(['编号','片段','动作','起帧','止帧','原时长 (秒)','采样率 (帧/秒)','采样数'])
        for r in table:writer.writerow([r['number'],r['key'],r['title'],r['start'],r['end'],r['seconds'],r['fps'],r['samples']])
    (root/'timeline.json').write_text(json.dumps(table,ensure_ascii=False,indent=1),encoding='utf-8')
    log('NLA',len(actions),'actions',len(table),'strips',cursor,'frames',total_curves,'curves',total_keys,'keys')
    return table,dict(actions=len(actions),strips=len(table),end=cursor,curves=total_curves,keys=total_keys)

def guide(scene,table,live_cloth=False):
    intro='''AMADEUS | Blender 全身动作预演

01  打开与浏览
默认是经典常服。切换窗口右上角的视图层可换成白大褂，两套衣服共用同一个骨架。
按空格播放。下方标记给出动作起帧，帧号也列在本文后半页和 Timeline.csv。
工作区 02 的左侧是资产浏览器，选择「当前文件」即可按缩略图浏览动作。下方是非线性动画编辑器。
按小键盘 0 退出或进入相机视图。小键盘 1 正视，3 侧视。点视图右上角的双圆图标切换叠加层。
要单独循环一段，鼠标放在时间轴上按 P，框选起止帧。Alt P 清除预览范围。

02  检查或修改
骨架名为 01 · 动作骨架 / Amadeus。展开骨架数据中的骨骼集合，可以单独显示手指、头发与衣袖。
打开非线性动画编辑器，选择片段后按 Tab 进入微调模式，再切回 3D 视图。
选骨架，按 Ctrl Tab 进入姿态模式，选关节用 R 调旋转，I 插入关键帧。再回非线性动画编辑器按 Tab 结束微调。
修改前先另存副本。拾起片段被三个交接动作共用，修改会影响三处。
若要新建动作，先在 NLA 中暂时禁用预演轨道，在动作编辑器新建动作，再给姿态骨骼插关键帧。
打开骨架前置显示与叠加层后可见各关节。中性表情可在 Head 骨骼自定义属性中设置。
Facing 为水平朝向角，Eyes 与 Mouth 为眼睛和嘴型的色格编号。表情为分档预览。
Eyes 设为 0 正常，3 闭眼，4 或 5 单眼，16–19 与 24–27 侧视，20–23 脸红。Mouth 设为 0 正常，2 微笑，4 张嘴。
Hair pitch 和 Hair roll 补偿低头与侧倾时的悬垂方向。Fringe lag 是刘海相对头部的滞后幅度。
整理头发时，Fringe press、Temple press、Lock lift 与 Tip lift 依次带动额发、鬓角、长发和发尾。
Nape drift、Shoulder drift 与 Tip drift 给出水平偏移量。Hair bounce 与 Hair impulse 控制步行时的弹动，单位为毫米。
Grip_R 是物体跟随右手的锚点，不连接文件系统。

03  范围
工程用于排姿。衣服与头发使用静态色稿，九组头部三维轮廓之间插值，面部按分区选择色格。
最终轮廓线、投影、发束碰撞、嘴型与连续表情仍由离线 GLSL 着色器生成。
保存 Blender 文件不会自动更改桌宠。要调整正式动作，请回到 character/acting.js 或 performance/performances.cjs。
相机 01 跟随左右位移，相机 02 固定，方便检查脚掌着地。向右走的起点移到了对应左行的落点。
场景以每秒 30 帧显示。待机保留每秒 12 个原始采样，放在子帧并线性插值。

04  时间轴
'''
    if live_cloth:
        extra='旋转 Shoulder 或 Elbow 时，袖子骨骼会自动跟随。保持四元数旋转模式。'
    else:extra='衣袖形状记录在 Drape 辅助骨上。大幅改肘时可打开衣袖集合，配合调整这些辅助骨。'
    intro=intro.replace('Grip_R 是',extra+'\nGrip_R 是')
    content=intro+'\n'.join('%4d – %4d     %s'%(t['start'],t['end'],t['title']) for t in table)+'\n'
    text=bpy.data.texts.new('00 · 先读我 / READ ME.txt')
    text.write(content)
    text.cursor_set(0,character=0)
    scene['Guide']='Text Editor → '+text.name
    scene['Actions']='68 actions, 70 strips. Frame 1 is neutral.'
    scene['Display']='Preview only. Final expression, linework and dynamic hair are rendered by the offline GLSL stage.'
    return text
