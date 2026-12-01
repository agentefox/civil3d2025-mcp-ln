namespace Civil3DMcpPlugin;

/// <summary>
/// Identificación de la versión del plugin.
/// Versión 2 desarrollada por Ing. Leonard Natividad sobre la base del proyecto
/// civil3d-mcp (licencia MIT, Copyright (c) 2025 lisiting01).
/// </summary>
public static class PluginInfo
{
  public const string Name = "Civil3D MCP";
  public const string Version = "2.3.0";
  public const string Author = "Ing. Leonard Natividad";
  public const string BasedOn = "civil3d-mcp (MIT, (c) 2025 lisiting01)";

  public static string Banner =>
    $"{Name} v{Version} - desarrollado por {Author}. Basado en {BasedOn}.";
}
