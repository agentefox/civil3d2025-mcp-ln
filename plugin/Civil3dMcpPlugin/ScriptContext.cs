using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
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

  /// <summary>Redondeo corto para respuestas compactas.</summary>
  public static double R(double value, int digits = 3) => Math.Round(value, digits);
}
