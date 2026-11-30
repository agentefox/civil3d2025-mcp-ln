using System.Text;

namespace Civil3DMcpPlugin;

/// <summary>
/// Registro local de cada llamada (código, duración y resultado o error completo) en
/// %LOCALAPPDATA%\civil3d-mcp\logs\AAAA-MM-DD.log. Sirve para diagnosticar fallos de
/// compilación o ejecución cuyo mensaje llega recortado a la IA.
/// </summary>
public static class ExecLog
{
  private static readonly object Sync = new();

  public static string Folder { get; } = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "civil3d-mcp", "logs");

  public static void Write(string kind, string? description, string? code, TimeSpan elapsed, string outcome)
  {
    try
    {
      Directory.CreateDirectory(Folder);
      var file = Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
      var sb = new StringBuilder();
      sb.AppendLine($"---- {DateTime.Now:HH:mm:ss} {kind} ({elapsed.TotalSeconds:F1} s) {description}");
      if (!string.IsNullOrEmpty(code)) sb.AppendLine(code);
      sb.AppendLine("=> " + outcome);
      lock (Sync) File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
    }
    catch
    {
      // El registro nunca debe interrumpir la operación.
    }
  }
}
