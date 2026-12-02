// @description Encaja el contenido de un layout SINCO A1 en la zona útil del marco con margen (guías Defpoints del membrete SC MEMBRETE 2023: marco 29-830 x 10-584, cajetín hasta y=70; 5 mm => 34-825 x 75-579) sin cambiar escalas: centra en vertical, corre la columna derecha (leyenda, tablas, notas) hasta el borde derecho y recorta el viewport principal (y su marco) por la izquierda y la derecha; mueve el texto de los multileaders que salgan. Verifica que la vista del modelo no se desplace.
// @write true
// @param layout string | Layout a encajar.
// @param margen number 5 | Separación al marco en mm (5 o 10, según las guías).
// @param cajetinY number 70 | Borde superior del cajetín.
// @param soloInforme bool false | Solo informar el desajuste, sin mover nada.
// @param recortarArriba bool true | Si el contenido es más alto que la zona: apoyarlo en el margen inferior, recortar el viewport principal por arriba y bajar los textos de multileaders que se salgan.
double X0=29+margen, X1=830-margen, Y0=cajetinY+margen, Y1=584-margen;
var R_=new Dictionary<string,object>();
var lo=(Layout)Transaction.GetObject(LayoutManager.Current.GetLayoutId(layout),OpenMode.ForRead); var b=(BlockTableRecord)Transaction.GetObject(lo.BlockTableRecordId,OpenMode.ForRead);
var rxC=new System.Text.RegularExpressions.Regex(@"^\s*(N|E)\s*[=:]?\s*\d{1,3}([',.\s]?\d{3})*\s*$");
bool Antigua(Autodesk.AutoCAD.DatabaseServices.Entity e){ var u=e.Layer.ToUpper(); if((e is Line||e is Polyline)&&(u.Contains("MALLA")||u.Contains("GRILLA")||u.Contains("GRID")||u.Contains("CUADRICULA"))) return true; if(e is MText m&&rxC.IsMatch(m.Text)) return true; if(e is DBText t&&rxC.IsMatch(t.TextString)) return true; return false; }
bool Excluir(Autodesk.AutoCAD.DatabaseServices.Entity e){ if(e is Viewport v0&&(v0.Layer=="0"||v0.Width>800)) return true; if(e is BlockReference br&&(br.Name=="SC MEMBRETE 2023"||br.Name=="DAYSTAMP")) return true; return Antigua(e); }
// viewport principal = mayor área
Viewport vp=null; foreach(ObjectId id in b){ if(id.ObjectClass.DxfName!="VIEWPORT") continue; var v=(Viewport)Transaction.GetObject(id,OpenMode.ForRead); if(v.Layer=="0"||v.Width>800) continue; if(vp==null||v.Width*v.Height>vp.Width*vp.Height) vp=v; }
if(vp==null) return "sin viewport principal";
Extents3d mapa = vp.NonRectClipOn? ((Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(vp.NonRectClipEntityId,OpenMode.ForRead)).GeometricExtents : vp.GeometricExtents;
double colX=mapa.MaxPoint.X+0.5;
double x0=1e9,y0=1e9,x1=-1e9,y1=-1e9,cx1=-1e9;
foreach(ObjectId id in b){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); if(Excluir(e)) continue; Extents3d g; try{g=e.GeometricExtents;}catch{continue;} if(g.MaxPoint.Y<=cajetinY+0.5) continue; if(e is Viewport vv&&vv.NonRectClipOn) continue;
 x0=Math.Min(x0,g.MinPoint.X); y0=Math.Min(y0,g.MinPoint.Y); x1=Math.Max(x1,g.MaxPoint.X); y1=Math.Max(y1,g.MaxPoint.Y); if(g.MinPoint.X>=colX) cx1=Math.Max(cx1,g.MaxPoint.X); }
double alto=y1-y0, dy=(Y0+Y1)/2-(y0+y1)/2, dxR=cx1>-1e8? X1-cx1:0;
R_["antes"]=new[]{Math.Round(x0,1),Math.Round(y0,1),Math.Round(x1,1),Math.Round(y1,1)}; R_["dy"]=Math.Round(dy,2); R_["dxColumna"]=Math.Round(dxR,2);
bool alto_=alto>Y1-Y0+0.05; double cortarArriba=0;
if(alto_){ if(recortarArriba){ dy=Y0-y0; cortarArriba=(y1+dy)-Y1; R_["recorteArriba_mm"]=Math.Round(cortarArriba,1); } else R_["aviso"]=$"el contenido mide {alto:0.0} mm de alto y la zona {Y1-Y0:0.0}: revisar a mano"; R_["dy"]=Math.Round(dy,2); }
if(soloInforme) return R_;
Matrix3d P2M(Viewport v){ var d2w=Matrix3d.Rotation(-v.TwistAngle,v.ViewDirection,v.ViewTarget)*Matrix3d.Displacement(v.ViewTarget-Point3d.Origin)*Matrix3d.PlaneToWorld(v.ViewDirection); var d2p=Matrix3d.Scaling(v.CustomScale,v.CenterPoint)*Matrix3d.Displacement(v.CenterPoint-new Point3d(v.ViewCenter.X,v.ViewCenter.Y,0)); return d2w*d2p.Inverse(); }
var refP=new Point3d((mapa.MinPoint.X+mapa.MaxPoint.X)/2,(mapa.MinPoint.Y+mapa.MaxPoint.Y)/2+dy,0);
int mov=0; foreach(ObjectId id in b){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); if(Excluir(e)) continue; Extents3d g; try{g=e.GeometricExtents;}catch{continue;} if(g.MaxPoint.Y<=cajetinY+0.5) continue;
 e.UpgradeOpen(); e.TransformBy(Matrix3d.Displacement(new Vector3d(g.MinPoint.X>=colX?dxR:0,dy,0))); mov++; }
vp.UpgradeOpen(); var antes=refP.TransformBy(P2M(vp));
// recorte del mapa (clip y su marco): borde izquierdo a X0 si sale; borde derecho se corre con la columna
double mx0=mapa.MinPoint.X, mx1=mapa.MaxPoint.X, my1=mapa.MaxPoint.Y+dy, nx0=Math.Max(mx0,X0), nx1=mx1+Math.Min(0,dxR), ny1=cortarArriba>0?Y1:my1; int vx=0;
Point2d Nuevo(Point2d p){ double x=p.X,y=p.Y; if(Math.Abs(x-mx0)<0.05) x=nx0; else if(Math.Abs(x-mx1)<0.05) x=nx1; if(Math.Abs(y-my1)<0.05) y=ny1; return new Point2d(x,y); }
foreach(ObjectId id in b){ var c=Transaction.GetObject(id,OpenMode.ForRead) as Curve; if(c==null||!(c is Polyline||c is Polyline2d)) continue; var g=c.GeometricExtents; if(Math.Abs(g.MinPoint.X-mx0)>0.2||Math.Abs(g.MaxPoint.X-mx1)>0.2||Math.Abs(g.MaxPoint.Y-my1)>0.2) continue; c.UpgradeOpen();
 if(c is Polyline pl){ for(int i=0;i<pl.NumberOfVertices;i++){ var p=pl.GetPoint2dAt(i); var q=Nuevo(p); if(q!=p){pl.SetPointAt(i,q);vx++;} } }
 else { foreach(ObjectId v in (Polyline2d)c){ var vt=(Vertex2d)Transaction.GetObject(v,OpenMode.ForWrite); var p=new Point2d(vt.Position.X,vt.Position.Y); var q=Nuevo(p); if(q!=p){ vt.Position=new Point3d(q.X,q.Y,vt.Position.Z); vx++; } } } }
int ml=0; foreach(ObjectId id in b){ var m=Transaction.GetObject(id,OpenMode.ForRead) as MLeader; if(m==null) continue; var g=m.GeometricExtents; double mx=g.MinPoint.X<X0?X0+0.5-g.MinPoint.X:0, my=g.MaxPoint.Y>Y1?Y1-0.5-g.MaxPoint.Y:0; if(mx!=0||my!=0){ m.UpgradeOpen(); var tl=m.TextLocation; m.TextLocation=new Point3d(tl.X+mx,tl.Y+my,0); ml++; } }
R_["movidos"]=mov; R_["verticesRecorte"]=vx; R_["mleaders"]=ml; R_["mapaX"]=new[]{Math.Round(nx0,1),Math.Round(nx1,1)};
// la vista del modelo no debe moverse
var desp=refP.TransformBy(P2M(vp)).DistanceTo(antes); R_["desplazamientoVista_m"]=Math.Round(desp,3);
if(desp>0.01){ var d=refP.TransformBy(P2M(vp))-antes; R_["aviso2"]="la vista se desplazó; revisar"; }
return R_;
