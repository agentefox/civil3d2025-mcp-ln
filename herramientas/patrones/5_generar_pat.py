import math, random
from fractions import Fraction as F

def egcd(a,b):
    if b==0: return (a,1,0)
    g,x,y=egcd(b,a%b); return (g,y,x-(a//b)*y)

def familia(p0, p1, W, H):
    """Línea .pat para el segmento p0-p1 (coordenadas racionales) en una red de celdas W x H."""
    x0,y0=p0; x1,y1=p1; dx=x1-x0; dy=y1-y0
    L=math.hypot(dx,dy)
    if dy==0:   # horizontal
        if dx<0: x0,x1,dx=x1,x0,-dx
        return (0.0, float(x0), float(y0), 0.0, float(H), float(dx), -float(W-dx))
    if dx==0:   # vertical
        if dy<0: y0,y1,dy=y1,y0,-dy
        return (90.0, float(x0), float(y0), 0.0, float(W), float(dy), -float(H-dy))
    if dx<0: x0,y0,x1,y1=x1,y1,x0,y0; dx,dy=-dx,-dy
    # dirección en la red: k*(dx/W, dy/H) entero
    fa, fb = F(dx)/W, F(dy)/H
    k = math.lcm(fa.denominator, fb.denominator)
    A, B = int(fa*k), int(fb*k)
    g=math.gcd(A,abs(B)); A//=g; B//=g
    vx, vy = A*W, B*H; Lr=math.hypot(vx,vy)
    # c,d con A*d - B*c = 1
    gg, s, t = egcd(A, abs(B))          # A*s + |B|*t = 1
    d = s; c = -t if B>0 else t         # A*d - B*c = A*s + |B|*t = 1
    wx, wy = c*W, d*H
    shift=(wx*vx+wy*vy)/Lr; perp=float(W*H)/Lr
    ang=math.degrees(math.atan2(dy,dx))
    assert L < Lr - 1e-9
    return (ang, float(x0), float(y0), shift, perp, L, -(Lr-L))

def onda(cx, cy, s, amp_pasos, paso=4, n=12):
    # puntos de una sinusoide (un periodo) en la subred s
    pts=[]
    for i in range(n+1):
        x=i*paso
        y=round(amp_pasos*math.sin(2*math.pi*i/n))
        pts.append((cx+F(x)*s, cy+F(y)*s))
    return pts


import json
r=json.load(open("red.json"))
T=F(25)
lineas=[]
def fr(v): return F(v).limit_denominator(16)
for k,a,b in r["H"]:
    if a==0 and b==25: lineas.append((0.0,0.0,float(k),0.0,25.0)); continue
    lineas.append(familia((fr(a),fr(k)),(fr(b),fr(k)),T,T))
for k,a,b in r["V"]:
    if a==0 and b==25: lineas.append((90.0,float(k),0.0,0.0,25.0)); continue
    lineas.append(familia((fr(k),fr(a)),(fr(k),fr(b)),T,T))
# ondas: 3 por fila, filas cada 5 (red 25 x 5); periodo 5, amplitud 0.75
OW, OH = F(25), F(5)
for x0 in (F(26,16), F(166,16), F(308,16)):
    y0=F(35,16); pts=[]
    for i in range(13):
        pts.append((x0+F(5,12)*i, y0+F(round(12*math.sin(2*math.pi*i/12)),16)))
    for a,b in zip(pts,pts[1:]): lineas.append(familia(a,b,OW,OH))
nombre="SINCO_ONDAS"
txt=[f"*{nombre},Tejido ortogonal con ondas (SINCO) - modulo 25 x 25, ondas cada 5",";%UNITS=MM"]
def fmt(v): 
    s=f"{v:.8f}".rstrip('0').rstrip('.'); return s if s not in ("-0","") else "0"
for l in lineas: txt.append(", ".join(fmt(v) for v in l))
open(f"{nombre}.pat","w",newline="\r\n").write("\n".join(txt)+"\n\n")
print(len(lineas),"familias")
