// @description Resumen de áreas por capa (polilíneas cerradas, hatch, regiones, círculos) en el modelo o un layout: total, cantidad y los N mayores con handle. Para calcar o verificar áreas sin escribir código ni devolver listas largas.
// @write false
// @param capas string[] - | Capas a incluir (comodín * permitido). Por defecto todas.
// @param layout string Model | Model o nombre del layout.
// @param top number 5 | Cuántos objetos mayores listar por capa.
// @param factor number 1 | Factor de área (p. ej. 0.0001 para m² -> ha).
var pats = (capas==null||capas.Length==0||(capas.Length==1&&capas[0]=="-")) ? null : capas.Select(c=>new System.Text.RegularExpressions.Regex("^"+System.Text.RegularExpressions.Regex.Escape(c).Replace("\\*",".*")+"$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToArray();
ObjectId spaceId;
if (string.IsNullOrEmpty(layout) || layout.Equals("Model", StringComparison.OrdinalIgnoreCase)) { var bt=(BlockTable)Transaction.GetObject(Database.BlockTableId,OpenMode.ForRead); spaceId=bt[BlockTableRecord.ModelSpace]; }
else { var lo=(Layout)Transaction.GetObject(LayoutManager.Current.GetLayoutId(layout),OpenMode.ForRead); spaceId=lo.BlockTableRecordId; }
var btr=(BlockTableRecord)Transaction.GetObject(spaceId,OpenMode.ForRead);
var por = new Dictionary<string, List<(string h,string t,double a)>>();
int abiertas=0;
foreach (ObjectId id in btr) {
  var e = Transaction.GetObject(id, OpenMode.ForRead) as Autodesk.AutoCAD.DatabaseServices.Entity; if (e==null) continue;
  if (pats!=null && !pats.Any(p=>p.IsMatch(e.Layer))) continue;
  double a; string t;
  try {
    switch (e) {
      case Polyline p: if(!p.Closed){abiertas++;continue;} a=p.Area; t="PL"; break;
      case Polyline2d p2: if(!p2.Closed){abiertas++;continue;} a=p2.Area; t="PL2d"; break;
      case Hatch hh: a=hh.Area; t="H"; break;
      case Region r: a=r.Area; t="RG"; break;
      case Circle c: a=Math.PI*c.Radius*c.Radius; t="C"; break;
      default: continue;
    }
  } catch { continue; }
  if (!por.TryGetValue(e.Layer, out var l)) por[e.Layer]=l=new List<(string,string,double)>();
  l.Add((id.Handle.ToString(), t, a*factor));
}
var res = por.OrderByDescending(kv=>kv.Value.Sum(x=>x.a)).Select(kv=>new {
  capa=kv.Key, n=kv.Value.Count, total=Math.Round(kv.Value.Sum(x=>x.a),3),
  mayores=kv.Value.OrderByDescending(x=>x.a).Take((int)top).Select(x=>$"{x.h} {x.t} {Math.Round(x.a,3)}").ToArray() }).ToList();
return new { capas=res.Count, totalGeneral=Math.Round(res.Sum(r=>r.total),3), polilineasAbiertasOmitidas=abiertas, res };
