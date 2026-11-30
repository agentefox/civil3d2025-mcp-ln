using System.Globalization;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AcPolyline = Autodesk.AutoCAD.DatabaseServices.Polyline;
using AcHatch = Autodesk.AutoCAD.DatabaseServices.Hatch;

namespace Civil3DMcpPlugin;

/// <summary>
/// Importador nativo de registros de dibujo (una entidad por línea, coordenadas de modelo en metros,
/// separador '|'):
///
///  P|capa|color|lw|cerrado(0/1)|x y x y ...|tipoLinea|escalaTL|elevación
///  H|capa|color|PATRÓN|escala|ángulo°|loop1;loop2|RAL         (PATRÓN: SOLID, _USER o predefinido)
///  T|capa|x y|altura|rot°|TL/TR/TC/MC|máscara0/1|texto|escala  (escala = S/1000 → texto anotativo)
///  D|capa|x1 y1|x2 y2|xdim ydim|ángulo°|escala|textoReemplazo|xtexto ytexto
///  M|capa|x y|altura|escala|TL/TR|texto|tramo1;tramo2|rot°|FRAME/DOT
///
/// Norma SINCO (por defecto, annotative=true): cotas con el estilo "SINCO", leaders con "SINCO - Texto"
/// y textos con "CENTURY GOTHIC", todos ANOTATIVOS con la escala de anotación 1:S (S = escala×1000),
/// texto de 2.5 mm en papel. Con annotative=false se usan objetos no anotativos (modo anterior).
/// color: "R,G,B", "aci:N" o "BYLAYER". La capa ACERO se crea con color 152.
/// </summary>
public static class RecordImporter
{
  private static readonly CultureInfo IC = CultureInfo.InvariantCulture;

  public static Task<object?> ImportAsync(JsonObject? p)
  {
    var path = PluginRuntime.GetRequiredString(p, "path");
    var from = PluginRuntime.GetOptionalInt(p, "from") ?? 0;
    var to = PluginRuntime.GetOptionalInt(p, "to") ?? int.MaxValue;
    var clearPrefix = PluginRuntime.GetOptionalString(p, "clearLayerPrefix");
    var annotative = PluginRuntime.GetOptionalBool(p, "annotative") ?? true;

    if (!File.Exists(path)) throw new JsonRpcDispatchException("CIVIL3D.NOT_FOUND", $"No existe {path}");
    var lines = File.ReadAllLines(path, System.Text.Encoding.UTF8);

    return CivilExecution.WriteAsync<object?>((doc, civilDoc, db, tr) =>
    {
      var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
      var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
      var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
      var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
      var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
      var mld = (DBDictionary)tr.GetObject(db.MLeaderStyleDictionaryId, OpenMode.ForRead);
      var occ = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");

      ObjectId tsPlain = tst.Has("ROMANS") ? tst["ROMANS"] : (tst.Has("SC_TEXTO") ? tst["SC_TEXTO"] : db.Textstyle); // ROMANS de la plantilla = GOTHIC.TTF            // no anotativo, altura 0
      ObjectId tsCentury = tst.Has("CENTURY GOTHIC") ? tst["CENTURY GOTHIC"] : tsPlain;    // norma SINCO
      ObjectId dsSinco = dst.Has("SINCO") ? dst["SINCO"] : db.Dimstyle;
      ObjectId mlsSinco = mld.Contains("SINCO - Texto") ? mld.GetAt("SINCO - Texto") : db.MLeaderstyle;
      ObjectId dotId = bt.Has("_DotBlank") ? bt["_DotBlank"] : ObjectId.Null;

      // Escalas de anotación 1:S (se crean si no existen)
      var scales = new Dictionary<int, AnnotationScale>();
      AnnotationScale Scale(double f)
      {
        int s = (int)Math.Round(f * 1000);
        if (scales.TryGetValue(s, out var a)) return a;
        var name = "1:" + s.ToString(IC);
        if (occ.HasContext(name)) a = (AnnotationScale)occ.GetContext(name);
        else
        {
          var nuevo = new AnnotationScale { Name = name, PaperUnits = 1, DrawingUnits = s / 1000.0 };
          occ.AddContext(nuevo);
          a = (AnnotationScale)occ.GetContext(name);
        }
        scales[s] = a;
        return a;
      }
      var originalCannoscale = db.Cannoscale;
      void UseScale(AnnotationScale a) { if (db.Cannoscale.Name != a.Name) db.Cannoscale = a; }
      void MakeAnnotative(Entity e, AnnotationScale a)
      {
        e.Annotative = AnnotativeStates.True;
        if (!e.HasContext(a)) e.AddContext(a);
        if (originalCannoscale.Name != a.Name && e.HasContext(originalCannoscale)) e.RemoveContext(originalCannoscale);
      }

      // Borrado previo de las capas del lote (para reimportar)
      int erased = 0;
      if (!string.IsNullOrWhiteSpace(clearPrefix))
      {
        foreach (ObjectId id in ms)
        {
          var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
          if (e.Layer.StartsWith(clearPrefix, StringComparison.OrdinalIgnoreCase) &&
              (e is AcPolyline || e is AcHatch || e is MText || e is DBText || e is MLeader || e is Dimension))
          {
            e.UpgradeOpen(); e.Erase(); erased++;
          }
        }
      }

      ObjectId Layer(string name)
      {
        if (lt.Has(name)) return lt[name];
        var r = new LayerTableRecord { Name = name };
        if (name == "ACERO") r.Color = Color.FromColorIndex(ColorMethod.ByAci, 152);
        if (!lt.IsWriteEnabled) lt.UpgradeOpen();
        var id = lt.Add(r); tr.AddNewlyCreatedDBObject(r, true); return id;
      }
      static Color Col(string s)
      {
        if (s == "BYLAYER") return Color.FromColorIndex(ColorMethod.ByLayer, 256);
        if (s.StartsWith("aci:")) return Color.FromColorIndex(ColorMethod.ByAci, short.Parse(s.Substring(4)));
        var c = s.Split(','); return Color.FromRgb(byte.Parse(c[0]), byte.Parse(c[1]), byte.Parse(c[2]));
      }
      static double D(string s) => double.Parse(s, IC);
      static Point3d P3(string s) { var a = s.Trim().Split(' '); return new Point3d(D(a[0]), D(a[1]), 0); }
      static AttachmentPoint At(string s) => s switch
      {
        "TL" => AttachmentPoint.TopLeft, "TR" => AttachmentPoint.TopRight,
        "TC" => AttachmentPoint.TopCenter, _ => AttachmentPoint.MiddleCenter,
      };

      int nP = 0, nH = 0, nT = 0, nD = 0, nM = 0, err = 0;
      var errs = new List<string>();
      try
      {
        for (int i = Math.Max(0, from); i < Math.Min(to, lines.Length); i++)
        {
          var ln = lines[i];
          if (ln.Length < 3) continue;
          var f = ln.Split('|');
          try
          {
            switch (f[0])
            {
              case "P":
              {
                var v = f[5].Split(' ');
                var pl = new AcPolyline();
                for (int k = 0; k + 1 < v.Length; k += 2) pl.AddVertexAt(k / 2, new Point2d(D(v[k]), D(v[k + 1])), 0, 0, 0);
                pl.Closed = f[4] == "1";
                Layer(f[1]); pl.Layer = f[1]; pl.Color = Col(f[2]);
                pl.LineWeight = (LineWeight)int.Parse(f[3]);
                if (f.Length > 7 && f[6] != "") { pl.Linetype = f[6]; pl.LinetypeScale = D(f[7]); pl.Plinegen = true; }
                if (f.Length > 8 && f[8].Trim() != "") pl.Elevation = D(f[8]);
                ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true); nP++;
                break;
              }
              case "H":
              {
                Layer(f[1]);
                var h = new AcHatch(); h.SetDatabaseDefaults(); h.Layer = f[1]; h.Color = Col(f[2]);
                ms.AppendEntity(h); tr.AddNewlyCreatedDBObject(h, true);
                if (f[3] == "SOLID") h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                else if (f[3] == "_USER")
                {
                  h.SetHatchPattern(HatchPatternType.UserDefined, "_USER");
                  h.PatternSpace = D(f[4]); h.PatternAngle = D(f[5]) * Math.PI / 180;
                  h.SetHatchPattern(HatchPatternType.UserDefined, "_USER");
                }
                else
                {
                  h.PatternScale = D(f[4]);
                  h.SetHatchPattern(HatchPatternType.PreDefined, f[3]);
                  if (D(f[5]) != 0) { h.PatternAngle = D(f[5]) * Math.PI / 180; h.SetHatchPattern(HatchPatternType.PreDefined, f[3]); }
                }
                h.HatchStyle = HatchStyle.Normal;
                foreach (var lp in f[6].Split(';'))
                {
                  var v = lp.Trim().Split(' ');
                  var pc = new Point2dCollection(); var bc = new DoubleCollection();
                  for (int k = 0; k + 1 < v.Length; k += 2) { pc.Add(new Point2d(D(v[k]), D(v[k + 1]))); bc.Add(0); }
                  if (pc.Count < 3) continue;
                  pc.Add(pc[0]); bc.Add(0);
                  h.AppendLoop(HatchLoopTypes.Polyline, pc, bc);
                }
                if (f.Length > 7 && f[7] == "RAL")
                {
                  try { h.BackgroundColor = Color.FromNames("RAL 190-6", "RAL E1 EFFECT"); }
                  catch { h.BackgroundColor = Color.FromRgb(163, 193, 191); }
                }
                h.EvaluateHatch(true); nH++;
                break;
              }
              case "T":
              {
                Layer(f[1]);
                double sc = f.Length > 8 && f[8].Trim() != "" ? D(f[8]) : 0;
                bool ann = annotative && sc > 0;
                AnnotationScale? a = ann ? Scale(sc) : null;
                if (a != null) UseScale(a);
                var mt = new MText(); mt.SetDatabaseDefaults();
                mt.Layer = f[1]; mt.TextStyleId = ann ? tsCentury : tsPlain;
                // Al volverse anotativo, AutoCAD toma la altura como altura de PAPEL (mm).
                mt.TextHeight = ann ? D(f[3]) / sc : D(f[3]);
                mt.Rotation = D(f[4]) * Math.PI / 180; mt.Attachment = At(f[5]); mt.Location = P3(f[2]); mt.Contents = f[7];
                if (f[6] == "1") { mt.BackgroundFill = true; mt.UseBackgroundColor = true; mt.BackgroundScaleFactor = 1.2; }
                ms.AppendEntity(mt); tr.AddNewlyCreatedDBObject(mt, true);
                if (a != null) MakeAnnotative(mt, a);
                nT++;
                break;
              }
              case "D":
              {
                Layer(f[1]);
                double sc = D(f[6]);
                string dn = "Esc_" + Math.Round(sc * 1000).ToString(IC);
                ObjectId ds = annotative ? dsSinco : (dst.Has(dn) ? dst[dn] : dsSinco);
                AnnotationScale? a = annotative ? Scale(sc) : null;
                if (a != null) UseScale(a);
                var dm = new RotatedDimension(D(f[5]) * Math.PI / 180, P3(f[2]), P3(f[3]), P3(f[4]), f.Length > 7 ? f[7] : "", ds);
                dm.SetDatabaseDefaults(); dm.DimensionStyle = ds; dm.Layer = f[1];
                if (!annotative && !dst.Has(dn)) dm.Dimscale = sc;
                ms.AppendEntity(dm); tr.AddNewlyCreatedDBObject(dm, true);
                if (a != null) MakeAnnotative(dm, a);
                if (f.Length > 8 && f[8].Trim() != "") { dm.Dimtmove = 2; dm.TextPosition = P3(f[8]); }
                dm.RecomputeDimensionBlock(true); nD++;
                break;
              }
              case "M":
              {
                Layer(f[1]);
                double hgt = D(f[3]), sc = D(f[4]);
                double rot = f.Length > 8 && f[8] != "" ? D(f[8]) * Math.PI / 180 : 0;
                var legs = f[7].Split(';');
                AnnotationScale? a = annotative ? Scale(sc) : null;
                if (a != null) UseScale(a);

                // Se construye no anotativo (Scale = S/1000) y al final se convierte a anotativo con la
                // escala 1:S: la geometría queda exacta y el texto mide 2.5 mm en papel.
                var ml = new MLeader(); ml.SetDatabaseDefaults(); ml.Layer = f[1];
                ml.MLeaderStyle = mlsSinco;
                ms.AppendEntity(ml); tr.AddNewlyCreatedDBObject(ml, true);
                ml.Annotative = AnnotativeStates.False; ml.Scale = sc; ml.ContentType = ContentType.MTextContent;
                var mt = new MText(); mt.SetDatabaseDefaults();
                mt.TextStyleId = annotative ? tsCentury : tsPlain; mt.TextHeight = hgt; mt.Contents = f[6];
                mt.Attachment = At(f[5]); mt.Rotation = rot; mt.Location = P3(f[2]);
                ml.MText = mt;

                // Todas las patas en el MISMO grupo de leader → llegan al mismo rellano.
                int li = ml.AddLeader();
                var v0 = legs[0].Split(',');
                int lnn = ml.AddLeaderLine(li);
                ml.AddFirstVertex(lnn, P3(v0[0]));
                for (int k = 1; k < v0.Length; k++) ml.AddLastVertex(lnn, P3(v0[k]));
                for (int k = 1; k < legs.Length; k++)
                {
                  int extra = ml.AddLeaderLine(li);
                  ml.AddFirstVertex(extra, P3(legs[k].Split(',')[0]));
                }
                double sg = f[5] == "TR" ? -1 : 1;
                ml.SetDogleg(li, new Vector3d(sg * Math.Cos(rot), sg * Math.Sin(rot), 0));
                ml.DoglegLength = 2; ml.LandingGap = 2; ml.ArrowSize = 2;
                ml.TextLocation = P3(f[2]);
                var flag = f.Length > 9 ? f[9] : "";
                if (flag == "FRAME")
                {
                  ml.EnableFrameText = true;
                  ml.LeaderLineColor = Color.FromColorIndex(ColorMethod.ByAci, 1);
                  var m2 = ml.MText; m2.BackgroundFill = true; m2.UseBackgroundColor = false;
                  m2.BackgroundFillColor = Color.FromRgb(254, 249, 171); m2.BackgroundScaleFactor = 1.25; ml.MText = m2;
                }
                else if (flag == "DOT" && !dotId.IsNull) { ml.ArrowSymbolId = dotId; ml.ArrowSize = 1.6; }
                if (a != null) MakeAnnotative(ml, a);
                nM++;
                break;
              }
            }
          }
          catch (Exception ex)
          {
            err++;
            if (errs.Count < 20) errs.Add($"línea {i + 1} ({f[0]}): {ex.Message}");
          }
        }
      }
      finally
      {
        if (db.Cannoscale.Name != originalCannoscale.Name) db.Cannoscale = originalCannoscale;
      }
      return new
      {
        file = path, total = lines.Length, erased, annotative,
        annotationScales = scales.Values.Select(s => s.Name).ToArray(),
        polylines = nP, hatches = nH, texts = nT, dimensions = nD, mleaders = nM, errors = err, errorDetail = errs,
      };
    });
  }
}
