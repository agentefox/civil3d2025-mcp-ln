using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// v2.1 (Ing. Leonard Natividad): membrete SINCO sin scripts.
/// Llena el bloque de logos del cliente, las filas del cuadro de revisiones (bloques dinámicos
/// SC_REVISIÓN, SC_DESCRIPCIÓN, SC_TRABAJADO_POR, SC-REVISADO POR), la revisión general
/// (SC_REVICIÓN_G) y los atributos del membrete. Trabaja sobre el dibujo activo o sobre una
/// lista de archivos cerrados (base de datos lateral, con respaldo previo).
/// Si un valor no existe en la lista del bloque, usa el estado EDITAR y escribe el texto en su atributo.
/// </summary>
public static class TitleBlockOps
{
  private const string LogoBlock = "SC-LOGOS- A- 15-03-2023";
  private const string RevBlock = "SC_REVISIÓN";
  private const string DescBlock = "SC_DESCRIPCIÓN";
  private const string WorkBlock = "SC_TRABAJADO_POR";
  private const string ReviewBlock = "SC-REVISADO POR";
  private const string GeneralRevBlock = "SC_REVICIÓN_G";
  private const string TitleBlockName = "SC MEMBRETE 2023";

  private sealed class RevRow
  {
    public int Row;
    public string? Date, Rev, Description, DrawnBy, DesignedBy, ReviewedBy, ApprovedBy;
  }

  private sealed class Options
  {
    public string? Client;
    public string? GeneralRevision;
    public List<RevRow> Rows = new();
    public Dictionary<string, string> Attributes = new(StringComparer.OrdinalIgnoreCase);
    public string? Layout;
  }

  private static Options Parse(JsonObject? p)
  {
    var o = new Options
    {
      Client = PluginRuntime.GetOptionalString(p, "client"),
      GeneralRevision = PluginRuntime.GetOptionalString(p, "generalRevision"),
      Layout = PluginRuntime.GetOptionalString(p, "layout"),
    };
    if (p?["revisions"] is JsonArray arr)
    {
      foreach (var n in arr)
      {
        if (n is not JsonObject r) continue;
        o.Rows.Add(new RevRow
        {
          Row = r["row"]?.GetValue<int>() ?? (o.Rows.Count + 1),
          Rev = r["rev"]?.GetValue<string>(),
          Description = r["description"]?.GetValue<string>(),
          DrawnBy = r["drawnBy"]?.GetValue<string>(),
          DesignedBy = r["designedBy"]?.GetValue<string>(),
          ReviewedBy = r["reviewedBy"]?.GetValue<string>(),
          ApprovedBy = r["approvedBy"]?.GetValue<string>(),
          Date = r["date"]?.GetValue<string>(),
        });
      }
    }
    // La fecha de cada fila es el atributo FECHA-n del membrete.
    foreach (var row in o.Rows)
    {
      if (row.Date != null) o.Attributes["FECHA-" + row.Row] = row.Date;
    }
    if (p?["attributes"] is JsonObject at)
    {
      foreach (var kv in at)
      {
        if (kv.Value != null) o.Attributes[kv.Key] = kv.Value.GetValue<string>();
      }
    }
    return o;
  }

  // ── Utilidades de bloques ──

  private static string EffectiveName(BlockReference br, Transaction tr)
  {
    var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
    return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
  }

  private static DynamicBlockReferenceProperty? Visibility(BlockReference br)
  {
    if (!br.IsDynamicBlock) return null;
    foreach (DynamicBlockReferenceProperty prop in br.DynamicBlockReferencePropertyCollection)
    {
      if (prop.PropertyName.StartsWith("Visib", StringComparison.OrdinalIgnoreCase)) return prop;
    }
    return null;
  }

  private static string? GetVisibility(BlockReference br) => Visibility(br)?.Value?.ToString();

  /// <summary>Asigna un estado de visibilidad; si no existe, usa EDITAR y escribe el texto en el atributo.</summary>
  private static string SetValue(BlockReference br, Transaction tr, string value, List<string> warnings, string label)
  {
    var prop = Visibility(br);
    if (prop == null)
    {
      warnings.Add($"{label}: el bloque no tiene estados de visibilidad.");
      return "";
    }
    var allowed = prop.GetAllowedValues().Select(v => v.ToString() ?? "").ToList();
    var match = allowed.FirstOrDefault(a => string.Equals(a.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase));
    if (!br.IsWriteEnabled) br.UpgradeOpen();
    if (match != null)
    {
      prop.Value = match;
      return match;
    }
    if (allowed.Contains("EDITAR"))
    {
      prop.Value = "EDITAR";
      foreach (ObjectId aid in br.AttributeCollection)
      {
        var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForWrite);
        ar.TextString = value;
        ar.Invisible = false;
      }
      warnings.Add($"{label}: '{value}' no está en la lista del bloque; se usó EDITAR con texto libre.");
      return "EDITAR=" + value;
    }
    warnings.Add($"{label}: '{value}' no está en la lista del bloque y no hay estado EDITAR. Opciones: {string.Join(" | ", allowed)}");
    return "";
  }

  private static IEnumerable<(BlockReference br, string name, string layout)> LayoutBlocks(Database db, Transaction tr, string? onlyLayout)
  {
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    foreach (ObjectId bid in bt)
    {
      var btr = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
      if (!btr.IsLayout || btr.Name.Equals(BlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase)) continue;
      var layoutName = ((Layout)tr.GetObject(btr.LayoutId, OpenMode.ForRead)).LayoutName;
      if (onlyLayout != null && !layoutName.Equals(onlyLayout, StringComparison.OrdinalIgnoreCase)) continue;
      foreach (ObjectId id in btr)
      {
        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
        {
          yield return (br, EffectiveName(br, tr), layoutName);
        }
      }
    }
  }

  // ── Núcleo: aplica sobre una base de datos ──

  private static object ApplyToDatabase(Database db, Transaction tr, Options o)
  {
    var changes = new List<string>();
    var warnings = new List<string>();
    var all = LayoutBlocks(db, tr, o.Layout).ToList();

    foreach (var layout in all.Select(b => b.layout).Distinct())
    {
      var blocks = all.Where(b => b.layout == layout).ToList();

      if (!string.IsNullOrWhiteSpace(o.Client))
      {
        foreach (var b in blocks.Where(b => b.name == LogoBlock))
        {
          var r = SetValue(b.br, tr, o.Client!, warnings, $"{layout} cliente");
          if (r != "") changes.Add($"{layout} cliente={r}");
        }
      }

      if (!string.IsNullOrWhiteSpace(o.GeneralRevision))
      {
        foreach (var b in blocks.Where(b => b.name == GeneralRevBlock))
        {
          var r = SetValue(b.br, tr, o.GeneralRevision!, warnings, $"{layout} revisión general");
          if (r != "") changes.Add($"{layout} revisión general={r}");
        }
      }

      if (o.Rows.Count > 0)
      {
        // Filas: posiciones Y de los bloques SC_REVISIÓN, de arriba hacia abajo (fila 1 = la superior).
        var rowYs = blocks.Where(b => b.name == RevBlock)
          .Select(b => Math.Round(b.br.Position.Y, 1)).Distinct().OrderByDescending(y => y).ToList();
        if (rowYs.Count == 0) warnings.Add($"{layout}: no se encontró el cuadro de revisiones.");

        foreach (var row in o.Rows)
        {
          if (row.Row < 1 || row.Row > rowYs.Count)
          {
            if (rowYs.Count > 0) warnings.Add($"{layout}: la fila {row.Row} no existe (hay {rowYs.Count}).");
            continue;
          }
          var y = rowYs[row.Row - 1];
          List<BlockReference> InRow(string n) => blocks
            .Where(b => b.name == n && Math.Abs(b.br.Position.Y - y) < 1.0)
            .Select(b => b.br).OrderBy(b => b.Position.X).ToList();

          void Put(List<BlockReference> list, int index, string? value, string label)
          {
            if (value == null) return;
            if (index >= list.Count) { warnings.Add($"{layout} fila {row.Row}: falta la casilla {label}."); return; }
            var r = SetValue(list[index], tr, value, warnings, $"{layout} fila {row.Row} {label}");
            if (r != "") changes.Add($"{layout} fila {row.Row} {label}={r}");
          }

          Put(InRow(RevBlock), 0, row.Rev, "revisión");
          Put(InRow(DescBlock), 0, row.Description, "descripción");
          var work = InRow(WorkBlock);
          Put(work, 0, row.DrawnBy, "dibujado");
          Put(work, 1, row.DesignedBy, "diseñado");
          var rev = InRow(ReviewBlock);
          Put(rev, 0, row.ReviewedBy, "revisado");
          Put(rev, 1, row.ApprovedBy, "aprobado");
        }
      }

      if (o.Attributes.Count > 0)
      {
        foreach (var b in blocks.Where(b => b.name == TitleBlockName))
        {
          foreach (ObjectId aid in b.br.AttributeCollection)
          {
            var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
            if (!o.Attributes.TryGetValue(ar.Tag, out var val)) continue;
            ar.UpgradeOpen();
            if (ar.IsMTextAttribute)
            {
              var mt = ar.MTextAttribute;
              mt.Contents = val;
              ar.MTextAttribute = mt;
              ar.UpdateMTextAttribute();
            }
            else
            {
              ar.TextString = val;
            }
            changes.Add($"{layout} {ar.Tag}={val}");
          }
        }
      }
    }
    return new { changes, warnings };
  }

  private static object ReadDatabase(Database db, Transaction tr, string? onlyLayout)
  {
    var result = new List<object>();
    var all = LayoutBlocks(db, tr, onlyLayout).ToList();
    foreach (var layout in all.Select(b => b.layout).Distinct())
    {
      var blocks = all.Where(b => b.layout == layout).ToList();
      var rowYs = blocks.Where(b => b.name == RevBlock)
        .Select(b => Math.Round(b.br.Position.Y, 1)).Distinct().OrderByDescending(y => y).ToList();
      var attrs = new Dictionary<string, string>();
      foreach (var b in blocks.Where(b => b.name == TitleBlockName))
      {
        foreach (ObjectId aid in b.br.AttributeCollection)
        {
          var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
          attrs[ar.Tag] = ar.IsMTextAttribute ? ar.MTextAttribute.Contents : ar.TextString;
        }
      }
      string? attrsFor(int n) => attrs.TryGetValue("FECHA-" + n, out var d) ? d : null;
      var rows = new List<object>();
      for (var i = 0; i < rowYs.Count; i++)
      {
        var y = rowYs[i];
        List<string?> V(string n) => blocks.Where(b => b.name == n && Math.Abs(b.br.Position.Y - y) < 1.0)
          .OrderBy(b => b.br.Position.X).Select(b => GetVisibility(b.br)).ToList();
        var work = V(WorkBlock);
        var rev = V(ReviewBlock);
        rows.Add(new
        {
          row = i + 1,
          date = attrsFor(i + 1),
          rev = V(RevBlock).FirstOrDefault(),
          description = V(DescBlock).FirstOrDefault(),
          drawnBy = work.ElementAtOrDefault(0),
          designedBy = work.ElementAtOrDefault(1),
          reviewedBy = rev.ElementAtOrDefault(0),
          approvedBy = rev.ElementAtOrDefault(1),
        });
      }
      var logo = blocks.FirstOrDefault(b => b.name == LogoBlock).br;
      result.Add(new
      {
        layout,
        client = logo != null ? GetVisibility(logo) : null,
        clientOptions = logo != null ? Visibility(logo)?.GetAllowedValues().Select(v => v.ToString()).ToList() : null,
        generalRevision = blocks.Where(b => b.name == GeneralRevBlock).Select(b => GetVisibility(b.br)).FirstOrDefault(),
        revisions = rows,
        attributes = attrs,
      });
    }
    return result;
  }

  // ── Entradas RPC ──

  /// <summary>Lee el membrete del dibujo activo o de un archivo (path).</summary>
  public static Task<object?> ReadAsync(JsonObject? p)
  {
    var path = PluginRuntime.GetOptionalString(p, "path");
    var layout = PluginRuntime.GetOptionalString(p, "layout");
    return CivilExecution.ExecuteAsync<object?>((doc, civilDoc, db, tr) =>
    {
      if (string.IsNullOrWhiteSpace(path)) return ReadDatabase(db, tr, layout);
      return WithSideDatabase(path!, false, (sdb, str) => ReadDatabase(sdb, str, layout));
    }, false);
  }

  /// <summary>Aplica cambios al dibujo activo o a una lista de archivos cerrados (files).</summary>
  public static Task<object?> ApplyAsync(JsonObject? p)
  {
    var o = Parse(p);
    var backup = PluginRuntime.GetOptionalBool(p, "backup") ?? true;
    var files = (p?["files"] as JsonArray)?.Select(n => n?.GetValue<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Cast<string>().ToList();

    if (files == null || files.Count == 0)
    {
      return CivilExecution.WriteAsync<object?>((doc, civilDoc, db, tr) =>
        new { document = doc.Name, result = ApplyToDatabase(db, tr, o) });
    }

    return CivilExecution.ExecuteAsync<object?>((doc, civilDoc, db, tr) =>
    {
      var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (Document d in App.DocumentManager) open.Add(d.Name);

      string? backupDir = null;
      var results = new List<object>();
      foreach (var f in files)
      {
        try
        {
          if (!File.Exists(f)) { results.Add(new { file = f, error = "No existe." }); continue; }
          if (open.Contains(f))
          {
            results.Add(new { file = f, error = "Está abierto en Civil 3D: actívelo y llame sin 'files', o ciérrelo." });
            continue;
          }
          if (backup)
          {
            backupDir ??= Path.Combine(Path.GetDirectoryName(f)!, "_RESPALDO_" + DateTime.Now.ToString("yyyyMMdd_HHmm"));
            Directory.CreateDirectory(backupDir);
            File.Copy(f, Path.Combine(backupDir, Path.GetFileName(f)), true);
          }
          var r = WithSideDatabase(f, true, (sdb, str) => ApplyToDatabase(sdb, str, o));
          results.Add(new { file = f, result = r });
        }
        catch (Exception ex)
        {
          results.Add(new { file = f, error = ex.Message });
        }
      }
      return new { backupDir, results };
    }, false);
  }

  /// <summary>Abre un DWG como base de datos lateral, ejecuta la acción y, si save, lo guarda.</summary>
  private static object WithSideDatabase(string path, bool save, Func<Database, Transaction, object> action)
  {
    using var sdb = new Database(false, true);
    sdb.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, true, null);
    sdb.CloseInput(true);
    var previous = HostApplicationServices.WorkingDatabase;
    HostApplicationServices.WorkingDatabase = sdb; // necesario para propiedades de bloques dinámicos
    try
    {
      object result;
      using (var str = sdb.TransactionManager.StartTransaction())
      {
        result = action(sdb, str);
        str.Commit();
      }
      if (save) sdb.SaveAs(path, DwgVersion.Current);
      return result;
    }
    finally
    {
      HostApplicationServices.WorkingDatabase = previous;
    }
  }
}
