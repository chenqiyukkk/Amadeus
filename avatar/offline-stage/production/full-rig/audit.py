
"""A stable digest of authored data, excluding head materials and preview icons."""
import hashlib, json, numpy as np
import bpy

def snapshot(arm):
    shape=hashlib.sha256()
    moves=hashlib.sha256()
    def field(h,arr,name,width,dtype=np.float32):
        points=np.empty(len(arr)*width,dtype=dtype)
        arr.foreach_get(name,points)
        h.update(points.tobytes())
    def token(h,*data):
        h.update(json.dumps(data,ensure_ascii=False,separators=(',',':')).encode('utf-8'))
    for b in sorted(arm.data.bones,key=lambda x:x.name):
        token(shape,b.name,b.parent.name if b.parent else '',b.use_deform)
        shape.update(np.array(b.matrix_local,dtype='<f4').tobytes())
    for obj in sorted((o for o in bpy.data.objects if o.get('Surface')),key=lambda o:o.name):
        token(shape,obj.name,obj['Surface'],obj['Paint kind'])
        field(shape,obj.data.vertices,'co',3)
        field(shape,obj.data.loops,'vertex_index',1,np.int32)
        for uv in obj.data.uv_layers:
            token(shape,uv.name)
            field(shape,uv.data,'uv',2)
        for mat in obj.data.materials:
            token(shape,mat.name)
            for node in mat.node_tree.nodes:
                if node.type=='TEX_IMAGE':
                    token(shape,node.image.name)
                    shape.update(node.image.packed_file.data)
    for a in sorted((a for a in bpy.data.actions if a.get('Clip')),key=lambda x:x.name):
        token(moves,a.name,a['Clip'],a.frame_start,a.frame_end)
        for fc in a.fcurves:
            token(moves,fc.data_path,fc.array_index)
            field(moves,fc.keyframe_points,'co',2)
            field(moves,fc.keyframe_points,'interpolation',1,np.int32)
    for track in arm.animation_data.nla_tracks:
        token(moves,track.name)
        for s in track.strips:token(moves,s.name,s.action.name,s.frame_start,s.frame_end,s.scale)
    for fc in arm.animation_data.drivers:
        token(moves,fc.data_path,fc.array_index,fc.driver.expression)
    return {'bodyAndMaps':shape.hexdigest(),'animation':moves.hexdigest()}
