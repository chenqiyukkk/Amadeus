from PIL import Image,ImageChops
from pathlib import Path
import json,os,numpy as np
os.chdir(Path(__file__).parent)
work=Path('work/expression')
def load(name):
 return json.loads(Path(name+'.js').read_text().split('=',1)[1].strip().rstrip(';'))
clips={**load('manifest')['clips'],**load('extra')}
def parts(c,i,sheet):
 k=clips[c]['cols']
 x,y=i%k*480+120,i//k*800
 base=sheet.crop((x,y,x+240,y+280))
 for p in ['eye','mouth']:
    im=Image.open(work/f'{c}{i}{p}.png').resize((240,280),Image.Resampling.LANCZOS)
    diff=np.max(abs(np.array(base,dtype='int16')-np.asarray(im)),axis=2)
    yield im,diff
if __name__=='__main__':
 for c,d in clips.items():
    if not (work/f"{c}{d['count']-1}mouth.png").exists():continue
    sheet=Image.open(d['src'])
    gaps=[]
    for i in range(d['count']):
        boxes=[Image.fromarray((a>2).astype('uint8')).getbbox() for _,a in parts(c,i,sheet)]
        if i==d['count']//2:print(c,boxes)
        if all(boxes):gaps.append(boxes[1][1]-boxes[0][3])
    print('gap',min(gaps))
