import math,sys
import matplotlib; matplotlib.use("Agg")
import matplotlib.pyplot as plt
def leer(p):
    fams=[]
    for l in open(p):
        l=l.strip()
        if not l or l[0] in "*;": continue
        fams.append([float(v) for v in l.split(",")])
    return fams
def dibujar(fams, X0,Y0,X1,Y1, ax):
    for f in fams:
        a,x0,y0,dxs,dyp=f[:5]; dash=f[5:]
        t=math.radians(a); u=(math.cos(t),math.sin(t)); nv=(-math.sin(t),math.cos(t))
        per=sum(abs(d) for d in dash)
        R=math.hypot(X1-X0,Y1-Y0)*2+100
        nmax=int(R/abs(dyp))+2
        for n in range(-nmax,nmax+1):
            bx=x0+n*(dxs*u[0]+dyp*nv[0]); by=y0+n*(dxs*u[1]+dyp*nv[1])
            # proyección del centro de la caja sobre la línea
            cx=(X0+X1)/2; cy=(Y0+Y1)/2
            dist=(cx-bx)*nv[0]+(cy-by)*nv[1]
            if abs(dist)>R/2: continue
            s0=(cx-bx)*u[0]+(cy-by)*u[1]
            k0=math.floor((s0-R/2)/per)
            s=k0*per
            while s< s0+R/2:
                for d in dash:
                    if d>0:
                        p=(bx+s*u[0],by+s*u[1]); q=(bx+(s+d)*u[0],by+(s+d)*u[1])
                        ax.plot([p[0],q[0]],[p[1],q[1]],color="0.45",lw=0.6)
                    s+=abs(d)
    ax.set_xlim(X0,X1); ax.set_ylim(Y0,Y1); ax.set_aspect("equal"); ax.axis("off")
fams=leer(sys.argv[1])
fig,ax=plt.subplots(figsize=(8,8)); dibujar(fams,0,0,15,15,ax)
fig.savefig(sys.argv[2],dpi=110,bbox_inches="tight")
