using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Colors;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// Aplica en el dibujo activo las normas de dibujo usadas en los planos SINCO,
/// complementando la plantilla SINCO SAC.dwt:
///  - Norma de anotación: estilos ANOTATIVOS de la plantilla (cotas "SINCO", leaders "SINCO - Texto",
///    textos "CENTURY GOTHIC" 2.5). Aquí se crean las escalas de anotación 1:S y la capa "A - COTAS".
///  - No crea estilos de texto: los textos no anotativos usan el estilo ROMANS de la plantilla (GOTHIC.TTF, altura 0).
///  - Capa ACERO color 152, bloque de flecha _DotBlank, tipos de línea DASHED/CENTER,
///    PSLTSCALE = 1 y MSLTSCALE = 1.
/// </summary>
public static class StandardsOps
{
  private const string CenturyFile = "GOTHIC.TTF";

  public static Task<object?> ApplyAsync(JsonObject? p)
  {
    var scales = new List<int>();
    if (p?["scales"] is JsonArray arr) foreach (var n in arr) if (n != null) scales.Add(n.GetValue<int>());
    if (scales.Count == 0) scales.Add(50);

    return CivilExecution.WriteAsync<object?>((doc, civilDoc, db, tr) =>
    {
      var log = new List<string>();

      // v2.1.2: no se crean estilos de texto (uso exclusivo de los estilos de la plantilla).

      // ── Flecha _DotBlank (se crea al asignarla a DIMBLK y restaurar)
      var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
      if (!bt.Has("_DotBlank"))
      {
        var old = App.GetSystemVariable("DIMBLK");
        App.SetSystemVariable("DIMBLK", "_DOTBLANK");
        App.SetSystemVariable("DIMBLK", old ?? "");
        log.Add("Bloque _DotBlank creado");
      }
      if (!bt.Has("_ArchTick"))
      {
        var old = App.GetSystemVariable("DIMBLK");
        App.SetSystemVariable("DIMBLK", "_ARCHTICK");
        App.SetSystemVariable("DIMBLK", old ?? "");
      }
      bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

      // ── Escalas de anotación 1:S (cotas SINCO, leaders SINCO - Texto y textos CENTURY GOTHIC son anotativos)
      var occ = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
      foreach (var s in scales)
      {
        var name = "1:" + s;
        if (!occ.HasContext(name))
        {
          occ.AddContext(new AnnotationScale { Name = name, PaperUnits = 1, DrawingUnits = s / 1000.0 });
          log.Add($"Escala de anotación {name} creada");
        }
        else log.Add($"Escala de anotación {name} disponible");
      }

      // ── Capa de cotas
      var ltc = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
      if (!ltc.Has("A - COTAS"))
      {
        ltc.UpgradeOpen();
        var lc = new LayerTableRecord { Name = "A - COTAS" };
        ltc.Add(lc); tr.AddNewlyCreatedDBObject(lc, true);
        log.Add("Capa A - COTAS creada");
      }

      // ── Capa ACERO
      var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
      if (!lt.Has("ACERO"))
      {
        lt.UpgradeOpen();
        var l = new LayerTableRecord { Name = "ACERO", Color = Color.FromColorIndex(ColorMethod.ByAci, 152) };
        lt.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        log.Add("Capa ACERO (152) creada");
      }

      // ── Tipos de línea
      var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
      foreach (var n in new[] { "DASHED", "CENTER" })
      {
        if (!ltt.Has(n))
        {
          try { db.LoadLineTypeFile(n, "acadiso.lin"); log.Add($"Tipo de línea {n} cargado"); }
          catch (Exception ex) { log.Add($"No se cargó {n}: {ex.Message}"); }
        }
      }
      db.Psltscale = true;
      try { App.SetSystemVariable("MSLTSCALE", 1); } catch { /* opcional */ }

      return new { applied = log, scales, document = doc.Name };
    });
  }

  private static ObjectId EnsureTextStyle(Transaction tr, TextStyleTable tst, string name, string typeface, string file, List<string> log)
  {
    if (tst.Has(name)) return tst[name];
    var ts = new TextStyleTableRecord
    {
      Name = name,
      FileName = file,
      TextSize = 0,
      XScale = 1.0,
      Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor(typeface, false, false, 0, 0),
    };
    tst.UpgradeOpen();
    var id = tst.Add(ts);
    tr.AddNewlyCreatedDBObject(ts, true);
    log.Add($"Estilo de texto {name} ({typeface}, altura 0) creado");
    return id;
  }

  private static ObjectId EnsureShxStyle(Transaction tr, TextStyleTable tst, string name, string shx, List<string> log)
  {
    if (tst.Has(name)) return tst[name];
    var ts = new TextStyleTableRecord { Name = name, FileName = shx, TextSize = 0, XScale = 1.0 };
    tst.UpgradeOpen();
    var id = tst.Add(ts);
    tr.AddNewlyCreatedDBObject(ts, true);
    log.Add($"Estilo de texto {name} ({shx}, altura 0) creado");
    return id;
  }
}
