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

lineas=[]
# --- ondas: una por celda 5 x 3 ---
CW, CH = F(5), F(3)
s = F(1,16)
pts = onda(F(1,2), F(19,10), s, 6)
for a,b in zip(pts, pts[1:]):
    lineas.append(familia(a,b,CW,CH))

# --- tejido ortogonal: bloque de 3 x 2 celdas (15 x 6) para que no se note la repeticion ---
TW, TH = F(15), F(6)
rnd=random.Random(7)
q=F(1,20)
def r(a,b): return F(rnd.randint(int(a/q), int(b/q)))*q
segs=[]
for col in range(3):
    for fila in range(2):
        ox, oy = CW*col, CH*fila
        # dos racimos verticales por celda (3-4 líneas a 0.2-0.25) con largos distintos
        for base in [F(1,5), F(13,5)]:
            n=rnd.choice([3,4]); paso=rnd.choice([F(1,5),F(1,4)])
            for i in range(n):
                if rnd.random()<0.15: continue
                y0=oy+r(-2,F(2)); L=r(F(1), F(5))
                segs.append(((ox+base+paso*i, y0),(ox+base+paso*i, y0+L)))
        # dos racimos horizontales por celda
        for base in [F(1,10), F(6,5)]:
            n=rnd.choice([2,3,4]); paso=rnd.choice([F(1,5),F(1,4)])
            for i in range(n):
                if rnd.random()<0.15: continue
                x0=ox+r(-3,F(3)); L=r(F(3,2), F(6))
                segs.append(((x0, oy+base+paso*i),(x0+L, oy+base+paso*i)))
for a,b in segs:
    lineas.append(familia(a,b,TW,TH))

nombre="SINCO_ONDAS"
txt=[f"*{nombre},Tejido ortogonal con ondas (SINCO) - celda 5 x 3, bloque 15 x 6",
     ";%UNITS=MM"]
for l in lineas:
    txt.append(", ".join(f"{v:.8f}".rstrip('0').rstrip('.') if abs(v)>1e-12 else "0" for v in l))
open(f"{nombre}.pat","w",newline="\r\n").write("\n".join(txt)+"\n\n")
print(len(lineas),"familias")
import json; json.dump(lineas, open("familias.json","w"))
