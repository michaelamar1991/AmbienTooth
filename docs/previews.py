"""Render README design previews; these are not Windows screenshots."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
from brand import tile

here=Path(__file__).resolve().parent
fontpath=Path('/usr/share/fonts/truetype/dejavu')
def font(size, bold=False):
    name='DejaVuSans-Bold.ttf' if bold else 'DejaVuSans.ttf'
    return ImageFont.truetype(name,size)
def render(name,retry=False):
    w,h=900,718
    im=Image.new('RGB',(w,h),'#0a0e1b')
    d=ImageDraw.Draw(im)
    def label(x,y,t,sz=16,fg='#e9edfc',bold=False):
        d.text((x,y),t,font=font(sz,bold),fill=fg,anchor='lt')
    def box(x,y,x2,y2,r,fill,outline=None): d.rounded_rectangle((x,y,x2,y2),r,fill,outline=outline)
    amber='#ffc985'; mint='#5fe8d2'; dim='#a9b4d2'
    box(26,18,874,693,17,'#0f1323','#34445e')
    box(26,18,874,62,16,'#1d263d')
    d.rectangle((27,46,873,62),fill='#1d263d')
    im.paste(tile(18),(45,31),tile(18))
    label(73,32,'AmbienTooth  |  Screen lighting',13)
    label(786,30,'–     □     ×',14,dim)
    for x in range(52,848):
        p=(x-52)/796
        mix=tuple(round(a*(1-p)+b*p) for a,b in zip((28,46,72),(38,29,64)))
        d.line((x,80,x,159),fill=mix)
    im.paste(tile(55),(68,92),tile(55))
    label(136,92,'AmbienTooth',29,bold=True)
    label(138,131,'SCREEN LIGHTING  /  BLUETOOTH LE',11,mint,True)
    label(54,176,'Match your display to up to two RGB strips or bulbs.',15,dim)
    def control(x,y,x2,t,active=False,dropdown=False):
        box(x,y,x2,y+34,5,mint if active else '#202942','#46597d' if not active else None)
        label(x+12,y+9,t,14,'#0f1828' if active else '#edf1ff',active)
        if dropdown: label(x2-23,y+8,'⌄',15,dim)
    entries=[
        ('Display','DISPLAY1 (main)  ·  2560 × 1440','Refresh'),
        ('Light 1','Example Lotus strip  ·  10A1  ·  Lotus','Scan'),
        ('Light 2 (optional)','Example RGB bulb  ·  20B2  ·  Triones','Find more'),
        ('Color mapping','Light 1 left · light 2 right',None),
        ('Sample region','Screen edges',None),
        ('Lotus command','Lotus Lantern (standard)',None),
    ]
    for i,(k,v,b) in enumerate(entries):
        y=205+i*41
        label(54,y+10,k,14,dim)
        control(225,y,726 if b else 847,v,dropdown=True)
        if b: control(735,y,847,b)
    label(54,462,'Output %',14,dim);control(142,452,203,'60')
    label(232,462,'Fade ms',14,dim);control(306,452,378,'450')
    box(399,453,445,484,6,'#45d4c0');box(452,453,498,484,6,'#a67afd')
    label(513,461,'L #45D4C0   R #A67AFD',14,dim)
    for x,t,active in [(54,'Preview only',False),(212,'Test light 1',False),(370,'Test light 2',False),
                       (528,'Start sync',not retry),(686,'Stop',retry)]:
        control(x,500,x+149,t,active)
    control(54,547,249,'Save & enable startup');control(258,547,403,'Disable startup')
    label(419,557,'Starts at sign-in',13,dim)
    box(54,593,846,652,6,'#202942')
    label(66,605,'Screen sync enabled. You can minimize to tray.',14)
    label(66,629,'Light 1: syncing',13,mint)
    label(237,629,'Light 2: retrying' if retry else 'Light 2: syncing',13,amber if retry else mint)
    label(55,667,'LOCAL ONLY  ·  ONE COLOR PER LIGHT  ·  MINIMIZE TO TRAY',10,dim,True)
    im.save(here/name,optimize=True)
render('dashboard.png')
render('recovery.png',True)
