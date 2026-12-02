from PIL import Image; import numpy as np, json
im=np.array(Image.open('/mnt/user-data/uploads/52009151-image.png').convert('L')).astype(int)
D=im<235
def runs(v, minlen):
    out=[]; i=0; n=len(v)
    while i<n:
        if v[i]:
            j=i
            while j<n and v[j]: j+=1
            if j-i>=minlen: out.append((i,j-1))
            i=j
        else: i+=1
    return out
H=[]; V=[]
for y in range(D.shape[0]):
    for a,b in runs(D[y],18): H.append((y,a,b))
for x in range(D.shape[1]):
    for a,b in runs(D[:,x],18): V.append((x,a,b))
def merge(L):
    # une filas/columnas contiguas con el mismo tramo (antialias)
    L=sorted(L); out=[]
    for k,a,b in L:
        if out and k-out[-1][3]<=1 and abs(a-out[-1][1])<=3 and abs(b-out[-1][2])<=3:
            o=out[-1]; out[-1]=(o[0],min(a,o[1]),max(b,o[2]),k)
        else: out.append((k,a,b,k))
    return [((o[0]+o[3])/2,o[1],o[2]) for o in out]
H=merge(H); V=merge(V)
print(len(H),len(V))
xs=sorted(set(round(v[0]) for v in V)); ys=sorted(set(round(h[0]) for h in H))
print("x:",xs); print("y:",ys)
json.dump({"H":H,"V":V},open("trazo.json","w"))
