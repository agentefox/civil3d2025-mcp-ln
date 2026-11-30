using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// v2.1 (Ing. Leonard Natividad): ejecuta comandos o expresiones AutoLISP en el dibujo activo
/// y ESPERA a que terminen (sin teclear en la interfaz ni usar el portapapeles).
/// Sirve para lo que la API .NET no cubre (editor de bloques, BVSTATE/BVSHOW/BVHIDE, BSAVE, comandos
/// con guion). Para devolver datos desde LISP: (setvar "USERS1" "texto") … USERS5.
/// </summary>
public static class CommandOps
{
  private static readonly string[] UserVars = { "USERS1", "USERS2", "USERS3", "USERS4", "USERS5" };

  private static object Sys(string name)
  {
    try { return App.GetSystemVariable(name)?.ToString() ?? ""; } catch { return ""; }
  }

  public static async Task<object?> RunAsync(JsonObject? p)
  {
    var commands = new List<string>();
    if (p?["commands"] is JsonArray arr)
      commands.AddRange(arr.Select(n => n?.GetValue<string>() ?? "").Where(s => s.Length > 0));
    var single = PluginRuntime.GetOptionalString(p, "command");
    if (!string.IsNullOrWhiteSpace(single)) commands.Insert(0, single!);
    if (commands.Count == 0)
      throw new JsonRpcDispatchException("CIVIL3D.INVALID_INPUT", "Indique 'command' o 'commands'.");
    var timeoutMs = PluginRuntime.GetOptionalInt(p, "timeoutMs") ?? 60000;
    var document = PluginRuntime.GetOptionalString(p, "document");

    var steps = new List<object>();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    foreach (var cmd in commands)
    {
      var step = await RunOneAsync(cmd, timeoutMs, document);
      steps.Add(step.info);
      if (!step.ok) break; // no seguir si un paso quedó colgado
    }
    return new
    {
      seconds = Math.Round(sw.Elapsed.TotalSeconds, 1),
      steps,
      blockEditor = Sys("BLOCKEDITOR"),
      users = UserVars.ToDictionary(v => v, v => Sys(v)),
    };
  }

  private static async Task<(bool ok, object info)> RunOneAsync(string cmd, int timeoutMs, string? document)
  {
    if (!MainThread.HasDocument)
      throw new JsonRpcDispatchException("CIVIL3D.NO_DRAWING", "Civil 3D no tiene dibujos abiertos.");
    var text = cmd.EndsWith(" ") || cmd.EndsWith("\n") ? cmd : cmd + "\n";
    var started = false;
    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    DateTime sentAt = DateTime.MinValue;
    Document? doc = null;

    CommandEventHandler onStart = (_, _) => started = true;
    LispWillStartEventHandler onLisp = (_, _) => started = true;
    EventHandler? onIdle = null;
    onIdle = (_, _) =>
    {
      if (sentAt == DateTime.MinValue) return;
      var elapsed = (DateTime.Now - sentAt).TotalMilliseconds;
      var active = Convert.ToInt32(App.GetSystemVariable("CMDACTIVE"));
      // Terminado: arrancó y ya no hay comando ni LISP activo (o pasó 1.5 s sin arrancar: cadena instantánea).
      if (active == 0 && (started ? elapsed > 150 : elapsed > 1500)) tcs.TrySetResult(true);
    };

    await App.DocumentManager.ExecuteInCommandContextAsync(_ =>
    {
      doc = App.DocumentManager.MdiActiveDocument;
      if (!string.IsNullOrWhiteSpace(document))
      {
        foreach (Document d in App.DocumentManager)
          if (d.Name.EndsWith(document!, StringComparison.OrdinalIgnoreCase)) doc = d;
      }
      if (doc == null) return Task.CompletedTask;
      foreach (var v in UserVars) { try { App.SetSystemVariable(v, ""); } catch { } }
      doc.CommandWillStart += onStart;
      doc.LispWillStart += onLisp;
      App.Idle += onIdle;
      doc.SendStringToExecute(text, true, false, false);
      sentAt = DateTime.Now;
      return Task.CompletedTask;
    }, null);

    if (doc == null) throw new JsonRpcDispatchException("CIVIL3D.NO_DRAWING", "No hay un dibujo activo.");
    var finished = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
    try { App.Idle -= onIdle; } catch { }
    try { if (doc != null) { doc.CommandWillStart -= onStart; doc.LispWillStart -= onLisp; } } catch { }

    var ok = finished == tcs.Task;
    return (ok, new
    {
      command = cmd.Trim(),
      status = ok ? "done" : "timeout",
      cmdNames = Sys("CMDNAMES"),
      lastPrompt = Sys("LASTPROMPT"),
      hint = ok ? null : "El comando sigue activo: probablemente espera una respuesta o hay un cuadro de diálogo abierto. " +
                         "Envíe la respuesta con civil3d_command o cancele con command='\\x03' (ESC).",
    });
  }
}
