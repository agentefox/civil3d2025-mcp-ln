// @description Inventario compacto del dibujo activo en una sola llamada: layouts con viewports y escalas, conteo por tipo y capa (top N), superficies, alineamientos y perfiles. Reemplaza las consultas exploratorias sueltas al empezar una tarea.
// @write false
// @param top number 15 | Cuántas combinaciones tipo|capa listar.
var bt=(BlockTable)Transaction.GetObject(Database.BlockTableId,OpenMode.ForRead);
var ms=(BlockTableRecord)Transaction.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForRead);
var cnt=new Dictionary<string,int>(); int n=0;
foreach(ObjectId id in ms){ n++; var e=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForRead); var k=id.ObjectClass.DxfName+"|"+e.Layer; cnt[k]=cnt.TryGetValue(k,out var c)?c+1:1; }
var lays=new List<string>(); var dict=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead);
foreach(DBDictionaryEntry de in dict){ var lo=(Layout)Transaction.GetObject(de.Value,OpenMode.ForRead); if(lo.ModelType) continue;
  var b=(BlockTableRecord)Transaction.GetObject(lo.BlockTableRecordId,OpenMode.ForRead); var vps=new List<string>();
  foreach(ObjectId id in b){ if(id.ObjectClass.DxfName!="VIEWPORT") continue; var v=(Viewport)Transaction.GetObject(id,OpenMode.ForRead); if(v.Number==1) continue; vps.Add($"{id.Handle} 1:{Math.Round(1000/v.CustomScale)}"); }
  lays.Add($"{lo.TabOrder}:{lo.LayoutName} vp[{string.Join(",",vps)}]"); }
string Nm(ObjectId id){ var o=Transaction.GetObject(id,OpenMode.ForRead); var p=o.GetType().GetProperty("Name"); return p?.GetValue(o) as string ?? id.Handle.ToString(); }
var surf=CivilDoc.GetSurfaceIds().Cast<ObjectId>().Select(Nm).ToArray();
var alg=CivilDoc.GetAlignmentIds().Cast<ObjectId>().Select(id=>{ var a=(Alignment)Transaction.GetObject(id,OpenMode.ForRead); return $"{a.Name} L={Math.Round(a.Length,2)} perfiles={a.GetProfileIds().Count}"; }).ToArray();
return new { dwg=System.IO.Path.GetFileName(Document.Name), modelo=n, layouts=lays.OrderBy(x=>x).ToArray(), superficies=surf, alineamientos=alg,
  top=cnt.OrderByDescending(kv=>kv.Value).Take((int)top).Select(kv=>$"{kv.Value} {kv.Key}").ToArray(), combinaciones=cnt.Count };
