using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DMcpPlugin;

/// <summary>
/// Vista y salida gráfica sin control de pantalla:
///  - SetView: cambia de layout, hace zoom (extensión o ventana) y regenera.
///  - RenderPng: imprime a PNG (trazador "PublishToWeb PNG.pc3") el layout completo o una
///    ventana del modelo/papel, para revisar el resultado sin capturas de pantalla.
/// </summary>
public static class ViewOps
{
  public static Task<object?> SetViewAsync(JsonObject? p)
  {
    var layout = PluginRuntime.GetOptionalString(p, "layout");
    var zoom = PluginRuntime.GetOptionalString(p, "zoom") ?? "none";   // none | extents | window
    var regen = PluginRuntime.GetOptionalBool(p, "regen") ?? false;
    double[]? win = ReadWindow(p);
    double[]? lim = (p?["limits"] as JsonArray)?.Select(n => n!.GetValue<double>()).ToArray(); // v2.2: límites de hoja

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var doc = App.DocumentManager.MdiActiveDocument
        ?? throw new JsonRpcDispatchException("CIVIL3D.NO_DRAWING", "No hay un dibujo activo.");
      using (doc.LockDocument())
      {
        if (!string.IsNullOrWhiteSpace(layout)) LayoutManager.Current.CurrentLayout = layout;
        if (lim != null && lim.Length == 4 && LayoutManager.Current.CurrentLayout != "Model")
        {
          doc.Database.Plimmin = new Autodesk.AutoCAD.Geometry.Point2d(lim[0], lim[1]);
          doc.Database.Plimmax = new Autodesk.AutoCAD.Geometry.Point2d(lim[2], lim[3]);
        }
        dynamic acad = App.AcadApplication;
        if (zoom == "extents") acad.ZoomExtents();
        else if (zoom == "window" && win != null)
          acad.ZoomWindow(new double[] { win[0], win[1], 0 }, new double[] { win[2], win[3], 0 });
        if (regen) doc.Editor.Regen();
      }
      return new { layout = LayoutManager.Current.CurrentLayout, zoom, regen, limits = lim };
    }, 300000);
  }

  public static Task<object?> RenderPngAsync(JsonObject? p)
  {
    var layout = PluginRuntime.GetOptionalString(p, "layout");          // null = layout actual
    var output = PluginRuntime.GetOptionalString(p, "output")
      ?? Path.Combine(Path.GetTempPath(), "civil3d-mcp", $"render_{DateTime.Now:yyyyMMdd_HHmmss}.png");
    var minPixels = PluginRuntime.GetOptionalInt(p, "minWidth") ?? 1600;
    double[]? win = ReadWindow(p);

    return MainThread.RunInApplicationContextAsync<object?>(() =>
    {
      var doc = App.DocumentManager.MdiActiveDocument
        ?? throw new JsonRpcDispatchException("CIVIL3D.NO_DRAWING", "No hay un dibujo activo.");
      if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
        throw new JsonRpcDispatchException("CIVIL3D.BUSY", "Hay una impresión en curso.");

      Directory.CreateDirectory(Path.GetDirectoryName(output)!);
      var oldBg = App.GetSystemVariable("BACKGROUNDPLOT");
      App.SetSystemVariable("BACKGROUNDPLOT", 0);
      string media;
      try
      {
        using (doc.LockDocument())
        {
          if (!string.IsNullOrWhiteSpace(layout)) LayoutManager.Current.CurrentLayout = layout;
          var db = doc.Database;
          using var tr = db.TransactionManager.StartTransaction();
          var lay = (Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(LayoutManager.Current.CurrentLayout), OpenMode.ForRead);

          var ps = new PlotSettings(lay.ModelType);
          ps.CopyFrom(lay);
          var psv = PlotSettingsValidator.Current;
          psv.SetPlotConfigurationName(ps, "PublishToWeb PNG.pc3", null);
          psv.RefreshLists(ps);
          media = PickMedia(psv.GetCanonicalMediaNameList(ps), minPixels);
          psv.SetPlotConfigurationName(ps, "PublishToWeb PNG.pc3", media);

          // Ventana de impresión:
          //  - Papel: la ventana indicada o, por defecto, los límites del layout (hoja completa).
          //  - Modelo: la ventana indicada (en WCS) se convierte a DCS de la vista actual,
          //    porque el trazado por ventana en modelo trabaja en coordenadas de vista.
          if (lay.ModelType && win == null)
          {
            psv.SetPlotType(ps, Autodesk.AutoCAD.DatabaseServices.PlotType.Extents);
          }
          else
          {
            Extents2d area;
            if (win == null)
            {
              area = new Extents2d(lay.Limits.MinPoint, lay.Limits.MaxPoint);
            }
            else if (lay.ModelType)
            {
              var v = doc.Editor.GetCurrentView();
              var dcs2wcs = Matrix3d.Rotation(-v.ViewTwist, v.ViewDirection, v.Target)
                          * Matrix3d.Displacement(v.Target - Point3d.Origin)
                          * Matrix3d.PlaneToWorld(v.ViewDirection);
              var wcs2dcs = dcs2wcs.Inverse();
              var a = new Point3d(win[0], win[1], 0).TransformBy(wcs2dcs);
              var b = new Point3d(win[2], win[3], 0).TransformBy(wcs2dcs);
              area = new Extents2d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            }
            else
            {
              area = new Extents2d(win[0], win[1], win[2], win[3]);
            }
            psv.SetPlotWindowArea(ps, area);
            psv.SetPlotType(ps, Autodesk.AutoCAD.DatabaseServices.PlotType.Window);
          }
          psv.SetUseStandardScale(ps, true);
          psv.SetStdScaleType(ps, StdScaleType.ScaleToFit);
          try { psv.SetPlotCentered(ps, true); } catch { /* no aplica a todos los tipos de trazado */ }
          psv.SetPlotRotation(ps, PlotRotation.Degrees000);

          var pi = new PlotInfo { Layout = lay.ObjectId, OverrideSettings = ps };
          var piv = new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled };
          piv.Validate(pi);

          using (var pe = PlotFactory.CreatePublishEngine())
          {
            pe.BeginPlot(null, null);
            pe.BeginDocument(pi, doc.Name, null, 1, true, output);
            pe.BeginPage(new PlotPageInfo(), pi, true, null);
            pe.BeginGenerateGraphics(null);
            pe.EndGenerateGraphics(null);
            pe.EndPage(null);
            pe.EndDocument(null);
            pe.EndPlot(null);
          }
          tr.Commit();
        }
      }
      finally
      {
        App.SetSystemVariable("BACKGROUNDPLOT", oldBg ?? 2);
      }

      var fi = new FileInfo(output);
      if (!fi.Exists) throw new JsonRpcDispatchException("CIVIL3D.RENDER_FAILED", "No se generó la imagen.");
      return new { path = fi.FullName, bytes = fi.Length, media, layout = LayoutManager.Current.CurrentLayout };
    }, 300000);
  }

  /// <summary>Elige el tamaño de imagen más pequeño cuyo ancho sea ≥ minPixels (o el mayor disponible).</summary>
  private static string PickMedia(System.Collections.Specialized.StringCollection names, int minPixels)
  {
    var rx = new System.Text.RegularExpressions.Regex(@"\((\d+)(?:\.\d+)?_x_(\d+)(?:\.\d+)?_Pixels\)");
    string? best = null; int bestW = 0; string? largest = null; int largestW = 0;
    foreach (string? n in names)
    {
      if (n == null) continue;
      var m = rx.Match(n);
      if (!m.Success) continue;
      int w = Math.Max(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
      if (w > largestW) { largestW = w; largest = n; }
      if (w >= minPixels && (best == null || w < bestW)) { best = n; bestW = w; }
    }
    return best ?? largest ?? (names.Count > 0 ? names[0]! : throw new JsonRpcDispatchException(
      "CIVIL3D.RENDER_FAILED", "El trazador PublishToWeb PNG.pc3 no tiene tamaños disponibles."));
  }

  private static double[]? ReadWindow(JsonObject? p)
  {
    if (p?["window"] is JsonArray a && a.Count == 4)
      return new[] { a[0]!.GetValue<double>(), a[1]!.GetValue<double>(), a[2]!.GetValue<double>(), a[3]!.GetValue<double>() };
    return null;
  }
}
