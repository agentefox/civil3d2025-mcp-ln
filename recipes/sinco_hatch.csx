// @description Formato SINCO en láminas existentes (3/3): en el modelo, solo dentro de los viewports de los layouts indicados: hatch de concreto existentes a AR-CONC 30°, color 251, fondo RAL 190-6 y escala 0.00005·S; acero a color 152; solado a _USER 90°; y hatch nuevo en el concreto dibujado con líneas o polilíneas (cerradas o abiertas) mediante caras planas del grafo de la capa de concreto. No usa BOUNDARY.
// @write true
// @param layouts string[] | Layouts cuyas vistas se procesan.
// @param concreteLayers string[] concreto | Capas con el contorno del concreto.
// @param steelLayers string[] ACERO | Capas de acero (pasan a color 152).
// @param soladoLayers string[] SOLADO | Capas con hatch de solado existente.
// @param soladoAci number 251 | Color de los polígonos cerrados delgados de solado en capa 0 (0 = ninguno).
// @param maxArea number 20 | Área máxima (m²) de una cara de concreto.
// @param thin number 0.17 | Máxima relación área/perímetro (m) de una cara de concreto (excluye agua y vacíos).
var lm=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead); var wins=new List<(double x0,double y0,double x1,double y1,double sc)>();
foreach(var ln in layouts){ var lbtr=(BlockTableRecord)Transaction.GetObject(((Layout)Transaction.GetObject(lm.GetAt(ln),OpenMode.ForRead)).BlockTableRecordId,OpenMode.ForRead);
 foreach(ObjectId id in lbtr){ if(Transaction.GetObject(id,OpenMode.ForRead) is Viewport vp && vp.Number!=1 && vp.CustomScale>1.5){ double cx=vp.ViewTarget.X+vp.ViewCenter.X, cy=vp.ViewTarget.Y+vp.ViewCenter.Y, w=vp.Width/vp.CustomScale/2, h=vp.Height/vp.CustomScale/2; wins.Add((cx-w,cy-h,cx+w,cy+h,1000.0/vp.CustomScale)); } } }
var ms=(BlockTableRecord)Transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(Database),OpenMode.ForWrite);
var lt=(LayerTable)Transaction.GetObject(Database.LayerTableId,OpenMode.ForRead); string concLayer=lt.Has("SC_CIV_10_CONCRETO 1")?"SC_CIV_10_CONCRETO 1":"0"; string solLayer=lt.Has("SC_CIV_10_SOLADO DE CONCRETO")?"SC_CIV_10_SOLADO DE CONCRETO":concLayer;
var ents=new List<(Autodesk.AutoCAD.DatabaseServices.Entity e,Extents3d b)>(); foreach(ObjectId id in ms){ var en=Transaction.GetObject(id,OpenMode.ForRead) as Autodesk.AutoCAD.DatabaseServices.Entity; if(en==null) continue; try{ var b=en.GeometricExtents; if(wins.Any(w=>b.MinPoint.X<w.x1&&b.MaxPoint.X>w.x0&&b.MinPoint.Y<w.y1&&b.MaxPoint.Y>w.y0)) ents.Add((en,b)); }catch{} }
double ScaleOf(Extents3d b)=>wins.Where(w=>b.MinPoint.X<w.x1&&b.MaxPoint.X>w.x0&&b.MinPoint.Y<w.y1&&b.MaxPoint.Y>w.y0).Min(w=>w.sc);
Autodesk.AutoCAD.Colors.Color bg; try{ bg=Autodesk.AutoCAD.Colors.Color.FromNames("RAL 190-6","RAL E1 EFFECT"); }catch{ bg=Autodesk.AutoCAD.Colors.Color.FromRgb(163,193,191); }
void ToConc(Hatch h,double S){ if(!h.IsWriteEnabled) h.UpgradeOpen(); h.Layer=concLayer; h.ColorIndex=251; h.PatternScale=0.00005*S; h.SetHatchPattern(HatchPatternType.PreDefined,"AR-CONC"); h.PatternAngle=Math.PI/6; h.SetHatchPattern(HatchPatternType.PreDefined,"AR-CONC"); h.BackgroundColor=bg; }
void ToSol(Hatch h,double S){ if(!h.IsWriteEnabled) h.UpgradeOpen(); h.Layer=solLayer; h.ColorIndex=7; h.SetHatchPattern(HatchPatternType.UserDefined,"_USER"); h.PatternSpace=0.001588*S; h.PatternAngle=Math.PI/2; h.SetHatchPattern(HatchPatternType.UserDefined,"_USER"); }
var newIds=new ObjectIdCollection(); int conv=0,sol=0,ac=0,made=0,solNew=0; var hatches=new List<Hatch>();
Hatch NewHatch(List<Point2d> P){ var h=new Hatch(); h.SetDatabaseDefaults(); ms.AppendEntity(h); Transaction.AddNewlyCreatedDBObject(h,true); h.Associative=false; return h; }
void Loop(Hatch h,List<Point2d> P){ var pc=new Point2dCollection(); foreach(var p in P) pc.Add(p); pc.Add(P[0]); var bc=new DoubleCollection(); for(int i=0;i<pc.Count;i++) bc.Add(0); h.AppendLoop(HatchLoopTypes.Polyline|HatchLoopTypes.External,pc,bc); h.EvaluateHatch(true); newIds.Add(h.ObjectId); hatches.Add(h); }
foreach(var a in ents){ if(a.e is Hatch h){ if(h.PatternName=="AR-CONC"||h.Layer==concLayer){ ToConc(h,ScaleOf(a.b)); conv++; hatches.Add(h); } else if(soladoLayers.Contains(h.Layer)){ ToSol(h,ScaleOf(a.b)); sol++; hatches.Add(h); } else if(h.Layer==solLayer) hatches.Add(h); else if(h.PatternName=="SOLID") hatches.Add(h); }
 else if(steelLayers.Contains(a.e.Layer)){ a.e.UpgradeOpen(); a.e.ColorIndex=152; ac++; } }
bool InPoly(List<Point2d> P, Point2d pt){ bool c=false; for(int a=0,j=P.Count-1;a<P.Count;j=a++){ var A=P[a]; var D=P[j]; if(((A.Y>pt.Y)!=(D.Y>pt.Y))&&(pt.X<(D.X-A.X)*(pt.Y-A.Y)/(D.Y-A.Y)+A.X)) c=!c;} return c; }
bool Covered(Point2d pt){ foreach(var h in hatches){ try{ var b=h.GeometricExtents; if(pt.X<b.MinPoint.X||pt.X>b.MaxPoint.X||pt.Y<b.MinPoint.Y||pt.Y>b.MaxPoint.Y) continue; int inside=0; for(int i=0;i<h.NumberOfLoops;i++){ var lp=h.GetLoopAt(i); List<Point2d> P; if(lp.IsPolyline) P=lp.Polyline.Cast<BulgeVertex>().Select(v=>v.Vertex).ToList(); else { P=new List<Point2d>(); foreach(Curve2d c in lp.Curves) P.Add(c.StartPoint); } if(P.Count>2&&InPoly(P,pt)) inside++; } if(inside%2==1) return true; }catch{} } return false; } // paridad: respeta huecos
double Area(List<Point2d> P){ double s=0; for(int i=0;i<P.Count;i++){ var A=P[i]; var B=P[(i+1)%P.Count]; s+=A.X*B.Y-B.X*A.Y; } return s/2; }
double Per(List<Point2d> P){ double s=0; for(int i=0;i<P.Count;i++) s+=P[i].GetDistanceTo(P[(i+1)%P.Count]); return s; }
List<Point2d> Pts(Autodesk.AutoCAD.DatabaseServices.Entity e){ var L=new List<Point2d>(); if(e is Polyline p){ for(int i=0;i<p.NumberOfVertices;i++){ L.Add(p.GetPoint2dAt(i)); if(p.GetBulgeAt(i)!=0&&(i<p.NumberOfVertices-1||p.Closed)){ var arc=p.GetArcSegment2dAt(i); double t0=arc.GetParameterOf(arc.StartPoint), t1=arc.GetParameterOf(arc.EndPoint); for(int k=1;k<8;k++) L.Add(arc.EvaluatePoint(t0+(t1-t0)*k/8.0)); } } if(p.Closed) L.Add(L[0]); }
 else if(e is Line l){ L.Add(new Point2d(l.StartPoint.X,l.StartPoint.Y)); L.Add(new Point2d(l.EndPoint.X,l.EndPoint.Y)); }
 else if(e is Polyline2d p2){ foreach(ObjectId v in p2){ var vx=(Vertex2d)Transaction.GetObject(v,OpenMode.ForRead); L.Add(new Point2d(vx.Position.X,vx.Position.Y)); } if(p2.Closed) L.Add(L[0]); } return L; }
// 1) polígonos cerrados de concreto (con huecos por paridad de anidamiento)
var polys=new List<(List<Point2d> P,Extents3d b,double S,double A)>();
foreach(var a in ents.Where(a=>concreteLayers.Contains(a.e.Layer)&&a.e is Polyline pl&&(pl.Closed||pl.StartPoint.DistanceTo(pl.EndPoint)<1e-6))){ var P=Pts(a.e); if(P.Count>1&&P[0].GetDistanceTo(P[P.Count-1])<1e-6) P.RemoveAt(P.Count-1); if(P.Count<3) continue; double A0=Math.Abs(Area(P)); if(A0<1e-4) continue; polys.Add((P,a.b,ScaleOf(a.b),A0)); }
bool Contains(int o,int i){ var O=polys[o]; var I=polys[i]; if(o==i||O.A<=I.A) return false; if(I.b.MinPoint.X<O.b.MinPoint.X-1e-6||I.b.MinPoint.Y<O.b.MinPoint.Y-1e-6||I.b.MaxPoint.X>O.b.MaxPoint.X+1e-6||I.b.MaxPoint.Y>O.b.MaxPoint.Y+1e-6) return false; return I.P.All(pt=>InPoly(O.P,pt)); }
var depth=Enumerable.Range(0,polys.Count).Select(i=>Enumerable.Range(0,polys.Count).Count(o=>Contains(o,i))).ToList(); int madeClosed=0;
for(int i=0;i<polys.Count;i++){ if(depth[i]%2==1) continue; var c0=new Point2d(polys[i].P.Average(q=>q.X),polys[i].P.Average(q=>q.Y)); if(InPoly(polys[i].P,c0)&&Covered(c0)) continue;
 var kids=Enumerable.Range(0,polys.Count).Where(j=>depth[j]==depth[i]+1&&Contains(i,j)).ToList();
 var h=NewHatch(polys[i].P); ToConc(h,polys[i].S);
 var pc=new Point2dCollection(); foreach(var q in polys[i].P) pc.Add(q); pc.Add(polys[i].P[0]); var bc=new DoubleCollection(); for(int k=0;k<pc.Count;k++) bc.Add(0); h.AppendLoop(HatchLoopTypes.Polyline|HatchLoopTypes.External,pc,bc);
 foreach(var j in kids){ var pk=new Point2dCollection(); foreach(var q in polys[j].P) pk.Add(q); pk.Add(polys[j].P[0]); var bk=new DoubleCollection(); for(int k=0;k<pk.Count;k++) bk.Add(0); h.AppendLoop(HatchLoopTypes.Polyline,pk,bk); }
 h.EvaluateHatch(true); newIds.Add(h.ObjectId); hatches.Add(h); madeClosed++; }
var res=new List<string>();
foreach(var w in wins){ bool In(Extents3d b)=> b.MinPoint.X<w.x1&&b.MaxPoint.X>w.x0&&b.MinPoint.Y<w.y1&&b.MaxPoint.Y>w.y0;
 if(soladoAci>0) foreach(var a in ents.Where(a=>a.e is Polyline p&&p.Layer=="0"&&p.ColorIndex==(int)soladoAci&&p.Closed&&In(a.b))){ var P=Pts(a.e); P.RemoveAt(P.Count-1); double ar=Math.Abs(Area(P)); if(ar<0.005||ar/Per(P)>0.05) continue; if(Covered(new Point2d(P.Average(q=>q.X),P.Average(q=>q.Y)))) continue; var h=NewHatch(P); ToSol(h,w.sc); Loop(h,P); solNew++; }
 const double T=0.002; var segs=new List<(Point2d a,Point2d b)>();
 foreach(var a in ents.Where(a=>concreteLayers.Contains(a.e.Layer)&&(a.e is Line||a.e is Polyline||a.e is Polyline2d)&&In(a.b))){ var P=Pts(a.e); for(int i=0;i+1<P.Count;i++) if(P[i].GetDistanceTo(P[i+1])>T) segs.Add((P[i],P[i+1])); }
 if(segs.Count==0) continue;
 var cuts=segs.Select(s=>new List<double>{0,1}).ToList();
 for(int i=0;i<segs.Count;i++){ double bx0=Math.Min(segs[i].a.X,segs[i].b.X)-T,bx1=Math.Max(segs[i].a.X,segs[i].b.X)+T,by0=Math.Min(segs[i].a.Y,segs[i].b.Y)-T,by1=Math.Max(segs[i].a.Y,segs[i].b.Y)+T;
  for(int j=i+1;j<segs.Count;j++){ if(Math.Max(segs[j].a.X,segs[j].b.X)<bx0||Math.Min(segs[j].a.X,segs[j].b.X)>bx1||Math.Max(segs[j].a.Y,segs[j].b.Y)<by0||Math.Min(segs[j].a.Y,segs[j].b.Y)>by1) continue;
   var p=segs[i].a; var r=segs[i].b-segs[i].a; var q=segs[j].a; var s=segs[j].b-segs[j].a; double den=r.X*s.Y-r.Y*s.X; var qp=q-p;
   if(Math.Abs(den)<1e-12){ if(Math.Abs(qp.X*r.Y-qp.Y*r.X)/r.Length>T) continue; foreach(var e in new[]{segs[j].a,segs[j].b}){ double t=((e-p).DotProduct(r))/r.DotProduct(r); if(t>1e-6&&t<1-1e-6) cuts[i].Add(t);} foreach(var e in new[]{segs[i].a,segs[i].b}){ double t=((e-q).DotProduct(s))/s.DotProduct(s); if(t>1e-6&&t<1-1e-6) cuts[j].Add(t);} continue; }
   double t1=(qp.X*s.Y-qp.Y*s.X)/den, u1=(qp.X*r.Y-qp.Y*r.X)/den; double e1=T/r.Length, e2=T/s.Length;
   if(t1>=-e1&&t1<=1+e1&&u1>=-e2&&u1<=1+e2){ if(t1>e1&&t1<1-e1) cuts[i].Add(t1); if(u1>e2&&u1<1-e2) cuts[j].Add(u1); } } }
 var nodes=new List<Point2d>(); var grid=new Dictionary<(long,long),List<int>>();
 int Node(Point2d p){ long gx=(long)Math.Floor(p.X/0.01), gy=(long)Math.Floor(p.Y/0.01); for(long dx=-1;dx<=1;dx++) for(long dy=-1;dy<=1;dy++) if(grid.TryGetValue((gx+dx,gy+dy),out var L)) foreach(var k in L) if(nodes[k].GetDistanceTo(p)<T) return k; nodes.Add(p); if(!grid.ContainsKey((gx,gy))) grid[(gx,gy)]=new List<int>(); grid[(gx,gy)].Add(nodes.Count-1); return nodes.Count-1; }
 var edges=new HashSet<(int,int)>();
 for(int i=0;i<segs.Count;i++){ var ts=cuts[i].Distinct().OrderBy(t=>t).ToList(); for(int k=0;k+1<ts.Count;k++){ int u=Node(segs[i].a+(segs[i].b-segs[i].a)*ts[k]), v=Node(segs[i].a+(segs[i].b-segs[i].a)*ts[k+1]); if(u!=v) edges.Add(u<v?(u,v):(v,u)); } }
 bool ch=true; while(ch){ ch=false; var deg=new Dictionary<int,int>(); foreach(var e in edges){ deg[e.Item1]=deg.GetValueOrDefault(e.Item1)+1; deg[e.Item2]=deg.GetValueOrDefault(e.Item2)+1; } var rm=edges.Where(e=>deg[e.Item1]==1||deg[e.Item2]==1).ToList(); if(rm.Count>0){ foreach(var e in rm) edges.Remove(e); ch=true; } }
 var adj=new Dictionary<int,List<int>>(); foreach(var e in edges){ if(!adj.ContainsKey(e.Item1)) adj[e.Item1]=new List<int>(); if(!adj.ContainsKey(e.Item2)) adj[e.Item2]=new List<int>(); adj[e.Item1].Add(e.Item2); adj[e.Item2].Add(e.Item1); }
 foreach(var k in adj.Keys.ToList()) adj[k]=adj[k].OrderBy(n=>Math.Atan2(nodes[n].Y-nodes[k].Y,nodes[n].X-nodes[k].X)).ToList();
 var used=new HashSet<(int,int)>(); int nc=0;
 foreach(var e in edges) foreach(var st in new[]{(e.Item1,e.Item2),(e.Item2,e.Item1)}){ if(used.Contains(st)) continue; var face=new List<int>(); var cur=st; int g=0; bool ok=true;
  while(g++<5000){ used.Add(cur); face.Add(cur.Item1); var L=adj[cur.Item2]; int idx=L.IndexOf(cur.Item1); cur=(cur.Item2,L[(idx-1+L.Count)%L.Count]); if(cur==st) break; if(used.Contains(cur)){ ok=false; break; } }
  if(!ok||face.Count<3) continue; var P=face.Select(n=>nodes[n]).ToList(); double ar=Area(P); if(ar<=0) continue; double per=Per(P); if(ar<0.01||ar>maxArea||ar/per>thin) continue;
  int bi=0; double bl=0; for(int i=0;i<P.Count;i++){ double dd=P[i].GetDistanceTo(P[(i+1)%P.Count]); if(dd>bl){bl=dd;bi=i;} } var A2=P[bi]; var B2=P[(bi+1)%P.Count]; var dir=(B2-A2).GetNormal(); var ip=A2+(B2-A2)*0.5+new Vector2d(-dir.Y,dir.X)*Math.Min(0.01,ar/per*0.5); if(!InPoly(P,ip)) ip=new Point2d(P.Average(q=>q.X),P.Average(q=>q.Y)); if(Covered(ip)) continue;
  var h=NewHatch(P); ToConc(h,w.sc); Loop(h,P); nc++; }
 made+=nc; if(nc>0) res.Add("1:"+Math.Round(w.sc)+" +"+nc); }
if(newIds.Count>0) ((DrawOrderTable)Transaction.GetObject(ms.DrawOrderTableId,OpenMode.ForWrite)).MoveToBottom(newIds);
res.Insert(0,"vistas "+wins.Count+"; concreto cerrado "+madeClosed+"; hatch convertidos "+conv+", solado convertido "+sol+", solado nuevo "+solNew+", acero "+ac+", concreto nuevo "+made); return res;
