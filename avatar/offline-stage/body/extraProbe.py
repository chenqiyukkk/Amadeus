from PIL import Image,ImageDraw
import re,json
from pathlib import Path
counts=json.loads(re.sub(r'(\w+):',r'"\1":',Path('extraScene.js').read_text().split('const counts=')[1].split(';')[0]))
out=Image.new('RGB',(5*222,8*218),'#b7cbd4')
for row,(c,n) in enumerate(counts.items()):
 for j,t in enumerate([.2,.33,.5,.66,.8]):
    i=int(t*(n-1)+.5)
    a=Image.open(f'work/extra/{c}{i}.png').crop((0,0,960,940)).resize((222,217))
    out.paste(a,(222*j,218*row),a)
    ImageDraw.Draw(out).text((222*j+4,218*row+3),c+str(i),fill='#243442')
out.save('work/extra/probe.jpg',quality=96)
