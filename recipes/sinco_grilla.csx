// @description Grilla de coordenadas SINCO en el modelo para el viewport principal de cada layout (misma lógica que GRILLA de GrillaSinco.cs): contorno del viewport llevado al modelo, líneas N/E recortadas, etiquetas Civil 3D COORDENADA NORTE/ESTE, capa SC_CIV_06_COORDENADAS, XData SC_GRILLA "VP:<handle>" (compatible con GRILLABORRAR). Borra la grilla antigua del papel (G_MALLA y textos N/E) y del modelo dentro del contorno, y congela la capa en los demás viewports.
// @write true
// @param layouts string[] | Layouts a procesar.
// @param viewports string[] - | Handles de viewport (opcional; por defecto el de mayor área de cada layout).
// @param intervaloCm number 10 | Intervalo en cm de papel (a 1:15000 = 1500 m).
// @param capa string SC_CIV_06_COORDENADAS | Capa de la grilla.
// @param estiloNorte string COORDENADA NORTE | Estilo de etiqueta de línea para el Norte.
// @param estiloEste string COORDENADA ESTE | Estilo de etiqueta de línea para el Este.
// @param plantilla string D:\STANDAR SINCO\SINCO SAC.dwt | Plantilla de donde copiar la capa si falta.
// @param contorno bool true | Dibujar el contorno del viewport en el modelo.
// @param congelarOtros bool true | Congelar la capa de la grilla en los demás viewports del dibujo.
// @param capasAntiguas string G_MALLA,*MALLA*,*GRILLA*,*GRID*,*CUADRICULA* | Capas de grillas antiguas a limpiar.
var R_=new Dictionary<string,object>(); var avisos=new List<string>();
const string APP="SC_GRILLA";
bool Com(string t,string pats){ foreach(var p0 in pats.Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries)){ var rx="^"+System.Text.RegularExpressions.Regex.Escape(p0.Trim()).Replace("\\*",".*").Replace("\\?",".")+"$"; if(System.Text.RegularExpressions.Regex.IsMatch(t,rx,System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;} return false; }
var rxC=new System.Text.RegularExpressions.Regex(@"^\s*(N|E|NORTE|ESTE)\s*[=:]?\s*\d{1,3}([',.\s]?\d{3})*(\.\d+)?\s*(m)?\s*$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
List<Point2d> Mue(Curve c){ var l=new List<Point2d>(); double len=c.GetDistanceAtParameter(c.EndParam); for(int i=0;i<720;i++){var p=c.GetPointAtDist(len*i/720); l.Add(new Point2d(p.X,p.Y));} return l; }
bool Den(Point2d p,List<Point2d> pol){ bool c=false; for(int i=0,j=pol.Count-1;i<pol.Count;j=i++){var a=pol[i];var b=pol[j]; if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X) c=!c;} return c; }
double Dist(Point2d p,List<Point2d> pol){ double d=double.MaxValue; for(int i=0;i<pol.Count;i++){var a=pol[i];var b=pol[(i+1)%pol.Count];var ab=b-a;double L2=ab.DotProduct(ab);double t=L2<1e-12?0:Math.Max(0,Math.Min(1,(p-a).DotProduct(ab)/L2)); d=Math.Min(d,(a+ab*t).GetDistanceTo(p));} return d; }
Point2d Cen(Extents3d e)=>new Point2d((e.MinPoint.X+e.MaxPoint.X)/2,(e.MinPoint.Y+e.MaxPoint.Y)/2);
void Marcar(Autodesk.AutoCAD.DatabaseServices.Entity e,string g){ e.XData=new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName,APP),new TypedValue((int)DxfCode.ExtendedDataAsciiString,g)); }
string Grupo(Autodesk.AutoCAD.DatabaseServices.Entity e){ var rb=e.GetXDataForApplication(APP); if(rb==null) return null; foreach(var tv in rb) if(tv.TypeCode==(int)DxfCode.ExtendedDataAsciiString) return (string)tv.Value; return null; }
Matrix3d P2M(Viewport vp){ var d2w=Matrix3d.Rotation(-vp.TwistAngle,vp.ViewDirection,vp.ViewTarget)*Matrix3d.Displacement(vp.ViewTarget-Point3d.Origin)*Matrix3d.PlaneToWorld(vp.ViewDirection); var d2p=Matrix3d.Scaling(vp.CustomScale,vp.CenterPoint)*Matrix3d.Displacement(vp.CenterPoint-new Point3d(vp.ViewCenter.X,vp.ViewCenter.Y,0)); return d2w*d2p.Inverse(); }
Curve ContPapel(Viewport vp){ if(vp.NonRectClipOn&&!vp.NonRectClipEntityId.IsNull) return (Curve)((Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(vp.NonRectClipEntityId,OpenMode.ForRead)).Clone(); double w=vp.Width/2,h=vp.Height/2;var c=vp.CenterPoint;var pl=new Polyline(); pl.AddVertexAt(0,new Point2d(c.X-w,c.Y-h),0,0,0);pl.AddVertexAt(1,new Point2d(c.X+w,c.Y-h),0,0,0);pl.AddVertexAt(2,new Point2d(c.X+w,c.Y+h),0,0,0);pl.AddVertexAt(3,new Point2d(c.X-w,c.Y+h),0,0,0);pl.Closed=true;return pl; }
// estilos
var civ=CivilDoc; ObjectId Est(string n){ foreach(ObjectId id in civ.Styles.LabelStyles.GeneralLineLabelStyles) if(string.Equals(((Autodesk.Civil.DatabaseServices.Styles.LabelStyle)Transaction.GetObject(id,OpenMode.ForRead)).Name,n,StringComparison.OrdinalIgnoreCase)) return id; return ObjectId.Null; }
var stN=Est(estiloNorte); var stE=Est(estiloEste); if(stN.IsNull||stE.IsNull) avisos.Add("faltan estilos de etiqueta (usar GRILLA una vez para importarlos de la plantilla); se usó el estilo por defecto");
// capa
var lt=(LayerTable)Transaction.GetObject(Database.LayerTableId,OpenMode.ForRead);
if(!lt.Has(capa)){ bool ok=false; try{ using(var src=new Database(false,true)){ src.ReadDwgFile(plantilla,FileOpenMode.OpenForReadAndAllShare,true,""); ObjectId lid=ObjectId.Null; using(var t2=src.TransactionManager.StartOpenCloseTransaction()){var s=(LayerTable)t2.GetObject(src.LayerTableId,OpenMode.ForRead); if(s.Has(capa)) lid=s[capa];} if(!lid.IsNull){ src.WblockCloneObjects(new ObjectIdCollection(new[]{lid}),Database.LayerTableId,new IdMapping(),DuplicateRecordCloning.Ignore,false); ok=true; } } }catch(System.Exception ex){avisos.Add("plantilla: "+ex.Message);}
 lt=(LayerTable)Transaction.GetObject(Database.LayerTableId,OpenMode.ForRead);
 if(!lt.Has(capa)){ lt.UpgradeOpen(); var l=new LayerTableRecord{Name=capa,Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,253),LineWeight=LineWeight.LineWeight005}; lt.Add(l); Transaction.AddNewlyCreatedDBObject(l,true); avisos.Add("capa creada (no estaba en la plantilla)"); } else R_["capa"]=ok?"copiada de la plantilla":"existente"; }
var capaId=((LayerTable)Transaction.GetObject(Database.LayerTableId,OpenMode.ForRead))[capa];
var rat=(RegAppTable)Transaction.GetObject(Database.RegAppTableId,OpenMode.ForRead); if(!rat.Has(APP)){rat.UpgradeOpen();var r=new RegAppTableRecord{Name=APP};rat.Add(r);Transaction.AddNewlyCreatedDBObject(r,true);}
var ms=(BlockTableRecord)Transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(Database),OpenMode.ForWrite);
var lm=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead);
var usados=new List<ObjectId>();
foreach(var ln in layouts){
 var lay=(Layout)Transaction.GetObject(lm.GetAt(ln),OpenMode.ForRead); var btr=(BlockTableRecord)Transaction.GetObject(lay.BlockTableRecordId,OpenMode.ForRead);
 var vps=btr.Cast<ObjectId>().Where(i=>i.ObjectClass.DxfName=="VIEWPORT").Select(i=>(Viewport)Transaction.GetObject(i,OpenMode.ForRead)).Where(v=>v.Number!=1).ToList();
 var vpH=viewports.Where(x=>x!="-"&&x.Length>0).ToArray(); var sel=vpH.Length>0? vps.Where(v=>vpH.Contains(v.Handle.ToString())).ToList() : vps.OrderByDescending(v=>v.Width*v.Height).Take(1).ToList();
 foreach(var vp in sel){
  usados.Add(vp.ObjectId); string g="VP:"+vp.Handle; var m=P2M(vp);
  var cp=ContPapel(vp); var polP=Mue(cp); var cm=(Curve)cp.GetTransformedCopy(m); var polM=Mue(cm);
  // 1) grilla propia anterior
  int nb=0; foreach(ObjectId id in ms.Cast<ObjectId>().ToList()){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); if(Grupo(e)==g){ e.UpgradeOpen(); e.Erase(); nb++; } }
  // 2) grilla antigua en el papel: lineas de capas de grilla dentro o en el borde; textos N/E dentro o a <=15 mm del borde
  int np=0; foreach(ObjectId id in btr){ var e=Transaction.GetObject(id,OpenMode.ForRead) as Autodesk.AutoCAD.DatabaseServices.Entity; if(e==null||e is Viewport||id==vp.NonRectClipEntityId) continue; bool b=false;
   if((e is Line||e is Polyline)&&Com(e.Layer,capasAntiguas)){ Extents3d x; try{x=e.GeometricExtents;}catch{continue;} var c=Cen(x); b=Den(c,polP)||Dist(c,polP)<=1.0; }
   else if(e is MText mt&&rxC.IsMatch(mt.Text)){ var c=Cen(mt.GeometricExtents); b=Den(c,polP)||Dist(c,polP)<=15; }
   else if(e is DBText dt&&rxC.IsMatch(dt.TextString)){ var c=Cen(dt.GeometricExtents); b=Den(c,polP)||Dist(c,polP)<=15; }
   if(b){ e.UpgradeOpen(); e.Erase(); np++; } }
  // 3) grilla antigua en el modelo dentro del contorno (no toca grillas de GRILLA de otros viewports)
  int nm=0; var bor=new List<ObjectId>(); foreach(ObjectId id in ms){ var e=Transaction.GetObject(id,OpenMode.ForRead) as Autodesk.AutoCAD.DatabaseServices.Entity; if(e==null||e.IsErased) continue; if(!Com(e.Layer,capasAntiguas+","+capa+","+capa+"_??")) continue; if(Grupo(e)!=null) continue;
   if(!(e is Line||e is Polyline||e is Autodesk.Civil.DatabaseServices.Label||e is MText||e is DBText||(e is BlockReference&&!Com(e.Layer,capa+","+capa+"_??")))) continue; Extents3d x; try{x=e.GeometricExtents;}catch{continue;} if(Den(Cen(x),polM)) bor.Add(id); }
  foreach(var id in bor.OrderBy(i=>i.ObjectClass.DxfName.Contains("LINE")?1:0)){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForWrite,true); if(!e.IsErased){e.Erase();nm++;} }
  // 4) dibujar
  double iv=Math.Max(1,Math.Round(intervaloCm*10.0/vp.CustomScale)); var ext=cm.GeometricExtents; var lin=new List<Tuple<ObjectId,bool>>();
  for(int eje=0;eje<2;eje++){ double mn=eje==0?ext.MinPoint.Y:ext.MinPoint.X, mx=eje==0?ext.MaxPoint.Y:ext.MaxPoint.X, tol=iv*1e-6;
   for(double v=Math.Ceiling(mn/iv)*iv;v<=mx-tol;v+=iv){ if(v<=mn+tol) continue;
    var a=eje==0?new Point3d(ext.MinPoint.X-iv,v,0):new Point3d(v,ext.MinPoint.Y-iv,0); var b=eje==0?new Point3d(ext.MaxPoint.X+iv,v,0):new Point3d(v,ext.MaxPoint.Y+iv,0);
    using(var gu=new Line(a,b)){ var pts=new Point3dCollection(); gu.IntersectWith(cm,Intersect.OnBothOperands,pts,IntPtr.Zero,IntPtr.Zero);
     var ord=pts.Cast<Point3d>().OrderBy(p=>p.DistanceTo(a)).ToList(); var lim=new List<Point3d>(); foreach(var p in ord) if(lim.Count==0||lim[lim.Count-1].DistanceTo(p)>1e-6) lim.Add(p);
     for(int k=0;k+1<lim.Count;k++){ var p0=lim[k];var p1=lim[k+1]; if(p0.DistanceTo(p1)<1e-6||!Den(new Point2d((p0.X+p1.X)/2,(p0.Y+p1.Y)/2),polM)) continue;
      var l=new Line(p0,p1){LayerId=capaId}; ms.AppendEntity(l); Transaction.AddNewlyCreatedDBObject(l,true); Marcar(l,g); lin.Add(Tuple.Create(l.ObjectId,eje==0)); } } } }
  if(contorno){ var c2=(Curve)cm.Clone(); c2.LayerId=capaId; ms.AppendEntity(c2); Transaction.AddNewlyCreatedDBObject(c2,true); Marcar(c2,g); }
  int ne=0; foreach(var t in lin){ try{ var lid=Autodesk.Civil.DatabaseServices.GeneralSegmentLabel.Create(t.Item1,0.5); var lb=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(lid,OpenMode.ForWrite); var st=t.Item2?stN:stE; if(!st.IsNull) ((Autodesk.Civil.DatabaseServices.Label)lb).StyleId=st; lb.LayerId=capaId; Marcar(lb,g); ne++; }catch(System.Exception ex){ if(avisos.Count<5) avisos.Add("etiqueta: "+ex.Message); } }
  R_[ln+"/"+vp.Handle]=new{escala="1:"+Math.Round(1000/vp.CustomScale),intervalo_m=iv,lineas=lin.Count,etiquetas=ne,borrado_propia=nb,borrado_papel=np,borrado_modelo=nm};
  cp.Dispose(); cm.Dispose(); } }
// 4b) grupos SC_GRILLA huérfanos (de viewports que ya no existen, p. ej. heredados de un respaldo)
{ var vivos=new HashSet<string>(); foreach(DBDictionaryEntry de in lm){ var lay=(Layout)Transaction.GetObject(de.Value,OpenMode.ForRead); var b=(BlockTableRecord)Transaction.GetObject(lay.BlockTableRecordId,OpenMode.ForRead); foreach(ObjectId id in b) if(id.ObjectClass.DxfName=="VIEWPORT") vivos.Add("VP:"+id.Handle); }
 var hu=new List<ObjectId>(); foreach(ObjectId id in ms){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); if(e.IsErased) continue; var gg=Grupo(e); if(gg!=null&&gg.StartsWith("VP:")&&!vivos.Contains(gg)) hu.Add(id); }
 int nh=0; foreach(var id in hu.OrderBy(i=>i.ObjectClass.DxfName.Contains("LINE")?1:0)){ var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForWrite,true); if(!e.IsErased){e.Erase();nh++;} } if(nh>0) R_["huerfanos_borrados"]=nh; }
// 5) congelar en los demas viewports
if(congelarOtros){ int nf=0; var ids=new ObjectIdCollection(new[]{capaId}); foreach(DBDictionaryEntry de in lm){ var lay=(Layout)Transaction.GetObject(de.Value,OpenMode.ForRead); if(lay.ModelType) continue; var b=(BlockTableRecord)Transaction.GetObject(lay.BlockTableRecordId,OpenMode.ForRead);
 foreach(ObjectId id in b){ if(id.ObjectClass.DxfName!="VIEWPORT"||usados.Contains(id)) continue; var v=(Viewport)Transaction.GetObject(id,OpenMode.ForWrite); if(v.Number==1) continue; v.FreezeLayersInViewport(ids.GetEnumerator()); nf++; } } R_["viewports_congelados"]=nf; }
if(avisos.Count>0) R_["avisos"]=avisos;
return R_;
