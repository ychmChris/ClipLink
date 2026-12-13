"""ClipLink's 2x pixel scene and synchronized Windows/macOS animation frames."""
from pathlib import Path
import math
import random
from PIL import Image, ImageDraw

assets=Path('work/package/Mac')
sky=Image.new('RGB',(336,126),'#191b38')
d=ImageDraw.Draw(sky)
rng=random.Random(914)
for y,c in [(30,'#20203f'),(57,'#282346'),(78,'#372b50'),(94,'#50405e'),(103,'#70506b')]:
    d.rectangle((0,y,335,125),fill=c)
for _ in range(90):
    x,y=rng.randrange(336),rng.randrange(3,94)
    if x<193 and y<110 and rng.random()<.8: continue
    d.point((x,y),fill=rng.choice(['#57517b','#88799a','#57517b']))
for x,y in [(172,16),(217,11),(316,35),(201,45),(153,40)]:
    d.line((x-1,y,x+1,y),fill='#9691b0'); d.line((x,y-1,x,y+1),fill='#c5b9c7')
for x,y in [(238,38),(309,51),(164,72)]:
    for dx,dy,wide in [(0,0,20),(3,-1,15),(7,-3,7),(17,1,8)]:
        d.rectangle((x+dx,y+dy,x+dx+wide,y+2),fill='#47405e')
# The moon and distant roofs sit behind the desktop.
d.ellipse((273,23,293,43),fill='#ffd891')
d.rectangle((272,38,294,39),fill='#3b2b4d'); d.line((272,35,295,35),fill='#9f707a')
for level,shade in [(113,'#40354f'),(121,'#25253e')]:
    x=0
    while x<336:
        width=rng.randrange(4,16); top=level-rng.randrange(1,12)
        d.rectangle((x,top,x+width,125),fill=shade)
        if width>9: d.rectangle((x+3,top-2,x+7,top),fill=shade)
        if x>165 and rng.random()<.45:d.point((x+3,top+3),fill='#bd8f83')
        x+=width+1
d.rectangle((0,123,335,125),fill='#8374b1'); d.line((0,123,335,123),fill='#beb0d4')

# Wordmark drawn from bitmap glyphs so the lettering is identical on both platforms.
glyphs={'C':['01111','11000','11000','11000','11000','11000','01111'],
        'L':['11000','11000','11000','11000','11000','11000','11111'],
        'I':['111','010','010','010','010','010','111'],
        'P':['11110','11001','11001','11110','11000','11000','11000'],
        'N':['10001','11001','11001','10101','10011','10011','10001'],
        'K':['11001','11010','11100','11000','11100','11010','11001']}
x=16
for ch in 'CLIPLINK':
    for y,row in enumerate(glyphs[ch]):
        for dx,bit in enumerate(row):
            if bit=='1': d.point((x+dx,13+y),fill='#ffebc3')
    x+=len(row)+2

def scene(mode,step):
    im=sky.copy(); dr=ImageDraw.Draw(im)
    rect=lambda box,fill:dr.rectangle(box,fill=fill)
    # Desk, its front face and brackets.
    rect((190,102,324,105),'#191a30');rect((189,101,323,102),'#efbf91')
    rect((193,103,320,105),'#9e6d77');rect((197,106,200,110),'#624962')
    rect((311,106,314,110),'#624962')
    edge='#171b31'; shell='#b8acc3'; hi='#eee2cf'; shade='#807594'
    # A rounded, stepped CRT, including the case vents and front drive.
    rect((199,57,237,86),edge);rect((196,60,240,84),edge)
    rect((199,59,236,84),shell);rect((198,61,238,82),shell)
    rect((201,59,235,60),hi);rect((237,63,238,81),shade)
    rect((201,63,232,80),'#64637e');rect((202,64,231,79),edge)
    rect((204,66,229,77),'#365865');rect((205,67,228,76),'#477775')
    rect((207,86,228,89),shade);rect((203,89,232,91),shell)
    rect((195,92,241,100),edge);rect((197,93,239,98),shell)
    rect((199,94,215,94),hi);rect((219,95,230,96),shade)
    # The little laptop has its own palette and silhouette.
    rect((274,69,310,92),edge);rect((276,67,308,93),edge)
    rect((276,69,308,91),'#b9b9d3');rect((278,71,306,89),'#444360')
    rect((280,73,304,87),'#586595')
    dr.polygon([(274,92),(309,92),(316,98),(316,100),(266,100),(266,97)],fill=edge)
    dr.polygon([(275,92),(308,92),(313,97),(269,97)],fill='#cec6d3')
    rect((276,94,305,94),'#817e9c');rect((285,96,295,96),'#9b92a8')
    rect((270,98,313,98),'#9b92a8')
    rect((317,94,322,96),'#eca38d');rect((318,97,321,100),'#b9787a')
    rect((319,86,320,93),'#7fbc9d');rect((316,88,317,90),'#699b88')
    rect((317,90,319,91),'#699b88');rect((321,85,322,88),'#94cc9e')
    face='#c9ffdb' if mode!='off' else '#8da49a'
    for cx,cy in [(216,71),(292,79)]:
        blink=mode=='idle' and step==1
        for ex in (cx-4,cx+4):rect((ex,cy,ex+1,cy+(0 if blink else 2)),face)
        rect((cx-1,cy+4,cx+2,cy+4),face)
    led={'idle':['#efbf86','#958379'][step%2],'live':'#83efc4','off':'#a88b9d'}[mode]
    rect((234,95,236,96),led)
    if mode=='live':
        phase=step if step<=6 else 12-step
        cx=233+phase*7; cy=55-round(10*math.sin(phase*math.pi/6))
        rect((cx-2,cy+3,cx+3,cy+4),'#8f829b')
        rect((cx-2,cy-3,cx+3,cy+3),'#ffe9aa')
        rect((cx-1,cy-1,cx+1,cy-1),'#a58079')
        dr.point((cx-5 if step<6 else cx+6,cy+1),fill='#bda5b6')
    return im.resize((672,252),Image.Resampling.NEAREST)

crop=(376,80,656,226)
scene('idle',0).save(assets/'hero.png')
names=[('idle',2),('live',12),('off',1)]
tiles=[]
for mode,n in names:
    for i in range(n):
        tile=scene(mode,i).crop(crop); tiles.append(tile); tile.save(assets/f'{mode}-{i}.png')
atlas=Image.new('RGB',(280,146*len(tiles)))
for i,tile in enumerate(tiles):atlas.paste(tile,(0,i*146))
atlas.save('work/src/pixel-frames.png')

icon=Image.new('RGBA',(32,32)); ic=ImageDraw.Draw(icon)
ic.rectangle((3,1,28,30),fill='#292642');ic.rectangle((1,3,30,28),fill='#292642')
ic.rectangle((6,7,22,20),fill='#e7cfba');ic.rectangle((8,9,20,17),fill='#477775')
ic.rectangle((10,11,11,13),fill='#c9ffdb');ic.rectangle((16,11,17,13),fill='#c9ffdb')
ic.rectangle((10,21,17,23),fill='#a290ac');ic.rectangle((6,24,22,25),fill='#d2bfd0')
ic.rectangle((21,15,26,21),fill='#ffe9aa');ic.line((22,17,24,17),fill='#a58079')
big=icon.resize((1024,1024),Image.Resampling.NEAREST)
big.save(assets/'ClipLink.icns');big.save('work/src/ClipLink.ico',sizes=[(16,16),(32,32),(48,48),(64,64),(128,128),(256,256)])
