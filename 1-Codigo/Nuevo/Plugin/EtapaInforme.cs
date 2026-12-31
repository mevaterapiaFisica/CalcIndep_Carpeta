using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.DataVisualization.Charting;
using CalcIndep.Core;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;
using Paragraph = MigraDoc.DocumentObjectModel.Paragraph;
using Table = MigraDoc.DocumentObjectModel.Tables.Table;

namespace CalcIndep.Plugin
{
    // Informe físico en PDF (plan simple): texto + 3 imágenes (axial, coronal, sagital) + DVH + tabla de volúmenes + tabla de campos.
    // Textos/formatos en Core.InformeFormato. Imágenes: las 3 capturas del paciente en <programa>\Imagenes (como el programa actual).
    // Pendiente: generar las imágenes desde ESAPI, PlanSum, y reemplazar el diálogo de estructuras por una selección por defecto del flujo.
    public class EtapaInforme : Window
    {
        // Todos los archivos de datos están junto a la DLL del plugin
        internal static string RutaPrograma { get { return Path.GetDirectoryName(typeof(EtapaInforme).Assembly.Location); } }
        internal static string Dato(string nombre) { return Path.Combine(RutaPrograma, nombre); }

        // nombres que faltan en RutaPrograma (se avisa al iniciar)
        internal static List<string> DatosFaltantes()
        {
            var archivos = new[] { "Haces.csv", "Equipos.csv", "PresetsIsodosis.txt", "DicomExport_config.ini", "PPFheader.txt", "LogoMeva.png", "LogoCastelar.png", "credentials.json" };
            var carpetas = new[] { "token.json", "Imagenes", "Corrimientos" };
            return archivos.Where(n => !File.Exists(Dato(n))).Concat(carpetas.Where(n => !Directory.Exists(Dato(n)))).ToList();
        }

        readonly Patient paciente;
        readonly PlanningItem plan;          // plan o suma de planes
        readonly List<PlanSetup> etapas;     // [plan] o los planes de la suma
        readonly PlanSetup primero;
        readonly TextBox txtDosis = new TextBox { Margin = new Thickness(0, 2, 0, 8) };
        readonly TextBox txtFracciones = new TextBox { Margin = new Thickness(0, 2, 0, 8) };
        readonly ComboBox cbTipo = new ComboBox { Margin = new Thickness(0, 2, 0, 8), ItemsSource = InformeFormato.Tipos };
        readonly ComboBox cbCentro = new ComboBox { Margin = new Thickness(0, 2, 0, 8) };
        readonly TextBox txtNiveles = new TextBox { Margin = new Thickness(0, 2, 0, 8) };
        readonly ListBox lstEstructuras = new ListBox { Height = 200, SelectionMode = SelectionMode.Multiple };
        readonly List<Structure> estructuras;
        readonly List<string> imagenes;

        public static bool Ejecutar(Patient paciente, PlanningItem plan, Tecnica tecnica, Window owner)
        {
            var w = new EtapaInforme(paciente, plan, tecnica) { Owner = owner }; w.ShowDialog(); return w.hecho;
        }

        // técnica detectada para una suma: la del primer plan
        public static Tecnica TecnicaDe(PlanSum suma) { return DetectorTecnica.Detectar(LectorPlan.Leer(suma.PlanSetups.First())); }

        bool hecho;
        EtapaInforme(Patient paciente, PlanningItem plan, Tecnica tecnica)
        {
            this.paciente = paciente; this.plan = plan;
            etapas = plan is PlanSum ? ((PlanSum)plan).PlanSetups.ToList() : new List<PlanSetup> { (PlanSetup)plan };
            primero = etapas.First();
            Title = "Informe - " + plan.Id;
            Width = 560; SizeToContent = SizeToContent.Height;
            Estilo.Preparar(this);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            string dirImg = Path.Combine(RutaPrograma, "Imagenes");
            imagenes = Directory.Exists(dirImg)
                ? Directory.GetFiles(dirImg).Where(f => CalcIndep_Carpeta.IO.ArchivoEsDePaciente(f, paciente.Id) && !f.EndsWith("_DVH.png", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToList()
                : new List<string>();

            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock { Text = "Tipo de tratamiento:" });
            cbTipo.SelectedItem = InformeFormato.TipoTratamiento(tecnica);
            panel.Children.Add(cbTipo);
            panel.Children.Add(new TextBlock { Text = "Dosis total de prescripción [cGy] y fracciones" + (etapas.Count > 1 ? " (suma de los " + etapas.Count + " planes, editable):" : " (editable):") });
            txtDosis.Text = etapas.Sum(x => x.TotalPrescribedDose.Dose).ToString("0.##");
            txtFracciones.Text = etapas.Sum(x => CalcIndep_Carpeta.EsapiCompat.GetNumberOfFractions(x)).ToString();
            panel.Children.Add(txtDosis);
            panel.Children.Add(txtFracciones);

            panel.Children.Add(new TextBlock
            {
                Text = imagenes.Count == 3 ? "Imágenes: 3 capturas encontradas (axial, sagital, coronal, por orden de nombre)."
                                           : "Imágenes: sin 3 capturas en " + dirImg + " (hay " + imagenes.Count + "); se generan desde el plan (centro del PTV, isodosis 107/100/95/80/50 %).",
                Foreground = System.Windows.Media.Brushes.Black,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });

            panel.Children.Add(new TextBlock { Text = "Estructuras del DVH:" });
            estructuras = primero.StructureSet.Structures.Where(s => s.DicomType != "SUPPORT" && !s.IsEmpty).ToList();
            lstEstructuras.ItemsSource = estructuras.Select(s => s.Id).ToList();
            foreach (var i in estructuras.Select((s, k) => new { s, k }).Where(x => EstructurasInforme.PorDefecto(x.s.Id, x.s.DicomType))) lstEstructuras.SelectedItems.Add(lstEstructuras.Items[i.k]);
            panel.Children.Add(lstEstructuras);

            panel.Children.Add(new TextBlock { Text = "Centrar las imágenes en (volumen):", Margin = new Thickness(0, 8, 0, 0) });
            cbCentro.ItemsSource = new[] { "(automático: PTV alto)" }.Concat(estructuras.Select(x => x.Id)).ToList();
            cbCentro.SelectedIndex = 0;
            panel.Children.Add(cbCentro);
            // presets de isodosis (PresetsIsodosis.txt): se elige uno de la lista; el primero es el de siempre
            var presets = new List<KeyValuePair<string, double[]>> { new KeyValuePair<string, double[]>("Por defecto", ImagenesPlan.PorcentajesDefecto) };
            presets.AddRange(ImagenesPlan.Presets());
            // RC y SBRT arrancan con el preset "RC y SBRT"; IMRT y VMAT con "IMRT" (si están en el archivo); el resto, "Por defecto"
            bool rcSbrt = tecnica == Tecnica.RC_HazSRS || tecnica == Tecnica.RC_VMAT || tecnica == Tecnica.SBRT_HazSRS || tecnica == Tecnica.SBRT_VMAT;
            string preferido = rcSbrt ? "RC y SBRT" : tecnica == Tecnica.IMRT || tecnica == Tecnica.VMAT ? "IMRT" : null;
            int inicial = Math.Max(0, presets.FindIndex(x => x.Key == preferido));
            var cbPreset = new ComboBox { Margin = new Thickness(0, 2, 0, 4), ItemsSource = presets.Select(x => x.Key + ":  " + string.Join(" / ", x.Value) + " %").ToList(), SelectedIndex = inicial };
            panel.Children.Add(new TextBlock { Text = "Preset de isodosis (% de la prescripción):", Margin = new Thickness(0, 8, 0, 0) });
            panel.Children.Add(cbPreset);
            panel.Children.Add(new TextBlock { Text = "Curvas de isodosis [cGy] (separadas por coma, editables):", TextWrapping = TextWrapping.Wrap });
            double presc = double.Parse(txtDosis.Text, System.Globalization.CultureInfo.InvariantCulture);
            Func<double, string> sugeridos = p => string.Join(", ", presets[Math.Max(0, cbPreset.SelectedIndex)].Value.Select(x => Math.Round(x * p / 100).ToString("0")));
            string auto = txtNiveles.Text = sugeridos(presc);
            cbPreset.SelectionChanged += (s, e) =>
            {
                double p;
                if (double.TryParse(txtDosis.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out p) && p > 0) auto = txtNiveles.Text = sugeridos(p);
            };
            panel.Children.Add(txtNiveles);
            // al cambiar la dosis se actualizan las isodosis sugeridas, salvo que el usuario ya las haya editado
            txtDosis.TextChanged += (s, e) =>
            {
                double p;
                if (txtNiveles.Text != auto || !double.TryParse(txtDosis.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out p) || p <= 0) return;
                auto = txtNiveles.Text = sugeridos(p);
            };

            var generar = new Button { Content = "Generar PDF", Width = 110, Margin = new Thickness(0, 10, 8, 0) };
            Estilo.Primario(generar);
            generar.Click += (s, e) => Generar();
            var cerrar = new Button { Content = "Cerrar", Width = 90, Margin = new Thickness(0, 10, 0, 0) };
            cerrar.Click += (s, e) => Close();
            var botones = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            botones.Children.Add(generar); botones.Children.Add(cerrar);
            panel.Children.Add(botones);
            Content = panel;
        }

        void Generar()
        {
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                var elegidas = lstEstructuras.SelectedItems.Cast<string>().Select(id => estructuras.First(s => s.Id == id)).ToList();
                if (elegidas.Count == 0) { Dialogos.Informar(this, "Elegir al menos una estructura.", Title); return; }
                var niveles = txtNiveles.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => double.Parse(t.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (niveles.Length == 0 || niveles.Length > 12) { Dialogos.Informar(this, "Definir entre 1 y 12 niveles de isodosis.", Title); return; }
                double d;
                if (!double.TryParse(txtDosis.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) || d <= 0) { Dialogos.Informar(this, "Dosis total inválida.", Title); return; }
                prescripta = d;
                centrarEn = cbCentro.SelectedIndex > 0 ? estructuras[cbCentro.SelectedIndex - 1] : null;
                nivelesCGy = niveles;
                var doc = Armar(elegidas);
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, primero.Course.Id, plan.Id, primero.Beams.First().TreatmentUnit.Id);
                string nombre = paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id;
                string pdf = CalcIndep_Carpeta.IO.GetUniqueFilename(carpeta + @"\", nombre + "_Informe", "pdf");
                var r = new PdfDocumentRenderer { Document = doc };
                r.RenderDocument();
                r.PdfDocument.Save(pdf);
                hecho = true; Close();
            }
            catch (Exception ex) { Dialogos.Informar(this, "No se pudo generar el informe:\n" + ex, Title); }
            finally { System.Windows.Input.Mouse.OverrideCursor = null; foreach (var t in temporales) try { File.Delete(t); } catch { } temporales.Clear(); }
        }

        // MigraDoc 1.32 no mostró imágenes "base64:" (PDF sin imágenes): se pasan como archivos temporales, como el programa actual.
        readonly List<string> temporales = new List<string>();
        string Temporal(byte[] png)
        {
            string f = Path.Combine(Path.GetTempPath(), "calcindep_" + Guid.NewGuid().ToString("N") + ".jpg");
            File.WriteAllBytes(f, png); temporales.Add(f); return f;
        }

        // axial, sagital, coronal: las 3 capturas del paciente si existen; si no, generadas desde ESAPI (una vez)
        Structure centrarEn; double[] nivelesCGy; double prescripta;
        List<byte[]> generadas; List<Structure> seleccion;
        string Img(int i)
        {
            if (imagenes.Count == 3) return imagenes[i];
            if (generadas == null) generadas = ImagenesPlan.Generar(plan, primero, seleccion, centrarEn, nivelesCGy, prescripta);
            return Temporal(generadas[i]);
        }

        static double Aspecto(string archivo)
        {
            using (var b = System.Drawing.Image.FromFile(archivo)) return (double)b.Height / b.Width;
        }

        Document Armar(List<Structure> elegidas)
        {
            seleccion = elegidas; generadas = null;
            return ArmarDoc(elegidas);
        }

        Document ArmarDoc(List<Structure> elegidas)
        {
            var doc = new Document();
            CalcIndep_Carpeta.Estilos.definirEstilos(doc);
            var sec = new Section();
            CalcIndep_Carpeta.Estilos.formatearSeccion(sec);

            var equipo = CalcIndep_Carpeta.Equipo.seleccionarEquipo(primero);
            bool castelar = equipo.Centro == "Castelar";
            var pLogo = sec.AddParagraph();
            pLogo.Format.Alignment = ParagraphAlignment.Right;
            pLogo.AddImage(Path.Combine(RutaPrograma, castelar ? "LogoCastelar.png" : "LogoMeva.png")).Height = 70;
            sec.AddParagraph(castelar ? "Centro de Radiaciones Castelar" : "Mevaterapia Oncología Radiante", "Titulo");
            sec.AddParagraph("Informe Físico del tratamiento realizado", "Titulo");

            var p1 = new Paragraph { Style = "Texto" };
            p1.AddText("El paciente ");
            p1.AddFormattedText(paciente.LastName + ", " + paciente.FirstName + " HC: " + paciente.Id, TextFormat.Bold);
            p1.AddText(" realizó tratamiento radiante " + cbTipo.SelectedItem + " con una dosis de prescripción de " + prescripta.ToString("0.##") + "cGy en " + txtFracciones.Text
                + " fracciones. En el presente informe se adjunta corte axial en isocentro de la lesión y planificación del tratamiento (Figura 1). Las curvas representan niveles de dosis en Gy, indicados con diferentes colores.");
            sec.Add(p1);

            var axial = sec.AddImage(Img(0));
            axial.Width = new Unit(14, UnitType.Centimeter);
            axial.Left = MigraDoc.DocumentObjectModel.Shapes.ShapePosition.Center;
            sec.AddParagraph("Figura 1. Corte axial de la lesión", "Texto Centro Cursiva");
            sec.AddParagraph("En la Figura 2, se muestran las vistas coronal y sagital reconstruidas a partir de los cortes tomográficos axiales.", "Texto");

            // coronal y sagital van alineadas: misma altura; el ancho se reparte según la proporción de cada una (la coronal sale más ancha)
            string pCor = Img(2), pSag = Img(1);
            double aCor = Aspecto(pCor), aSag = Aspecto(pSag);          // alto / ancho
            double k = 17.0 / (1 / aCor + 1 / aSag);                    // altura común en cm; ancho total de las dos = 17 cm
            double wCor = k / aCor, wSag = k / aSag;
            var imgs = new Table();
            imgs.AddColumn(new Unit(wCor + 0.4, UnitType.Centimeter));
            imgs.AddColumn(new Unit(wSag + 0.4, UnitType.Centimeter));
            imgs.AddRow();
            imgs.Rows.LeftIndent = "1cm";
            imgs.Rows[0].Cells[0].AddImage(pCor).Width = new Unit(wCor, UnitType.Centimeter);
            imgs.Rows[0].Cells[1].AddImage(pSag).Width = new Unit(wSag, UnitType.Centimeter);
            sec.Add(imgs);
            sec.AddParagraph("Figura 2. Vista coronal y sagital reconstruidas en el plano isocéntrico", "Texto Centro Cursiva");

            sec.AddParagraph("En la Figura 3 se presenta la distribución de dosis en los diferentes volúmenes de interés en forma de histograma dosis-volumen acumulado, con los valores de dosis máxima, media y mínima reportados en la Tabla 1.", "Texto");
            var dvh = sec.AddImage(Temporal(ImagenDvh(elegidas)));
            dvh.Width = new Unit(14, UnitType.Centimeter);
            dvh.Height = new Unit(7, UnitType.Centimeter);
            dvh.Left = MigraDoc.DocumentObjectModel.Shapes.ShapePosition.Center;
            sec.AddParagraph("Figura 3. Histograma Dosis-Volumen acumulado", "Texto Centro Cursiva");
            sec.Add(TablaDvh(elegidas));
            sec.AddParagraph("Tabla 1. Referencia de volúmenes en histograma dosis-volumen, valores absolutos de dosis máxima, media  y mínima", "Texto Centro Cursiva");
            sec.AddParagraph("En la Tabla 2 se enumeran los campos utilizados con las características de los mismos.", "Texto");
            foreach (var etapa in etapas)
            {
                if (etapas.Count > 1) sec.AddParagraph(etapa.Id + " (dosis: " + etapa.TotalPrescribedDose.Dose + "cGy)", "Texto");
                sec.Add(TablaCampos(etapa));
            }
            sec.AddParagraph("Tabla 2. Campos de tratamiento y características de los mismos.", "Texto Centro Cursiva");
            doc.Add(sec);
            return doc;
        }

        // DVH acumulado relativo de las estructuras elegidas (PNG en memoria).
        byte[] ImagenDvh(List<Structure> elegidas)
        {
            double maxima = plan.Dose.DoseMax3D.Unit == DoseValue.DoseUnit.Percent ? plan.Dose.DoseMax3D.Dose * prescripta / 100 : plan.Dose.DoseMax3D.Dose;
            using (var chart = new Chart { Width = 900, Height = 450 })
            {
                var area = new ChartArea();
                area.AxisX.Title = "Dosis [cGy]"; area.AxisX.TitleFont = new System.Drawing.Font("Arial", 15);
                area.AxisX.Minimum = 0; area.AxisX.Maximum = maxima; area.AxisX.Interval = prescripta / 10;
                area.AxisY.Title = "Volumen [%]"; area.AxisY.TitleFont = new System.Drawing.Font("Arial", 15);
                area.AxisY.Minimum = 0; area.AxisY.Maximum = 100;
                chart.ChartAreas.Add(area);
                foreach (var s in elegidas)
                {
                    var d = plan.GetDVHCumulativeData(s, DoseValuePresentation.Absolute, VolumePresentation.Relative, 1);
                    if (d == null) continue;
                    var serie = new System.Windows.Forms.DataVisualization.Charting.Series { ChartType = SeriesChartType.Line, Color = System.Drawing.Color.FromArgb(s.Color.A, s.Color.R, s.Color.G, s.Color.B) };
                    serie.Points.DataBindXY(d.CurveData.Select(p => p.DoseValue.Dose).ToArray(), d.CurveData.Select(p => p.Volume).ToArray());
                    chart.Series.Add(serie);
                }
                using (var ms = new MemoryStream())
                {
                    chart.SaveImage(ms, ChartImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        Table TablaDvh(List<Structure> elegidas)
        {
            var t = new Table();
            for (int i = 0; i < 6; i++) t.AddColumn();
            var h = t.AddRow();
            h.HeadingFormat = true; h.Format.Font.Bold = true;
            string[] cab = { "Color", "Estructura", "Volumen[cm3]", "Dosis Min[cGy]", "Dosis Max[cGy]", "Dosis Media[cGy]" };
            for (int i = 0; i < 6; i++) h.Cells[i].AddParagraph(cab[i]);
            foreach (var s in elegidas)
            {
                var d = plan.GetDVHCumulativeData(s, DoseValuePresentation.Absolute, VolumePresentation.AbsoluteCm3, 0.1);
                if (d == null) continue;
                var f = t.AddRow();
                f.Cells[0].Shading.Color = new MigraDoc.DocumentObjectModel.Color(s.Color.R, s.Color.G, s.Color.B);
                f.Cells[1].AddParagraph(s.Id);
                f.Cells[2].AddParagraph(Math.Round(s.Volume, 1).ToString());
                f.Cells[3].AddParagraph(Math.Round(d.MinDose.Dose, 1).ToString());
                f.Cells[4].AddParagraph(Math.Round(d.MaxDose.Dose, 1).ToString());
                f.Cells[5].AddParagraph(Math.Round(d.MeanDose.Dose, 1).ToString());
            }
            CalcIndep_Carpeta.Estilos.formatearTabla(t);
            t.Columns.Width = 85;
            t.Columns[0].Width = 40;
            t.Rows.LeftIndent = "1cm";
            return t;
        }

        Table TablaCampos(PlanSetup etapa)
        {
            var t = new Table();
            for (int i = 0; i < 9; i++) t.AddColumn();
            var h = t.AddRow();
            h.HeadingFormat = true; h.Format.Font.Bold = true;
            string[] cab = { "Campo", "Técnica", "Gantry [º]", "Col [º]", "Camilla [º]", "X (X1/X2)", "Y (Y1/Y2)", "DFS [cm]", "UM" };
            for (int i = 0; i < 9; i++) h.Cells[i].AddParagraph(cab[i]);
            foreach (var b in etapa.Beams)
            {
                bool iec = CalcIndep_Carpeta.crearPPF.EquipoEsIEC(b);
                Func<double, double> v = a => CalcIndep_Carpeta.crearPPF.IECaVarian(a, iec);
                var cp0 = b.ControlPoints.First();
                var f = t.AddRow();
                f.Cells[0].AddParagraph(b.Id);
                f.Cells[1].AddParagraph(InformeFormato.TecnicaCampo(b.IsSetupField, b.MLCPlanType.ToString(), b.ControlPoints.Count));
                f.Cells[2].AddParagraph(InformeFormato.Gantry(v(cp0.GantryAngle), v(b.ControlPoints.Last().GantryAngle)));
                f.Cells[3].AddParagraph(v(cp0.CollimatorAngle).ToString());
                f.Cells[4].AddParagraph(v(cp0.PatientSupportAngle).ToString());
                f.Cells[5].AddParagraph(InformeFormato.Tamano(cp0.JawPositions.X1, cp0.JawPositions.X2));
                f.Cells[6].AddParagraph(InformeFormato.Tamano(cp0.JawPositions.Y1, cp0.JawPositions.Y2));
                f.Cells[7].AddParagraph((Math.Round(b.SSD, 0) / 10).ToString());
                f.Cells[8].AddParagraph(b.IsSetupField ? "" : Math.Round(b.Meterset.Value, 0).ToString());
            }
            CalcIndep_Carpeta.Estilos.formatearTabla(t);
            t.Columns.Width = 60;
            t.Columns[5].Width = 65; t.Columns[6].Width = 65; t.Columns[8].Width = 40;
            t.Columns[1].Format.Alignment = ParagraphAlignment.Center;
            t.Rows.LeftIndent = "0.5cm";
            return t;
        }
    }
}
