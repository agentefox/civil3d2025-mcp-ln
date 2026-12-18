using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;

namespace Civil3DMcpPlugin;

/// <summary>
/// Globals exposed to Roslyn scripts. Every property here is accessible
/// directly by name in the C# code sent by the AI.
/// </summary>
public class ScriptContext
{
  public Document Document { get; }
  public CivilDocument CivilDoc { get; }
  public Database Database { get; }
  public Transaction Transaction { get; }
  public Editor Editor { get; }

  public ScriptContext(
    Document document,
    CivilDocument civilDoc,
    Database database,
    Transaction transaction)
  {
    Document = document;
    CivilDoc = civilDoc;
    Database = database;
    Transaction = transaction;
    Editor = document.Editor;
  }

  // ---------------------------------------------------------------- atajos (Ing. Leonard Natividad)
  // Reducen codigo repetido en cada script: buscar por handle, recorrer el espacio modelo
  // y leer nombres de estilo.

  /// <summary>ObjectId a partir de un handle hexadecimal ("6FFD").</summary>
  public ObjectId Id(string handle) =>
    Database.GetObjectId(false, new Handle(Convert.ToInt64(handle, 16)), 0);

  /// <summary>Abre un objeto por handle. Get&lt;FeatureLine&gt;("6FFD", true) para escritura.</summary>
  public T Get<T>(string handle, bool write = false) where T : DBObject =>
    (T)Transaction.GetObject(Id(handle), write ? OpenMode.ForWrite : OpenMode.ForRead);

  /// <summary>Objetos del espacio modelo; dxf opcional (p. ej. "AECC_FEATURE_LINE", "AECC_PARCEL").</summary>
  public IEnumerable<ObjectId> ModelSpace(string? dxf = null)
  {
    var bt = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead);
    var ms = (BlockTableRecord)Transaction.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
    foreach (ObjectId id in ms)
    {
      if (dxf == null || string.Equals(id.ObjectClass.DxfName, dxf, StringComparison.OrdinalIgnoreCase))
      {
        yield return id;
      }
    }
  }

  /// <summary>Nombre de un estilo (o cualquier objeto con propiedad Name).</summary>
  public string? NameOf(ObjectId id)
  {
    if (id.IsNull) return null;
    var obj = Transaction.GetObject(id, OpenMode.ForRead);
    switch (obj)
    {
      case Autodesk.Civil.DatabaseServices.Styles.StyleBase s: return s.Name;
      case SymbolTableRecord r: return r.Name;
    }
    foreach (var p in obj.GetType().GetProperties())
    {
      if (p.Name != "Name" || p.GetIndexParameters().Length > 0 || p.GetGetMethod() == null) continue;
      try { return p.GetValue(obj) as string; } catch { }
    }
    return null;
  }

  // ---------------------------------------------------------------- atajos v2.5 (uso real CHUSPIC)
  // Los scripts más repetidos abrían BlockTable/Layout, creaban capas, añadían entidades y
  // borraban por handle. Estos atajos reemplazan ~10 líneas de código por llamada.

  /// <summary>Handle hexadecimal de un ObjectId.</summary>
  public static string H(ObjectId id) => id.Handle.ToString();

  /// <summary>Espacio de un layout: null o "Model" = modelo; si no, el papel del layout indicado.</summary>
  public BlockTableRecord Space(string? layout = null, bool write = false)
  {
    var mode = write ? OpenMode.ForWrite : OpenMode.ForRead;
    if (string.IsNullOrEmpty(layout) || layout.Equals("Model", StringComparison.OrdinalIgnoreCase))
    {
      var bt = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead);
      return (BlockTableRecord)Transaction.GetObject(bt[BlockTableRecord.ModelSpace], mode);
    }
    var dict = (DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId, OpenMode.ForRead);
    if (!dict.Contains(layout)) throw new ArgumentException($"No existe el layout '{layout}'.");
    var lay = (Layout)Transaction.GetObject(dict.GetAt(layout), OpenMode.ForRead);
    return (BlockTableRecord)Transaction.GetObject(lay.BlockTableRecordId, mode);
  }

  /// <summary>Nombres de los layouts de papel, en orden de pestaña.</summary>
  public List<string> Layouts()
  {
    var dict = (DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId, OpenMode.ForRead);
    var list = new List<(int, string)>();
    foreach (DBDictionaryEntry e in dict)
    {
      var lay = (Layout)Transaction.GetObject(e.Value, OpenMode.ForRead);
      if (!lay.ModelType) list.Add((lay.TabOrder, lay.LayoutName));
    }
    return list.OrderBy(x => x.Item1).Select(x => x.Item2).ToList();
  }

  /// <summary>Entidades de un layout (o del modelo), con filtro opcional por DXF y capa.</summary>
  public IEnumerable<ObjectId> Ents(string? layout = null, string? dxf = null, string? layer = null)
  {
    foreach (ObjectId id in Space(layout))
    {
      if (dxf != null && !string.Equals(id.ObjectClass.DxfName, dxf, StringComparison.OrdinalIgnoreCase)) continue;
      if (layer != null && !string.Equals(((Entity)Transaction.GetObject(id, OpenMode.ForRead)).Layer, layer, StringComparison.OrdinalIgnoreCase)) continue;
      yield return id;
    }
  }

  /// <summary>Crea la capa si no existe (color ACI) y devuelve su ObjectId.</summary>
  public ObjectId Layer(string name, short aci = 7, string? linetype = null)
  {
    var lt = (LayerTable)Transaction.GetObject(Database.LayerTableId, OpenMode.ForRead);
    if (lt.Has(name)) return lt[name];
    lt.UpgradeOpen();
    var r = new LayerTableRecord { Name = name, Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aci) };
    if (linetype != null)
    {
      var ltt = (LinetypeTable)Transaction.GetObject(Database.LinetypeTableId, OpenMode.ForRead);
      if (ltt.Has(linetype)) r.LinetypeObjectId = ltt[linetype];
    }
    var id = lt.Add(r);
    Transaction.AddNewlyCreatedDBObject(r, true);
    return id;
  }

  /// <summary>Añade una entidad al modelo o a un layout (capa opcional, se crea si falta). Devuelve el handle.</summary>
  public string Add(Entity e, string? layer = null, string? layout = null)
  {
    if (layer != null) { Layer(layer); e.Layer = layer; }
    var space = Space(layout, true);
    var id = space.AppendEntity(e);
    Transaction.AddNewlyCreatedDBObject(e, true);
    return H(id);
  }

  /// <summary>Polilínea 2D desde pares x,y: Pl(new[]{x0,y0,x1,y1,...}, closed).</summary>
  public static Polyline Pl(double[] xy, bool closed = false)
  {
    var pl = new Polyline();
    for (int i = 0; i + 1 < xy.Length; i += 2) pl.AddVertexAt(i / 2, new Point2d(xy[i], xy[i + 1]), 0, 0, 0);
    pl.Closed = closed;
    return pl;
  }

  /// <summary>Borra entidades por handle; devuelve cuántas borró (ignora las ya borradas).</summary>
  public int Del(params string[] handles)
  {
    int n = 0;
    foreach (var h in handles)
    {
      try { var o = Transaction.GetObject(Id(h), OpenMode.ForWrite); if (!o.IsErased) { o.Erase(); n++; } } catch { }
    }
    return n;
  }

  /// <summary>Redondeo corto para respuestas compactas.</summary>
  public static double R(double value, int digits = 3) => Math.Round(value, digits);
}
