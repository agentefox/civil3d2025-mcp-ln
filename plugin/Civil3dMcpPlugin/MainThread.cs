using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// Ejecuta acciones en el contexto de aplicación de AutoCAD (fuera de cualquier comando).
/// Es el único contexto donde se pueden abrir, activar, guardar o cerrar documentos.
///
/// v2.1: se usa un control oculto creado en el hilo principal al cargar el plugin para
/// entrar al hilo principal con BeginInvoke. Así funciona también cuando Civil 3D no tiene
/// ningún dibujo abierto (pestaña Start), caso en el que ExecuteInCommandContextAsync no se
/// ejecuta nunca. Desde ahí se suscribe Application.Idle de un solo uso.
/// </summary>
public static class MainThread
{
  private static System.Windows.Forms.Control? _ui;

  /// <summary>Llamar desde Initialize (hilo principal).</summary>
  public static void Init()
  {
    try
    {
      _ui = new System.Windows.Forms.Control();
      _ui.CreateControl();
      _ = _ui.Handle; // fuerza la creación del handle en el hilo principal
    }
    catch
    {
      _ui = null;
    }
  }

  /// <summary>true si hay al menos un dibujo abierto.</summary>
  public static bool HasDocument
  {
    get
    {
      try { return App.DocumentManager.Count > 0; } catch { return true; }
    }
  }

  public static async Task<T> RunInApplicationContextAsync<T>(Func<T> action, int timeoutMs = 60000)
  {
    var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
    EventHandler? handler = null;

    handler = (_, _) =>
    {
      App.Idle -= handler;
      try
      {
        tcs.TrySetResult(action());
      }
      catch (Exception ex)
      {
        tcs.TrySetException(ex);
      }
    };

    if (_ui != null && _ui.IsHandleCreated)
    {
      _ui.BeginInvoke(new Action(() => App.Idle += handler));
    }
    else
    {
      await App.DocumentManager.ExecuteInCommandContextAsync(_ =>
      {
        App.Idle += handler;
        return Task.CompletedTask;
      }, null);
    }

    var finished = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
    if (finished != tcs.Task)
    {
      try { App.Idle -= handler; } catch { /* ignorar */ }
      throw new JsonRpcDispatchException(
        "CIVIL3D.BUSY",
        $"Civil 3D no quedó libre en {timeoutMs / 1000} s. Cierre cualquier cuadro de diálogo o comando en curso y reintente."
      );
    }

    return await tcs.Task;
  }

  /// <summary>v2.1.2: ejecuta una acción en el hilo principal tras una espera (p. ej. cerrar Civil 3D después de responder).</summary>
  public static void PostDelayed(Action action, int delayMs)
  {
    _ = Task.Delay(delayMs).ContinueWith(_ =>
    {
      try
      {
        if (_ui != null && _ui.IsHandleCreated) _ui.BeginInvoke(new Action(() => { try { action(); } catch { } }));
      }
      catch { /* ignorar */ }
    });
  }
}
