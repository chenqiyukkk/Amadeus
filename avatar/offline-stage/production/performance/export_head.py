"""Check an editable head against the exported surfaces, or write a fresh stream.
Use --out <new folder> after editing the Basis mesh in Blender. Topology and object
names must be preserved. The runtime eye shaders control angle-dependent corrections."""
import bpy,sys,struct,json,argparse
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('--out',type=Path)
args=p.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
src=Path(__file__).resolve().parent
meta=json.loads((src/'volume.json').read_text(encoding='utf-8'))
previous=(src/'volume.bin').read_bytes()
data=bytearray()
maxdiff=0.
n=0
for d in meta:
    ob=bpy.data.objects[d['name']]
    me=ob.data
    assert ob.type=='MESH' and ob.parent and ob.parent.name=='Neck • pivot'
    assert len(me.vertices)==(d['nu']+1)*(d['nv']+1) and d['offset']==len(data)
    layer=me.shape_keys.reference_key.data if me.shape_keys else me.vertices
    for index,vertex in enumerate(layer):
        x,y,z=vertex.co
        orig=struct.unpack_from('<5f',previous,len(data))
        triple=(x/.00036,(1.606-z)/.00036,(-y-.011)/.00036)
        maxdiff=max(maxdiff,max(abs(a-b) for a,b in zip(triple,orig[:3])))
        data.extend(struct.pack('<5f',*triple,*orig[3:]))
        n+=1
assert len(data)==len(previous)
maps=[im for im in bpy.data.images if im.name.startswith('Unlit') and im.packed_file]
assert len(maps)==len(meta)
for image in maps:
    assert image.filepath_raw.startswith('//') and all(e.filepath.startswith('//') for e in image.packed_files)
result=dict(file=Path(bpy.data.filepath).name,surfaces=len(meta),packedUV=len(maps),vertices=n,maxSourcePixelError=maxdiff)
if args.out:
    args.out.mkdir(exist_ok=False,parents=True)
    (args.out/'volume.bin').write_bytes(data)
    (args.out/'volume.json').write_bytes((src/'volume.json').read_bytes())
else:
    assert maxdiff<.001, 'The editable basis differs from the baked volume. Supply --out to save edits.'
print('COMPARE_VOLUME '+json.dumps(result))
