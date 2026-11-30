using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// Operaciones sobre documentos: listar, abrir, crear desde plantilla, activar, guardar y cerrar.
/// Todas se ejecutan en contexto de aplicación (ver MainThread), por lo que no requieren
/// teclear comandos en la interfaz ni cuadros de diálogo.
/// </summary>
public static class DocumentOps
{
  /// <summary>Documentos abiertos o creados a través del MCP en esta sesión.</summary>
  private static readonly HashSet<string> Owned = new(StringComparer.OrdinalIgnoreCase);

  public static bool IsOwned(string docName) => Owned.Contains(docName);

  // ── Utilidades ──

  private static Document? Find(string nameOrPath)
  {
    foreach (Document d in App.DocumentManager)
    {
      if (string.Equals(d.Name, nameOrPath, StringComparison.OrdinalIgnoreCase) ||
          string.Equals(Path.GetFileName(d.Name), nameOrPath, StringComparison.OrdinalIgnoreCase) ||
          string.Equals(Path.GetFileNameWithoutExtension(d.Name), nameOrPath, StringComparison.OrdinalIgnoreCase))
      {
        return d;
      }
    }
    return null;
  }

  private static Document Require(string? nameOrPath)
  {
    if (string.IsNullOrWhiteSpace(nameOrPath))
    {
      return App.DocumentManager.MdiActiveDocument
        ?? throw new JsonRpcDispatchException("CIVIL3D.NO_DRAWING", "No hay un dibujo activo.");
    }
    return Find(nameOrPath)
      ?? throw new JsonRpcDispatchException("CIVIL3D.NOT_FOUND", $"El dibujo '{nameOrPath}' no está abierto.");
  }

  /// <summary>true si el documento tiene cambios sin guardar (null si no se pudo determinar).</summary>
  private static bool? IsModified(Document d)
  {
    try
    {
      dynamic acadDoc = d.GetAcadDocument();
      return !(bool)acadDoc.Saved;
    }
    catch
    {
      return null;
    }
  }

  private static object Describe(Document d) => new
  {
    name = Path.GetFileName(d.Name),
    path = d.Name,
    active = d == App.DocumentManager.MdiActiveDocument,
    modified = IsModified(d),
    readOnly = d.IsReadOnly,
    openedByMcp = Owned.Contains(d.Name),
  };

  // ── Operaciones ──

  public static Task<object?> ListAsync() =>
    MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var list = new List<object>();
      foreach (Document d in App.DocumentManager) list.Add(Describe(d));
      return list;
    });

  public static Task<object?> OpenAsync(JsonObject? p)
  {
    var path = PluginRuntime.GetRequiredString(p, "path");
    var readOnly = PluginRuntime.GetOptionalBool(p, "readOnly") ?? false;
    var claim = PluginRuntime.GetOptionalBool(p, "claim") ?? false; // v2.1.2: marcar como abierto por el MCP

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var existing = Find(path);
      if (existing != null)
      {
        App.DocumentManager.MdiActiveDocument = existing;
        if (claim) Owned.Add(existing.Name);
        return new { status = "already_open", document = Describe(existing) };
      }
      if (!File.Exists(path))
      {
        throw new JsonRpcDispatchException("CIVIL3D.NOT_FOUND", $"No existe el archivo: {path}");
      }
      var doc = App.DocumentManager.Open(path, readOnly);
      App.DocumentManager.MdiActiveDocument = doc;
      Owned.Add(doc.Name);
      return new { status = "opened", document = Describe(doc) };
    });
  }

  public static Task<object?> NewFromTemplateAsync(JsonObject? p)
  {
    var template = PluginRuntime.GetRequiredString(p, "template");
    var path = PluginRuntime.GetRequiredString(p, "path");
    var overwrite = PluginRuntime.GetOptionalBool(p, "overwrite") ?? false;
    var open = PluginRuntime.GetOptionalBool(p, "open") ?? true;

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      if (!File.Exists(template))
      {
        throw new JsonRpcDispatchException("CIVIL3D.NOT_FOUND", $"No existe la plantilla: {template}");
      }
      if (File.Exists(path) && !overwrite)
      {
        throw new JsonRpcDispatchException("CIVIL3D.ALREADY_EXISTS",
          $"Ya existe {path}. Use overwrite=true para reemplazarlo.");
      }
      if (Find(path) != null)
      {
        throw new JsonRpcDispatchException("CIVIL3D.IN_USE", $"{path} está abierto; ciérrelo antes de reemplazarlo.");
      }
      var dir = Path.GetDirectoryName(path);
      if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

      using (var db = new Database(false, true))
      {
        db.ReadDwgFile(template, FileOpenMode.OpenForReadAndAllShare, true, null);
        db.CloseInput(true);
        db.SaveAs(path, DwgVersion.Current);
      }

      if (!open) return new { status = "created", path };

      var doc = App.DocumentManager.Open(path, false);
      App.DocumentManager.MdiActiveDocument = doc;
      Owned.Add(doc.Name);
      return new { status = "created_and_opened", document = Describe(doc) };
    });
  }

  public static Task<object?> ActivateAsync(JsonObject? p)
  {
    var name = PluginRuntime.GetRequiredString(p, "name");
    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var doc = Require(name);
      App.DocumentManager.MdiActiveDocument = doc;
      return new { status = "activated", document = Describe(doc) };
    });
  }

  public static Task<object?> SaveAsync(JsonObject? p)
  {
    var name = PluginRuntime.GetOptionalString(p, "name");
    var saveAsPath = PluginRuntime.GetOptionalString(p, "saveAs");

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var doc = Require(name);
      var sw = System.Diagnostics.Stopwatch.StartNew();
      try
      {
        // Guardado mediante COM: equivalente a QSAVE/SAVEAS y limpia el indicador de cambios.
        dynamic acadDoc = doc.GetAcadDocument();
        if (string.IsNullOrWhiteSpace(saveAsPath)) acadDoc.Save();
        else acadDoc.SaveAs(saveAsPath);
      }
      catch (Exception comError)
      {
        // Alternativa: guardar la base de datos directamente.
        using (doc.LockDocument())
        {
          var db = doc.Database;
          var target = string.IsNullOrWhiteSpace(saveAsPath) ? doc.Name : saveAsPath;
          db.SaveAs(target, true, DwgVersion.Current, db.SecurityParameters);
        }
        System.Diagnostics.Debug.WriteLine($"[C3D-MCP] COM save failed, used Database.SaveAs: {comError.Message}");
      }
      var info = new FileInfo(string.IsNullOrWhiteSpace(saveAsPath) ? doc.Name : saveAsPath);
      return new
      {
        status = "saved",
        path = info.FullName,
        lastWrite = info.Exists ? info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss") : null,
        seconds = Math.Round(sw.Elapsed.TotalSeconds, 1),
        document = Describe(doc),
      };
    }, 300000);
  }

  public static Task<object?> CloseAsync(JsonObject? p)
  {
    var name = PluginRuntime.GetRequiredString(p, "name");
    var save = PluginRuntime.GetOptionalBool(p, "save") ?? false;
    var force = PluginRuntime.GetOptionalBool(p, "force") ?? false;

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var doc = Require(name);
      var fullName = doc.Name;
      var modified = IsModified(doc) ?? true;

      // Protección: no cerrar sin guardar dibujos del usuario con cambios pendientes.
      if (!save && modified && !Owned.Contains(fullName) && !force)
      {
        throw new JsonRpcDispatchException("CIVIL3D.PROTECTED",
          $"'{Path.GetFileName(fullName)}' tiene cambios sin guardar y no fue abierto por el MCP. " +
          "Use save=true o force=true.");
      }

      if (save) doc.CloseAndSave(fullName);
      else doc.CloseAndDiscard();
      Owned.Remove(fullName);
      return new { status = save ? "saved_and_closed" : "closed", path = fullName };
    }, 300000);
  }

  /// <summary>
  /// v2.1.2: cierra Civil 3D. Por protección no cierra si hay dibujos con cambios sin guardar,
  /// salvo save=true (los guarda) o force=true (los descarta). Responde antes de cerrar.
  /// </summary>
  public static Task<object?> QuitAsync(JsonObject? p)
  {
    var save = PluginRuntime.GetOptionalBool(p, "save") ?? false;
    var force = PluginRuntime.GetOptionalBool(p, "force") ?? false;

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var docs = new List<Document>();
      foreach (Document d in App.DocumentManager) docs.Add(d);
      var pending = docs.Where(d => IsModified(d) ?? true).ToList();
      if (pending.Count > 0 && !save && !force)
      {
        throw new JsonRpcDispatchException("CIVIL3D.PROTECTED",
          "Hay dibujos con cambios sin guardar: " + string.Join(", ", pending.Select(d => Path.GetFileName(d.Name))) +
          ". Use save=true o force=true.");
      }
      var saved = new List<string>();
      foreach (var d in docs)
      {
        var modified = IsModified(d) ?? true;
        if (modified && save)
        {
          try { dynamic a = d.GetAcadDocument(); a.Save(); saved.Add(d.Name); }
          catch { d.CloseAndSave(d.Name); saved.Add(d.Name); continue; }
        }
        d.CloseAndDiscard();
      }
      Owned.Clear();
      MainThread.PostDelayed(() => App.Quit(), 500);
      return new { status = "quitting", closed = docs.Count, saved };
    }, 300000);
  }
}
