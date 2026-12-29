from exprData import *
from PIL import ImageDraw
import sys
w,h,k=96,80,20
names=['idle','wave','nod','explain','reach','shake','think','bow','shrug','cheer','offer']
if '--idle' in sys.argv:names=names[:1]
meta=dict(src='expression.webp',cols=k,width=w,height=h,clips={})
atlas=Image.new('RGBA',(k*w,((sum(clips[c]['count'] for c in names)+k-1)//k)*h))
cell=0
for c in names:
    sheet=Image.open(clips[c]['src'])
    entries=meta['clips'][c]=[]
    for i in range(clips[c]['count']):
        (eye,a),(mouth,b)=parts(c,i,sheet)
        def mask(im,d):
            z=(d>0)&(np.asarray(im)[:,:,3]==255)
            z[:48]=False;z[215:]=False;z[:,:22]=False;z[:,218:]=False
            return z
        ma,mb=mask(eye,a),mask(mouth,b)
        rows,cols=np.where(mb&(b>45))
        assert len(rows),(c,i)
        mid=int(np.median(rows))-12
        center=int(np.median(cols))
        er,ec=np.where(ma&(a>24))
        if len(er):
            center=(int(ec.min())+int(ec.max()))//2
            mid=max(mid,int(er.max())+3)
        x,y=center-48,mid-40
        assert 0<=x<=144 and 0<=y<=200,(c,i,x,y)
        for j,(img,d,m) in enumerate([(eye,a,ma),(mouth,b,mb)]):
            l,t=x,y+40*j
            keep=np.zeros_like(m);keep[t:t+40,l:l+96]=True
            missed=d[m&~keep].max(initial=0)
            if missed>12:print('check',c,i,j,missed,flush=True)
            patch=Image.new('RGBA',img.size)
            patch.paste(img,(0,0),Image.fromarray(m))
            atlas.paste(patch.crop((l,t,l+96,t+40)),(cell%k*w,cell//k*h+40*j))
        entries.append(dict(x=x+120,y=y,cell=cell,split=40))
        cell+=1
    print(c,cell,flush=True)
tmp=work/'expression.webp'
atlas.save(tmp,lossless=True,exact=True,method=3)
assert Image.open(tmp).convert('RGBA').tobytes()==atlas.tobytes()
tmp.replace('expression.webp')
Path('expression.js').write_text('window.AMA_EXPR='+json.dumps(meta,separators=(',',':'))+';\n')
