using System.Net.Sockets;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(Civil3DMcpPlugin.PluginEntry))]
[assembly: CommandClass(typeof(Civil3DMcpPlugin.PluginEntry))]

namespace Civil3DMcpPlugin;

/// <summary>
/// Entry point for the Civil 3D MCP plugin.
/// Se carga con NETLOAD o automáticamente desde el bundle
/// %APPDATA%\Autodesk\ApplicationPlugins\Civil3dMcp.bundle y levanta un servidor TCP
/// que recibe los comandos JSON-RPC del servidor MCP.
/// </summary>
public sealed class PluginEntry : IExtensionApplication
{
  public void Initialize()
  {
    MainThread.Init(); // v2.1: acceso al hilo principal aunque no haya dibujos abiertos
    try
    {
      PluginRuntime.StartServer();
      WriteMessage(PluginInfo.Banner);
      WriteMessage($"Escuchando en el puerto {PluginRuntime.Port}. Registro: {ExecLog.Folder}");
    }
    catch (SocketException)
    {
      WriteMessage($"{PluginInfo.Name}: el puerto {PluginRuntime.Port} ya está en uso. " +
                   "Probablemente otra copia del plugin ya está cargada (NETLOAD manual y bundle a la vez).");
    }
    catch (System.Exception ex)
    {
      WriteMessage($"{PluginInfo.Name} no pudo iniciar: {ex.Message}");
    }
  }

  public void Terminate()
  {
    PluginRuntime.StopServer();
  }

  /// <summary>Manually start the MCP TCP listener.</summary>
  [CommandMethod("C3DMCPSTART")]
  public void StartCommand()
  {
    PluginRuntime.StartServer();
    WriteMessage($"Civil3D MCP listener started on port {PluginRuntime.Port}.");
  }

  /// <summary>Manually stop the MCP TCP listener.</summary>
  [CommandMethod("C3DMCPSTOP")]
  public void StopCommand()
  {
    PluginRuntime.StopServer();
    WriteMessage("Civil3D MCP listener stopped.");
  }

  /// <summary>Check the status of the MCP TCP listener.</summary>
  [CommandMethod("C3DMCPSTATUS")]
  public void StatusCommand()
  {
    var status = PluginRuntime.GetStatus();
    WriteMessage(PluginInfo.Banner);
    WriteMessage(
      $"Civil3D MCP listener running: {status.IsRunning}; " +
      $"pending: {status.QueueDepth}; " +
      $"active: {status.OperationInProgress}; " +
      $"current: {status.CurrentOperation ?? "<none>"}"
    );
  }

  private static void WriteMessage(string message)
  {
    var doc = App.DocumentManager.MdiActiveDocument;
    doc?.Editor.WriteMessage($"\n{message}");
  }
}
