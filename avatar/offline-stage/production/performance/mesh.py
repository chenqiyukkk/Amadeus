"""Build an editable 3D head in Blender and write the same surfaces into a compact
little-endian stream for the offline cel pass. World units are metres, Y up on export."""
import bpy,struct,math,json,os
from math import cos,sin,sqrt,pi,exp,atan2
from pathlib import Path
from mathutils import Vector
dst=Path(__file__).resolve().parent
root=Path(os.environ.get('AMADEUS_ROOT',str(dst.parents[3])))
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
profile=bpy.data.images.load(str(root/'art-review/Kurisu-2D/portrait/front.png'))
profile.pack()
profile.filepath_raw='//../../../../art-review/Kurisu-2D/portrait/front.png'
for entry in profile.packed_files:entry.filepath=profile.filepath_raw
doc=[]
buf=bytearray()
unit=.00036
def vec(x,y,z):return (x*unit,.011+z*unit,1.606-y*unit)
def bvec(x,y,z):
    u,v,w=vec(x,y,z)
    return u,-v,w
def curve(keys,t):
    if t<=keys[0][0]:return keys[0][1:]
    if t>=keys[-1][0]:return keys[-1][1:]
    j=next(i for i,k in enumerate(keys) if k[0]>=t)
    a,b=keys[j-1],keys[j]
    m,p=keys[max(j-2,0)],keys[min(j+1,len(keys)-1)]
    h=b[0]-a[0];f=(t-a[0])/h
    return [(1-3*f*f+2*f**3)*a[k]+(3*f*f-2*f**3)*b[k]+
      (f-2*f*f+f**3)*(b[k]-m[k])*h/(b[0]-m[0])+(f**3-f*f)*(p[k]-a[k])*h/(p[0]-a[0]) for k in range(1,len(a))]
def smooth(t):
    x=max(0,min(1,t));return x*x*(3-2*x)
head=bpy.data.objects.new("Neck • pivot",None);scene.collection.objects.link(head)
head.location=(0,-.021,1.393)
def material(name,shade,project=False):
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    nodes=mat.node_tree.nodes;links=mat.node_tree.links;nodes.clear()
    final=nodes.new('ShaderNodeOutputMaterial');final.location=(380,0)
    fill=nodes.new('ShaderNodeEmission');fill.location=(120,0)
    col=tuple((x/255)**2.2 for x in shade)+(1,)
    mat.diffuse_color=col;fill.inputs[0].default_value=col
    links.new(fill.outputs[0],final.inputs[0])
    if project:
        pic=nodes.new('ShaderNodeTexImage');pic.image=profile;pic.location=(-730,0)
        mix=nodes.new('ShaderNodeMixRGB');mix.location=(-90,0);mix.inputs[1].default_value=col
        sep=nodes.new('ShaderNodeSeparateColor');sep.location=(-420,-70)
        key=nodes.new('ShaderNodeMath');key.operation='LESS_THAN';key.inputs[1].default_value=.135;key.location=(-250,-150)
        links.new(pic.outputs[0],sep.inputs[0]);links.new(sep.outputs[1],key.inputs[0])
        links.new(key.outputs[0],mix.inputs[0]);links.new(pic.outputs[0],mix.inputs[2])
        links.new(mix.outputs[0],fill.inputs[0])
    return mat
mats=[material('Skin • warm ivory',[242,221,210]),material('Bangs • painted',[97,45,35],True),material('Lengths • burgundy',[79,36,28]),material('Strand • front',[100,43,33],True),material('Pinna',[230,199,182]),material('Curl',[101,43,33],True)]
def surf(name,kind,nu,nv,fn,side=0,thick=1.0,flip=False,wrap=False):
    raw=[];uv=[];faces=[]
    for j in range(nv+1):
        for i in range(nu+1):
            x,y,z=fn(i/nu,j/nv)
            raw.append((x,y,z));uv.append(((x+516)/1024,1-y/1536))
    for j in range(nv):
        for i in range(nu):
            k=(nu+1)*j+i
            a=(k,k+1,k+nu+2,k+nu+1)
            faces.append(a if flip else a[::-1])
    me=bpy.data.meshes.new(name)
    me.from_pydata([bvec(*q) for q in raw],[],faces);me.update()
    me.materials.append(mats[kind])
    tex=me.uv_layers.new(name='Original portrait')
    for loop in me.loops:tex.data[loop.index].uv=uv[loop.vertex_index]
    for p in me.polygons:p.use_smooth=True
    ob=bpy.data.objects.new(name,me);scene.collection.objects.link(ob)
    ob.parent=head;ob.location=-head.location
    if kind==0:
        ob.shape_key_add(name='Rest')
        for d in [-1,1]:
            fix=ob.shape_key_add(name='Profile '+('R' if d>0 else 'L'))
            for v,(x,y,z) in zip(fix.data,raw):
                a=smooth((z-42)/120)*math.exp(-((y-436)/102)**2)
                v.co.x+=unit*d*5*a
                v.co.y+=unit*7*a*math.exp(-((abs(x)-78)/65)**2)
            for f in range(1,50):
                fix.value=smooth((d*(f-25)-4)/20);fix.keyframe_insert(data_path='value',frame=f)
    off=len(buf)
    for k,(x,y,z) in enumerate(raw):
        buf.extend(struct.pack('<5f',x,y,z,(k%(nu+1))/nu,(k//(nu+1))/nv))
    doc.append(dict(name=name,kind=kind,nu=nu,nv=nv,side=side,flip=flip,offset=off,thick=thick,wrap=wrap))
# Differential depth profiles, sampled against original front and lateral model sheet.
# y, half-width, sagittal origin, brow/cheek plane, profile projection
# The outer sagittal profile follows the separate model-sheet drawing.
# y, half breadth, centreline, face plane, ridge projection. Tiny extra
# radii between nose / philtrum / lips keep their tangencies continuous.
contour=[(56,2,34,36,0),(95,105,35,165,0),(164,163,37,226,0),(242,184,44,257,0),
 (310,182,52,265,0),(357,172,57,259,0),(383,167,60,255,2),(401,162,62,255,7),
 (423,157,65,260,13),(440,154,67,263,22),(457,151,70,264,36),
 (466,150,72,264,45),(471,149,73,264,47),(477,148,74,264,44),
 (487,146,76,264,36),(499,143,80,264,24),(509,138,84,263,18),
 (518,134,88,262,17.5),(524,131,90,261.5,17),(530,127,93,261,12),
 (535,124,96,260,7),(540,121,99,259,5),(546,117,104,258,6),
 (551,113,110,256,5),(559,108,117,254,2),(573,96,132,251,1),
 (592,73,154,248,0),(610,46,169,245,0),(620,29,191,243,0),
 (628,17,208,240,0),(633,9,218,236,0),(635,1,227,228,0)]
def face(u,v):
    y=56+(635-56)*(1-(1-v)**1.57)
    w,o,z,n=curve(contour,y)
    t=(2*u-1)*pi;c=cos(t)
    x=w*sin(t)
    width=20+11*smooth((y-472)/52)
    front=o+(z-o)*(max(0,c)**.79)+n*exp(-(x/width)**2)
    rear=o+min(0,c)*w*.98
    return x+3*smooth((y-420)/213),y,front if c>0 else rear
surf('01 • cheek to profile',0,236,168,face,thick=1.64,wrap=True)
# Continuous cranial shell with an arched side part, a descending centre
# fringe and the hairline curling around the pinna. Shared rim with the back.
join=1.815
bang=[(0,455),(.041,438),(.135,394),(.224,335),(.274,288),(.320,257),
      (.36,282),(.403,312),(.513,354),(.588,387),(.657,423),(.794,433),
      (.944,417),(1.089,391),(1.164,377),(1.294,365),(1.448,354),
      (1.59,361),(1.66,353),(1.745,373),(join,402)]
cap=[(16,0,0,23),(45,113,133,23),(84,164,194,23),(142,206,250,24),(202,232,285,25),(264,248,305,25),(332,256,313,23),(386,259,312,21),(452,257,302,18),(480,255,298,16)]
def capdims(y):
    if y<=45:
        return (sqrt(max(.00001,(y-16)*(469-(y-16)))),sqrt(max(.00001,(y-16)*(639-(y-16)))),23)
    return curve(cap,y)
def skull(t,y):
    w,r,o=capdims(y)
    c=cos(t)
    return w*sin(t)-7, y, o+r*(1.-.083*smooth(-c/.78))*c
def fringe(u,v):
    t=(2*u-1)*join
    a=abs(t)
    y=16+(curve(bang,a)[0]-16)*v*v
    x,y,z=skull(t,y)
    roll=smooth((y-209)/184)*smooth((a-.24)/.54)*(1-smooth((a-1.31)/.46))
    # Tuck short bangs towards the temples, leaving the eye itself clear.
    # Let each side taper into the temporal rail in three dimensions. The
    # undercut follows the ear instead of forming a transverse helmet rim.
    blend=smooth((y-243)/146)*smooth((a-.326)/.389)*(1-smooth((a-1.14)/.58))
    return x-8*roll*(1 if t>0 else -1),y,z-62*roll-42*smooth((y-331)/123)*(1-smooth(a/.45))-53*blend
surf('02 • crown and fringe',1,286,102,fringe,thick=1.44,wrap=False)
# The rear guide is the longitudinal contour of the design drawing.
# Keep a single tangent through the widest region under the crown and
# let the lower lengths separate only after they have cleared the neck.
back_arc=[(16,23),(24,-55),(40,-109),(66,-162),(97,-199),
          (141,-229),(184,-248),(232,-260),(285,-267),
          (342,-270),(410,-270),(503,-272),(574,-276),
          (635,-287),(709,-303),(783,-325),(852,-344),
          (974,-366),(1184,-403),(1372,-414),(1516,-389),
          (1632,-349),(1800,-271),(1910,-237)]
def lengths(u,v):
    t=join+(2*pi-2*join)*u
    e=1755-310*abs(2*u-1)**2+38*sin(17*u+.5)+40*sin(37*u)
    y=16+(e-16)*v**1.80
    w,r,c=curve([(250,226,234,17),(336,254,277,16),(470,258,281,9),(602,253,284,-1),(754,265,286,-33),(948,297,273,-72),(1220,310,243,-92),(1445,302,224,-104),(1610,272,196,-120),(1900,216,145,-111)],y)
    d=(.38*sin(34*u+2*v)+.54*sin(14*u-1.6*v)+.5*sin(23*u-4*v))*smooth((y-490)/680)
    xx=(w+13*d)*sin(t)-7+20*smooth((y-396)/1200)*v
    zz=c+(r+14*d)*cos(t)-85*smooth((y-443)/410)*abs(2*u-1)**3
    x,_,z=skull(t,min(480,y))
    a=smooth((y-402)/110)
    lo=x+(xx-x)*a
    depth=z+(zz-z)*a
    far=curve(back_arc,y)[0]
    side_depth=20.-22.*smooth((y-319)/282)-55.*smooth((y-549)/400)
    across=abs(cos(t))
    lateral=across*(1.-.083*smooth(across/.78))/.917
    registered=side_depth+(far-side_depth)*lateral
    q=smooth((across-.247)/.42)*smooth((y-24)/41)
    depth+=(registered-depth)*q
    depth+=smooth((y-659)/343)*d*12.*q
    return lo,y,depth
surf('03 • occipital mantle',2,160,126,lengths,thick=1.6)
# Each rail is a cross section over a separate, curved strip with a tapered end.
def lock(label,side,rails,kind=3,thick=1.3,sub=14,div=60):
    def strand(u,v):
        y=rails[0][0]+(rails[-1][0]-rails[0][0])*v
        l,r,a,b,bulge=curve(rails,y)
        return side*(l+(r-l)*u)-4,y,a+(b-a)*u+bulge*4*u*(1-u)
    surf(label+(' • L' if side<0 else ' • R'),kind,sub,div,strand,side,thick,flip=side<0)
for d in (-1,1):
    def ear(u,v):
        a=pi*(2*u-1);b=pi*v;r=sin(b)
        # Helix leans back. The lower attachment runs under the temple.
        return d*(166+28*r*cos(a)),424-72*cos(b),-20+43*r*sin(a)-17*cos(b)
    surf('04 • ear '+str(d),4,56,38,ear,d,1.28,flip=d>0,wrap=True)
    lock('05 • temple lock',d,[(81,83,102,132,97,1),(133,103,153,177,86,8),
      (201,129,189,201,60,14),(265,142,205,192,37,14),
      (334,149,208,158,21,12),(399,153,206,137,17,9),(462,153,204,128,16,7),
      (536,149,195,111,23,8),(624,137,177,116,42,8),(710,116,151,128,76,6),
      (788,92,111,146,127,2),(854,70,70.2,169,169,0)],thick=1.56,sub=26,div=92)
    lock('06 • outer lengths',d,[(165,132,135,66,54,1),(247,180,204,5,-59,3),
      (326,215,247,-23,-79,9),(385,213,253,-61,-102,10),(448,219,258,-66,-125,10),
      (559,209,255,-50,-132,10),(684,183,243,-27,-122,13),
      (812,155,231,-17,-119,15),(960,133,198,-62,-151,8),(1190,86,87,-153,-153,0)],thick=1.1,sub=21,div=97)
    lock('07 • edge',d,[(235,168,176,-66,-71,0),(322,207,218,-95,-116,3),
      (480,241,256,-118,-163,6),(690,226,249,-134,-193,7),
      (883,227,253,-136,-192,3),(1099,231,231.4,-217,-217,0)],thick=.87,sub=11)
    # Fine fringes leave the surface only close to the tip.
    lock('08 • feather',d,[(188,66,75,261,256,1),(266,64,75,308,305,1),
      (331,56,67,318,315,2),(388,44,50,309,307,1),(433,22,22.1,284,284,0)],thick=.87,sub=9)
    lock('09 • fine fringe',d,[(175,73,78,244,240,0),(242,79,90,302,296,1),
      (305,97,108,305,294,1),(359,121,127,277,268,1),(397,145,145.1,218,218,0)],thick=.72,sub=8)
    lock('10 • fringe glint',d,[(229,44,46,283,282,1),(331,49,53,324,323,1),(385,37,42,311,310,1),(435,19,19.1,289,289,0)],thick=.47,sub=6)
    lock('17 • under fringe',d,[(168,117,150,168,126,1),(257,145,180,181,116,10),
     (339,148,190,153,75,7),(398,152,187,129,52,6),(530,144,166,119,70,4),
     (676,122,122.2,123,123,0)],3,.72,13)
    lock('13 • ear wisp',d,[(165,163,165,141,133,1),(262,181,204,92,62,4),
      (331,190,207,48,22,3),(422,192,204,27,12,4),(539,182,194,27,21,3),
      (694,148,148.1,83,83,0)],3,.8,10)
    lock('14 • flyaway',d,[(245,139,143,183,181,0),(351,146,150,145,141,1),
      (455,150,153,128,124,1),(572,140,142,128,126,1),(716,104,104.4,144,144,0)],3,.62,6)
    lock('15 • cap taper',d,[(112,87,98,123,93,1),(171,112,150,182,98,5),
      (218,132,169,208,99,9),(252,139,177,207,95,10),(280,144,180,195,89,12),
      (323,152,184,163,92,9),(355,159,178,138,99,7),(389,159,164,119,106,1),
      (414,161,161.2,112,112,0)],3,.9,12)
    lock('16 • tapered wisps',d,[(154,52,63,241,239,1),(265,65,79,308,304,1),
      (340,62,69,310,306,1),(412,38,38.2,286,286,0)],3,.65,8)
    lock('18 • swept nape',d,[(274,139,154,-32,-52,3),(354,154,189,-61,-84,7),
      (449,151,202,-46,-126,13),(511,143,201,-24,-107,10),
      (607,142,178,3,-89,9),(779,130,169,9,-129,7),(979,80,80.2,-98,-98,0)],3,1.05,14)
    lock('19 • silk thread',d,[(294,198,201,-73,-87,1),(420,219,224,-94,-102,1),
      (559,212,218,-72,-86,3),(682,191,195,-63,-72,1),(781,174,174.4,-43,-43,0)],3,.7,7)
    lock('20 • outer strand',d,[(215,133,143,-89,-96,2),(373,211,222,-133,-151,4),
      (544,236,247,-171,-226,11),(697,247,271,-202,-267,11),(912,292,310,-259,-287,6),
      (1153,313,313.2,-306,-306,0)],3,.84,11)
    # Thick edge below the front fringe. Its roots are inside the skull;
    # only the crescent over the forehead is visible at grazing incidence.
    lock('21 • brow sweep',d,[(140,30,59,205,189,4),(216,31,68,272,245,4),
      (266,25,68,307,235,4),(302,23,63,316,248,4),(349,19,51,311,254,4),
      (388,12,35,301,268,2),(418,6,17,284,271,1),(443,1,1.2,271,271,0)],3,1.,16)
    lock('22 • temple shade',d,[(141,87,110,191,178,1),(240,98,161,215,163,1),
      (293,111,190,219,129,3),(333,126,188,181,112,4),
      (367,143,179,152,118,3),(412,156,156.3,121,121,0)],3,.88,15)
    lock('23 • near lash wisp',d,[(209,90,99,262,243,1),(263,100,107,269,257,1),
      (313,117,128,224,195,2),(366,138,142,157,150,1),(396,150,150.1,159,159,0)],3,.67,7)
    # A pair of long ribbons bridges the short forelock and the lock
    # behind the temple. Only a tapered tip is visible above the lash.
    lock('24 • swept temple',d,[(105,84,104,197,189,2),(171,101,169,265,181,12),
      (224,102,190,283,154,12),(283,97,203,285,116,17),(319,112,208,269,78,21),
      (355,136,215,236,47,18),(404,157,216,179,35,18),(458,165,210,139,31,14),
      (515,171,199,109,44,9),(593,174,175,72,70,0)],3,1.26,32, 90)
    lock('25 • brow taper',d,[(133,72,86,196,166,1),(191,81,98,279,258,2),
      (241,83,107,311,290,4),(284,93,109,309,285,2),(321,109,122,290,269,1),
      (366,139,144,244,225,1),(412,164,164.2,171,171,0)],3,.8,9,56)
    lock('26 • cheek silk',d,[(237,107,116,233,204,1),(311,132,153,238,197,3),
      (368,147,159,202,169,1),(431,153,161,159,145,1),(500,148,155,143,138,1),
      (572,135,138,141,135,1),(635,127,127.3,148,148,0)],3,.76,9,68)
    lock('27 • upper rim',d,[(142,59,86,214,204,3),(228,72,84,295,291,2),
      (289,66,79,314,307,2),(358,53,64,310,307,1),(411,25,31,305,303,.5),
      (461,6,6.15,281,281,0)],3,.61,9,62)
    # Fine secondary lengths separate from the main volume near the end.
    lock('28 • nape stream',d,[(317,212,218,-58,-87,1),(483,232,250,-96,-148,6),
      (604,225,246,-112,-154,5),(793,235,259,-161,-218,7),(968,247,267,-224,-260,8),
      (1171,258,274,-252,-290,5),(1378,237,240,-311,-324,2),(1451,223,223.1,-328,-328,0)],3,.8,12,96)
    lock('29 • loose end',d,[(439,229,230,-74,-154,0),(600,229,236,-95,-119,3),
      (770,230,236,-119,-144,1),(936,266,274,-169,-214,2),(1138,297,301,-209,-240,1),
      (1276,292,295,-219,-231,1),(1377,271,271.2,-237,-237,0)],3,.67,9,84)
    # A continuous cheek ribbon over the temporal root. Its leading edge
    # sweeps across the ear and returns under the jaw without a rigid kink.
    lock('30 • ear curtain',d,[(110,139,162,175,147,1),
      (183,142,199,216,110,7),(239,135,220,224,76,16),(302,141,227,214,29,16),
      (355,149,227,181,5,17),(401,154,224,158,2,14),(465,157,217,144,9,14),
      (535,152,209,138,27,13),(594,145,198,138,46,12),(666,134,176,139,76,10),
      (733,111,143,146,106,6),(805,91,101,153,142,2),(840,80,80.14,165,165,0)],3,1.46,30,100)
    lock('31 • fine temple line',d,[(241,140,143,222,218,1),
      (342,143,148,196,186,1),(421,147,152,156,152,.2),(513,141,146,138,134,.2),
      (598,132,135,137,131,1),(660,126,127.6,149,141,1),(708,120,120.2,152,152,0)],3,.63,8,64)
    # Two soft, tapered locks leave the underside of the curtain. Their
    # roots and tips have different curvatures; they do not form a flat fan.
    lock('32 • face taper',d,[(222,135,140,211,207,0),(273,136,156,218,210,2),
      (315,140,159,205,197,1),(378,151,163,182,165,1),(440,153,164,154,142,1),
      (537,147,156,143,134,.8),(638,139,145,148,142,.8),(735,118,121,158,155,.6),
      (816,103,103.15,169,169,0)],3,.82,9,83)
    lock('33 • trailing silk',d,[(384,173,179,116,105,1),(453,169,179,102,87,1),
      (542,163,174,99,92,1),(694,151,159,115,111,.5),(763,133,138,130,128,.5),
      (865,92,94,169,165,.2),(918,72,72.1,183,183,0)],3,.78,8,76)
    lock('34 • parting accent',d,[(152,75,79,219,213,0),(215,74,96,289,270,4),
      (266,79,112,314,283,4),(321,103,131,289,249,2),(357,124,140,248,218,2),
      (390,142,147,218,207,1),(415,149,149.1,194,194,0)],3,.86,13,76)
    # The visible edge of the ear and the coat overlap at a very oblique
    # angle. Leave a layer in the nape gap, and a long inner lock on the
    # other side of the chin. The separations stay readable from the back.
    lock('35 • inner veil',d,[(358,147,178,-22,-60,1),(423,163,202,-17,-93,6),
      (491,177,214,-14,-111,7),(547,187,218,-5,-117,5),
      (636,181,217,2,-128,8),(775,161,214,11,-156,10),
      (952,159,219,-6,-178,8),(1114,174,196,-104,-174,7),
      (1274,168,168.1,-203,-203,0)],3,.83,19,92)
    lock('36 • lower temple fall',d,[(222,151,151.1,103,103,0),
      (282,165,178,102,71,2),(331,167,183,100,64,3),
      (384,165,184,96,63,4),(437,161,181,108,63,5),
      (482,156,178,113,66,6),(608,142,167,126,72,11),
      (725,127,145,144,84,10),(828,112,136,160,113,8),
      (910,103,125,179,141,4),(985,90,97,204,183,1),
      (1067,74,74.1,227,227,0)],3,1.1,22,80)
    # Long deep folds leave the main mass on separate arcs. The last
    # two rails carry a little more inertia and have independent tips.
    lock('37 • occipital fold',d,[(272,105,113,-151,-174,0),
      (367,153,198,-180,-205,8),(455,180,235,-188,-218,12),
      (572,200,257,-175,-242,17),(704,218,271,-181,-287,23),
      (881,229,288,-209,-338,21),(1096,248,299,-227,-393,19),
      (1312,260,307,-245,-404,24),(1530,268,288,-266,-365,15),
      (1690,229,247,-267,-308,5),(1804,207,207.1,-269,-269,0)],3,1.08,22,114)
    lock('38 • free length',d,[(390,190,195,-149,-161,0),
      (516,219,243,-165,-204,6),(744,247,280,-219,-295,19),
      (941,267,304,-248,-375,14),(1225,298,325,-266,-417,11),
      (1392,302,329,-290,-416,14),(1540,301,318,-309,-387,10),
      (1685,290,292,-322,-346,5),(1737,273,273.1,-298,-298,0)],3,1.16,22,115)
    lock('39 • escaping thread',d,[(483,229,237,-148,-163,2),
      (728,242,257,-207,-246,4),(924,270,284,-315,-338,3),
      (1136,301,311,-398,-421,4),(1332,328,337,-419,-432,3),
      (1490,339,344,-397,-415,2),(1644,331,334,-360,-379,1),
      (1734,318,318.2,-341,-341,0)],3,.64,9,96)
    # Sideburn base below the front curtains. It ends behind the ear.
    lock('41 • temporal root',d,[(221,143,153,75,-12,1),
      (285,175,186,82,-26,2),(343,182,199,82,-31,3),
      (386,181,199,72,-32,3),(437,176,183,57,-28,1),
      (507,161,166,29,8,1),(568,137,137.1,16,16,0)],3,1.,12,40)
    # Broad, nearly straight curtain crossing the temple above the ear.
    # It shares the same shoulder constraint and grip as the shorter curls.
    lock('43 • temple veil',d,[(100,132,154,152,114,1),
      (163,155,182,152,98,6),(215,165,202,147,55,10),
      (277,166,219,135,27,14),(354,168,217,125,20,13),
      (426,165,207,126,23,12),(508,150,194,132,38,11),
      (585,146,184,139,52,10),(681,131,164,149,78,8),
      (787,111,139,163,119,7),(873,111,121,195,161,3),
      (928,123,123.12,209,209,0)],3,1.,24,111)
    # A brush-width separator above the eye. Both edges share a single
    # root with the crown, and taper along a curved path to the nose.
    lock('42 • inner forelock',d,[(126,58,60,204,203,.2),
      (205,67,74,280,257,1),(255,65,73,307,272,2),
      (305,60,70,321,283,1),(343,56,63,312,277,1),
      (380,47,53,300,276,1),(409,34,38,284,278,.1),
      (431,20,20.15,277,277,0)],3,.68,10,81)
    lock('40 • free fringe tip',d,[(173,83,90,240,236,.1),(252,73,82,324,318,.2),
      (316,59,66,343,337,.4),(358,52,56,339,335,.2),
      (391,45,49,328,321,.2),(408,34,36,317,314,.1),
      (423,21,21.1,296,296,0)],3,.74,7,59)
lock('11 • front curl',1,[(265,175,181,14,-6,1),(380,181,216,-65,-93,6),
 (471,181,222,-60,-86,8),(563,171,212,-19,-69,14),(649,151,202,71,-8,14),
 (739,134,190,186,124,16),(836,111,179,240,207,13),(951,85,158,266,228,19),
 (1018,99,165,260,216,12),(1091,143,184,256,242,9),(1170,125,162,250,241,6),
 (1213,130,147,258,254,5),(1248,163,163.2,267,267,0)],5,1.8,24,131)
lock('12 • curl filament',1,[(454,193,194,-78,-79,0),(553,202,210,-45,-59,2),
 (661,197,211,56,38,2),(758,193,203,144,129,3),(853,178,182,192,189,1),
 (952,157,157.3,217,217,0)],3,.9,9)
scene.frame_start=1;scene.frame_end=49
for f in range(1,50):
    head.rotation_euler[2]=(f-25)*pi/48;head.keyframe_insert(data_path='rotation_euler',frame=f)
scene.frame_set(25)
cam=bpy.data.cameras.new("Orthographic model sheet");cam.type='ORTHO';cam.ortho_scale=.42
obj=bpy.data.objects.new('Review • head',cam);scene.collection.objects.link(obj)
obj.location=(0,-3,1.412);obj.rotation_euler=(pi*.5,0,0);scene.camera=obj
scene.render.resolution_x=1050;scene.render.resolution_y=1200;scene.render.film_transparent=True
scene.view_settings.view_transform='Standard'
(dst/'volume.bin').write_bytes(buf)
(dst/'volume.json').write_text(json.dumps(doc,ensure_ascii=False),encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(dst/'InkHead.blend'),compress=True,copy=True)
print('BLENDER EXPORT',len(doc),len(buf)//20,'verts')
