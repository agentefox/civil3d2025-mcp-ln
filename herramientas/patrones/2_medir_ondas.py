from PIL import Image; import numpy as np, json
from scipy import ndimage
im=np.array(Image.open('/mnt/user-data/uploads/52009151-image.png').convert('L')).astype(int)
D=im<235
t=json.load(open("trazo.json"))
M=np.zeros_like(D)
for y,a,b in t["H"]:
    for yy in (int(np.floor(y))-1,int(np.floor(y)),int(np.ceil(y)),int(np.ceil(y))+1): M[yy,a:b+1]=True
for x,a,b in t["V"]:
    for xx in (int(np.floor(x))-1,int(np.floor(x)),int(np.ceil(x)),int(np.ceil(x))+1): M[a:b+1,xx]=True
S=D&~M
lab,n=ndimage.label(S,structure=np.ones((3,3)))
objs=ndimage.find_objects(lab)
big=[(o, (lab[o]>0).sum()) for o in objs]
big=[o for o,c in big if c>40]
for o in big: print(o[1].start,o[1].stop,o[0].start,o[0].stop)

from scipy.optimize import curve_fit
res=[]
for cx0,cx1 in [(100,220),(272,392),(443,563)]:
    for cy in [100,198,296,394,491]:
        ys,xs=np.where(S[cy-30:cy+30, cx0:cx1]); ys=ys+cy-30; xs=xs+cx0
        if len(xs)<30: print("pocos",cx0,cy); continue
        f=lambda x,x0,P,A,c: c - A*np.sin(2*np.pi*(x-x0)/P)
        p,_=curve_fit(f,xs,ys,p0=[xs.min(),xs.max()-xs.min(),13,cy])
        res.append(dict(x0=p[0],P=p[1],A=p[2],c=p[3],xmin=int(xs.min()),xmax=int(xs.max())))
        print(cx0,cy, [round(v,1) for v in p], xs.min(), xs.max())
json.dump(res,open("ondas.json","w"))
