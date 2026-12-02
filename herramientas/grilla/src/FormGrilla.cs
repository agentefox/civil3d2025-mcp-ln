// Ventana de GRILLA SINCO (WinForms, sin disenador)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GrillaSinco
{
    public class FormGrilla : Form
    {
        // version tomada del ensamblado (<Version> del .csproj): cambiarla solo ahi
        public static readonly string Version = typeof(FormGrilla).Assembly.GetName().Version.ToString(3);

        public Accion Resultado = Accion.Cancelar;
        readonly Ajustes aj;
        readonly double escalaVp;

        TabControl tabs;
        RadioButton rbPapel, rbModelo, rbDosPuntos, rbObjeto;
        TextBox txCm, txM, txModelM, txEscala;
        ComboBox cbLinea, cbCapa, cbNorte, cbEste, cbNota;
        CheckBox chContorno, chCongelar, chLimpiar;
        Label lbInfo;

        static readonly Color Azul = Color.FromArgb(0, 112, 192);
        static readonly Color Amarillo = Color.FromArgb(255, 192, 0);

        public FormGrilla(Ajustes a, string info, double escala, List<string> estLinea, List<string> estNota, List<string> capas)
        {
            aj = a; escalaVp = escala;
            Text = "GRILLA - Coordenadas SINCO v" + Version;
            Font = new Font("Century Gothic", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(500, 612);

            // banda SINCO
            var banda = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Azul };
            var franja = new Panel { Dock = DockStyle.Bottom, Height = 5, BackColor = Amarillo };
            banda.Controls.Add(franja);
            banda.Controls.Add(new Label { Text = "GRILLA DE COORDENADAS  v" + Version, ForeColor = Color.White, Font = new Font("Century Gothic", 11f, FontStyle.Bold), AutoSize = true, Location = new Point(10, 6) });
            Controls.Add(banda);

            tabs = new TabControl { Location = new Point(8, 42), Size = new Size(484, 348) };
            Controls.Add(tabs);

            // ---------------- pestana Layout
            var tL = new TabPage("Grilla en Layout");
            var gVp = Grupo("Viewport", 8, 8, 460, 74);
            var bSel = Boton("Seleccionar viewport  <", 12, 22, 200);
            bSel.Click += (s, e) => Cerrar(Accion.SeleccionarViewport);
            lbInfo = new Label { Text = info, Location = new Point(12, 50), Size = new Size(440, 18), ForeColor = Azul };
            gVp.Controls.AddRange(new Control[] { bSel, lbInfo });

            var gIv = Grupo("Lineas e intervalo de la grilla", 8, 88, 460, 222);
            rbPapel = new RadioButton { Text = "Intervalo en el papel (cm):", Location = new Point(12, 24), AutoSize = true, Checked = aj.IntervaloEnPapel };
            txCm = new TextBox { Location = new Point(230, 22), Width = 70, Text = Num(aj.IntervaloCm) };
            rbModelo = new RadioButton { Text = "Intervalo en el modelo (m):", Location = new Point(12, 52), AutoSize = true, Checked = !aj.IntervaloEnPapel };
            txM = new TextBox { Location = new Point(230, 50), Width = 70, Text = Num(aj.IntervaloM) };
            var lbLin = new Label { Text = "Tipo de linea:", Location = new Point(12, 84), AutoSize = true };
            cbLinea = new ComboBox { Location = new Point(230, 80), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            cbLinea.Items.AddRange(new object[] { "Continua  ______", "Guiones  - - - - - -", "Puntos  . . . . . . ." });
            cbLinea.SelectedIndex = Math.Max(0, Math.Min(2, aj.TipoLinea));
            chContorno = new CheckBox { Text = "Llevar el contorno del viewport al modelo", Location = new Point(12, 114), AutoSize = true, Checked = aj.DibujarContorno };
            chCongelar = new CheckBox { Text = "Congelar por viewport (capa nueva en los otros, capas ajenas en este)", Location = new Point(12, 138), AutoSize = true, Checked = aj.CongelarEnOtros };
            chLimpiar = new CheckBox { Text = "Eliminar grillas existentes en el area del viewport", Location = new Point(12, 162), AutoSize = true, Checked = aj.EliminarExistentes };
            var bDib = Boton("Dibujar grilla", 330, 184, 120);
            bDib.BackColor = Azul; bDib.ForeColor = Color.White;
            bDib.Click += (s, e) => { if (Leer()) Cerrar(Accion.DibujarLayout); };
            gIv.Controls.AddRange(new Control[] { rbPapel, txCm, rbModelo, txM, lbLin, cbLinea, chContorno, chCongelar, chLimpiar, bDib });
            rbPapel.CheckedChanged += (s, e) => Modos();
            txCm.TextChanged += (s, e) => Recalcular();
            tL.Controls.AddRange(new Control[] { gVp, gIv });

            // ---------------- pestana Model
            var tM = new TabPage("Grilla en Model");
            var gZ = Grupo("Zona", 8, 8, 460, 84);
            rbDosPuntos = new RadioButton { Text = "Seleccionar 2 vertices opuestos", Location = new Point(12, 24), AutoSize = true, Checked = aj.ModelDosPuntos };
            rbObjeto = new RadioButton { Text = "Seleccionar objeto (polilinea, circulo, elipse, spline)", Location = new Point(12, 50), AutoSize = true, Checked = !aj.ModelDosPuntos };
            gZ.Controls.AddRange(new Control[] { rbDosPuntos, rbObjeto });
            var gMi = Grupo("Intervalo y escala", 8, 98, 460, 88);
            gMi.Controls.Add(new Label { Text = "Intervalo de la grilla (m):", Location = new Point(12, 26), AutoSize = true });
            txModelM = new TextBox { Location = new Point(230, 22), Width = 70, Text = Num(aj.ModelIntervaloM) };
            gMi.Controls.Add(txModelM);
            gMi.Controls.Add(new Label { Text = "Escala de anotacion 1:", Location = new Point(12, 56), AutoSize = true });
            txEscala = new TextBox { Location = new Point(230, 52), Width = 70, Text = Num(aj.ModelEscala) };
            gMi.Controls.Add(txEscala);
            gMi.Controls.Add(new Label { Text = "(tamano de las etiquetas en el modelo)", Location = new Point(306, 56), AutoSize = true, ForeColor = Color.DimGray });
            txModelM.TextChanged += (s, e) => { if (Lee(txModelM.Text, out double iv)) txEscala.Text = Num(iv * 10); };
            var bMod = Boton("Seleccionar zona y dibujar  <", 250, 196, 218);
            bMod.BackColor = Azul; bMod.ForeColor = Color.White;
            bMod.Click += (s, e) => { if (Leer()) Cerrar(Accion.DibujarModel); };
            tM.Controls.AddRange(new Control[] { gZ, gMi, bMod });

            // ---------------- pestana Utilitarios
            var tU = new TabPage("Utilitarios");
            var gN = Grupo("Simbolo norte (etiqueta de nota en el modelo)", 8, 8, 460, 92);
            gN.Controls.Add(new Label { Text = "Estilo de nota:", Location = new Point(12, 28), AutoSize = true });
            cbNota = Combo(estNota, aj.EstiloNotaNorte, 130, 24, 200);
            var bNor = Boton("Insertar norte  <", 130, 56, 200);
            bNor.Click += (s, e) => { if (Leer()) Cerrar(Accion.Norte); };
            gN.Controls.AddRange(new Control[] { cbNota, bNor });
            var gB = Grupo("Grilla existente", 8, 106, 460, 60);
            var bBor = Boton("Borrar una grilla  <", 130, 22, 200);
            bBor.Click += (s, e) => Cerrar(Accion.Borrar);
            gB.Controls.Add(bBor);
            var cred = new Label
            {
                Text = "GRILLA v" + Version + " - Ing. Leonard Natividad - SINCO Geotechnical S.A.C. - 2026\nIdea original: GRILLA (VBA) de Walter Huatuco Lopez, Peru 2017",
                Location = new Point(12, 190), Size = new Size(450, 40), ForeColor = Color.DimGray
            };
            tU.Controls.AddRange(new Control[] { gN, gB, cred });

            tabs.TabPages.AddRange(new[] { tL, tM, tU });
            tabs.SelectedIndex = Math.Max(0, Math.Min(2, aj.Pestana));

            // ---------------- capa y estilos (comun)
            var gC = Grupo("Capa y estilos de etiqueta (plantilla SINCO)", 8, 396, 484, 170);
            gC.Controls.Add(new Label { Text = "Capa:", Location = new Point(12, 28), AutoSize = true });
            cbCapa = new ComboBox { Location = new Point(150, 24), Width = 310, DropDownStyle = ComboBoxStyle.DropDown };
            foreach (var c in capas) cbCapa.Items.Add(c);
            cbCapa.Text = aj.Capa;
            gC.Controls.Add(cbCapa);
            gC.Controls.Add(new Label { Text = "Etiqueta Norte:", Location = new Point(12, 62), AutoSize = true });
            cbNorte = Combo(estLinea, aj.EstiloNorte, 150, 58, 310);
            gC.Controls.Add(new Label { Text = "Etiqueta Este:", Location = new Point(12, 96), AutoSize = true });
            cbEste = Combo(estLinea, aj.EstiloEste, 150, 92, 310);
            gC.Controls.Add(new Label { Text = "Si la capa ya tiene objetos, se ofrece crear una copia (_02, _03...).", Location = new Point(12, 130), Size = new Size(460, 30), ForeColor = Color.DimGray });
            gC.Controls.AddRange(new Control[] { cbNorte, cbEste });
            Controls.Add(gC);

            var bCan = Boton("Cerrar", 392, 574, 100);
            bCan.Click += (s, e) => Cerrar(Accion.Cancelar);
            Controls.Add(bCan);
            CancelButton = bCan;

            Modos();
            Recalcular();
        }

        GroupBox Grupo(string t, int x, int y, int w, int h) =>
            new GroupBox { Text = t, Location = new Point(x, y), Size = new Size(w, h), ForeColor = Azul };

        Button Boton(string t, int x, int y, int w) =>
            new Button { Text = t, Location = new Point(x, y), Size = new Size(w, 28), FlatStyle = FlatStyle.Flat, ForeColor = Color.Black };

        ComboBox Combo(List<string> items, string sel, int x, int y, int w)
        {
            var c = new ComboBox { Location = new Point(x, y), Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var i in items) c.Items.Add(i);
            int k = items.FindIndex(i => string.Equals(i, sel, StringComparison.OrdinalIgnoreCase));
            if (k >= 0) c.SelectedIndex = k; else if (c.Items.Count > 0) c.SelectedIndex = 0;
            return c;
        }

        static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static bool Lee(string s, out double v) => double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0;

        void Modos()
        {
            txCm.Enabled = rbPapel.Checked;
            txM.Enabled = !rbPapel.Checked;
            Recalcular();
        }

        void Recalcular()
        {
            if (rbPapel.Checked && escalaVp > 0 && Lee(txCm.Text, out double cm))
                txM.Text = Num(Math.Max(1, Math.Round(cm * 10.0 / escalaVp)));
        }

        bool Leer()
        {
            if (!Lee(txCm.Text, out double cm) || !Lee(txM.Text, out double m) || !Lee(txModelM.Text, out double mm) || !Lee(txEscala.Text, out double esc))
            {
                MessageBox.Show("Revise los intervalos: deben ser numeros mayores que cero.", "GRILLA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (string.IsNullOrWhiteSpace(cbCapa.Text)) { MessageBox.Show("Indique la capa.", "GRILLA"); return false; }
            aj.IntervaloEnPapel = rbPapel.Checked; aj.IntervaloCm = cm; aj.IntervaloM = m; aj.ModelIntervaloM = mm; aj.ModelEscala = esc;
            aj.TipoLinea = cbLinea.SelectedIndex; aj.DibujarContorno = chContorno.Checked; aj.CongelarEnOtros = chCongelar.Checked; aj.EliminarExistentes = chLimpiar.Checked;
            aj.Capa = cbCapa.Text.Trim();
            if (cbNorte.SelectedItem != null) aj.EstiloNorte = (string)cbNorte.SelectedItem;
            if (cbEste.SelectedItem != null) aj.EstiloEste = (string)cbEste.SelectedItem;
            if (cbNota.SelectedItem != null) aj.EstiloNotaNorte = (string)cbNota.SelectedItem;
            aj.ModelDosPuntos = rbDosPuntos.Checked;
            return true;
        }

        void Cerrar(Accion a)
        {
            if (a == Accion.SeleccionarViewport || a == Accion.Borrar) Leer();
            aj.Pestana = tabs.SelectedIndex;
            Resultado = a;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
