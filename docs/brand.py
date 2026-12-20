"""Regenerate the AmbienTooth icon and repository artwork (Pillow)."""
from PIL import Image, ImageDraw
from io import BytesIO
from pathlib import Path
import struct

root = Path(__file__).resolve().parent.parent
sizes = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
def tile(n):
    q = 4
    s = n * q
    im = Image.new('RGBA',(s,s))
    d = ImageDraw.Draw(im)
    def rect(x,y,w,h,r,fill):
        d.rounded_rectangle(tuple(round(v*s) for v in (x,y,x+w,y+h)),
                            radius=round(r*s),fill=fill)
    def line(points,w,color):
        d.line([(round(x*s),round(y*s)) for x,y in points],
               width=max(round(w*s),1),fill=color,joint='curve')
    rect(.028,.028,.944,.944,.228,(78,102,152))
    rect(.060,.060,.88,.88,.195,(21,29,51))
    rect(.16,.22,.68,.51,.09,(98,241,216))
    rect(.22,.28,.56,.39,.05,(21,29,51))
    rect(.53,.70,.31,.045,.02,(229,129,246))
    line([(.38,.80),(.62,.80)],.055,(150,173,220))
    line([(.40,.40),(.59,.555),(.502,.625),(.502,.325),(.59,.395),(.40,.555)],.048,(245,247,255))
    return im.resize((n,n),Image.Resampling.LANCZOS)

def ico():
    frames=[]
    for n in sizes:
        b=BytesIO()
        tile(n).save(b,format='PNG',optimize=True)
        frames.append((n,b.getvalue()))
    header=struct.pack('<HHH',0,1,len(frames))
    entries=[]
    off=6+16*len(frames)
    for n,frame in frames:
        entries.append(struct.pack('<BBBBHHII',n%256,n%256,0,0,1,32,len(frame),off))
        off+=len(frame)
    (root/'Source/App/AmbienTooth.ico').write_bytes(header+b''.join(entries)+b''.join(f for _,f in frames))
    tile(256).save(root/'docs/icon.png',optimize=True)
if __name__=='__main__':
    ico()
