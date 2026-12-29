
"""In Blender, mirror the three travel rails in the supplied head vertex shader.

The values from performances.cjs are baked on the Head bone in millimetres.
A single native geometry node group is shared by the long strands. It applies
the world-X displacement in head coordinates before the rig's armature.
"""
import math
import bpy, numpy as np

RAIL='Atelier · Rail weights'
SPRING='Atelier · Rise weights'
PARTS={6,7,18,19,20,28,29,35,37,38,39}
def smooth(y,a,b):
    t=np.clip((y-a)/(b-a),0.,1.)
    return t*t*(3.-2.*t)
def assign_weights(ob,source,part,group):
    if part not in PARTS and part!=3:return
    y=source[:,1]
    root=smooth(y,454.,1180.)
    mid=smooth(y,561.,1283.)
    tip=smooth(y,1014.,1824.)
    outer={28:1.22,29:.78,37:.895,38:1.16,39:1.31,20:1.11}.get(part,1.)
    lift={28:.55,29:1.47,37:1.32,38:.67,39:1.51}.get(part,1.)
    layer={37:.24,38:.62,39:.87}.get(part,.42)
    tail=tip*(1.-.36*layer)
    common=root*outer
    shape=np.column_stack((common*(1-tail)*(1-mid),common*(1-tail)*mid,common*tail))
    rise=np.column_stack((root*tip*(.18+.89*layer),root*(.28+.53*tip)*lift,.52/(.36*np.maximum(45.,y-414.))))
    for name,data in ((RAIL,shape),(SPRING,rise)):
        field=ob.data.attributes.new(name,'FLOAT_VECTOR','POINT')
        field.data.foreach_set('vector',np.ascontiguousarray(data,dtype=np.float32).ravel())
    mod=ob.modifiers.new('发丝惯性 / Hair travel','NODES')
    mod.node_group=group
def create_group(arm,scale,driven,head_prop):
    tree=bpy.data.node_groups.new('Amadeus · 长发惯性 / Hair travel','GeometryNodeTree')
    tree.is_modifier=True
    for flow in ('INPUT','OUTPUT'):
        tree.interface.new_socket(name='Geometry',in_out=flow,socket_type='NodeSocketGeometry')
    def node(kind,label,x,y):
        item=tree.nodes.new(kind)
        item.label=label;item.location=(x,y);item.width=185
        return item
    def feed(out,target):
        if isinstance(out,(int,float)):target.default_value=float(out)
        else:tree.links.new(out,target)
    def channel(key,x,y,formula='v',title=None):
        control=node('ShaderNodeValue',title or key,x,y)
        control.use_custom_color=True;control.color=(.226,.116,.145)
        socket=control.outputs[0]
        driven(socket,'default_value',None,arm,{'v':head_prop(key)},formula)
        return socket
    def attributes(name,x,y):
        a=node('GeometryNodeInputNamedAttribute',name,x,y)
        a.data_type='FLOAT_VECTOR';a.inputs['Name'].default_value=name
        return a.outputs['Attribute']
    def triple(label,x,y,xyz):
        c=node('ShaderNodeCombineXYZ',label,x,y)
        for k,out in enumerate(xyz):feed(out,c.inputs[k])
        return c.outputs[0]
    def calc(label,x,y,op,a,b):
        m=node('ShaderNodeMath',label,x,y);m.operation=op
        feed(a,m.inputs[0]);feed(b,m.inputs[1])
        return m.outputs[0]
    source=node('NodeGroupInput','发丝 / Hair',330,480)
    target=node('NodeGroupOutput','变形 / Deformed',1410,480)
    weights=attributes(RAIL,-1070,390)
    drift=triple('颈 • 肩 • 发尾 / mm',-1070,110,[channel(k,-1320,110-i*133)
                  for i,k in enumerate(('Nape drift','Shoulder drift','Tip drift'))])
    lag=node('ShaderNodeVectorMath','水平惯性 / mm',-805,370)
    lag.operation='DOT_PRODUCT'
    feed(weights,lag.inputs[0]);feed(drift,lag.inputs[1])
    length=lag.outputs['Value']
    rise=attributes(SPRING,-1070,-240)
    factors=node('ShaderNodeSeparateXYZ','抬升与回弹 / Spring',-805,-260)
    feed(rise,factors.inputs[0])
    drive=channel('Hair impulse',-805,60)
    impulse=calc('随转向偏移',-527,60,'MULTIPLY',factors.outputs[0],drive)
    travel=calc('水平位移 / mm',-255,300,'ADD',length,impulse)
    sq=calc('滞后量²',-528,-388,'MULTIPLY',length,length)
    lift=calc('向上提起 / mm',-248,-393,'MULTIPLY',sq,factors.outputs[2])
    bounce=channel('Hair bounce',-805,-630)
    drop=calc('重力与回弹 / mm',-528,-646,'MULTIPLY',factors.outputs[1],bounce)
    lift_mm=calc('竖直位移 / mm',5,-388,'SUBTRACT',lift,drop)
    sx,sy,sz=map(float,scale)
    c=channel('Facing',0,150,f'cos(v*{math.pi/180})*{.001*sx}','局部 X / World X')
    s=channel('Facing',0,-14,f'-sin(v*{math.pi/180})*{.001*sz}','局部 Y / World X')
    x=calc('X • 左右 / m',254,270,'MULTIPLY',travel,c)
    y=calc('Y • 前后 / m',254,0,'MULTIPLY',travel,s)
    z=calc('Z • 高低 / m',254,-388,'MULTIPLY',lift_mm,.001*sy)
    delta=triple('局部位移 / Offset',560,245,(x,y,z))
    displace=node('GeometryNodeSetPosition','跟随步伐 / Travel',1065,485)
    feed(source.outputs['Geometry'],displace.inputs['Geometry'])
    feed(delta,displace.inputs['Offset'])
    feed(displace.outputs['Geometry'],target.inputs['Geometry'])
    return tree
