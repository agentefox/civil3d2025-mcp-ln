import json, numpy as np, math
from PIL import Image, ImageDraw
im=np.array(Image.open('/mnt/user-data/uploads/52009151-image.png').convert('L'))
D=im<235
r=json.load(open("red.json")); on=json.load(open("ondas.json")); p=19.42
px=lambda X:(X-0.5)*p+88; py=lambda Y:((25-Y)-0.5)*p+57
can=Image.new("L",(im.shape[1],im.shape[0]),0); d=ImageDraw.Draw(can)
for k,a,b in r["H"]: d.line([(px(a),py(k)),(px(b),py(k))],fill=255,width=5)
for k,a,b in r["V"]: d.line([(px(k),py(a)),(px(k),py(b))],fill=255,width=5)
for o in on:
    xs=np.linspace(o["xmin"],o["xmax"],200); ys=o["c"]-o["A"]*np.sin(2*np.pi*(xs-o["x0"])/o["P"])
    d.line(list(zip(xs,ys)),fill=255,width=5)
C=np.array(can)>0
falta=D&~C
print("pixeles oscuros sin cubrir:",falta.sum(),"de",D.sum())
from scipy import ndimage
lab,n=ndimage.label(falta,np.ones((3,3)))
for o in ndimage.find_objects(lab):
    s=(lab[o]>0).sum()
    if s>4: print(o[1].start,o[1].stop,o[0].start,o[0].stop,s)
