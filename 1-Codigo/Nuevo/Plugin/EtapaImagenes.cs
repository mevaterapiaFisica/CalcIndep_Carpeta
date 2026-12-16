using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;
using LegacyEquipo = CalcIndep_Carpeta.Equipo;

namespace CalcIndep.Plugin
{
    // Guardar imágenes: DRR de cada campo estático / de setup con el campo, láminas y reglilla dibujados,
    // en la carpeta de imágenes del equipo; después ofrece sumar capturas sueltas del paciente (posicionamiento).
    public static class EtapaImagenes
    {
        public static bool Ejecutar(Patient paciente, PlanSetup plan, Window owner, Func<List<Beam>> pedirOrden)
        {
            var legacy = LegacyEquipo.seleccionarEquipo(plan);
            var eq = Equipos.Buscar(plan.Beams.First().TreatmentUnit.Id);
            if (legacy == null || eq == null || !eq.GuardaImagenes) { Avisos.Mostrar(owner, "Este equipo no guarda imágenes.", "Guardar imágenes"); return false; }

            // setup primero (orden de ESAPI); los de tratamiento en el orden real que elige el usuario (ESAPI solo conoce el de creación)
            var tratamiento = plan.Beams.Where(b => !b.IsSetupField && Elegible(b)).ToList();
            if (tratamiento.Count > 1) { var orden = pedirOrden(); if (orden == null) return false; tratamiento = orden.Where(Elegible).ToList(); }
            var campos = plan.Beams.Where(b => b.IsSetupField).OrderBy(b => Natural(b.Id)).Concat(tratamiento).ToList();
            var electrones = campos.Where(EsElectrones).ToList();
            campos = campos.Except(electrones).ToList();
            var sinDrr = campos.Where(b => b.ReferenceImage == null).Select(b => b.Id).ToList();
            if (sinDrr.Count > 0) { Avisos.Mostrar(owner, "Campos sin imagen DRR generada: " + string.Join(", ", sinDrr) + "\nGenerarlas en Eclipse y repetir.", "Guardar imágenes"); return false; }

            try
            {
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPacienteImagenes(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, legacy.DicomID);
                int n = 0;
                Mouse(true);
                foreach (var b in campos)
                    using (var bmp = Dibujar(b, plan, paciente))
                        bmp.Save(Path.Combine(carpeta, (++n) + "_" + Limpio(b.Id) + ".png"), ImageFormat.Png);
                Mouse(false);

                return true;
            }
            catch (Exception ex) { Mouse(false); Avisos.Mostrar(owner, "No se pudieron guardar las imágenes:\n" + ex, "Guardar imágenes"); return false; }
        }

        // posicionamiento 3D (tarea aparte, la pide el usuario); en mama y electrones se tildan todos los campos
        public static bool Posicionar(Patient paciente, PlanSetup plan, Window owner)
        {
            var legacy = LegacyEquipo.seleccionarEquipo(plan);
            var eq = Equipos.Buscar(plan.Beams.First().TreatmentUnit.Id);
            if (legacy == null || eq == null || !eq.GuardaImagenes) { Avisos.Mostrar(owner, "Este equipo no guarda imágenes.", "Posicionamiento"); return false; }
            try
            {
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPacienteImagenes(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, legacy.DicomID);
                bool auto = DetectorTecnica.EsMama(LectorPlan.Leer(plan)) || plan.Beams.Any(b => !b.IsSetupField && EsElectrones(b));
                Posicionamiento.Ejecutar(plan, carpeta, auto, owner);
                return true;
            }
            catch (Exception ex) { Mouse(false); Avisos.Mostrar(owner, "No se pudo completar el posicionamiento:\n" + ex, "Posicionamiento"); return false; }
        }

        // capturas sueltas del paciente (carpeta Imagenes del programa) que se suman a las imágenes del plan; tarea aparte, a pedido
        public static bool Capturas(Patient paciente, PlanSetup plan, Window owner)
        {
            var legacy = LegacyEquipo.seleccionarEquipo(plan);
            if (legacy == null) { Avisos.Mostrar(owner, "No se pudo determinar el equipo del plan.", "Capturas"); return false; }
            try
            {
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPacienteImagenes(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, legacy.DicomID);
                if (Extras(paciente, carpeta, owner) == 0) { Avisos.Mostrar(owner, "No hay capturas del paciente para sumar (o no se eligió ninguna).", "Capturas"); return false; }
                return true;
            }
            catch (Exception ex) { Avisos.Mostrar(owner, "No se pudieron guardar las capturas:\n" + ex, "Capturas"); return false; }
        }

        // orden natural por ID (Campo 2 < Campo 10), solo para los campos de setup
        static string Natural(string id) { return System.Text.RegularExpressions.Regex.Replace(id, @"\d+", m => m.Value.PadLeft(8, '0')); }
        static void Mouse(bool espera) { System.Windows.Input.Mouse.OverrideCursor = espera ? System.Windows.Input.Cursors.Wait : null; }
        static string Limpio(string s) { return string.Join("_", s.Split(Path.GetInvalidFileNameChars())); }
        static bool EsElectrones(Beam b) { return b.EnergyModeDisplayName != null && b.EnergyModeDisplayName.Contains("E"); }
        // campos de setup o estáticos (los arcos no llevan DRR única)
        static bool Elegible(Beam b) { return b.IsSetupField || b.ControlPoints.First().GantryAngle == b.ControlPoints.Last().GantryAngle; }

        // ---------- DRR ----------
        // El eje del campo se toma en el centro de la imagen (igual que el programa anterior).
        public static Bitmap Dibujar(Beam campo, PlanSetup plan, Patient paciente)
        {
            var img = campo.ReferenceImage;
            int w = img.XSize, h = img.YSize;
            var m = new int[w, h];
            img.GetVoxels(0, m);
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var px = new int[w * h];
            double ventana = img.Window > 0 ? img.Window : 1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int g = (int)Math.Max(0, Math.Min(255, m[x, y] * 255.0 / ventana)); // acotado: sin desborde
                    px[y * w + x] = Color.FromArgb(g, g, g).ToArgb();
                }
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, bd.Scan0, px.Length);
            bmp.UnlockBits(bd);

            var cp = campo.ControlPoints.First();
            double cx = img.XRes > 0 ? 10.0 / img.XRes : 1, cy = img.YRes > 0 ? 10.0 / img.YRes : 1; // píxeles por cm
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(w / 2f, h / 2f);
                g.RotateTransform(-(float)cp.CollimatorAngle); // mismo giro neto que el programa anterior
                Reglilla(g, w, h, cx, cy);
                var amarillo = new Pen(Color.Yellow, 1);
                var pen = campo.IsSetupField ? new Pen(Color.Cyan, 1) : amarillo;
                var j = cp.JawPositions;
                float x1 = (float)(j.X1 / 10 * cx), x2 = (float)(j.X2 / 10 * cx), y1 = (float)(-j.Y1 / 10 * cy), y2 = (float)(-j.Y2 / 10 * cy);
                g.DrawRectangle(pen, Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
                if (!campo.IsSetupField && cp.LeafPositions != null && cp.LeafPositions.Length > 0)
                    Laminas(g, campo, cp.LeafPositions, j.Y1, j.Y2, cx, cy, amarillo);
            }
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool iec = CalcIndep_Carpeta.crearPPF.EquipoEsIEC(campo);
                string texto = paciente.Name + "\n" + plan.Id + " - " + plan.Course.Id + "\n" + campo.Id + "\nGantry: " + CalcIndep_Carpeta.crearPPF.IECaVarian(cp.GantryAngle, iec) +
                    " - Col: " + CalcIndep_Carpeta.crearPPF.IECaVarian(cp.CollimatorAngle, iec) + "º\nDFP: " + Math.Round(campo.SSD / 10.0, 1) + "cm";
                g.DrawString(texto, new Font("Arial", 14), Brushes.Yellow, new RectangleF(30, 30, 450, 150));
            }
            return bmp;
        }

        // ejes y marcas cada cm (largas cada 5 cm) alrededor del centro, ya con la rotación del colimador aplicada
        internal static void Reglilla(Graphics g, int w, int h, double cx, double cy)
        {
            using (var p = new Pen(Color.Yellow, 1))
            {
                g.DrawLine(p, -w / 2f, 0, w / 2f, 0);
                g.DrawLine(p, 0, -h / 2f, 0, h / 2f);
                for (int i = 1; i * cx < w / 2.0; i++) { float t = i % 5 == 0 ? 5 : 2.5f; g.DrawLine(p, (float)(i * cx), -t, (float)(i * cx), t); g.DrawLine(p, (float)(-i * cx), -t, (float)(-i * cx), t); }
                for (int i = 1; i * cy < h / 2.0; i++) { float t = i % 5 == 0 ? 5 : 2.5f; g.DrawLine(p, -t, (float)(i * cy), t, (float)(i * cy)); g.DrawLine(p, -t, (float)(-i * cy), t, (float)(-i * cy)); }
            }
        }

        // bordes de las láminas (mm, desde Y1 = -borde inferior) según el MLC real del campo
        internal static double[] BordesLaminas(Beam campo, int pares)
        {
            string modelo = "";
            try { var mlc = campo.GetType().GetProperty("MLC"); var o = mlc == null ? null : mlc.GetValue(campo, null); if (o != null) modelo = (string)o.GetType().GetProperty("Model").GetValue(o, null) ?? ""; } catch { }
            var anchos = new List<double>();
            if (pares == 60 && modelo.IndexOf("HD", StringComparison.OrdinalIgnoreCase) >= 0)
            { for (int i = 0; i < 14; i++) anchos.Add(5); for (int i = 0; i < 32; i++) anchos.Add(2.5); for (int i = 0; i < 14; i++) anchos.Add(5); }
            else if (pares == 60)
            { for (int i = 0; i < 10; i++) anchos.Add(10); for (int i = 0; i < 40; i++) anchos.Add(5); for (int i = 0; i < 10; i++) anchos.Add(10); }
            else for (int i = 0; i < pares; i++) anchos.Add(400.0 / pares); // ponytail: MLC desconocido, láminas parejas en 40 cm
            double total = anchos.Sum(), y = -total / 2;
            var b = new double[pares + 1]; b[0] = y;
            for (int i = 0; i < pares; i++) { y += anchos[i]; b[i + 1] = y; }
            return b;
        }

        internal static void Laminas(Graphics g, Beam campo, float[,] L, double y1mm, double y2mm, double cx, double cy, Pen pen)
        {
            int n = L.GetLength(1);
            var by = BordesLaminas(campo, n);
            double ymin = Math.Min(y1mm, y2mm), ymax = Math.Max(y1mm, y2mm);
            Func<double, float> px = mm => (float)(mm / 10 * cx);
            Func<double, float> py = mm => (float)(-mm / 10 * cy);
            for (int i = 0; i < n; i++)
            {
                if (by[i + 1] <= ymin || by[i] >= ymax || L[0, i] == L[1, i]) continue;
                g.DrawLine(pen, px(L[0, i]), py(by[i]), px(L[0, i]), py(by[i + 1]));
                g.DrawLine(pen, px(L[1, i]), py(by[i]), px(L[1, i]), py(by[i + 1]));
                if (i + 1 < n && L[0, i + 1] != L[1, i + 1])
                {
                    g.DrawLine(pen, px(L[0, i]), py(by[i + 1]), px(L[0, i + 1]), py(by[i + 1]));
                    g.DrawLine(pen, px(L[1, i]), py(by[i + 1]), px(L[1, i + 1]), py(by[i + 1]));
                }
            }
        }

        // ---------- capturas extra del paciente (posicionamiento) ----------
        static int Extras(Patient paciente, string carpeta, Window owner)
        {
            string dir = Path.Combine(EtapaInforme.RutaPrograma, "Imagenes");
            if (!Directory.Exists(dir)) return 0;
            var archivos = Directory.GetFiles(dir).Where(f => CalcIndep_Carpeta.IO.ArchivoEsDePaciente(f, paciente.Id)).OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (archivos.Count == 0) return 0;

            var w = new Window { Title = "Imágenes extra del paciente", Width = 560, Height = 560, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Estilo.Preparar(w);
            var filas = new StackPanel { Margin = new Thickness(8) };
            var items = new List<Tuple<CheckBox, TextBox, string>>();
            for (int i = 0; i < archivos.Count; i++)
            {
                var bi = new System.Windows.Media.Imaging.BitmapImage();
                bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 180; bi.UriSource = new Uri(archivos[i]); bi.EndInit();
                var chk = new CheckBox { Content = "Incluir", IsChecked = true, Margin = new Thickness(8, 0, 0, 4) };
                var nom = new TextBox { Text = "Imagen" + i, Width = 200 };
                var der = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                der.Children.Add(chk); der.Children.Add(new TextBlock { Text = "Nombre:", Margin = new Thickness(8, 0, 0, 0) }); der.Children.Add(nom);
                var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                fila.Children.Add(new System.Windows.Controls.Image { Source = bi, Width = 180 }); fila.Children.Add(der);
                filas.Children.Add(fila);
                items.Add(Tuple.Create(chk, nom, archivos[i]));
            }
            int movidas = 0;
            var ok = new Button { Content = "Guardar seleccionadas", Margin = new Thickness(8), Padding = new Thickness(10, 3, 10, 3) };
            Estilo.Primario(ok);
            ok.Click += (s, e) =>
            {
                foreach (var it in items.Where(x => x.Item1.IsChecked == true))
                { File.Move(it.Item3, CalcIndep_Carpeta.IO.GetUniqueFilename(carpeta + @"\", Limpio(it.Item2.Text), "png")); movidas++; }
                w.Close();
            };
            var sp = new DockPanel();
            DockPanel.SetDock(ok, Dock.Bottom);
            sp.Children.Add(ok);
            sp.Children.Add(new ScrollViewer { Content = filas });
            w.Content = sp;
            w.ShowDialog();
            return movidas;
        }
    }
}
