using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// Enruta los métodos JSON-RPC.
/// v1: executeCode, getCivil3DHealth.
/// v2 (Ing. Leonard Natividad): gestión de documentos sin interfaz
///     (listDocuments, openDocument, newFromTemplate, activateDocument, saveDocument, closeDocument),
///     normas SINCO (applyStandards), vista e imagen (setView, renderPng) e importador (importRecords).
/// v2.1: membrete (getTitleBlock, setTitleBlock), comandos con espera (runCommand) e inventario de estilos (listStyles).
/// </summary>
public static class CommandDispatcher
{
  public static async Task<object?> DispatchAsync(
    string method,
    JsonObject? parameters,
    CancellationToken cancellationToken)
  {
    return method switch
    {
      "executeCode" => await ExecuteCodeAsync(parameters),
      "getCivil3DHealth" => await GetHealthAsync(),
      "ping" => new { ok = true, plugin = PluginInfo.Name, version = PluginInfo.Version, author = PluginInfo.Author },

      "listDocuments" => await Logged(method, parameters, () => DocumentOps.ListAsync()),
      "openDocument" => await Logged(method, parameters, () => DocumentOps.OpenAsync(parameters)),
      "newFromTemplate" => await Logged(method, parameters, () => DocumentOps.NewFromTemplateAsync(parameters)),
      "activateDocument" => await Logged(method, parameters, () => DocumentOps.ActivateAsync(parameters)),
      "saveDocument" => await Logged(method, parameters, () => DocumentOps.SaveAsync(parameters)),
      "closeDocument" => await Logged(method, parameters, () => DocumentOps.CloseAsync(parameters)),
      "applyStandards" => await Logged(method, parameters, () => StandardsOps.ApplyAsync(parameters)),
      "setView" => await Logged(method, parameters, () => ViewOps.SetViewAsync(parameters)),
      "renderPng" => await Logged(method, parameters, () => ViewOps.RenderPngAsync(parameters)),
      "importRecords" => await Logged(method, parameters, () => RecordImporter.ImportAsync(parameters)),

      // v2.1
      "getTitleBlock" => await Logged(method, parameters, () => TitleBlockOps.ReadAsync(parameters)),
      "setTitleBlock" => await Logged(method, parameters, () => TitleBlockOps.ApplyAsync(parameters)),
      "runCommand" => await Logged(method, parameters, () => CommandOps.RunAsync(parameters)),
      "listStyles" => await Logged(method, parameters, () => StylesOps.ListAsync(parameters)),
      "quitApplication" => await Logged(method, parameters, () => DocumentOps.QuitAsync(parameters)),

      _ => throw new JsonRpcDispatchException(
        "CIVIL3D.INVALID_INPUT",
        $"Unknown method '{method}'. Available: executeCode, getCivil3DHealth, listDocuments, " +
        "openDocument, newFromTemplate, activateDocument, saveDocument, closeDocument, applyStandards, " +
        "setView, renderPng, importRecords, getTitleBlock, setTitleBlock, runCommand, listStyles, quitApplication"
      ),
    };
  }

  /// <summary>Ejecuta una operación y la deja registrada en el log local.</summary>
  private static async Task<object?> Logged(string method, JsonObject? parameters, Func<Task<object?>> op)
  {
    var sw = System.Diagnostics.Stopwatch.StartNew();
    try
    {
      var result = await op();
      ExecLog.Write(method, parameters?.ToJsonString(), null, sw.Elapsed, "OK");
      return result;
    }
    catch (Exception ex)
    {
      ExecLog.Write(method, parameters?.ToJsonString(), null, sw.Elapsed, "ERROR " + ex);
      throw;
    }
  }

  /// <summary>
  /// Execute C# code via Roslyn in the Civil 3D context.
  /// </summary>
  private static async Task<object?> ExecuteCodeAsync(JsonObject? parameters)
  {
    var code = PluginRuntime.GetRequiredString(parameters, "code");
    var readOnly = parameters?["readOnly"]?.GetValue<bool>() ?? false;
    var description = PluginRuntime.GetOptionalString(parameters, "description") ?? "Script execution";

    System.Diagnostics.Debug.WriteLine($"[C3D-MCP] {(readOnly ? "QUERY" : "EXECUTE")}: {description}");

    var sw = System.Diagnostics.Stopwatch.StartNew();
    try
    {
      // Execute on Civil 3D main thread with proper document locking
      var result = await CivilExecution.ExecuteAsync((doc, civilDoc, db, tr) =>
      {
        var context = new ScriptContext(doc, civilDoc, db, tr);

        // Run the Roslyn script synchronously within the command context
        // (we're already on the main thread here)
        var task = RoslynExecutor.ExecuteAsync(code, context);
        task.Wait(); // Safe because we're in ExecuteInCommandContextAsync

        return task.Result;
      }, write: !readOnly);

      ExecLog.Write(readOnly ? "QUERY" : "EXECUTE", description, code, sw.Elapsed, "OK");
      return result;
    }
    catch (Exception ex)
    {
      var inner = ex is AggregateException ag && ag.InnerException != null ? ag.InnerException : ex;
      ExecLog.Write(readOnly ? "QUERY" : "EXECUTE", description, code, sw.Elapsed, "ERROR " + inner);
      if (inner is JsonRpcDispatchException) throw inner;
      throw;
    }
  }

  /// <summary>Health check — verifies the plugin is alive and Civil 3D is responsive.</summary>
  private static Task<object?> GetHealthAsync()
  {
    return CivilExecution.ReadAsync<object?>((doc, civilDoc, db, tr) =>
    {
      return new
      {
        connected = true,
        drawingName = doc.Name,
        mode = "code_execution",
        roslyn = true,
        plugin = PluginInfo.Name,
        version = PluginInfo.Version,
        author = PluginInfo.Author,
        basedOn = PluginInfo.BasedOn,
        logFolder = ExecLog.Folder,
      };
    });
  }
}
