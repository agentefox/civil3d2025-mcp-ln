// =============================================================================
// GRILLA SINCO - Grilla de coordenadas en el modelo para Civil 3D 2025
// Ing. Leonard Natividad - SINCO Geotechnical S.A.C. - 2026
// Basado en la idea de la rutina GRILLA (VBA) de Walter Huatuco Lopez, Peru 2017.
//
// Comandos:
//   GRILLA         Ventana con tres pestanas: Grilla en Layout, Grilla en Model, Utilitarios
//   GRILLABORRAR   Borra una grilla (se elige una de sus lineas, etiquetas o su contorno)
//
// Todo se dibuja en el espacio modelo:
//   - contorno del area del viewport (rectangulo o recorte complejo: polilinea, circulo,
//     elipse, spline) llevado al modelo con la transformacion exacta del viewport;
//   - lineas Norte y Este recortadas a ese contorno;
//   - etiquetas de Civil 3D (Line and Curve > Single Segment) con los estilos de la
//     plantilla (COORDENADA NORTE / COORDENADA ESTE), anotativas por naturaleza;
//   - norte como etiqueta de nota (estilo SC_ NORTE).
// Capa por defecto: SC_CIV_06_COORDENADAS (se copia de la plantilla o se crea).
// v1.1 (02/12/2026): si el dibujo no acepta los estilos de la plantilla (coleccion danada),
// avisa, no deja copias vacias de Standard y recomienda rehacer el plano desde SINCO SAC.dwt.
// La misma logica, sin interfaz, esta en las recetas del MCP: sinco_grilla, sinco_rehacer_plano, sinco_encajar.
// Si la capa ya tiene objetos, ofrece crear una copia (_02, _03...) para poder
// congelarla por viewport en laminados.
// =============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
using CivDb = Autodesk.Civil.DatabaseServices;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

[assembly: CommandClass(typeof(GrillaSinco.Comandos))]

namespace GrillaSinco
{
    // ---------------------------------------------------------------- ajustes
    public class Ajustes
    {
        public int Pestana = 0;
        public bool IntervaloEnPapel = true;
        public double IntervaloCm = 10;
        public double IntervaloM = 1500;
        public int TipoLinea = 0;              // 0 continua, 1 guiones, 2 puntos
        public bool DibujarContorno = true;
        public bool CongelarEnOtros = true;
        public string Capa = "SC_CIV_06_COORDENADAS";
        public string EstiloNorte = "COORDENADA NORTE";
        public string EstiloEste = "COORDENADA ESTE";
        public string EstiloNotaNorte = "0 NORTE";
        public bool ModelDosPuntos = true;
        public double ModelIntervaloM = 200;
        public double ModelEscala = 2000;        // escala de anotacion del modelo (1:N)
        public string Plantilla = @"D:\STANDAR SINCO\SINCO SAC.dwt";
        public bool EliminarExistentes = true;
        public string CapasGrillaExistente = "G_MALLA,*MALLA*,*GRILLA*,*GRID*,*CUADRICULA*";

        static string Ruta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SincoGrilla.cfg");

        public static Ajustes Cargar()
        {
            var a = new Ajustes();
            try
            {
                if (!File.Exists(Ruta)) return a;
                foreach (var l in File.ReadAllLines(Ruta))
                {
                    int i = l.IndexOf('='); if (i < 0) continue;
                    string k = l.Substring(0, i), v = l.Substring(i + 1);
                    var f = typeof(Ajustes).GetField(k); if (f == null) continue;
                    if (f.FieldType == typeof(int)) f.SetValue(a, int.Parse(v));
                    else if (f.FieldType == typeof(double)) f.SetValue(a, double.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                    else if (f.FieldType == typeof(bool)) f.SetValue(a, v == "1");
                    else f.SetValue(a, v);
                }
            }
            catch { }
            if (a.EstiloNotaNorte == "SC_ NORTE") a.EstiloNotaNorte = "0 NORTE";   // norte de la plantilla
            return a;
        }

        public void Guardar()
        {
            try
            {
                var l = new List<string>();
                foreach (var f in typeof(Ajustes).GetFields())
                {
                    object v = f.GetValue(this);
                    string s = v is bool b ? (b ? "1" : "0")
                             : v is double d ? d.ToString(System.Globalization.CultureInfo.InvariantCulture)
                             : Convert.ToString(v);
                    l.Add(f.Name + "=" + s);
                }
                File.WriteAllLines(Ruta, l);
            }
            catch { }
        }
    }

    public enum Accion { Cancelar, SeleccionarViewport, DibujarLayout, DibujarModel, Norte, Borrar }

    // ---------------------------------------------------------------- comandos
    public class Comandos
    {
        public const string App = "SC_GRILLA";
        public static readonly string[] TiposLinea = { "Continuous", "ACAD_ISO02W100", "DOT" };

        static ObjectId _vpSel = ObjectId.Null;

        [CommandMethod("GRILLA", CommandFlags.Modal)]
        public void Grilla()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            var ed = doc.Editor;
            var aj = Ajustes.Cargar();
            if (_vpSel.IsValid && (_vpSel.IsErased || _vpSel.Database != doc.Database)) _vpSel = ObjectId.Null;

            while (true)
            {
                string info = InfoViewport(doc, _vpSel);
                var estilos = Nucleo.EstilosDisponibles(doc, aj);
                var capas = Nucleo.Capas(doc.Database);
                Accion acc;
                using (var f = new FormGrilla(aj, info, Nucleo.EscalaViewport(doc, _vpSel), estilos.Item1, estilos.Item2, capas))
                {
                    Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f);
                    acc = f.Resultado;
                }
                aj.Guardar();
                try
                {
                    switch (acc)
                    {
                        case Accion.SeleccionarViewport:
                            _vpSel = SeleccionarViewport(doc);
                            continue;
                        case Accion.DibujarLayout:
                            if (!_vpSel.IsValid) { ed.WriteMessage("\nSeleccione primero un viewport."); continue; }
                            Nucleo.GrillaDesdeViewport(doc, _vpSel, aj);
                            return;
                        case Accion.DibujarModel:
                            Nucleo.GrillaEnModel(doc, aj);
                            return;
                        case Accion.Norte:
                            Nucleo.InsertarNorte(doc, aj, _vpSel);
                            return;
                        case Accion.Borrar:
                            Nucleo.BorrarGrillaInteractivo(doc);
                            return;
                        default:
                            return;
                    }
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage("\nGRILLA: " + ex.Message);
                    System.Windows.Forms.MessageBox.Show("No se pudo completar la grilla:\n" + ex.Message, "GRILLA",
                        System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
                    return;
                }
            }
        }

        [CommandMethod("GRILLABORRAR", CommandFlags.Modal)]
        public void GrillaBorrar()
        {
            Nucleo.BorrarGrillaInteractivo(AcApp.DocumentManager.MdiActiveDocument);
        }

        static string InfoViewport(Document doc, ObjectId vpId)
        {
            if (!vpId.IsValid) return "Ningun viewport seleccionado.";
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                var vp = (Viewport)tr.GetObject(vpId, OpenMode.ForRead);
                var lay = (BlockTableRecord)tr.GetObject(vp.OwnerId, OpenMode.ForRead);
                var l = (Layout)tr.GetObject(lay.LayoutId, OpenMode.ForRead);
                string forma = vp.NonRectClipOn ? "recorte " + tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead).GetType().Name : "rectangular";
                return $"Layout {l.LayoutName} - viewport {vp.Number} ({forma}) - Escala 1:{Nucleo.Miles(Math.Round(1000.0 / vp.CustomScale))}";
            }
        }

        static ObjectId SeleccionarViewport(Document doc)
        {
            var ed = doc.Editor; var db = doc.Database;
            if (db.TileMode) { db.TileMode = false; }
            if (AcApp.GetSystemVariable("CVPORT") is short cv && cv != 1) ed.SwitchToPaperSpace();
            var peo = new PromptEntityOptions("\nSeleccione el viewport o su contorno de recorte: ");
            peo.SetRejectMessage("\nDebe ser un viewport o una polilinea, circulo, elipse o spline de recorte.");
            peo.AddAllowedClass(typeof(Viewport), false);
            peo.AddAllowedClass(typeof(Polyline), false);
            peo.AddAllowedClass(typeof(Polyline2d), false);
            peo.AddAllowedClass(typeof(Circle), false);
            peo.AddAllowedClass(typeof(Ellipse), false);
            peo.AddAllowedClass(typeof(Spline), false);
            var per = ed.GetEntity(peo);
            if (per.Status != PromptStatus.OK) return _vpSel;
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var obj = tr.GetObject(per.ObjectId, OpenMode.ForRead);
                if (obj is Viewport) return per.ObjectId;
                var btr = (BlockTableRecord)tr.GetObject(((Entity)obj).OwnerId, OpenMode.ForRead);
                foreach (ObjectId id in btr)
                {
                    if (id.ObjectClass.DxfName != "VIEWPORT") continue;
                    var vp = (Viewport)tr.GetObject(id, OpenMode.ForRead);
                    if (vp.NonRectClipOn && vp.NonRectClipEntityId == per.ObjectId) return id;
                }
            }
            ed.WriteMessage("\nEse objeto no recorta ningun viewport.");
            return _vpSel;
        }
    }

    // ---------------------------------------------------------------- nucleo
    public static class Nucleo
    {
        // Solo para pruebas automaticas: si tiene valor, responde el aviso de capa en uso sin mostrarlo.
        public static System.Windows.Forms.DialogResult? RespuestaCapaPrueba = null;

        // ---------- formato
        public static string Miles(double v)
        {
            long n = (long)Math.Round(Math.Abs(v));
            string s = n.ToString(), o = ""; int c = 0;
            while (s.Length > 3) { o = (c == 0 ? "," : "'") + s.Substring(s.Length - 3) + o; s = s.Substring(0, s.Length - 3); c++; }
            return s + o;
        }

        public static double EscalaViewport(Document doc, ObjectId vpId)
        {
            if (!vpId.IsValid) return 0;
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
                return ((Viewport)tr.GetObject(vpId, OpenMode.ForRead)).CustomScale;
        }

        public static List<string> Capas(Database db)
        {
            var l = new List<string>();
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId id in lt) l.Add(((LayerTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
            }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }

        // ---------- estilos de etiqueta (se importan de la plantilla si faltan)
        public static Tuple<List<string>, List<string>> EstilosDisponibles(Document doc, Ajustes aj)
        {
            var civ = CivilApplication.ActiveDocument;
            ImportarEstilosSiFaltan(doc, aj);
            var lin = new List<string>(); var not = new List<string>();
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in civ.Styles.LabelStyles.GeneralLineLabelStyles) lin.Add(((LabelStyle)tr.GetObject(id, OpenMode.ForRead)).Name);
                foreach (ObjectId id in civ.Styles.LabelStyles.GeneralNoteLabelStyles) not.Add(((LabelStyle)tr.GetObject(id, OpenMode.ForRead)).Name);
            }
            return Tuple.Create(lin, not);
        }

        static ObjectId Estilo(LabelStyleCollection col, string nombre)
        {
            if (col == null || string.IsNullOrEmpty(nombre)) return ObjectId.Null;
            var db = AcApp.DocumentManager.MdiActiveDocument.Database;
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                foreach (ObjectId id in col)
                    if (string.Equals(((LabelStyle)tr.GetObject(id, OpenMode.ForRead)).Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
            return ObjectId.Null;
        }

        public static void ImportarEstilosSiFaltan(Document doc, Ajustes aj)
        {
            var civ = CivilApplication.ActiveDocument;
            var faltan = new List<Tuple<int, string>>();
            if (Estilo(civ.Styles.LabelStyles.GeneralLineLabelStyles, aj.EstiloNorte).IsNull) faltan.Add(Tuple.Create(0, aj.EstiloNorte));
            if (Estilo(civ.Styles.LabelStyles.GeneralLineLabelStyles, aj.EstiloEste).IsNull) faltan.Add(Tuple.Create(0, aj.EstiloEste));
            if (Estilo(civ.Styles.LabelStyles.GeneralNoteLabelStyles, aj.EstiloNotaNorte).IsNull) faltan.Add(Tuple.Create(1, aj.EstiloNotaNorte));
            if (faltan.Count == 0) return;
            if (!File.Exists(aj.Plantilla)) { doc.Editor.WriteMessage("\nGRILLA: no se encuentra la plantilla " + aj.Plantilla + "; faltan estilos de etiqueta."); return; }
            try
            {
                using (var src = new Database(false, true))
                {
                    src.ReadDwgFile(aj.Plantilla, FileOpenMode.OpenForReadAndAllShare, true, "");
                    var cs = CivilDocument.GetCivilDocument(src);
                    var ids = new ObjectIdCollection();
                    foreach (var f in faltan)
                    {
                        var col = f.Item1 == 0 ? cs.Styles.LabelStyles.GeneralLineLabelStyles : cs.Styles.LabelStyles.GeneralNoteLabelStyles;
                        using (var tr = src.TransactionManager.StartOpenCloseTransaction())
                            foreach (ObjectId id in col)
                                if (string.Equals(((LabelStyle)tr.GetObject(id, OpenMode.ForRead)).Name, f.Item2, StringComparison.OrdinalIgnoreCase)) ids.Add(id);
                    }
                    if (ids.Count > 0)
                    {
                        // Si el dibujo fue purgado, la importacion directa no crea el estilo:
                        // se crea primero el nombre y luego se importa encima (Override).
                        using (doc.LockDocument())
                        using (var tr = doc.Database.TransactionManager.StartTransaction())
                        {
                            foreach (var f in faltan)
                            {
                                var col = f.Item1 == 0 ? civ.Styles.LabelStyles.GeneralLineLabelStyles : civ.Styles.LabelStyles.GeneralNoteLabelStyles;
                                if (!col.Contains(f.Item2)) col.Add(f.Item2);
                            }
                            tr.Commit();
                        }
                        using (doc.LockDocument())
                            StyleBase.ExportTo(ids, doc.Database, Autodesk.Civil.StyleConflictResolverType.Override);
                        // v1.1 (02/12/2026): comprobar que el estilo llego completo. En dibujos con la coleccion
                        // de estilos danada (C01-C03 del Anexo C), ExportTo, Import Styles y el pegado no traen
                        // el estilo y col.Add deja una copia vacia de Standard (rumbo y distancia).
                        var vacios = EstilosVacios(doc, aj, src, faltan);
                        if (vacios.Count == 0)
                            doc.Editor.WriteMessage($"\nGRILLA: {ids.Count} estilo(s) traidos de la plantilla.");
                        else
                        {
                            QuitarEstilosVacios(doc, vacios);
                            string msg = "Este dibujo no acepta los estilos de etiqueta de la plantilla (" + string.Join(", ", vacios) + ").\n\n" +
                                         "La coleccion de estilos de Civil 3D del dibujo esta danada. Rehaga el plano desde " +
                                         "SINCO SAC.dwt (receta sinco_rehacer_plano del MCP) y vuelva a correr GRILLA.\n" +
                                         "Las lineas de la grilla se dibujan igual; las etiquetas quedan con el estilo Standard.";
                            doc.Editor.WriteMessage("\nGRILLA: " + msg.Replace("\n", " "));
                            System.Windows.Forms.MessageBox.Show(msg, "GRILLA - estilos", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
                        }
                    }
                }
            }
            catch (System.Exception ex) { doc.Editor.WriteMessage("\nGRILLA: no se pudieron importar estilos (" + ex.Message + ")."); }
        }

        // estilos que quedaron sin los componentes de la plantilla (copias vacias de Standard)
        static int Componentes(Database db, ObjectId estilo)
        {
            if (estilo.IsNull) return -1;
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var st = (LabelStyle)tr.GetObject(estilo, OpenMode.ForRead);
                int n = 0;
                foreach (ObjectId c in st.GetComponents(LabelStyleComponentType.Text))
                    n += ((LabelStyleTextComponent)tr.GetObject(c, OpenMode.ForRead)).Name.StartsWith("COORDENADAS", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                foreach (ObjectId c in st.GetComponents(LabelStyleComponentType.Block)) n++;
                return n;
            }
        }

        static ObjectId EstiloEn(Database db, int tipo, string nombre)
        {
            var cd = CivilDocument.GetCivilDocument(db);
            var col = tipo == 0 ? cd.Styles.LabelStyles.GeneralLineLabelStyles : cd.Styles.LabelStyles.GeneralNoteLabelStyles;
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                foreach (ObjectId id in col)
                    if (string.Equals(((LabelStyle)tr.GetObject(id, OpenMode.ForRead)).Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
            return ObjectId.Null;
        }

        static List<string> EstilosVacios(Document doc, Ajustes aj, Database src, List<Tuple<int, string>> faltan)
        {
            var l = new List<string>();
            foreach (var f in faltan)
            {
                int esperado = Componentes(src, EstiloEn(src, f.Item1, f.Item2));
                int obtenido = Componentes(doc.Database, EstiloEn(doc.Database, f.Item1, f.Item2));
                if (esperado > 0 && obtenido < esperado) l.Add(f.Item2);
            }
            return l;
        }

        static void QuitarEstilosVacios(Document doc, List<string> nombres)
        {
            var civ = CivilApplication.ActiveDocument;
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (var n in nombres)
                    {
                        var col = civ.Styles.LabelStyles.GeneralLineLabelStyles;
                        if (!col.Contains(n)) col = civ.Styles.LabelStyles.GeneralNoteLabelStyles;
                        try { if (col.Contains(n)) col.Remove(n); } catch { }
                    }
                    tr.Commit();
                }
            }
            catch { }
        }

        // ---------- capa
        static ObjectId CapaBase(Document doc, Transaction tr, string nombre, string plantilla)
        {
            var db = doc.Database;
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(nombre)) return lt[nombre];
            // copia de la plantilla
            if (File.Exists(plantilla))
            {
                try
                {
                    using (var src = new Database(false, true))
                    {
                        src.ReadDwgFile(plantilla, FileOpenMode.OpenForReadAndAllShare, true, "");
                        ObjectId lid = ObjectId.Null;
                        using (var t2 = src.TransactionManager.StartOpenCloseTransaction())
                        {
                            var slt = (LayerTable)t2.GetObject(src.LayerTableId, OpenMode.ForRead);
                            if (slt.Has(nombre)) lid = slt[nombre];
                        }
                        if (!lid.IsNull)
                        {
                            var map = new IdMapping();
                            src.WblockCloneObjects(new ObjectIdCollection(new[] { lid }), db.LayerTableId, map, DuplicateRecordCloning.Ignore, false);
                            lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                            if (lt.Has(nombre)) return lt[nombre];
                        }
                    }
                }
                catch { }
            }
            // creada con los valores de la plantilla SINCO
            lt.UpgradeOpen();
            var l = new LayerTableRecord
            {
                Name = nombre,
                Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 253),
                LineWeight = LineWeight.LineWeight005
            };
            var id = lt.Add(l); tr.AddNewlyCreatedDBObject(l, true);
            return id;
        }

        static int ObjetosEnCapa(Editor ed, string capa)
        {
            var psr = ed.SelectAll(new SelectionFilter(new[] { new TypedValue((int)DxfCode.LayerName, capa) }));
            return psr.Status == PromptStatus.OK ? psr.Value.Count : 0;
        }

        // devuelve la capa a usar (la base o una copia nueva)
        static string ResolverCapa(Document doc, Ajustes aj, out bool cancelado, out bool esNueva)
        {
            cancelado = false; esNueva = false;
            string nombre = aj.Capa;
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                CapaBase(doc, tr, nombre, aj.Plantilla);
                tr.Commit();
            }
            int n = ObjetosEnCapa(doc.Editor, nombre);
            if (n == 0) return nombre;
            // la capa tiene objetos de otra grilla u otro dibujo
            string nueva = SiguienteCopia(doc.Database, nombre);
            var r = RespuestaCapaPrueba ?? System.Windows.Forms.MessageBox.Show(
                $"La capa {nombre} ya tiene {n} objeto(s).\n\n" +
                $"Si: crear la capa {nueva} para esta grilla (podra congelarla por viewport).\n" +
                $"No: dibujar en la misma capa {nombre}.",
                "GRILLA - capa en uso", System.Windows.Forms.MessageBoxButtons.YesNoCancel, System.Windows.Forms.MessageBoxIcon.Question);
            if (r == System.Windows.Forms.DialogResult.Cancel) { cancelado = true; return null; }
            if (r == System.Windows.Forms.DialogResult.No) return nombre;
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForWrite);
                var b = (LayerTableRecord)tr.GetObject(lt[nombre], OpenMode.ForRead);
                var l = new LayerTableRecord
                {
                    Name = nueva, Color = b.Color, LineWeight = b.LineWeight, LinetypeObjectId = b.LinetypeObjectId,
                    IsPlottable = b.IsPlottable
                };
                lt.Add(l); tr.AddNewlyCreatedDBObject(l, true);
                try { l.Transparency = b.Transparency; } catch { }
                if (!doc.Database.PlotStyleMode) { try { l.PlotStyleNameId = b.PlotStyleNameId; } catch { } }   // solo con estilos STB
                tr.Commit();
            }
            esNueva = true;
            return nueva;
        }

        static string SiguienteCopia(Database db, string nombre)
        {
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                for (int i = 2; i < 100; i++) { string s = nombre + "_" + i.ToString("00"); if (!lt.Has(s)) return s; }
            }
            return nombre + "_" + DateTime.Now.ToString("HHmmss");
        }

        static ObjectId TipoLinea(Database db, Transaction tr, int i)
        {
            string n = Comandos.TiposLinea[Math.Max(0, Math.Min(2, i))];
            var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (!ltt.Has(n)) { try { db.LoadLineTypeFile(n, "acadiso.lin"); } catch { } }
            ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            return ltt.Has(n) ? ltt[n] : ltt["Continuous"];
        }

        static void RegApp(Database db, Transaction tr)
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(Comandos.App)) return;
            rat.UpgradeOpen();
            var r = new RegAppTableRecord { Name = Comandos.App };
            rat.Add(r); tr.AddNewlyCreatedDBObject(r, true);
        }

        static void Marcar(Entity e, string grupo)
        {
            e.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, Comandos.App),
                                       new TypedValue((int)DxfCode.ExtendedDataAsciiString, grupo));
        }

        static string GrupoDe(Entity e)
        {
            var rb = e.GetXDataForApplication(Comandos.App);
            if (rb == null) return null;
            foreach (var tv in rb) if (tv.TypeCode == (int)DxfCode.ExtendedDataAsciiString) return (string)tv.Value;
            return null;
        }


        // ---------- limpieza de grillas existentes
        static bool Comodin(string texto, string patrones)
        {
            foreach (var p0 in patrones.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var rx = "^" + System.Text.RegularExpressions.Regex.Escape(p0.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                if (System.Text.RegularExpressions.Regex.IsMatch(texto, rx, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;
            }
            return false;
        }

        static readonly System.Text.RegularExpressions.Regex RxCoord =
            new System.Text.RegularExpressions.Regex(@"^\s*(N|E|NORTE|ESTE)\s*[=:]?\s*\d{1,3}([',.\s]?\d{3})*(\.\d+)?\s*(m)?\s*$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static Point2d Centro(Extents3d e) => new Point2d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2);

        // espacio papel: malla y textos de coordenadas dentro del area del viewport
        static int LimpiarPapel(Transaction tr, Viewport vp, Ajustes aj, List<Point2d> polPapel)
        {
            int n = 0;
            var btr = (BlockTableRecord)tr.GetObject(vp.OwnerId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e == null || e is Viewport || id == vp.NonRectClipEntityId) continue;
                bool borrar = false;
                if (e is Line l0 && l0.Length < 0.01 && Comodin(e.Layer, aj.CapasGrillaExistente))
                {
                    if (Dentro(new Point2d(l0.StartPoint.X, l0.StartPoint.Y), polPapel) || CercaDelBorde(l0.StartPoint, polPapel, 1.0))
                    { e.UpgradeOpen(); e.Erase(); n++; }
                    continue;
                }
                Extents3d g; try { g = e.GeometricExtents; } catch { continue; }
                if ((e is Line || e is Polyline) && Comodin(e.Layer, aj.CapasGrillaExistente))
                {
                    if (e is Line ln)
                        borrar = Dentro(new Point2d((ln.StartPoint.X + ln.EndPoint.X) / 2, (ln.StartPoint.Y + ln.EndPoint.Y) / 2), polPapel)
                              || (ln.Length < 0.01 && CercaDelBorde(ln.StartPoint, polPapel, 1.0));
                    else borrar = Dentro(Centro(g), polPapel);
                }
                else if (e is MText mt) borrar = RxCoord.IsMatch(mt.Text) && Dentro(Centro(g), polPapel);
                else if (e is DBText dt) borrar = RxCoord.IsMatch(dt.TextString) && Dentro(Centro(g), polPapel);
                if (borrar) { e.UpgradeOpen(); e.Erase(); n++; }
            }
            return n;
        }

        static bool CercaDelBorde(Point3d p, List<Point2d> pol, double tol)
        {
            for (int i = 0; i < pol.Count; i++)
            {
                var a = pol[i]; var b = pol[(i + 1) % pol.Count];
                var ab = b - a; double L2 = ab.DotProduct(ab);
                double t = L2 < 1e-12 ? 0 : Math.Max(0, Math.Min(1, (new Point2d(p.X, p.Y) - a).DotProduct(ab) / L2));
                if ((a + ab * t).GetDistanceTo(new Point2d(p.X, p.Y)) <= tol) return true;
            }
            return false;
        }

        // modelo: lineas y etiquetas de grillas que no son de esta rutina, dentro del contorno
        static int LimpiarModelo(Transaction tr, Database db, Ajustes aj, List<Point2d> polModelo)
        {
            int n = 0;
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            string pat = aj.CapasGrillaExistente + "," + aj.Capa + "," + aj.Capa + "_??";
            var borrar = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e == null || !Comodin(e.Layer, pat)) continue;
                if (GrupoDe(e) != null) continue;                    // grillas de esta rutina: se respetan
                if (!(e is Line || e is Polyline || e is CivDb.Label || e is MText || e is DBText)) continue;
                Extents3d g; try { g = e.GeometricExtents; } catch { continue; }
                if (Dentro(Centro(g), polModelo)) borrar.Add(id);
            }
            foreach (var id in borrar.OrderBy(i => i.ObjectClass.DxfName == "LINE" ? 1 : 0))
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForWrite, true);
                if (!e.IsErased) { e.Erase(); n++; }
            }
            return n;
        }

        static List<Point2d> PoligonoPapel(Transaction tr, Viewport vp)
        {
            if (vp.NonRectClipOn && !vp.NonRectClipEntityId.IsNull)
                return Muestreo((Curve)tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead));
            double w = vp.Width / 2, h = vp.Height / 2; var c = vp.CenterPoint;
            return new List<Point2d> { new Point2d(c.X - w, c.Y - h), new Point2d(c.X + w, c.Y - h), new Point2d(c.X + w, c.Y + h), new Point2d(c.X - w, c.Y + h) };
        }

        // en este viewport congela las demas capas de grilla (base y copias)
        static void CongelarOtrasCapasEnEsteViewport(Database db, Transaction tr, Viewport vp, string capaBase, string capaActual)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ids = new ObjectIdCollection();
            foreach (ObjectId id in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!string.Equals(l.Name, capaActual, StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(l.Name, capaBase, StringComparison.OrdinalIgnoreCase) || Comodin(l.Name, capaBase + "_??")))
                    ids.Add(id);
            }
            if (ids.Count == 0) return;
            vp.UpgradeOpen();
            vp.FreezeLayersInViewport(ids.GetEnumerator());
        }

        // ---------- transformacion espacio papel -> modelo de un viewport
        public static Matrix3d PapelAModelo(Viewport vp)
        {
            Matrix3d dcs2wcs = Matrix3d.Rotation(-vp.TwistAngle, vp.ViewDirection, vp.ViewTarget)
                             * Matrix3d.Displacement(vp.ViewTarget - Point3d.Origin)
                             * Matrix3d.PlaneToWorld(vp.ViewDirection);
            Matrix3d dcs2psdcs = Matrix3d.Scaling(vp.CustomScale, vp.CenterPoint)
                               * Matrix3d.Displacement(vp.CenterPoint - new Point3d(vp.ViewCenter.X, vp.ViewCenter.Y, 0));
            return dcs2wcs * dcs2psdcs.Inverse();
        }

        static Curve ContornoEnModelo(Transaction tr, Viewport vp)
        {
            var m = PapelAModelo(vp);
            Curve c;
            if (vp.NonRectClipOn && !vp.NonRectClipEntityId.IsNull)
            {
                var src = (Entity)tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead);
                c = (Curve)src.GetTransformedCopy(m);
            }
            else
            {
                double w = vp.Width / 2, h = vp.Height / 2; var cp = vp.CenterPoint;
                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(cp.X - w, cp.Y - h), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(cp.X + w, cp.Y - h), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(cp.X + w, cp.Y + h), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(cp.X - w, cp.Y + h), 0, 0, 0);
                pl.Closed = true;
                pl.TransformBy(m); c = pl;
            }
            return c;
        }

        // ---------- poligono de muestreo para la prueba de punto interior
        static List<Point2d> Muestreo(Curve c)
        {
            var l = new List<Point2d>();
            double len = c.GetDistanceAtParameter(c.EndParam);
            int n = 720;
            for (int i = 0; i < n; i++) { var p = c.GetPointAtDist(len * i / n); l.Add(new Point2d(p.X, p.Y)); }
            return l;
        }

        static bool Dentro(Point2d p, List<Point2d> pol)
        {
            bool c = false;
            for (int i = 0, j = pol.Count - 1; i < pol.Count; j = i++)
            {
                var a = pol[i]; var b = pol[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) c = !c;
            }
            return c;
        }

        // ---------- grilla dentro de un contorno del modelo
        static int Dibujar(Document doc, Transaction tr, Curve contorno, double iv, Ajustes aj, string capa, string grupo, bool dibujarContorno)
        {
            var db = doc.Database;
            var civ = CivilApplication.ActiveDocument;
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            var ltId = TipoLinea(db, tr, aj.TipoLinea);
            var stN = Estilo(civ.Styles.LabelStyles.GeneralLineLabelStyles, aj.EstiloNorte);
            var stE = Estilo(civ.Styles.LabelStyles.GeneralLineLabelStyles, aj.EstiloEste);
            if (stN.IsNull || stE.IsNull) doc.Editor.WriteMessage("\nGRILLA: no se encontro el estilo de etiqueta; se usa Standard.");
            RegApp(db, tr);

            var ext = contorno.GeometricExtents;
            var pol = Muestreo(contorno);
            int n = 0;
            var lineas = new List<Tuple<ObjectId, bool>>();

            for (int eje = 0; eje < 2; eje++)            // 0 = Norte (lineas horizontales), 1 = Este
            {
                double min = eje == 0 ? ext.MinPoint.Y : ext.MinPoint.X;
                double max = eje == 0 ? ext.MaxPoint.Y : ext.MaxPoint.X;
                double tol = iv * 1e-6;
                for (double v = Math.Ceiling(min / iv) * iv; v <= max - tol; v += iv)
                {
                    if (v <= min + tol) continue;     // linea sobre el borde del contorno: no se dibuja
                    Point3d a = eje == 0 ? new Point3d(ext.MinPoint.X - iv, v, 0) : new Point3d(v, ext.MinPoint.Y - iv, 0);
                    Point3d b = eje == 0 ? new Point3d(ext.MaxPoint.X + iv, v, 0) : new Point3d(v, ext.MaxPoint.Y + iv, 0);
                    var guia = new Line(a, b);
                    var pts = new Point3dCollection();
                    guia.IntersectWith(contorno, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                    var ord = pts.Cast<Point3d>().OrderBy(p => p.DistanceTo(a)).ToList();
                    var lim = new List<Point3d>();
                    foreach (var p in ord) if (lim.Count == 0 || lim[lim.Count - 1].DistanceTo(p) > 1e-6) lim.Add(p);
                    for (int k = 0; k + 1 < lim.Count; k++)
                    {
                        var p0 = lim[k]; var p1 = lim[k + 1];
                        var mid = new Point2d((p0.X + p1.X) / 2, (p0.Y + p1.Y) / 2);
                        if (p0.DistanceTo(p1) < 1e-6 || !Dentro(mid, pol)) continue;
                        var ln = new Line(p0, p1) { Layer = capa, LinetypeId = ltId };
                        ms.AppendEntity(ln); tr.AddNewlyCreatedDBObject(ln, true);
                        Marcar(ln, grupo);
                        lineas.Add(Tuple.Create(ln.ObjectId, eje == 0));
                        n++;
                    }
                    guia.Dispose();
                }
            }

            if (dibujarContorno)
            {
                var c2 = (Curve)contorno.Clone();
                c2.Layer = capa;
                ms.AppendEntity(c2); tr.AddNewlyCreatedDBObject(c2, true);
                Marcar(c2, grupo);
            }

            // etiquetas Civil 3D (Single Segment) con los estilos de la plantilla
            foreach (var t in lineas)
            {
                var st = t.Item2 ? stN : stE;
                ObjectId lid = GeneralSegmentLabel.Create(t.Item1, 0.5);
                var lb = (Entity)tr.GetObject(lid, OpenMode.ForWrite);
                if (!st.IsNull) ((CivDb.Label)lb).StyleId = st;
                lb.Layer = capa;
                Marcar(lb, grupo);
            }
            return n;
        }

        static void BorrarGrupo(Database db, Transaction tr, string grupo)
        {
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            var borrar = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e != null && GrupoDe(e) == grupo) borrar.Add(id);
            }
            // primero etiquetas, luego lineas y contorno
            foreach (var id in borrar.OrderBy(i => i.ObjectClass.DxfName.Contains("LINE") ? 1 : 0))
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForWrite, true);
                if (!e.IsErased) e.Erase();
            }
        }

        // ---------- Grilla en Layout (se dibuja en el modelo)
        public static void GrillaDesdeViewport(Document doc, ObjectId vpId, Ajustes aj)
        {
            var db = doc.Database; var ed = doc.Editor;
            ImportarEstilosSiFaltan(doc, aj);
            string grupo; int quitadosP = 0, quitadosM = 0;
            // 1) borra su propia grilla anterior y las grillas ajenas del area
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var vp = (Viewport)tr.GetObject(vpId, OpenMode.ForRead);
                grupo = "VP:" + vp.Handle;
                BorrarGrupo(db, tr, grupo);
                if (aj.EliminarExistentes)
                {
                    quitadosP = LimpiarPapel(tr, vp, aj, PoligonoPapel(tr, vp));
                    using (var c = ContornoEnModelo(tr, vp)) quitadosM = LimpiarModelo(tr, db, aj, Muestreo(c));
                }
                tr.Commit();
            }
            // 2) capa (solo pregunta si quedan objetos de otras grillas)
            string capa = ResolverCapa(doc, aj, out bool cancel, out bool nueva);
            if (cancel) return;
            // 3) dibuja
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var vp = (Viewport)tr.GetObject(vpId, OpenMode.ForRead);
                double iv = aj.IntervaloEnPapel ? Math.Max(1, Math.Round(aj.IntervaloCm * 10.0 / vp.CustomScale)) : aj.IntervaloM;
                var cont = ContornoEnModelo(tr, vp);
                int n = Dibujar(doc, tr, cont, iv, aj, capa, grupo, aj.DibujarContorno);
                cont.Dispose();
                if (aj.CongelarEnOtros)
                {
                    if (nueva) CongelarEnOtrosViewports(db, tr, capa, vpId);
                    CongelarOtrasCapasEnEsteViewport(db, tr, vp, aj.Capa, capa);
                }
                tr.Commit();
                ed.WriteMessage($"\nGRILLA: {n} lineas cada {iv:0.###} m en la capa {capa} (modelo).");
                if (quitadosP + quitadosM > 0)
                    ed.WriteMessage($"\nGRILLA: se quitaron {quitadosP} objeto(s) de grilla en el papel y {quitadosM} en el modelo.");
            }
            ed.Regen();
        }

        static void CongelarEnOtrosViewports(Database db, Transaction tr, string capa, ObjectId vpExcepto)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ids = new ObjectIdCollection(new[] { lt[capa] });
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry de in dic)
            {
                var lay = (Layout)tr.GetObject(de.Value, OpenMode.ForRead);
                if (lay.ModelType) continue;
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead);
                foreach (ObjectId id in btr)
                {
                    if (id.ObjectClass.DxfName != "VIEWPORT" || id == vpExcepto) continue;
                    var vp = (Viewport)tr.GetObject(id, OpenMode.ForWrite);
                    if (vp.Number == 1) continue;
                    vp.FreezeLayersInViewport(ids.GetEnumerator());
                }
            }
        }

        // ---------- Grilla en Model
        public static void GrillaEnModel(Document doc, Ajustes aj)
        {
            var db = doc.Database; var ed = doc.Editor;
            ImportarEstilosSiFaltan(doc, aj);
            if (!db.TileMode) db.TileMode = true;
            Curve cont = null; ObjectId existente = ObjectId.Null; string grupo;
            if (aj.ModelDosPuntos)
            {
                var p1 = ed.GetPoint("\nPrimera esquina: "); if (p1.Status != PromptStatus.OK) return;
                var p2 = ed.GetCorner("\nSegunda esquina: ", p1.Value); if (p2.Status != PromptStatus.OK) return;
                var a = p1.Value; var b = p2.Value;
                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(Math.Max(a.X, b.X), Math.Min(a.Y, b.Y)), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(Math.Min(a.X, b.X), Math.Max(a.Y, b.Y)), 0, 0, 0);
                pl.Closed = true; cont = pl;
                grupo = "MODEL:" + DateTime.Now.ToString("yyyyMMddHHmmss");
            }
            else
            {
                var peo = new PromptEntityOptions("\nSeleccione polilinea, circulo, elipse o spline cerrado: ");
                peo.SetRejectMessage("\nObjeto no valido.");
                peo.AddAllowedClass(typeof(Polyline), false); peo.AddAllowedClass(typeof(Polyline2d), false);
                peo.AddAllowedClass(typeof(Circle), false); peo.AddAllowedClass(typeof(Ellipse), false); peo.AddAllowedClass(typeof(Spline), false);
                var per = ed.GetEntity(peo); if (per.Status != PromptStatus.OK) return;
                existente = per.ObjectId;
                grupo = "MODEL:" + per.ObjectId.Handle;
            }
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                BorrarGrupo(db, tr, grupo);      // si se repite sobre la misma zona, se reemplaza
                tr.Commit();
            }
            string capa = ResolverCapa(doc, aj, out bool cancel, out bool nueva);
            if (cancel) { cont?.Dispose(); return; }
            FijarEscalaAnotacion(db, aj.ModelEscala);
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                if (cont == null) cont = (Curve)((Entity)tr.GetObject(existente, OpenMode.ForRead)).Clone();
                int n = Dibujar(doc, tr, cont, aj.ModelIntervaloM, aj, capa, grupo, aj.ModelDosPuntos);
                cont.Dispose();
                tr.Commit();
                ed.WriteMessage($"\nGRILLA: {n} lineas cada {aj.ModelIntervaloM:0.###} m en la capa {capa}.");
            }
        }

        // escala de anotacion del modelo 1:N (dibujo en metros, papel en mm)
        static void FijarEscalaAnotacion(Database db, double n)
        {
            if (n <= 0) return;
            try
            {
                var occ = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
                AnnotationScale elegida = null;
                foreach (ObjectContext oc in occ)
                {
                    var a = oc as AnnotationScale;
                    if (a != null && a.PaperUnits > 0 && Math.Abs(a.DrawingUnits / a.PaperUnits - n / 1000.0) < 1e-9) { elegida = a; break; }
                }
                if (elegida == null)
                {
                    elegida = new AnnotationScale { Name = "1:" + Math.Round(n), PaperUnits = 1, DrawingUnits = n / 1000.0 };
                    occ.AddContext(elegida);
                    elegida = (AnnotationScale)occ.GetContext("1:" + Math.Round(n));
                }
                db.Cannoscale = elegida;
            }
            catch { }
        }

        // ---------- Norte como etiqueta de nota (modelo)
        public static void InsertarNorte(Document doc, Ajustes aj, ObjectId vpId)
        {
            var db = doc.Database; var ed = doc.Editor;
            var civ = CivilApplication.ActiveDocument;
            var st = Estilo(civ.Styles.LabelStyles.GeneralNoteLabelStyles, aj.EstiloNotaNorte);
            if (st.IsNull) { ed.WriteMessage($"\nNo existe el estilo de nota {aj.EstiloNotaNorte}."); return; }
            RedefinirBloquesDelEstilo(doc, st, aj.Plantilla);
            if (!db.TileMode) db.TileMode = true;
            var pr = ed.GetPoint("\nPunto de insercion del norte (modelo): ");
            if (pr.Status != PromptStatus.OK) return;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var id = NoteLabel.Create(db, pr.Value.TransformBy(ed.CurrentUserCoordinateSystem));
                var lb = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                ((CivDb.Label)lb).StyleId = st;
                ((CivDb.Label)lb).AnchorMarkerStyleId = ObjectId.Null;   // sin circulo de anclaje
                tr.Commit();
            }
            ed.WriteMessage("\nGRILLA: norte insertado como etiqueta de nota.");
        }

        // el bloque del norte se toma siempre de la plantilla (los planos de terceros
        // pueden traer un bloque con el mismo nombre y otro dibujo)
        static void RedefinirBloquesDelEstilo(Document doc, ObjectId estiloId, string plantilla)
        {
            if (!File.Exists(plantilla)) return;
            var nombres = new List<string>();
            using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                var st = (LabelStyle)tr.GetObject(estiloId, OpenMode.ForRead);
                foreach (ObjectId c in st.GetComponents(LabelStyleComponentType.Block))
                {
                    var bc = (LabelStyleBlockComponent)tr.GetObject(c, OpenMode.ForRead);
                    if (!string.IsNullOrEmpty(bc.Block.BlockName.Value)) nombres.Add(bc.Block.BlockName.Value);
                }
            }
            if (nombres.Count == 0) return;
            try
            {
                using (var src = new Database(false, true))
                {
                    src.ReadDwgFile(plantilla, FileOpenMode.OpenForReadAndAllShare, true, "");
                    var ids = new ObjectIdCollection();
                    using (var t2 = src.TransactionManager.StartOpenCloseTransaction())
                    {
                        var bt = (BlockTable)t2.GetObject(src.BlockTableId, OpenMode.ForRead);
                        foreach (var n in nombres) if (bt.Has(n)) ids.Add(bt[n]);
                    }
                    if (ids.Count == 0) return;
                    using (doc.LockDocument())
                        src.WblockCloneObjects(ids, doc.Database.BlockTableId, new IdMapping(), DuplicateRecordCloning.Replace, false);
                }
            }
            catch (System.Exception ex) { doc.Editor.WriteMessage("\nGRILLA: no se pudo actualizar el bloque del norte (" + ex.Message + ")."); }
        }

        // ---------- borrar una grilla
        public static void BorrarGrillaInteractivo(Document doc)
        {
            var ed = doc.Editor; var db = doc.Database;
            var per = ed.GetEntity("\nSeleccione una linea, etiqueta o contorno de la grilla a borrar: ");
            if (per.Status != PromptStatus.OK) return;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(per.ObjectId, OpenMode.ForRead);
                string g = GrupoDe(e);
                if (g == null) { ed.WriteMessage("\nEse objeto no pertenece a una grilla."); return; }
                BorrarGrupo(db, tr, g);
                tr.Commit();
                ed.WriteMessage("\nGRILLA: grilla borrada (" + g + ").");
            }
        }
    }
}
