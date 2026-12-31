using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Document = MigraDoc.DocumentObjectModel.Document;
using Section = MigraDoc.DocumentObjectModel.Section;
using ParagraphAlignment = MigraDoc.DocumentObjectModel.ParagraphAlignment;
using MColors = MigraDoc.DocumentObjectModel.Colors;
using MigraDoc.Rendering;
using CalcIndep.Core;
using EvilDICOM.Core;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep.Plugin
{
    // Cálculo independiente de electrones (port de UMindep v11, Core.CIElectrones) sobre el plan CI. ESAPI da energía, aplicador,
    // SSD, punto de referencia (con WED y dosis) y densidad estimada del CT; el contorno del bloque NO está en ESAPI: se exporta solo el RP
    // desde ARIA (DicomExport), se lee BlockSequence y el temporal se borra. WED, oblicuidad y densidad quedan editables por campo.
    public class EtapaCIElectrones : Window
    {
        class Bloque { public double[] X, Y; public bool Abertura; }

        class Fila : INotifyPropertyChanged
        {
            public Beam Campo;
            public string Id { get { return Campo.Id; } }
            public string Energia { get { return Campo.EnergyModeDisplayName; } }
            public string Aplicador;
            public string TxtAplicador { get { return Aplicador ?? "?"; } }
            public string UmEclipse { get { return Campo.Meterset.Value.ToString("0.0"); } }
            public List<string> Puntos { get; set; }
            string punto;
            public string Punto { get { return punto; } set { if (punto == value) return; punto = value; Cambio("Punto"); if (AlCambiar != null) AlCambiar(this); } }
            public string UltimoPunto;
            public double? Wed, Theta, Rho, SsdCm;      // WED en cm
            public string TxtWed { get { return Wed.HasValue ? Wed.Value.ToString("0.00") : ""; } set { Editar(value, v => Wed = v); } }
            public string TxtTheta { get { return Theta.HasValue ? Theta.Value.ToString("0") : ""; } set { Editar(value, v => Theta = v); } }
            public string TxtRho { get { return Rho.HasValue ? Rho.Value.ToString("0.00") : ""; } set { Editar(value, v => Rho = v); } }
            public string TxtSsd { get { return SsdCm.HasValue ? SsdCm.Value.ToString("0.0") : ""; } }
            void Editar(string s, Action<double> poner)
            {
                double v;
                if (!double.TryParse((s ?? "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return;
                poner(v); if (AlCambiar != null) AlCambiar(this);
            }
            public Action<Fila> AlCambiar;
            public bool Calculable;
            public Bloque Bloque; public bool BloqueLeido;
            public double? UmIndep, SesgoRel, SesgoAbs;
            public string Nota { get; set; }
            public Semaforo? Color;
            public string TxtIndep { get { return UmIndep.HasValue ? UmIndep.Value.ToString("0.0") : ""; } }
            public string TxtRel { get { return SesgoRel.HasValue ? SesgoRel.Value.ToString("0.0") : ""; } }
            public string TxtAbs { get { return SesgoAbs.HasValue ? SesgoAbs.Value.ToString("0.0") : ""; } }
            public Brush Pincel { get { return Color == Semaforo.Verde ? Brushes.Green : Color == Semaforo.Amarillo ? Brushes.DarkGoldenrod : Color == Semaforo.Rojo ? Brushes.Red : Brushes.Black; } }
            public event PropertyChangedEventHandler PropertyChanged;
            public void Cambio(string n) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(n)); }
            public void Refrescar() { foreach (var n in new[] { "TxtIndep", "TxtRel", "TxtAbs", "Pincel", "Nota", "TxtWed", "TxtTheta", "TxtRho", "TxtSsd" }) Cambio(n); }
        }

        readonly Patient paciente;
        readonly PlanSetup plan;
        readonly bool otroEquipo;       // usa las tablas del Equipo 4
        readonly ObservableCollection<Fila> filas = new ObservableCollection<Fila>();
        readonly DataGrid grilla = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column };
        readonly TextBlock estado = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        readonly Button generar = new Button { Content = "Generar informe (PDF + _CI.txt)", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 10, 8, 0), IsEnabled = false };
        bool hecho;

        public static bool Ejecutar(Patient paciente, PlanSetup clinico, Window owner)
        {
            var plan = EtapaCI.ElegirPlanCI(clinico, owner); // puntos de referencia, UM y RP salen del plan CI, como en fotones
            if (plan == null) return false;
            var campos = plan.Beams.Where(b => !b.IsSetupField && Regex.IsMatch(b.EnergyModeDisplayName ?? "", @"^\d+E")).ToList();
            if (campos.Count == 0) { Avisos.Mostrar(owner, "El plan no tiene campos de electrones.", "Cálculo independiente"); return false; }
            if (!ExportarAria.Disponible)
            {
                Avisos.Mostrar(owner, "Falta DicomExport_config.ini en\n" + ExportarAria.IniPath + "\nSin el RP no se puede leer el contorno del bloque.", "Cálculo independiente");
                return false;
            }
            string temp = ExportarAria.Exportar(paciente, plan, owner, true);
            if (temp == null) return false;
            Dictionary<string, Bloque> bloques;
            try { bloques = LeerBloques(temp); }
            catch (Exception ex) { Avisos.Mostrar(owner, "No se pudo leer el RP exportado:\n" + ex.Message, "Cálculo independiente"); return false; }
            finally { try { Directory.Delete(temp, true); } catch { } }
            var w = new EtapaCIElectrones(paciente, plan, campos, bloques) { Owner = owner };
            w.ShowDialog(); return w.hecho;
        }

        // BlockSequence (300A00F4) de cada campo del RP: BlockType (300A00F8) y BlockData (300A0106, pares x,y en mm en el plano del iso)
        static Dictionary<string, Bloque> LeerBloques(string carpeta)
        {
            var r = new Dictionary<string, Bloque>();
            var archivo = Directory.GetFiles(carpeta, "*.dcm", SearchOption.AllDirectories).FirstOrDefault();
            if (archivo == null) throw new FileNotFoundException("La exportación no devolvió el RP.");
            var o = DICOMObject.Read(archivo);
            foreach (var b in o.FindFirst("300A00B0").DData_)
            {
                var bo = (DICOMObject)b;
                string id = (string)bo.FindFirst("300A00C2").DData;
                var seq = bo.FindFirst("300A00F4");
                if (seq == null || seq.DData_ == null) continue;
                foreach (var it in seq.DData_)
                {
                    var io = (DICOMObject)it;
                    var datos = io.FindFirst("300A0106");
                    if (datos == null) continue;
                    var v = new List<double>();
                    if (datos.DData_ != null) foreach (var x in datos.DData_) v.Add(Convert.ToDouble(x));
                    else v.Add(Convert.ToDouble(datos.DData));
                    var tipo = io.FindFirst("300A00F8");
                    var bl = new Bloque { Abertura = tipo != null && tipo.DData != null && tipo.DData.ToString() == "APERTURE", X = new double[v.Count / 2], Y = new double[v.Count / 2] };
                    for (int i = 0; i < bl.X.Length; i++) { bl.X[i] = v[2 * i]; bl.Y[i] = v[2 * i + 1]; }
                    r[id] = bl;
                    break; // como el MATLAB, solo el primer bloque
                }
            }
            return r;
        }

        // Densidad estimada del CT en el punto (curva HU -> g/cm3 aproximada: agua 1, pulmón/aire lineal, hueso más suave). Editable en la tabla.
        static double DensidadEnPunto(PlanSetup plan, VVector p)
        {
            try
            {
                var img = plan.StructureSet.Image;
                var v = p - img.Origin;
                int i = (int)Math.Round(v.x * img.XDirection.x / img.XRes + v.y * img.XDirection.y / img.XRes + v.z * img.XDirection.z / img.XRes);
                int j = (int)Math.Round(v.x * img.YDirection.x / img.YRes + v.y * img.YDirection.y / img.YRes + v.z * img.YDirection.z / img.YRes);
                int k = (int)Math.Round(v.x * img.ZDirection.x / img.ZRes + v.y * img.ZDirection.y / img.ZRes + v.z * img.ZDirection.z / img.ZRes);
                if (i < 0 || j < 0 || k < 0 || i >= img.XSize || j >= img.YSize || k >= img.ZSize) return 1;
                var vox = new int[img.XSize, img.YSize];
                img.GetVoxels(k, vox);
                double hu = img.VoxelToDisplayValue(vox[i, j]);
                if (hu <= 0) return Math.Max(0.01, 1 + hu / 1000);
                if (hu <= 100) return 1 + hu * 0.0007;
                return 1.07 + (hu - 100) * 0.00059;
            }
            catch { return 1; }
        }

        EtapaCIElectrones(Patient paciente, PlanSetup plan, List<Beam> campos, Dictionary<string, Bloque> bloques)
        {
            this.paciente = paciente; this.plan = plan;
            var unidad = plan.Beams.First().TreatmentUnit.Id;
            otroEquipo = unidad != "D-2300CD";
            Title = "Cálculo independiente de electrones - " + plan.Id;
            Width = 1250; Height = 520;
            Estilo.Preparar(this);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            foreach (var b in campos)
            {
                var f = new Fila { Campo = b, AlCambiar = alCambiar, Aplicador = b.Applicator != null ? b.Applicator.Id : null };
                if (bloques.ContainsKey(b.Id)) { f.Bloque = bloques[b.Id]; }
                f.BloqueLeido = true;
                filas.Add(f);
                var puntos = b.FieldReferencePoints.Where(p => !double.IsNaN(p.RefPointLocation.x)).ToList();
                f.Puntos = puntos.Select(p => p.ReferencePoint.Id).ToList();
                if (puntos.Count == 0) { f.Nota = "sin punto con posición física"; continue; }
                f.Calculable = true;
                var prim = puntos.FirstOrDefault(p => p.IsPrimaryReferencePoint) ?? puntos[0];
                f.Theta = 0; f.UltimoPunto = prim.ReferencePoint.Id;
                PonerDatosDelPunto(f, prim);
                f.Punto = prim.ReferencePoint.Id; // dispara el cálculo
            }

            grilla.ItemsSource = filas;
            grilla.Columns.Add(Col("Campo", "Id", true, 90));
            grilla.Columns.Add(Col("Energía", "Energia", true, 55));
            grilla.Columns.Add(Col("Aplic.", "TxtAplicador", true, 50));
            grilla.Columns.Add(Col("SSD [cm]", "TxtSsd", true, 65));
            var combo = new FrameworkElementFactory(typeof(ComboBox));
            combo.SetBinding(ComboBox.ItemsSourceProperty, new Binding("Puntos"));
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding("Punto") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            combo.SetBinding(UIElement.IsEnabledProperty, new Binding("Calculable"));
            grilla.Columns.Add(new DataGridTemplateColumn { Header = "Punto de referencia", Width = 130, CellTemplate = new DataTemplate { VisualTree = combo } });
            grilla.Columns.Add(Col("WED [cm]", "TxtWed", false, 70));
            grilla.Columns.Add(Col("θ [°]", "TxtTheta", false, 50));
            grilla.Columns.Add(Col("ρ [g/cm³]", "TxtRho", false, 70));
            grilla.Columns.Add(Col("UM Eclipse", "UmEclipse", true, 75));
            grilla.Columns.Add(Col("UM indep", "TxtIndep", true, 70));
            grilla.Columns.Add(Col("Sesgo %", "TxtRel", true, 65, true));
            grilla.Columns.Add(Col("Sesgo cGy", "TxtAbs", true, 70, true));
            grilla.Columns.Add(Col("Observación", "Nota", true, 230));

            var izq = new DockPanel { Margin = new Thickness(12) };
            DockPanel.SetDock(estado, Dock.Top); izq.Children.Add(estado);
            if (otroEquipo)
            {
                var leyenda = new TextBlock { Text = "Equipo sin tablas propias: cálculo realizado con datos del Equipo 4 (Varian Trilogy).", Foreground = Brushes.Red, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
                DockPanel.SetDock(leyenda, Dock.Top); izq.Children.Add(leyenda);
            }
            var nota = new TextBlock { Text = "WED y SSD se obtienen del punto de referencia; ρ se estima del CT. WED, θ (0-60°) y ρ son editables.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(nota, Dock.Top); izq.Children.Add(nota);
            var botones = new StackPanel { Orientation = Orientation.Horizontal };
            generar.Click += (s, e) => Generar();
            Estilo.Primario(generar);
            var cerrar = new Button { Content = "Cerrar", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 10, 0, 0) };
            cerrar.Click += (s, e) => Close();
            botones.Children.Add(generar); botones.Children.Add(cerrar);
            DockPanel.SetDock(botones, Dock.Bottom); izq.Children.Add(botones);
            izq.Children.Add(grilla);
            Content = izq;
            ActualizarEstado();
        }

        static DataGridTextColumn Col(string titulo, string prop, bool soloLectura, double ancho, bool color = false)
        {
            var c = new DataGridTextColumn { Header = titulo, Binding = new Binding(prop) { Mode = soloLectura ? BindingMode.OneWay : BindingMode.TwoWay }, IsReadOnly = soloLectura, Width = ancho };
            if (color)
            {
                var st = new System.Windows.Style(typeof(TextBlock));
                st.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding("Pincel")));
                st.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                c.ElementStyle = st;
            }
            return c;
        }

        // WED, SSD y densidad del punto de referencia elegido
        void PonerDatosDelPunto(Fila f, FieldReferencePoint p)
        {
            f.Wed = p.EffectiveDepth / 10; f.SsdCm = p.SSD / 10;
            f.Rho = DensidadEnPunto(plan, p.RefPointLocation);
        }

        bool cambiandoPunto;
        void alCambiar(Fila f)
        {
            if (!cambiandoPunto && f.Calculable)
            {   // si cambió el punto (no una edición), se releen WED/SSD/ρ del nuevo punto
                var p = f.Campo.FieldReferencePoints.FirstOrDefault(x => x.ReferencePoint.Id == f.Punto);
                if (p != null && f.UltimoPunto != f.Punto) { f.UltimoPunto = f.Punto; cambiandoPunto = true; PonerDatosDelPunto(f, p); cambiandoPunto = false; }
            }
            Calcular(f); if (IsLoaded) ActualizarEstado();
        }

        void Calcular(Fila f)
        {
            f.UmIndep = f.SesgoRel = f.SesgoAbs = null; f.Color = null; f.Nota = "";
            try
            {
                var b = f.Campo;
                var p = b.FieldReferencePoints.FirstOrDefault(x => x.ReferencePoint.Id == f.Punto);
                if (p == null) return;
                if (f.Aplicador == null) { f.Nota = "el campo no tiene aplicador"; return; }
                if (!f.Wed.HasValue || !f.Theta.HasValue || !f.Rho.HasValue) { f.Nota = "faltan WED, θ o ρ"; return; }
                var cp = b.ControlPoints[0];
                double x, y, z;
                CIFotones.PuntoEnHaz(plan.TreatmentOrientation.ToString(), new[] { b.IsocenterPosition.x, b.IsocenterPosition.y, b.IsocenterPosition.z },
                    new[] { p.RefPointLocation.x, p.RefPointLocation.y, p.RefPointLocation.z }, cp.GantryAngle, cp.CollimatorAngle, cp.PatientSupportAngle, out x, out y, out z);
                var e = new CIElectronesEntrada
                {
                    EnergiaMeV = double.Parse(Regex.Match(b.EnergyModeDisplayName, @"^\d+").Value),
                    Aplicador = f.Aplicador, SsdMm = f.SsdCm.Value * 10, WedMm = f.Wed.Value * 10, X = x, Y = z,
                    BloqueX = f.Bloque != null ? f.Bloque.X : null, BloqueY = f.Bloque != null ? f.Bloque.Y : null, BloqueAbertura = f.Bloque != null && f.Bloque.Abertura,
                    ThetaGrados = f.Theta.Value, Densidad = f.Rho.Value, DosisCGy = p.FieldDose.Dose
                };
                string aviso;
                double dr = CIElectrones.TasaDosis(e, out aviso);
                double um = e.DosisCGy / dr;
                if (double.IsNaN(um) || double.IsInfinity(um)) { f.Nota = "resultado no numérico"; return; }
                double eclipse = b.Meterset.Value;
                f.UmIndep = um; f.SesgoAbs = eclipse - um; f.SesgoRel = 100 * (eclipse - um) / eclipse;
                f.Color = CIElectrones.Clasificar(f.SesgoRel.Value, f.SesgoAbs.Value);
                f.Nota = (f.Bloque == null ? "sin bloque (campo abierto). " : "") + aviso;
            }
            catch (Exception ex) { f.Nota = ex.Message; }
            finally { f.Refrescar(); }
        }

        void ActualizarEstado()
        {
            var calc = filas.Where(f => f.Calculable).ToList();
            int sinResultado = calc.Count(f => !f.SesgoRel.HasValue);
            int rojos = calc.Count(f => f.Color == Semaforo.Rojo), amarillos = calc.Count(f => f.Color == Semaforo.Amarillo);
            if (calc.Count == 0) { estado.Text = "Sin campos calculables"; estado.Foreground = Brushes.Gray; }
            else if (sinResultado > 0) { estado.Text = sinResultado + " campo(s) sin resultado"; estado.Foreground = Brushes.Red; }
            else if (rojos > 0) { estado.Text = rojos + " campo(s) fuera de tolerancia"; estado.Foreground = Brushes.Red; }
            else if (amarillos > 0) { estado.Text = "Dentro de tolerancia (" + amarillos + " campo(s) por cGy)"; estado.Foreground = Brushes.DarkGoldenrod; }
            else { estado.Text = "Todos los campos dentro de tolerancia"; estado.Foreground = Brushes.Green; }
            generar.IsEnabled = calc.Count > 0 && sinResultado == 0;
        }

        void Generar()
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                grilla.CommitEdit(DataGridEditingUnit.Row, true);
                var doc = ArmarDoc();
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                string nombre = paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id;
                string pdf = CalcIndep_Carpeta.IO.GetUniqueFilename(carpeta + @"\", nombre + "_CI", "pdf");
                var r = new PdfDocumentRenderer { Document = doc };
                r.RenderDocument();
                r.PdfDocument.Save(pdf);
                string txt = Path.Combine(carpeta, nombre + "_CI.txt");   // mismo formato que fotones: campo;sesgo%;sesgo cGy
                File.WriteAllLines(txt, filas.Where(f => f.SesgoRel.HasValue).Select(f => f.Id + ";" + Math.Round(f.SesgoRel.Value, 1) + ";" + Math.Round(f.SesgoAbs.Value, 1)));
                Mouse.OverrideCursor = null;
                hecho = true;
                Close();
            }
            catch (Exception ex) { Dialogos.Informar(this, "No se pudo generar el informe:\n" + ex, Title); }
            finally { Mouse.OverrideCursor = null; }
        }

        Document ArmarDoc()
        {
            var doc = new Document();
            CalcIndep_Carpeta.Estilos.definirEstilos(doc);
            var sec = new Section();
            CalcIndep_Carpeta.Estilos.formatearSeccion(sec);
            sec.PageSetup.Orientation = MigraDoc.DocumentObjectModel.Orientation.Landscape;
            sec.AddParagraph("Cálculo independiente - electrones", "Titulo");
            var eq = Equipos.Buscar(plan.Beams.First().TreatmentUnit.Id);
            var cab = new MigraDoc.DocumentObjectModel.Tables.Table { Borders = { Visible = false } };
            cab.AddColumn(270); cab.AddColumn(270);
            cab.AddRow(); cab.AddRow(); cab.AddRow();
            cab.Rows[0].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Paciente", paciente.LastName + ", " + paciente.FirstName));
            cab.Rows[1].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("HC", paciente.Id));
            cab.Rows[2].Cells[0].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Plan", plan.Id));
            cab.Rows[0].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Equipo", eq != null ? eq.Nombre : plan.Beams.First().TreatmentUnit.Id));
            cab.Rows[1].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Realizado por", EtapaCI.Usuario));
            cab.Rows[2].Cells[1].Add(CalcIndep_Carpeta.Estilos.etiquetaYValor("Fecha", DateTime.Today.ToShortDateString()));
            sec.Add(cab);
            if (otroEquipo)
            {
                var l = sec.AddParagraph("Calculado con las tablas del Equipo 4 (este equipo no tiene tablas propias).", "Texto");
                l.Format.Font.Color = MColors.Red; l.Format.Font.Bold = true;
            }
            sec.AddParagraph("");

            var t = new MigraDoc.DocumentObjectModel.Tables.Table();
            double[] anchos = { 55, 40, 40, 45, 55, 45, 35, 45, 50, 50, 50, 55, 175 };
            foreach (var a in anchos) t.AddColumn(a);
            var h = t.AddRow();
            string[] tit = { "Campo", "Energía", "Aplic.", "SSD [cm]", "Punto ref.", "WED [cm]", "θ [°]", "ρ [g/cm³]", "UM Eclipse", "UM CI", "Sesgo [%]", "Sesgo [cGy]", "Observación" };
            for (int c = 0; c < tit.Length; c++) h.Cells[c].AddParagraph(tit[c]);
            foreach (var f in filas)
            {
                var r = t.AddRow();
                string[] v = { f.Id, f.Energia, f.TxtAplicador, f.TxtSsd, f.Punto ?? "", f.TxtWed, f.TxtTheta, f.TxtRho, f.UmEclipse, f.TxtIndep, f.TxtRel, f.TxtAbs, f.Nota ?? "" };
                for (int c = 0; c < v.Length; c++) r.Cells[c].AddParagraph(v[c]);
                var col = f.Color == Semaforo.Verde ? MColors.Green : f.Color == Semaforo.Amarillo ? MColors.Orange : f.Color == Semaforo.Rojo ? MColors.Red : MColors.Black;
                r.Cells[10].Format.Font.Color = col; r.Cells[11].Format.Font.Color = col;
                r.Cells[10].Format.Font.Bold = r.Cells[11].Format.Font.Bold = true;
            }
            CalcIndep_Carpeta.Estilos.formatearTabla(t);
            for (int i = 0; i < t.Rows.Count; i++) t.Rows[i].VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
            t.Format.Alignment = ParagraphAlignment.Center;
            t.Columns[12].Format.Alignment = ParagraphAlignment.Left;
            sec.Add(t);
            sec.AddParagraph("");
            sec.AddParagraph("Tolerancia: |sesgo| ≤ 5 % (verde); si lo supera pero ≤ 2.5 cGy (naranja); fuera de ambos (rojo). La densidad es una estimación del CT en el punto.", "Texto");
            doc.Add(sec);
            return doc;
        }
    }
}
