using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep.Plugin
{
    // Imágenes de posicionamiento 3D (reemplaza las capturas de la vista 3D de Eclipse): superficie del BODY con render propio
    // (rasterizador por software, sin Viewport3D), isocentro, eje del haz, entrada en la piel y contorno del campo proyectado sobre la piel.
    // Todo lo de ESAPI se lee en el hilo de UI al abrir (Preparar); el render usa solo arrays y números.
    public static class Posicionamiento
    {
        const double SAD = 1000; // ponytail: todos los equipos son Varian con SAD 1000 mm

        class Malla { public double[] P; public int[] T; public double[] N; public double[] A; public double[] B; } // vértices xyz, triángulos, normales por vértice

        class Campo
        {
            public string Id;
            public double[] Iso, Dir, Bx, By; // Dir: del isocentro a la fuente (sistema del paciente, mm)
            public List<double[]> Apertura;   // polígono en el plano del isocentro (3D)
            public List<double[]> Contorno;   // puntos sobre la piel (null = corte)
            public double[] Entrada;          // donde el eje entra en la piel
            public bool Calculado;
            public double Az = 25, El = 10, Ancho = 450; // vista propia de cada campo
        }

        // ---------- geometría ----------
        static double[] Rot(double[] v, double[] e, double a) // Rodrigues, e unitario
        {
            double c = Math.Cos(a), s = Math.Sin(a), d = Dot(e, v);
            var x = Cross(e, v);
            return new[] { v[0] * c + x[0] * s + e[0] * d * (1 - c), v[1] * c + x[1] * s + e[1] * d * (1 - c), v[2] * c + x[2] * s + e[2] * d * (1 - c) };
        }
        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double[] Cross(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
        static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
        static double[] Mas(double[] a, double[] b, double k) { return new[] { a[0] + b[0] * k, a[1] + b[1] * k, a[2] + b[2] * k }; }
        static double Rad(double g) { return g * Math.PI / 180; }

        // ejes de la sala IEC 61217 (X derecha, Y hacia el gantry, Z arriba) -> coordenadas DICOM del paciente (x izquierda, y posterior, z cabeza)
        static double[] Paciente(double[] r, PatientOrientation o)
        {
            switch (o)
            {
                case PatientOrientation.HeadFirstProne: return new[] { -r[0], r[2], r[1] };
                case PatientOrientation.FeetFirstSupine: return new[] { -r[0], -r[2], -r[1] };
                case PatientOrientation.FeetFirstProne: return new[] { r[0], r[2], -r[1] };
                default: return new[] { r[0], -r[2], r[1] }; // HeadFirstSupine
            }
        }

        // dirección a la fuente y ejes X/Y del colimador, en el sistema del paciente.
        // ponytail: signos de colimador y camilla según IEC 61217; comparar contra la vista 3D de Eclipse y ajustar aquí si hace falta.
        static void Base(ControlPoint cp, PatientOrientation o, out double[] dir, out double[] bx, out double[] by)
        {
            double g = Rad(cp.GantryAngle), c = Rad(cp.CollimatorAngle), t = Rad(cp.PatientSupportAngle);
            Func<double[], double[]> f = v =>
            {
                var a = new[] { v[0] * Math.Cos(g) + v[2] * Math.Sin(g), v[1], -v[0] * Math.Sin(g) + v[2] * Math.Cos(g) }; // gantry: giro sobre Y
                var b = new[] { a[0] * Math.Cos(-t) - a[1] * Math.Sin(-t), a[0] * Math.Sin(-t) + a[1] * Math.Cos(-t), a[2] };  // camilla: giro sobre Z (el paciente gira con ella)
                return Paciente(b, o);
            };
            dir = f(new[] { 0.0, 0, 1 });
            // colimador: sentido contrario al IEC teórico; así queda alineado con el DRR del programa (validado contra el contorno de la piel en BALBONA)
            bx = f(new[] { Math.Cos(c), Math.Sin(c), 0 });
            by = f(new[] { -Math.Sin(c), Math.Cos(c), 0 });
        }

        static Malla LeerMalla(Structure body)
        {
            var g = body.MeshGeometry;
            var p = new double[g.Positions.Count * 3];
            for (int i = 0; i < g.Positions.Count; i++) { p[3 * i] = g.Positions[i].X; p[3 * i + 1] = g.Positions[i].Y; p[3 * i + 2] = g.Positions[i].Z; }
            var t = g.TriangleIndices.ToArray();
            var n = new double[p.Length];
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                int a = t[k] * 3, b = t[k + 1] * 3, c = t[k + 2] * 3;
                var nn = Cross(new[] { p[b] - p[a], p[b + 1] - p[a + 1], p[b + 2] - p[a + 2] }, new[] { p[c] - p[a], p[c + 1] - p[a + 1], p[c + 2] - p[a + 2] });
                foreach (int q in new[] { a, b, c }) { n[q] += nn[0]; n[q + 1] += nn[1]; n[q + 2] += nn[2]; }
            }
            for (int i = 0; i < n.Length; i += 3)
            {
                double l = Math.Sqrt(n[i] * n[i] + n[i + 1] * n[i + 1] + n[i + 2] * n[i + 2]);
                if (l > 0) { n[i] /= l; n[i + 1] /= l; n[i + 2] /= l; }
            }
            return new Malla { P = p, T = t, N = n };
        }

        static Campo Preparar(Beam b, PlanSetup plan)
        {
            var cp = b.ControlPoints.First();
            var c = new Campo { Id = b.Id };
            double[] dir, bx, by;
            Base(cp, plan.TreatmentOrientation, out dir, out bx, out by);
            var iso = b.IsocenterPosition;
            c.Iso = new[] { iso.x, iso.y, iso.z }; c.Dir = dir; c.Bx = bx; c.By = by;

            // abertura en coordenadas del colimador (mm, Y+ hacia arriba en el DRR): jaws y, si hay, láminas
            var j = cp.JawPositions; var L = cp.LeafPositions;
            var p2 = new List<double[]>();
            if (L != null && L.Length > 0)
            {
                int n = L.GetLength(1); var bl = EtapaImagenes.BordesLaminas(b, n);
                double ylo = Math.Min(j.Y1, j.Y2), yhi = Math.Max(j.Y1, j.Y2);
                var izq = new List<double[]>(); var der = new List<double[]>();
                for (int i = 0; i < n; i++)
                {
                    double lo = Math.Max(bl[i], ylo), hi = Math.Min(bl[i + 1], yhi);
                    double xa = Math.Max(L[0, i], j.X1), xb = Math.Min(L[1, i], j.X2);
                    if (hi <= lo || xb <= xa) continue;
                    izq.Add(new[] { xa, lo }); izq.Add(new[] { xa, hi }); der.Add(new[] { xb, lo }); der.Add(new[] { xb, hi });
                }
                izq.Reverse(); p2.AddRange(der); p2.AddRange(izq);
            }
            if (p2.Count < 3) p2 = new List<double[]> { new[] { j.X1, j.Y1 }, new[] { j.X2, j.Y1 }, new[] { j.X2, j.Y2 }, new[] { j.X1, j.Y2 } };
            c.Apertura = p2.Select(q => Mas(Mas(c.Iso, bx, q[0]), by, q[1])).ToList();

            return c;
        }

        // primer impacto del rayo con la malla (distancia t, o -1)
        static double Impacto(Malla m, double[] o, double[] d)
        {
            double best = double.MaxValue; var P = m.P; var T = m.T;
            for (int k = 0; k + 2 < T.Length; k += 3)
            {
                int a = T[k] * 3, b = T[k + 1] * 3, c = T[k + 2] * 3;
                double e1x = P[b] - P[a], e1y = P[b + 1] - P[a + 1], e1z = P[b + 2] - P[a + 2];
                double e2x = P[c] - P[a], e2y = P[c + 1] - P[a + 1], e2z = P[c + 2] - P[a + 2];
                double px = d[1] * e2z - d[2] * e2y, py = d[2] * e2x - d[0] * e2z, pz = d[0] * e2y - d[1] * e2x;
                double det = e1x * px + e1y * py + e1z * pz;
                if (Math.Abs(det) < 1e-12) continue;
                double inv = 1 / det, tx = o[0] - P[a], ty = o[1] - P[a + 1], tz = o[2] - P[a + 2];
                double u = (tx * px + ty * py + tz * pz) * inv; if (u < 0 || u > 1) continue;
                double qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
                double v = (d[0] * qx + d[1] * qy + d[2] * qz) * inv; if (v < 0 || u + v > 1) continue;
                double t = (e2x * qx + e2y * qy + e2z * qz) * inv;
                if (t > 1e-6 && t < best) best = t;
            }
            return best == double.MaxValue ? -1 : best;
        }

        // contorno del campo sobre la piel (rayos desde la fuente por el borde de la abertura) y punto de entrada del eje
        static void Calcular(Malla m, Campo c)
        {
            if (c.Calculado) return;
            var fuente = Mas(c.Iso, c.Dir, SAD);
            var muestras = new List<double[]>();
            for (int i = 0; i < c.Apertura.Count; i++)
            {
                var p = c.Apertura[i]; var q = c.Apertura[(i + 1) % c.Apertura.Count];
                double len = Math.Sqrt(Dot(Sub(q, p), Sub(q, p)));
                int n = Math.Max(1, (int)Math.Ceiling(len / 4));
                for (int s = 0; s < n; s++) muestras.Add(Mas(p, Sub(q, p), (double)s / n));
            }
            var hit = new double[muestras.Count][];
            Parallel.For(0, muestras.Count, i =>
            {
                var d = Sub(muestras[i], fuente); double l = Math.Sqrt(Dot(d, d)); d = new[] { d[0] / l, d[1] / l, d[2] / l };
                double t = Impacto(m, fuente, d);
                hit[i] = t < 0 ? null : Mas(fuente, d, t);
            });
            c.Contorno = hit.ToList(); if (hit.Length > 0) c.Contorno.Add(hit[0]); // cierra el polígono
            var de = Sub(c.Iso, fuente); double ld = Math.Sqrt(Dot(de, de)); de = new[] { de[0] / ld, de[1] / ld, de[2] / ld };
            double te = Impacto(m, fuente, de);
            c.Entrada = te < 0 ? null : Mas(fuente, de, te);
            c.Calculado = true;
        }

        // ---------- render ----------
        static Bitmap Render(Malla m, Campo c, double az, double el, double ancho, int W, int H)
        {
            // cámara: la del haz (desde la fuente, arriba = eje Y del colimador) girada az (izq/der) y el (arriba/abajo)
            var r1 = Rot(c.Bx, c.By, Rad(az)); var b1 = Rot(c.Dir, c.By, Rad(az));
            var back = Rot(b1, r1, Rad(el)); var up = Rot(c.By, r1, Rad(el));
            const double D = 1000;
            var C = Mas(c.Iso, back, D); double f = W / ancho * D;
            int nv = m.P.Length / 3;
            var sx = new double[nv]; var sy = new double[nv]; var sz = new double[nv]; var sh = new double[nv];
            for (int v = 0; v < nv; v++)
            {
                var d = new[] { m.P[3 * v] - C[0], m.P[3 * v + 1] - C[1], m.P[3 * v + 2] - C[2] };
                double xc = Dot(d, r1), yc = Dot(d, up), zc = -Dot(d, back);
                sz[v] = zc; sx[v] = W / 2.0 + f * xc / zc; sy[v] = H / 2.0 - f * yc / zc;
                sh[v] = 0.2 + 0.8 * Math.Abs(m.N[3 * v] * back[0] + m.N[3 * v + 1] * back[1] + m.N[3 * v + 2] * back[2]);
            }
            var zb = new float[W * H]; for (int i = 0; i < zb.Length; i++) zb[i] = float.MaxValue;
            var gris = new float[W * H];
            var T = m.T;
            for (int k = 0; k + 2 < T.Length; k += 3)
            {
                int i0 = T[k], i1 = T[k + 1], i2 = T[k + 2];
                if (sz[i0] < 20 || sz[i1] < 20 || sz[i2] < 20) continue;
                double x0 = sx[i0], y0 = sy[i0], x1 = sx[i1], y1 = sy[i1], x2 = sx[i2], y2 = sy[i2];
                double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (Math.Abs(area) < 1e-12) continue;
                int xa = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2)))), xb = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
                int ya = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2)))), yb = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
                double z0 = 1 / sz[i0], z1 = 1 / sz[i1], z2 = 1 / sz[i2];
                for (int y = ya; y <= yb; y++)
                    for (int x = xa; x <= xb; x++)
                    {
                        double px = x + 0.5, py = y + 0.5;
                        double w0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) / area, w1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) / area, w2 = 1 - w0 - w1;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        double iz = w0 * z0 + w1 * z1 + w2 * z2, z = 1 / iz; int idx = y * W + x;
                        if (z >= zb[idx]) continue;
                        zb[idx] = (float)z;
                        gris[idx] = (float)((w0 * sh[i0] * z0 + w1 * sh[i1] * z1 + w2 * sh[i2] * z2) / iz);
                    }
            }
            var px32 = new int[W * H];
            for (int i = 0; i < px32.Length; i++) { int g = zb[i] == float.MaxValue ? 0 : (int)Math.Max(0, Math.Min(255, gris[i] * 235)); px32[i] = Color.FromArgb(g, g, g).ToArgb(); }
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px32, 0, bd.Scan0, px32.Length);
            bmp.UnlockBits(bd);

            // punto 3D -> pantalla; visible si no lo tapa la piel (tolerancia 4 mm)
            Func<double[], double[]> proy = p =>
            {
                var d = Sub(p, C); double zc = -Dot(d, back);
                return new[] { W / 2.0 + f * Dot(d, r1) / zc, H / 2.0 - f * Dot(d, up) / zc, zc };
            };
            Func<double[], bool> visible = p =>
            {
                var s = proy(p); int x = (int)s[0], y = (int)s[1];
                return x >= 0 && y >= 0 && x < W && y < H && s[2] <= zb[y * W + x] + 4;
            };
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var naranja = new Pen(Color.Orange, 2))
                    for (int i = 0; i + 1 < c.Contorno.Count; i++)
                    {
                        var p = c.Contorno[i]; var q = c.Contorno[i + 1];
                        if (p == null || q == null || Dot(Sub(p, q), Sub(p, q)) > 400 || !visible(p) || !visible(q)) continue;
                        var a = proy(p); var b = proy(q);
                        g.DrawLine(naranja, (float)a[0], (float)a[1], (float)b[0], (float)b[1]);
                    }
                // eje del haz: del isocentro hacia la fuente, pasando la entrada en la piel
                double largo = c.Entrada != null ? Math.Sqrt(Dot(Sub(c.Entrada, c.Iso), Sub(c.Entrada, c.Iso))) + 120 : 300;
                var i0 = proy(c.Iso); var i1 = proy(Mas(c.Iso, c.Dir, largo));
                using (var amarillo = new Pen(Color.Yellow, 2)) g.DrawLine(amarillo, (float)i0[0], (float)i0[1], (float)i1[0], (float)i1[1]);
                g.FillEllipse(Brushes.Yellow, (float)i0[0] - 5, (float)i0[1] - 5, 10, 10);
                if (c.Entrada != null)
                {
                    var e = proy(c.Entrada);
                    using (var aro = new Pen(Color.Yellow, 2)) g.DrawEllipse(aro, (float)e[0] - 5, (float)e[1] - 5, 10, 10);
                }
                using (var fuente = new System.Drawing.Font("Arial", 10)) g.DrawString(c.Id, fuente, Brushes.Yellow, 6, 4);
            }
            return bmp;
        }

        static System.Windows.Media.Imaging.BitmapImage Fuente(Bitmap bmp)
        {
            var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png); ms.Position = 0;
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit();
            return bi;
        }

        // ---------- ventana ----------
        // devuelve la cantidad de imágenes guardadas; preseleccionar: todos los campos tildados (mama, electrones)
        public static int Ejecutar(PlanSetup plan, string carpeta, bool preseleccionar, Window owner)
        {
            var body = plan.StructureSet.Structures.FirstOrDefault(s => s.DicomType == "EXTERNAL" && !s.IsEmpty);
            if (body == null) { Avisos.Mostrar(owner, "El plan no tiene estructura BODY.", "Posicionamiento 3D"); return 0; }
            Malla malla; List<Campo> campos;
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                malla = LeerMalla(body);
                campos = plan.Beams.Where(b => !b.IsSetupField).Select(b => Preparar(b, plan)).ToList();
            }
            catch (Exception ex) { Avisos.Mostrar(owner, "No se pudo leer la geometría:\n" + ex, "Posicionamiento 3D"); return 0; }
            finally { System.Windows.Input.Mouse.OverrideCursor = null; }
            if (campos.Count == 0) return 0;

            const int W = 560, H = 500;
            var w = new Window { Title = "Posicionamiento 3D", Width = 900, Height = 640, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Estilo.Preparar(w);
            var lista = new ListBox { Height = 200 };
            var filas = new List<Tuple<CheckBox, TextBox, Campo>>();
            foreach (var c in campos)
            {
                var chk = new CheckBox { IsChecked = preseleccionar, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                var nom = new TextBox { Text = c.Id, Width = 150 };
                var fila = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                fila.Children.Add(chk); fila.Children.Add(nom);
                lista.Items.Add(fila); filas.Add(Tuple.Create(chk, nom, c));
            }
            var img = new System.Windows.Controls.Image { Width = W, Height = H, Stretch = System.Windows.Media.Stretch.Uniform, Cursor = System.Windows.Input.Cursors.SizeAll };
            var estado = new TextBlock { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            Func<Campo, double, Bitmap> dibujar = (c, esc) => { Calcular(malla, c); return Render(malla, c, c.Az, c.El, c.Ancho, (int)(W * esc), (int)(H * esc)); };
            bool arrastrando = false; // mientras se arrastra se dibuja a media resolución; al soltar, completa
            bool pendiente = false;
            Action refrescar = () =>
            {
                if (lista.SelectedIndex < 0 || pendiente) return;
                pendiente = true;
                w.Dispatcher.BeginInvoke(new Action(() =>
                {
                    pendiente = false;
                    if (lista.SelectedIndex < 0) return;
                    if (!arrastrando) System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                    var reloj = System.Diagnostics.Stopwatch.StartNew();
                    try { using (var bmp = dibujar(filas[lista.SelectedIndex].Item3, arrastrando ? 0.5 : 1)) img.Source = Fuente(bmp); estado.Text = "Último dibujo: " + reloj.ElapsedMilliseconds + " ms"; }
                    catch (Exception ex) { estado.Text = "Error: " + ex.Message; }
                    finally { if (!arrastrando) System.Windows.Input.Mouse.OverrideCursor = null; }
                }), System.Windows.Threading.DispatcherPriority.Background);
            };
            lista.SelectionChanged += (s, e) => refrescar();

            // mouse: izquierdo arrastrar = girar; derecho arrastrar (o rueda) = acercar/alejar
            Func<Campo> actual = () => filas[lista.SelectedIndex].Item3;
            Func<double, double, double, double> acotar = (v, mn, mx) => Math.Max(mn, Math.Min(mx, v));
            System.Windows.Point? ultimo = null; System.Windows.Input.MouseButton boton = System.Windows.Input.MouseButton.Left;
            img.MouseDown += (s, e) =>
            {
                if (lista.SelectedIndex < 0 || (e.ChangedButton != System.Windows.Input.MouseButton.Left && e.ChangedButton != System.Windows.Input.MouseButton.Right)) return;
                ultimo = e.GetPosition(img); boton = e.ChangedButton; arrastrando = true; img.CaptureMouse();
            };
            img.MouseMove += (s, e) =>
            {
                if (ultimo == null || lista.SelectedIndex < 0) return;
                var p = e.GetPosition(img); double dx = p.X - ultimo.Value.X, dy = p.Y - ultimo.Value.Y; ultimo = p;
                var c = actual();
                if (boton == System.Windows.Input.MouseButton.Left) { c.Az = acotar(c.Az + dx * 0.3, -90, 90); c.El = acotar(c.El - dy * 0.3, -70, 70); }
                else c.Ancho = acotar(c.Ancho * Math.Exp(dy * 0.005), 200, 900);
                refrescar();
            };
            img.MouseUp += (s, e) =>
            {
                if (ultimo == null) return;
                ultimo = null; arrastrando = false; img.ReleaseMouseCapture(); refrescar();
            };
            img.MouseWheel += (s, e) =>
            {
                if (lista.SelectedIndex < 0) return;
                var c = actual(); c.Ancho = acotar(c.Ancho * (e.Delta > 0 ? 0.9 : 1.1), 200, 900); refrescar();
            };

            int guardadas = 0;
            var ok = new Button { Content = "Guardar tildados", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 8, 0, 0) };
            Estilo.Primario(ok);
            ok.Click += (s, e) =>
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                try
                {
                    foreach (var f in filas.Where(x => x.Item1.IsChecked == true))
                        using (var bmp = dibujar(f.Item3, 1))
                        {
                            string nombre = string.Join("_", f.Item2.Text.Split(Path.GetInvalidFileNameChars()));
                            bmp.Save(CalcIndep_Carpeta.IO.GetUniqueFilename(carpeta + @"\", nombre, "png"), ImageFormat.Png); guardadas++;
                        }
                    w.Close();
                }
                catch (Exception ex) { estado.Text = "No se pudo guardar: " + ex.Message; }
                finally { System.Windows.Input.Mouse.OverrideCursor = null; }
            };
            var cerrar = new Button { Content = "Omitir", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 4, 0, 0) };
            cerrar.Click += (s, e) => w.Close();
            var izq = new StackPanel { Width = 250, Margin = new Thickness(8) };
            izq.Children.Add(new TextBlock { Text = "Campos (tildar los que se guardan; el nombre es el del archivo):", TextWrapping = TextWrapping.Wrap });
            izq.Children.Add(lista);
            izq.Children.Add(new TextBlock { Text = "En la imagen: botón izquierdo y arrastrar = girar; botón derecho y arrastrar (o rueda) = acercar / alejar.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = Estilo.Suave });
            izq.Children.Add(ok); izq.Children.Add(cerrar); izq.Children.Add(estado);
            var dock = new DockPanel();
            DockPanel.SetDock(izq, Dock.Left);
            dock.Children.Add(izq); dock.Children.Add(img);
            w.Content = dock;
            lista.SelectedIndex = 0;
            w.ShowDialog();
            return guardadas;
        }
    }
}
