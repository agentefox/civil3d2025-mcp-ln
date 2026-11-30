using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.DatabaseServices;

namespace Civil3DMcpPlugin;

/// <summary>
/// v2.1 (Ing. Leonard Natividad): inventario de estilos del dibujo activo (Civil 3D y AutoCAD),
/// para usar exclusivamente los estilos de la plantilla sin escribir scripts de consulta.
/// </summary>
public static class StylesOps
{
  public static Task<object?> ListAsync(JsonObject? p)
  {
    var filter = PluginRuntime.GetOptionalString(p, "filter");
    return CivilExecution.ReadAsync<object?>((doc, civilDoc, db, tr) =>
    {
      var civil = new SortedDictionary<string, List<string>>();
      var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
      Walk(civilDoc.Styles, "Styles", 0, tr, civil, visited);

      var acad = new Dictionary<string, List<string>>
      {
        ["Capas"] = Names<LayerTableRecord>(db.LayerTableId, tr, r => r.Name),
        ["Textos"] = Names<TextStyleTableRecord>(db.TextStyleTableId, tr, r => r.Name),
        ["Cotas"] = Names<DimStyleTableRecord>(db.DimStyleTableId, tr, r => r.Name),
        ["TiposDeLinea"] = Names<LinetypeTableRecord>(db.LinetypeTableId, tr, r => r.Name),
        ["Multileaders"] = DictKeys(db.MLeaderStyleDictionaryId, tr),
        ["Tablas"] = DictKeys(db.TableStyleDictionaryId, tr),
        ["Bloques"] = Names<BlockTableRecord>(db.BlockTableId, tr, r => r.IsLayout || r.IsAnonymous || r.Name.StartsWith("_") ? "" : r.Name),
      };
      var scales = new List<string>();
      foreach (var c in db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")) scales.Add(((AnnotationScale)c).Name);
      acad["EscalasAnotacion"] = scales;

      if (!string.IsNullOrWhiteSpace(filter))
      {
        bool Keep(string k) => k.Contains(filter!, StringComparison.OrdinalIgnoreCase);
        return new
        {
          civil = civil.Where(kv => Keep(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
          acad = acad.Where(kv => Keep(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
        };
      }
      return new { civil, acad };
    });
  }

  private static List<string> Names<T>(ObjectId tableId, Transaction tr, Func<T, string> name) where T : SymbolTableRecord
  {
    var list = new List<string>();
    var table = (SymbolTable)tr.GetObject(tableId, OpenMode.ForRead);
    foreach (ObjectId id in table)
    {
      var n = name((T)tr.GetObject(id, OpenMode.ForRead));
      if (!string.IsNullOrEmpty(n)) list.Add(n);
    }
    return list;
  }

  private static List<string> DictKeys(ObjectId dictId, Transaction tr)
  {
    var list = new List<string>();
    var d = (DBDictionary)tr.GetObject(dictId, OpenMode.ForRead);
    foreach (DBDictionaryEntry e in d) list.Add(e.Key);
    return list;
  }

  /// <summary>Recorre por reflexión el árbol civilDoc.Styles y junta los nombres de cada colección de estilos.</summary>
  private static void Walk(object? node, string path, int depth, Transaction tr,
    SortedDictionary<string, List<string>> output, HashSet<object> visited)
  {
    if (node == null || depth > 4 || !visited.Add(node)) return;

    if (node is IEnumerable enumerable && node is not string)
    {
      var names = new List<string>();
      var any = false;
      try
      {
        foreach (var item in enumerable)
        {
          if (item is not ObjectId id) { any = false; break; }
          any = true;
          try
          {
            if (tr.GetObject(id, OpenMode.ForRead) is Autodesk.Civil.DatabaseServices.Styles.StyleBase s) names.Add(s.Name);
          }
          catch { /* ignorar */ }
        }
      }
      catch { any = false; }
      if (any)
      {
        output[path] = names;
        // Las colecciones de etiquetas también tienen subcolecciones: seguir buscando.
      }
    }

    foreach (var prop in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
    {
      if (prop.GetIndexParameters().Length > 0) continue;
      var t = prop.PropertyType;
      if (t.Namespace == null || !t.Namespace.StartsWith("Autodesk.Civil")) continue;
      if (t.IsEnum || t.IsValueType) continue;
      object? value;
      try { value = prop.GetValue(node); } catch { continue; }
      Walk(value, path + "." + prop.Name, depth + 1, tr, output, visited);
    }
  }
}
