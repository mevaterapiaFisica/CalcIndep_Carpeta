using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.ComponentModel;
using System.Collections.ObjectModel;
using Document = MigraDoc.DocumentObjectModel.Document;
using Section = MigraDoc.DocumentObjectModel.Section;
using ParagraphAlignment = MigraDoc.DocumentObjectModel.ParagraphAlignment;
using MColors = MigraDoc.DocumentObjectModel.Colors;
using MigraDoc.Rendering;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Cálculo independiente de fotones 3DC sobre el plan CI. Todo en una ventana: tabla viva de campos (el punto de referencia
    // se cambia por campo o para todos y se recalcula al instante), vista de la apertura con el punto marcado y, al final, el
    // informe PDF + _CI.txt en la carpeta del plan CI. Cálculo en Core.CIFotones (validado contra el set de referencia).
    public class EtapaCI : Window
    {
        public static string Usuario = Environment.UserName; // lo fija Script.cs con el usuario de Eclipse

        class Fila : INotifyPropertyChanged
        {
            public Beam Campo;
            public string Id { get { return Campo.Id; } }
            public string Energia { get { return Campo.EnergyModeDisplayName; } }
            public string UmEclipse { get { return Campo.Meterset.Value.ToString("0.0"); } }
            public List<string> Puntos { get; set; }
            string punto;
            public string Punto { get { return punto; } set { if (punto == value) return; punto = value; Cambio("Punto"); if (AlCambiar != null) AlCambiar(this); } }
            public Action<Fila> AlCambiar;
            public bool Calculable;
            public double? UmIndep, SesgoRel, SesgoAbs, XIso, ZIso, Borde;
            public string Nota { get; set; }
            public Semaforo? Color;
            public string TxtIndep { get { return UmIndep.HasValue ? UmIndep.Value.ToString("0.0") : ""; } }
            public string TxtRel { get { return SesgoRel.HasValue ? SesgoRel.Value.ToString("0.0") : ""; } }
            public string TxtAbs { get { return SesgoAbs.HasValue ? SesgoAbs.Value.ToString("0.0") : ""; } }
            public Brush Pincel { get { return Color == Semaforo.Verde ? Brushes.Green : Color == Semaforo.Amarillo ? Brushes.DarkGoldenrod : Color == Semaforo.Rojo ? Brushes.Red : Brushes.Black; } }
            public event PropertyChangedEventHandler PropertyChanged;
            public void Cambio(string n) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(n)); }
            public void Refrescar() { foreach (var n in new[] { "TxtIndep", "TxtRel", "TxtAbs", "Pincel", "Nota" }) Cambio(n); }
        }

        readonly Patient paciente;
        readonly PlanSetup plan;
        readonly ObservableCollection<Fila> filas = new ObservableCollection<Fila>();
        readonly DataGrid grilla = new DataGrid { AutoGenerateColumns = false, IsReadOnly = false, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column };
        readonly TextBlock estado = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
        readonly TextBlock detalle = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Width = 380 };
        readonly System.Windows.Controls.Image vista = new System.Windows.Controls.Image { Width = 380, Height = 380, Stretch = Stretch.Uniform };
        readonly ComboBox cbTodos = new ComboBox { Width = 160, Margin = new Thickness(6, 0, 0, 0) };
        readonly Button generar = new Button { Content = "Generar informe (PDF + _CI.txt)", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 10, 8, 0), IsEnabled = false };

        public static bool Ejecutar(Patient paciente, PlanSetup clinico, Window owner)
        {
            var candidatos = clinico.Id.Contains("CI") ? new List<PlanSetup> { clinico } : LectorPlan.CandidatosCI(clinico);
            if (candidatos.Count == 0) { MessageBox.Show(owner, "No hay un plan CI en el curso (ID con \"CI\" y los mismos campos).", "Cálculo independiente"); return false; }
            PlanSetup ci = candidatos[0];
            if (candidatos.Count > 1)
            {
                var elegido = new Window { Title = "Plan CI", Width = 300, SizeToContent = SizeToContent.Height, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var lista = new ListBox { ItemsSource = candidatos.Select(p => p.Id).ToList(), SelectedIndex = 0, Margin = new Thickness(8) };
                var ok = new Button { Content = "Aceptar", Margin = new Thickness(8) };
                ok.Click += (s, e) => elegido.DialogResult = true;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "Hay más de un plan CI. Elegir:", Margin = new Thickness(8, 8, 8, 0) });
                sp.Children.Add(lista); sp.Children.Add(ok);
                elegido.Content = sp;
                if (elegido.ShowDialog() != true) return false;
                ci = candidatos[lista.SelectedIndex];
            }
            var w = new EtapaCI(paciente, ci) { Owner = owner }; w.ShowDialog(); return w.hecho;
        }

        bool hecho;
        EtapaCI(Patient paciente, PlanSetup plan)
        {
            this.paciente = paciente; this.plan = plan;
            Title = "Cálculo independiente - " + plan.Id;
            Width = 1180; Height = 640;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            foreach (var b in plan.Beams.Where(b => !b.IsSetupField))
            {
                var f = new Fila { Campo = b, AlCambiar = alCambiarPunto };
                filas.Add(f);
                bool fotones = b.EnergyModeDisplayName.Contains("X") && b.Technique.Id == "STATIC";
                if (!fotones) { f.Puntos = new List<string>(); f.Nota = b.EnergyModeDisplayName.Contains("X") ? "no es 3DC estático: sin CI" : "electrones: CI externo"; continue; }
                var puntos = b.FieldReferencePoints.Where(p => !double.IsNaN(p.RefPointLocation.x)).ToList();
                f.Puntos = puntos.Select(p => p.ReferencePoint.Id).ToList();
                if (puntos.Count == 0) { f.Nota = "sin punto con posición física"; continue; }
                f.Calculable = true;
                f.Punto = (puntos.FirstOrDefault(p => p.IsPrimaryReferencePoint) ?? puntos[0]).ReferencePoint.Id; // dispara el cálculo
            }

            grilla.ItemsSource = filas;
            grilla.Columns.Add(Col("Campo", "Id", true, 110));
            grilla.Columns.Add(Col("Energía", "Energia", true, 60));
            grilla.Columns.Add(Col("UM Eclipse", "UmEclipse", true, 80));
            var combo = new FrameworkElementFactory(typeof(ComboBox));
            combo.SetBinding(ComboBox.ItemsSourceProperty, new Binding("Puntos"));
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding("Punto") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            combo.SetBinding(UIElement.IsEnabledProperty, new Binding("Calculable"));
            grilla.Columns.Add(new DataGridTemplateColumn { Header = "Punto de referencia", Width = 140, CellTemplate = new DataTemplate { VisualTree = combo } });
            grilla.Columns.Add(Col("UM indep", "TxtIndep", true, 75));
            grilla.Columns.Add(Col("Sesgo %", "TxtRel", true, 70, true));
            grilla.Columns.Add(Col("Sesgo cGy", "TxtAbs", true, 75, true));
            grilla.Columns.Add(Col("Observación", "Nota", true, 220));
            grilla.SelectionChanged += (s, e) => Mostrar();

            var izq = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            top.Children.Add(new TextBlock { Text = "Mismo punto en todos los campos:", VerticalAlignment = VerticalAlignment.Center });
            var comunes = filas.Where(f => f.Calculable).Select(f => f.Puntos).Aggregate<IEnumerable<string>, IEnumerable<string>>(null, (a, b) => a == null ? b : a.Intersect(b)) ?? new List<string>();
            cbTodos.ItemsSource = comunes.ToList();
            cbTodos.IsEnabled = comunes.Any(); // sin punto común (p. ej. CI2 en un campo y CI3 en otro) no hay nada que unificar
            cbTodos.SelectionChanged += (s, e) => { var p = cbTodos.SelectedItem as string; if (p != null) foreach (var f in filas.Where(f => f.Calculable && f.Puntos.Contains(p))) f.Punto = p; };
            top.Children.Add(cbTodos);
            DockPanel.SetDock(estado, Dock.Top); izq.Children.Add(estado);
            DockPanel.SetDock(top, Dock.Top); izq.Children.Add(top);
            var botones = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            generar.Click += (s, e) => Generar();
            var cerrar = new Button { Content = "Cerrar", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 10, 0, 0) };
            cerrar.Click += (s, e) => Close();
            botones.Children.Add(generar); botones.Children.Add(cerrar);
            DockPanel.SetDock(botones, Dock.Bottom); izq.Children.Add(botones);
            izq.Children.Add(grilla);

            var der = new StackPanel { Margin = new Thickness(0, 12, 12, 12) };
            der.Children.Add(new TextBlock { Text = "Apertura del campo seleccionado", FontWeight = FontWeights.Bold });
            der.Children.Add(vista); der.Children.Add(detalle);
            var raiz = new DockPanel();
            DockPanel.SetDock(der, Dock.Right); raiz.Children.Add(der);
            raiz.Children.Add(izq);
            Content = raiz;
            ActualizarEstado();
            if (filas.Count > 0) grilla.SelectedIndex = 0;
        }

        static DataGridTextColumn Col(string titulo, string prop, bool soloLectura, double ancho, bool color = false)
        {
            var c = new DataGridTextColumn { Header = titulo, Binding = new Binding(prop) { Mode = BindingMode.OneWay }, IsReadOnly = soloLectura, Width = ancho };
            if (color)
            {
                var st = new System.Windows.Style(typeof(TextBlock));
                st.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding("Pincel")));
                st.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                c.ElementStyle = st;
            }
            return c;
        }

        void alCambiarPunto(Fila f) { Calcular(f); if (IsLoaded) { ActualizarEstado(); Mostrar(); } }

        void Calcular(Fila f)
        {
            f.UmIndep = f.SesgoRel = f.SesgoAbs = f.XIso = f.ZIso = f.Borde = null; f.Color = null; f.Nota = "";
            try
            {
                var b = f.Campo;
                var p = b.FieldReferencePoints.FirstOrDefault(x => x.ReferencePoint.Id == f.Punto);
                if (p == null) return;
                var haz = CalcIndep_Carpeta.Haz.seleccionarHaz(b);
                if (haz == null) { f.Nota = "sin datos del haz en Haces.csv"; return; }
                var cp = b.ControlPoints;
                var cunia = b.Wedges.FirstOrDefault();
                var e = new CIFotonesEntrada
                {
                    Energia = b.EnergyModeDisplayName,
                    Orientacion = plan.TreatmentOrientation.ToString(),
                    Iso = new[] { b.IsocenterPosition.x, b.IsocenterPosition.y, b.IsocenterPosition.z },
                    RefPos = new[] { p.RefPointLocation.x, p.RefPointLocation.y, p.RefPointLocation.z },
                    Gantry = cp[0].GantryAngle, Colimador = cp[0].CollimatorAngle, Camilla = cp[0].PatientSupportAngle,
                    Dmax = haz.Dmax, TrMLC = haz.tr_MLC, Tpr2010 = haz.TPR_20_10, Dose = haz.Dose,
                    Wed = p.EffectiveDepth, Dfp = p.SSD, DosisCampo = p.FieldDose.Dose,
                    JX1 = cp[0].JawPositions.X1, JX2 = cp[0].JawPositions.X2, JY1 = cp[0].JawPositions.Y1, JY2 = cp[0].JawPositions.Y2,
                    PesoMeterset = cp.Select(c => c.MetersetWeight).ToArray(),
                    Laminas = cp.Select(c => c.LeafPositions).ToList(),
                    CuniaAngulo = cunia != null ? (double?)cunia.WedgeAngle : null,
                    CuniaDireccion = cunia != null ? cunia.Direction : 0
                };
                double x, z, borde, xi, zi;
                double um = CIFotones.Calcular(e, out x, out z, out borde, out xi, out zi);
                if (double.IsNaN(um) || double.IsInfinity(um)) { f.Nota = "resultado no numérico"; return; }
                double eclipse = b.Meterset.Value;
                f.UmIndep = um; f.SesgoAbs = eclipse - um; f.SesgoRel = 100 * (eclipse - um) / eclipse;
                f.XIso = xi; f.ZIso = zi; f.Borde = borde;
                f.Color = CIFotones.Clasificar(f.SesgoRel.Value, f.SesgoAbs.Value);
                if (borde <= 3) f.Nota = borde == 0 ? "punto en el borde del campo: poco confiable" : "punto a " + borde + " mm del borde: poco confiable";
            }
            catch (Exception ex) { f.Nota = ex.Message; }
            finally { f.Refrescar(); }
        }

        // Resumen general y habilitación del informe (todos los campos calculables con resultado).
        void ActualizarEstado()
        {
            var calc = filas.Where(f => f.Calculable).ToList();
            int sinResultado = calc.Count(f => !f.SesgoRel.HasValue);
            int rojos = calc.Count(f => f.Color == Semaforo.Rojo), amarillos = calc.Count(f => f.Color == Semaforo.Amarillo), dudosos = calc.Count(f => f.Borde.HasValue && f.Borde <= 3);
            if (calc.Count == 0) { estado.Text = "Sin campos de fotones 3DC calculables"; estado.Foreground = Brushes.Gray; }
            else if (sinResultado > 0) { estado.Text = sinResultado + " campo(s) sin resultado"; estado.Foreground = Brushes.Red; }
            else if (rojos > 0) { estado.Text = rojos + " campo(s) fuera de tolerancia"; estado.Foreground = Brushes.Red; }
            else if (amarillos > 0) { estado.Text = "Dentro de tolerancia (" + amarillos + " campo(s) por cGy)"; estado.Foreground = Brushes.DarkGoldenrod; }
            else { estado.Text = "Todos los campos dentro de tolerancia"; estado.Foreground = Brushes.Green; }
            if (dudosos > 0) estado.Text += "  ·  " + dudosos + " con el punto cerca del borde";
            generar.IsEnabled = calc.Count > 0 && sinResultado == 0;
        }

        void Mostrar()
        {
            var f = grilla.SelectedItem as Fila;
            if (f == null) { vista.Source = null; detalle.Text = ""; return; }
            var j = f.Campo.ControlPoints[0].JawPositions;
            detalle.Text = f.Id + " · mordazas X " + Math.Round(j.X2 - j.X1, 1) + " × Y " + Math.Round(j.Y2 - j.Y1, 1) + " mm" +
                (f.XIso.HasValue ? "\nPunto en el plano del iso: X " + f.XIso + ", Y " + f.ZIso + " mm" : "") +
                (f.Borde.HasValue ? "\nDistancia al borde de la apertura: " + (f.Borde >= 99 ? "> 5" : f.Borde.ToString()) + " mm" : "");
            using (var bmp = Apertura(f.Campo, f.XIso, f.ZIso, 380))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0;
                var bi = new System.Windows.Media.Imaging.BitmapImage();
                bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit();
                vista.Source = bi;
            }
        }

        // Apertura (mordazas + láminas del primer punto de control) en el plano del iso con el punto de cálculo en rojo.
        static System.Drawing.Bitmap Apertura(Beam campo, double? xIso, double? zIso, int lado)
        {
            var bmp = new System.Drawing.Bitmap(lado, lado);
            var cp = campo.ControlPoints[0]; var j = cp.JawPositions;
            double ext = new[] { Math.Abs(j.X1), Math.Abs(j.X2), Math.Abs(j.Y1), Math.Abs(j.Y2), Math.Abs(xIso ?? 0), Math.Abs(zIso ?? 0) }.Max() + 20; // mm
            double pxCm = (lado / 2.0) / (ext / 10);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.Black);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(lado / 2f, lado / 2f);
                EtapaImagenes.Reglilla(g, lado, lado, pxCm, pxCm);
                float x1 = (float)(j.X1 / 10 * pxCm), x2 = (float)(j.X2 / 10 * pxCm), y1 = (float)(-j.Y1 / 10 * pxCm), y2 = (float)(-j.Y2 / 10 * pxCm);
                using (var cian = new System.Drawing.Pen(System.Drawing.Color.Cyan, 1))
                    g.DrawRectangle(cian, Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
                using (var amarillo = new System.Drawing.Pen(System.Drawing.Color.Yellow, 1.5f))
                    if (cp.LeafPositions != null && cp.LeafPositions.Length > 0)
                        EtapaImagenes.Laminas(g, campo, cp.LeafPositions, j.Y1, j.Y2, pxCm, pxCm, amarillo);
                if (xIso.HasValue && zIso.HasValue)
                    using (var rojo = new System.Drawing.Pen(System.Drawing.Color.Red, 2))
                    {
                        float px = (float)(xIso.Value / 10 * pxCm), py = (float)(-zIso.Value / 10 * pxCm);
                        g.DrawLine(rojo, px - 6, py, px + 6, py); g.DrawLine(rojo, px, py - 6, px, py + 6);
                    }
            }
            return bmp;
        }

        // ---------- informe ----------
        readonly List<string> temporales = new List<string>();

        void Generar()
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                var cal = filas.Where(f => f.Calculable).ToList();
                var doc = ArmarDoc(filas.ToList());
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                string nombre = paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id;
                string pdf = CalcIndep_Carpeta.IO.GetUniqueFilename(carpeta + @"\", nombre + "_CI", "pdf");
                var r = new PdfDocumentRenderer { Document = doc };
                r.RenderDocument();
                r.PdfDocument.Save(pdf);
                // mismo formato que el programa anterior: campo;sesgo%;sesgo cGy (0.1, cultura actual)
                string txt = Path.Combine(carpeta, nombre + "_CI.txt");
                File.WriteAllLines(txt, cal.Where(f => f.SesgoRel.HasValue).Select(f => f.Id + ";" + Math.Round(f.SesgoRel.Value, 1) + ";" + Math.Round(f.SesgoAbs.Value, 1)));
                Mouse.OverrideCursor = null;
                hecho = true;
                bool imprimir = MessageBox.Show(this, "Se generó el informe:\n" + pdf + "\n\ny los sesgos en:\n" + txt + "\n\n¿Imprimir el informe?", Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes;
                if (imprimir)
                {
                    var pd = new MigraDoc.Rendering.Printing.MigraDocPrintDocument();
                    var rend = new MigraDoc.Rendering.DocumentRenderer(doc);
                    rend.PrepareDocument();
                    pd.Renderer = rend;
                    var dlg = new System.Windows.Forms.PrintDialog();
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) { pd.PrinterSettings = dlg.PrinterSettings; pd.Print(); }
                }
            }
            catch (Exception ex) { MessageBox.Show(this, "No se pudo generar el informe:\n" + ex, Title); }
            finally { Mouse.OverrideCursor = null; foreach (var t in temporales) try { File.Delete(t); } catch { } temporales.Clear(); }
        }

        Document ArmarDoc(List<Fila> lista)
        {
            var doc = new Document();
            CalcIndep_Carpeta.Estilos.definirEstilos(doc);
            var sec = new Section();
            CalcIndep_Carpeta.Estilos.formatearSeccion(sec);
            sec.PageSetup.Orientation = MigraDoc.DocumentObjectModel.Orientation.Landscape;
            sec.AddParagraph("Cálculo independiente", "Titulo");
            var eq = Equipos.Buscar(plan.Beams.First().TreatmentUnit.Id);
            var cab = new MigraDoc.DocumentObjectModel.Tables.Table { Borders = { Visible = false } };
            cab.AddColumn(270); cab.AddColumn(270);
            cab.AddRow(); cab.AddRow(); cab.AddRow();
            cab.Rows[0].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Paciente", paciente.LastName + ", " + paciente.FirstName));
            cab.Rows[1].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("HC", paciente.Id));
            cab.Rows[2].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Plan", plan.Id));
            cab.Rows[0].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Equipo", eq != null ? eq.Nombre : plan.Beams.First().TreatmentUnit.Id));
            cab.Rows[1].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Realizado por", Usuario));
            cab.Rows[2].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Fecha", DateTime.Today.ToShortDateString()));
            sec.Add(cab);
            sec.AddParagraph("");

            var t = new MigraDoc.DocumentObjectModel.Tables.Table();
            double[] anchos = { 70, 45, 55, 70, 55, 55, 55, 170, 150 };
            foreach (var a in anchos) t.AddColumn(a);
            var h = t.AddRow();
            string[] tit = { "Campo", "Energía", "UM Eclipse", "Punto ref.", "UM CI", "Sesgo [%]", "Sesgo [cGy]", "Observación", "Apertura" };
            for (int c = 0; c < tit.Length; c++) h.Cells[c].AddParagraph(tit[c]);
            foreach (var f in lista)
            {
                var r = t.AddRow();
                r.Cells[0].AddParagraph(f.Id); r.Cells[1].AddParagraph(f.Energia); r.Cells[2].AddParagraph(f.UmEclipse);
                r.Cells[3].AddParagraph(f.Punto ?? "");
                r.Cells[4].AddParagraph(f.TxtIndep); r.Cells[5].AddParagraph(f.TxtRel); r.Cells[6].AddParagraph(f.TxtAbs);
                r.Cells[7].AddParagraph(f.Nota ?? "");
                var col = f.Color == Semaforo.Verde ? MColors.Green : f.Color == Semaforo.Amarillo ? MColors.Orange : f.Color == Semaforo.Rojo ? MColors.Red : MColors.Black;
                r.Cells[5].Format.Font.Color = col; r.Cells[6].Format.Font.Color = col;
                r.Cells[5].Format.Font.Bold = r.Cells[6].Format.Font.Bold = true;
                if (f.Calculable)
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "calcindep_" + Guid.NewGuid().ToString("N") + ".png");
                    using (var bmp = Apertura(f.Campo, f.XIso, f.ZIso, 300)) bmp.Save(tmp, System.Drawing.Imaging.ImageFormat.Png);
                    temporales.Add(tmp);
                    r.Cells[8].AddImage(tmp).Width = 140;
                }
            }
            CalcIndep_Carpeta.Estilos.formatearTabla(t);
            for (int i = 0; i < t.Rows.Count; i++) t.Rows[i].VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
            t.Format.Alignment = ParagraphAlignment.Center;
            t.Columns[7].Format.Alignment = ParagraphAlignment.Left;
            sec.Add(t);
            sec.AddParagraph("");
            sec.AddParagraph("Tolerancia: |sesgo| ≤ 4 % (verde); si lo supera pero ≤ 2 cGy (naranja); fuera de ambos (rojo). El punto de cálculo se marca en rojo sobre la apertura (mordazas en cian, láminas en amarillo).", "Texto");
            doc.Add(sec);
            return doc;
        }
    }
}
