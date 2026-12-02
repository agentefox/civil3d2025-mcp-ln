import json
t=json.load(open("trazo.json")); p=19.42
X=lambda px:(px-88)/p+0.5
Y=lambda py:25-((py-57)/p+0.5)
def sk(v): return round(v-0.5)+0.5
def se(v):
    if v< 0.2: return 0.0
    if v>24.8: return 25.0
    return round(v*2)/2   # medio paso: o sobre una linea de la red (k+0.5) o en el centro (k)
H=[]; V=[]
for y,a,b in t["H"]:
    yy=sk(Y(y)); a2,b2=sorted((se(X(a)),se(X(b)))); H.append((yy,a2,b2))
for x,a,b in t["V"]:
    xx=sk(X(x)); a2,b2=sorted((se(Y(a)),se(Y(b)))); V.append((xx,a2,b2))
# unir duplicados/solapes en la misma fila
def unir(L):
    L=sorted(L); out=[]
    for k,a,b in L:
        if out and out[-1][0]==k and a<=out[-1][2]+0.01: out[-1]=(k,out[-1][1],max(b,out[-1][2]))
        else: out.append((k,a,b))
    return out
H=unir(H); V=unir(V)
def toca(x,y,perp):  # hay linea perpendicular que pasa por (x,y)
    return any(abs(k-x)<1e-6 and a-1e-6<=y<=b+1e-6 for k,a,b in perp)
sueltos=[]
for k,a,b in H:
    for e in (a,b):
        if e in (0,25): continue
        if not toca(e,k,V): sueltos.append(("H",k,e))
Vt=[(k,a,b) for k,a,b in H]
for k,a,b in V:
    for e in (a,b):
        if e in (0,25): continue
        if not toca(e,k,[(kk,aa,bb) for kk,aa,bb in H]): sueltos.append(("V",k,e))
print(len(H),len(V),"extremos sin union:",len(sueltos)); print(sueltos[:40])
izq={k for k,a,b in H if a==0}; der={k for k,a,b in H if b==25}
aba={k for k,a,b in V if a==0}; arr={k for k,a,b in V if b==25}
print("H solo izq",sorted(izq-der),"solo der",sorted(der-izq))
print("V solo abajo",sorted(aba-arr),"solo arriba",sorted(arr-aba))
json.dump({"H":H,"V":V},open("red.json","w"))
