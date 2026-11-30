// @description Formato SINCO en láminas existentes (1/3): importa estilos, capas, TITULO SINCO y el membrete SINCO desde la plantilla; borra el membrete antiguo; centra el contenido en el área útil (29-830 x 72-584 mm); borra textos sueltos del cajetín antiguo; reubica las notas.
// @write true
// @param layouts string[] | Layouts a convertir, p. ej. ["10","11"].
// @param template string  | Plantilla SINCO (vacío = la del config).
// @param oldBlocks string[] MEMBRETE,Membrete A1,N° LÁMINA,A$C36C7194F | Bloques del membrete antiguo (coincidencia por inicio del nombre).
// @param oldTextLayers string[] _Membrete Texto | Capas de textos del membrete antiguo a borrar.
// @param notes string[] | Posición de notas por layout: "49:38,108,470,1.8" (x, y superior, ancho, altura de texto). Vacío = no se mueven.
// @param center bool true | Centrar el contenido en el área útil.
var log=new List<string>(); var lm=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead);
var keep=new HashSet<string>{"SC MEMBRETE 2023","SC-LOGOS- A- 15-03-2023","SC_DESCRIPCIÓN","SC_REVISIÓN","SC-REVISADO POR","SC_TRABAJADO_POR","SC_REVICIÓN_G","TOPOGRAFÍA_POR","SC_DATUM_HORIZONTAL","SC_SISTEMA_DE COORDENADAS","DAYSTAMP"};
string Eff(BlockReference br)=> br.IsDynamicBlock?((BlockTableRecord)Transaction.GetObject(br.DynamicBlockTableRecord,OpenMode.ForRead)).Name:br.Name;
var targets=layouts.ToDictionary(n=>n,n=>((Layout)Transaction.GetObject(lm.GetAt(n),OpenMode.ForRead)).BlockTableRecordId);
var noteMap=new Dictionary<string,double[]>(); foreach(var s in notes){ var k=s.Split(':'); if(k.Length==2) noteMap[k[0].Trim()]=k[1].Split(',').Select(v=>double.Parse(v,System.Globalization.CultureInfo.InvariantCulture)).ToArray(); }
using(var tpl=new Database(false,true)){ tpl.ReadDwgFile(template,FileOpenMode.OpenForReadAndAllShare,true,null); tpl.CloseInput(true);
 var ents=new ObjectIdCollection(); var layIds=new ObjectIdCollection(); ObjectId dsId,mlId,tsId,titId,tplLayId;
 using(var tr=tpl.TransactionManager.StartTransaction()){
  tsId=((TextStyleTable)tr.GetObject(tpl.TextStyleTableId,OpenMode.ForRead))["CENTURY GOTHIC"]; dsId=((DimStyleTable)tr.GetObject(tpl.DimStyleTableId,OpenMode.ForRead))["SINCO"]; mlId=((DBDictionary)tr.GetObject(tpl.MLeaderStyleDictionaryId,OpenMode.ForRead)).GetAt("SINCO - Texto"); titId=((BlockTable)tr.GetObject(tpl.BlockTableId,OpenMode.ForRead))["TITULO SINCO"];
  var tlt=(LayerTable)tr.GetObject(tpl.LayerTableId,OpenMode.ForRead); foreach(var ln in new[]{"SC_TEXT","SC_TITULO","SC_CIV_00_VENTANA","SC_CIV_10_CONCRETO 1","SC_CIV_10_SOLADO DE CONCRETO","SC_CIV_00_NOTA_TXT"}) if(tlt.Has(ln)) layIds.Add(tlt[ln]);
  var tl=(Layout)tr.GetObject(((DBDictionary)tr.GetObject(tpl.LayoutDictionaryId,OpenMode.ForRead)).GetAt("CIV-01"),OpenMode.ForRead); tplLayId=tl.ObjectId;
  foreach(ObjectId id in (BlockTableRecord)tr.GetObject(tl.BlockTableRecordId,OpenMode.ForRead)){ if(tr.GetObject(id,OpenMode.ForRead) is BlockReference br){ var nm=br.IsDynamicBlock?((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord,OpenMode.ForRead)).Name:br.Name; if(keep.Contains(nm)) ents.Add(id);} } tr.Commit(); }
 foreach(var (ids,owner) in new[]{(new ObjectIdCollection{tsId},Database.TextStyleTableId),(new ObjectIdCollection{dsId},Database.DimStyleTableId),(new ObjectIdCollection{mlId},Database.MLeaderStyleDictionaryId),(layIds,Database.LayerTableId),(new ObjectIdCollection{titId},Database.BlockTableId)}){ var m=new IdMapping(); tpl.WblockCloneObjects(ids,owner,m,DuplicateRecordCloning.Ignore,false); }
 foreach(var kv in targets){ var btr=(BlockTableRecord)Transaction.GetObject(kv.Value,OpenMode.ForRead); var list=btr.Cast<ObjectId>().ToList(); int er=0;
  foreach(var id in list){ var en=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead);
   if(en is BlockReference br && oldBlocks.Any(o=>Eff(br).StartsWith(o)||br.Name.StartsWith(o))){ en.UpgradeOpen(); en.Erase(); er++; }
   else if((en is MText||en is DBText) && oldTextLayers.Contains(en.Layer)){ en.UpgradeOpen(); en.Erase(); er++; } }
  // extensión del contenido (sin viewports generales ni objetos mayores que la hoja)
  var live=list.Where(i=>!i.IsErased).ToList();
  (double x0,double y0,double x1,double y1) Box(bool withNotes){ double a0=1e9,b0=1e9,a1=-1e9,b1=-1e9;
   foreach(var id in live){ var en=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); if(en is Viewport v&&(v.Number==1||v.CustomScale<1.5)) continue; if(en is DBPoint) continue;
    if(!withNotes && ((en is MText mt0 && mt0.Text.TrimStart().StartsWith("1.")) || (en is DBText dt0 && dt0.TextString.ToUpper().Contains("NOTAS")))) continue;
    Extents3d b; try{b=en.GeometricExtents;}catch{continue;} if(b.MaxPoint.X-b.MinPoint.X>900||b.MaxPoint.Y-b.MinPoint.Y>650) continue; a0=Math.Min(a0,b.MinPoint.X);b0=Math.Min(b0,b.MinPoint.Y);a1=Math.Max(a1,b.MaxPoint.X);b1=Math.Max(b1,b.MaxPoint.Y); }
   return (a0,b0,a1,b1); }
  // Las notas se desplazan con el contenido si todo cabe (tolerancia 12 mm por marcos de viewport); si no, se excluyen y se reubican con 'notes'.
  var bx=Box(true); bool withNotes=(bx.x1-bx.x0)<=813&&(bx.y1-bx.y0)<=524 && !noteMap.ContainsKey(kv.Key); if(!withNotes) bx=Box(false);
  double x0=bx.x0,y0=bx.y0,x1=bx.x1,y1=bx.y1;
  var mv=center?new Vector3d((29+830)/2.0-(x0+x1)/2,(72+584)/2.0-(y0+y1)/2,0):new Vector3d();
  bool fits=(x1-x0)<=813&&(y1-y0)<=524;
  foreach(var id in live){ var en=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForWrite); if(en is Viewport v&&v.Number==1) continue; en.TransformBy(Matrix3d.Displacement(mv)); }
  int leftovers=0; string noteInfo="";
  foreach(var id in live){ var en=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForWrite); if(en.IsErased) continue;
   if(en is MText m && m.Text.TrimStart().StartsWith("1.")){
     if(noteMap.TryGetValue(kv.Key,out var np)){ m.Attachment=AttachmentPoint.TopLeft; m.Location=new Point3d(np[0],np[1],0); m.Width=np[2]; m.TextHeight=np.Length>3?np[3]:1.8; m.Layer="SC_CIV_00_NOTA_TXT"; m.ColorIndex=256; m.Contents="{\\L\\C256;NOTAS:\\l}\\P"+System.Text.RegularExpressions.Regex.Replace(m.Contents,@"\\H[\d.]+x?;",""); m.Height=m.ActualHeight+1; }
     var nb=m.GeometricExtents; noteInfo=Math.Round(nb.MinPoint.X)+","+Math.Round(nb.MinPoint.Y)+"-"+Math.Round(nb.MaxPoint.X)+","+Math.Round(nb.MaxPoint.Y); continue; }
   if(en is DBText d && d.TextString.ToUpper().Contains("NOTAS:") && noteMap.ContainsKey(kv.Key)){ d.Erase(); continue; }
   if(fits && (en is DBText||en is MText)){ try{ if(en.GeometricExtents.MaxPoint.Y<70){ en.Erase(); leftovers++; } }catch{} } }
  var mp=new IdMapping(); tpl.WblockCloneObjects(ents,kv.Value,mp,DuplicateRecordCloning.Ignore,false);
  try{ var lay=(Layout)Transaction.GetObject(btr.LayoutId,OpenMode.ForWrite); using(var tr2=tpl.TransactionManager.StartTransaction()){ lay.CopyFrom((Layout)tr2.GetObject(tplLayId,OpenMode.ForRead)); tr2.Commit(); } }catch(System.Exception ex){ log.Add(kv.Key+": impresión no copiada ("+ex.Message+")"); }
  log.Add(kv.Key+": membrete antiguo borrado ("+er+"), contenido "+Math.Round(x1-x0)+"x"+Math.Round(y1-y0)+" mm"+(fits?"":" (NO CABE en 801x512: revisar)")+(withNotes?", notas dentro del contenido":", notas fuera del contenido")+", desplazado "+Math.Round(mv.X,1)+","+Math.Round(mv.Y,1)+", textos sueltos borrados "+leftovers+", notas "+(noteInfo==""?"no encontradas":noteInfo+(withNotes||noteMap.ContainsKey(kv.Key)?"":" (reubicar con el parámetro notes si quedan bajo y=72)"))); } }
var lt=(LayerTable)Transaction.GetObject(Database.LayerTableId,OpenMode.ForRead); if(!lt.Has("A - COTAS")){ lt.UpgradeOpen(); var l=new LayerTableRecord{Name="A - COTAS"}; lt.Add(l); Transaction.AddNewlyCreatedDBObject(l,true); }
log.Add("Siguiente: civil3d_view(layouts, limits=[0,0,840,594]); civil3d_titleblock por layout; recetas sinco_estilos y sinco_hatch.");
return log;
