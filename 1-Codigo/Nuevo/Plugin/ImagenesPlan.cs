using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep.Plugin
{
    // Cortes axial / sagital / coronal por el centro del PTV, con curvas de isodosis (107/100/95/80/50 % de la prescripción,
    // solo líneas) y contorno de las estructuras elegidas. PNG en memoria. Supone imagen sin inclinación (ejes de la imagen = ejes DICOM).
    // Dosis: volumen leído una vez con Dose.GetVoxels e interpolado (trilineal); se dibuja al doble de la resolución de la CT.
    // Axial recortado al body (+ margen); sagital/coronal a imagen completa.
    public static class ImagenesPlan
    {
        const int ESCALA = 2;           // píxeles de salida por voxel de CT
        const int SUPER = 2;            // sobremuestreo interno (se reduce al final con filtro: líneas suaves)
        const double MARGEN_Z_MM = 50;  // sagital/coronal: cortes a cada lado de los PTV
        const double MARGEN_MM = 15;    // aire alrededor del body en el axial
        // niveles por defecto: % de la prescripción
        public static readonly double[] PorcentajesDefecto = { 107, 100, 95, 80, 50 };
        // Presets: PresetsIsodosis.txt en la carpeta del programa. Una línea por preset: "nombre ; 107, 100, 95" (% de la prescripción).
        // Se eligen de una lista en el informe (los planes no tienen nombres estandarizados); '#' = comentario.
        public static List<KeyValuePair<string, double[]>> Presets()
        {
            var r = new List<KeyValuePair<string, double[]>>();
            try
            {
                string f = Path.Combine(EtapaInforme.RutaPrograma, "PresetsIsodosis.txt");
                if (!File.Exists(f)) return r;
                foreach (var linea in File.ReadAllLines(f))
                {
                    var t = linea.Trim(); if (t.Length == 0 || t[0] == '#') continue;
                    var partes = t.Split(';'); if (partes.Length != 2 || partes[0].Trim().Length == 0) continue;
                    var v = new List<double>(); double d;
                    foreach (var x in partes[1].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        if (double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) && d > 0) v.Add(d);
                    if (v.Count > 0) r.Add(new KeyValuePair<string, double[]>(partes[0].Trim(), v.OrderByDescending(x => x).ToArray()));
                }
            }
            catch { } // archivo ilegible: queda solo el de siempre
            return r;
        }
        static readonly Color[] Paleta = { Color.DeepSkyBlue, Color.Cyan, Color.LimeGreen, Color.Yellow, Color.Orange, Color.OrangeRed, Color.Red, Color.Magenta };
        // color del nivel i de n (ordenados de menor a mayor dosis): de frío a caliente
        static Color[] Colorear(int n) { return Enumerable.Range(0, n).Select(i => n == 1 ? Color.Red : Paleta[(int)Math.Round(i * (Paleta.Length - 1.0) / (n - 1))]).ToArray(); }

        // centro del PTV "alto"; si no el PTV más grande; si no el isocentro del primer campo
        public static VVector Centro(PlanningItem plan, PlanSetup primero, Structure centrarEn)
        {
            if (centrarEn != null && !centrarEn.IsEmpty) return centrarEn.CenterPoint;
            var ptvs = primero.StructureSet.Structures.Where(s => s.DicomType == "PTV" && !s.IsEmpty).ToList();
            var alto = ptvs.FirstOrDefault(s => s.Id.IndexOf("high", StringComparison.OrdinalIgnoreCase) >= 0 || s.Id.IndexOf("alt", StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? ptvs.OrderByDescending(s => s.Volume).FirstOrDefault();
            if (alto != null) return alto.CenterPoint;
            return primero.Beams.First(b => !b.IsSetupField).IsocenterPosition;
        }

        // dosis en cGy, interpolada
        class Dosis
        {
            readonly int kIni, kFin; readonly float[][,] v; readonly int nx, ny, nz; readonly double ox, oy, oz, rx, ry, rz;
            public Dosis(Dose d, double prescripta, double zMin, double zMax)
            {
                nx = d.XSize; ny = d.YSize; nz = d.ZSize; ox = d.Origin.x; oy = d.Origin.y; oz = d.Origin.z; rx = d.XRes; ry = d.YRes; rz = d.ZRes;
                var d0 = d.VoxelToDoseValue(0); var d1 = d.VoxelToDoseValue(1);
                double f = d0.Unit == DoseValue.DoseUnit.Percent ? prescripta / 100 : d0.Unit == DoseValue.DoseUnit.Gy ? 100 : 1; // a cGy
                double off = d0.Dose * f, paso = (d1.Dose - d0.Dose) * f; // dosis en cGy = off + paso * valor crudo
                // solo los cortes de dosis dentro de [zMin, zMax]
                kIni = Math.Max(0, (int)Math.Floor((zMin - oz) / rz)); kFin = Math.Min(nz - 1, (int)Math.Ceiling((zMax - oz) / rz));
                v = new float[nz][,];
                var buf = new int[nx, ny];
                for (int k = kIni; k <= kFin; k++)
                {
                    d.GetVoxels(k, buf);
                    var p = new float[nx, ny];
                    for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) p[i, j] = (float)(off + paso * buf[i, j]);
                    v[k] = p;
                }
            }
            public double En(double x, double y, double z)
            {
                double fx = (x - ox) / rx, fy = (y - oy) / ry, fz = (z - oz) / rz;
                if (fx < 0 || fy < 0 || fx > nx - 1 || fy > ny - 1 || fz < kIni || fz > kFin) return 0;
                int i = Math.Min((int)fx, Math.Max(0, nx - 2)), j = Math.Min((int)fy, Math.Max(0, ny - 2)), k = Math.Min((int)fz, Math.Max(0, nz - 2));
                double tx = fx - i, ty = fy - j, tz = fz - k;
                int i1 = Math.Min(i + 1, nx - 1), j1 = Math.Min(j + 1, ny - 1), k1 = Math.Min(k + 1, kFin); if (k < kIni) k = kIni; if (k1 < k) k1 = k;
                double c0 = Bil(v[k], i, j, i1, j1, tx, ty), c1 = Bil(v[k1], i, j, i1, j1, tx, ty);
                return c0 + (c1 - c0) * tz;
            }
            static double Bil(float[,] p, int i, int j, int i1, int j1, double tx, double ty)
            {
                double a = p[i, j] + (p[i1, j] - p[i, j]) * tx, b = p[i, j1] + (p[i1, j1] - p[i, j1]) * tx;
                return a + (b - a) * ty;
            }
        }

        // [axial, sagital, coronal]
        public static List<byte[]> Generar(PlanningItem plan, PlanSetup primero, List<Structure> estructuras, Structure centrarEn, double[] nivelesCGy, double prescripta)
        {
            cacheContornos.Clear();
            var img = primero.StructureSet.Image;
            var c = Centro(plan, primero, centrarEn);
            var niveles = nivelesCGy.OrderBy(x => x).ToArray();
            int ci = Lim((int)Math.Round((c.x - img.Origin.x) / img.XRes), img.XSize);
            int cj = Lim((int)Math.Round((c.y - img.Origin.y) / img.YRes), img.YSize);
            int ck = Lim((int)Math.Round((c.z - img.Origin.z) / img.ZRes), img.ZSize);

            // rango en z: PTV elegidos (si no hay, todas las elegidas) y el centro, con MARGEN_Z_MM de cada lado
            var base_ = estructuras.Where(x => x.DicomType == "PTV" && !x.IsEmpty).ToList();
            if (base_.Count == 0) base_ = estructuras.Where(x => !x.IsEmpty).ToList();
            double zMin = c.z, zMax = c.z;
            foreach (var x in base_) { var bz = x.MeshGeometry.Bounds; zMin = Math.Min(zMin, bz.Z); zMax = Math.Max(zMax, bz.Z + bz.SizeZ); }
            zMin -= MARGEN_Z_MM; zMax += MARGEN_Z_MM;
            int kMin = Lim((int)Math.Floor((zMin - img.Origin.z) / img.ZRes), img.ZSize), kMax = Lim((int)Math.Ceiling((zMax - img.Origin.z) / img.ZRes), img.ZSize);
            var dosis = new Dosis(plan.Dose, prescripta, zMin, zMax);

            var cortes = new int[img.ZSize][,];
            for (int k = kMin; k <= kMax; k++) { var b = new int[img.XSize, img.YSize]; img.GetVoxels(k, b); cortes[k] = b; }
            // HU = lineal en el valor crudo: 2 llamadas a ESAPI en vez de una por muestra (y permite paralelizar)
            double hu0 = img.VoxelToDisplayValue(0), huP = img.VoxelToDisplayValue(1) - hu0;
            Func<int, int, int, double> hu = (i, j, k) => hu0 + huP * cortes[k][i, j];
            int xs = img.XSize, ys = img.YSize; // ESAPI solo en el hilo de UI: los lambdas del Parallel.For usan solo locales

            // recorte axial: body del corte ck
            int a0 = 0, a1 = img.XSize - 1, b0 = 0, b1 = img.YSize - 1;
            var body = primero.StructureSet.Structures.FirstOrDefault(s => s.DicomType == "EXTERNAL" && !s.IsEmpty);
            if (body != null)
            {
                var pts = body.GetContoursOnImagePlane(ck).SelectMany(p => p).ToList();
                if (pts.Count > 0)
                {
                    a0 = Lim((int)Math.Floor((pts.Min(p => p.x) - MARGEN_MM - img.Origin.x) / img.XRes), img.XSize);
                    a1 = Lim((int)Math.Ceiling((pts.Max(p => p.x) + MARGEN_MM - img.Origin.x) / img.XRes), img.XSize);
                    b0 = Lim((int)Math.Floor((pts.Min(p => p.y) - MARGEN_MM - img.Origin.y) / img.YRes), img.YSize);
                    b1 = Lim((int)Math.Ceiling((pts.Max(p => p.y) + MARGEN_MM - img.Origin.y) / img.YRes), img.YSize);
                }
            }

            // sagital/coronal: ancho recortado al body completo (+ margen), como el axial; así el alto del PDF puede crecer
            int sa0 = 0, sa1 = img.YSize - 1, ca0 = 0, ca1 = img.XSize - 1;
            if (body != null)
            {
                var bb = body.MeshGeometry.Bounds;
                sa0 = Lim((int)Math.Floor((bb.Y - MARGEN_MM - img.Origin.y) / img.YRes), img.YSize);
                sa1 = Lim((int)Math.Ceiling((bb.Y + bb.SizeY + MARGEN_MM - img.Origin.y) / img.YRes), img.YSize);
                ca0 = Lim((int)Math.Floor((bb.X - MARGEN_MM - img.Origin.x) / img.XRes), img.XSize);
                ca1 = Lim((int)Math.Ceiling((bb.X + bb.SizeX + MARGEN_MM - img.Origin.x) / img.XRes), img.XSize);
            }
            var vistas = new List<byte[]>();
            // axial: (a,b)=(i,j) en el corte ck
            vistas.Add(Dibujar(img, dosis, a0, a1, b0, b1, 1.0, false,
                (a, b) => new[] { a, b, (double)ck },
                (a, b) => Bil((i, j) => hu(i, j, ck), a, b, 0, xs - 1, 0, ys - 1),
                null, estructuras, ck, niveles));
            // sagital: (a,b)=(j,k) en el plano i=ci
            vistas.Add(Dibujar(img, dosis, sa0, sa1, kMin, kMax, img.ZRes / img.YRes, true,
                (a, b) => new[] { (double)ci, a, b },
                (a, b) => Bil((j, k) => hu(ci, j, k), a, b, 0, ys - 1, kMin, kMax),
                (s, k) => Cruces(s, k, img, false, ci * img.XRes + img.Origin.x), estructuras, -1, niveles));
            // coronal: (a,b)=(i,k) en el plano j=cj
            vistas.Add(Dibujar(img, dosis, ca0, ca1, kMin, kMax, img.ZRes / img.XRes, true,
                (a, b) => new[] { a, (double)cj, b },
                (a, b) => Bil((i, k) => hu(i, cj, k), a, b, 0, xs - 1, kMin, kMax),
                (s, k) => Cruces(s, k, img, true, cj * img.YRes + img.Origin.y), estructuras, -1, niveles));
            return vistas;
        }

        // interpolación bilineal de f(i,j) en (a,b) fraccionarios, acotada a [a0,a1]x[b0,b1]
        static double Bil(Func<int, int, double> f, double a, double b, int a0, int a1, int b0, int b1)
        {
            a = Math.Max(a0, Math.Min(a1, a)); b = Math.Max(b0, Math.Min(b1, b));
            int i = (int)Math.Floor(a), j = (int)Math.Floor(b);
            int i1 = Math.Min(i + 1, a1), j1 = Math.Min(j + 1, b1);
            double tx = a - i, ty = b - j;
            double p = f(i, j) + (f(i1, j) - f(i, j)) * tx, q = f(i, j1) + (f(i1, j1) - f(i, j1)) * tx;
            return p + (q - p) * ty;
        }

        static int Lim(int v, int n) { return Math.Max(0, Math.Min(n - 1, v)); }

        // contornos por (estructura, corte): sagital y coronal piden los mismos; se limpia en cada Generar
        static readonly Dictionary<Tuple<Structure, int>, VVector[][]> cacheContornos = new Dictionary<Tuple<Structure, int>, VVector[][]>();

        // coordenadas (en voxel, eje a) donde los contornos del corte k cruzan la recta y=const (coronal) o x=const (sagital); par/impar = entra/sale
        static List<double> Cruces(Structure s, int k, VMS.TPS.Common.Model.API.Image img, bool rectaY, double valor)
        {
            var r = new List<double>();
            var key = Tuple.Create(s, k);
            VVector[][] polys;
            if (!cacheContornos.TryGetValue(key, out polys)) cacheContornos[key] = polys = s.GetContoursOnImagePlane(k);
            foreach (var poly in polys)
                for (int n = 0; n < poly.Length; n++)
                {
                    var p = poly[n]; var q = poly[(n + 1) % poly.Length];
                    double pu = rectaY ? p.y : p.x, qu = rectaY ? q.y : q.x; // coordenada fija
                    if ((pu < valor) == (qu < valor)) continue;
                    double t = (valor - pu) / (qu - pu);
                    double pv = rectaY ? p.x + (q.x - p.x) * t : p.y + (q.y - p.y) * t;
                    r.Add(rectaY ? (pv - img.Origin.x) / img.XRes : (pv - img.Origin.y) / img.YRes);
                }
            r.Sort();
            return r;
        }

        // bloque de n x n píxeles (línea más gruesa)
        static void Marca(int[] px, int w, int h, int x, int y, int n, int col)
        {
            for (int dy = 0; dy < n && y + dy < h; dy++) for (int dx = 0; dx < n && x + dx < w; dx++) px[(y + dy) * w + x + dx] = col;
        }

        // Dibuja el plano [a0..a1]x[b0..b1] (índices de voxel). mapa(a,b)->(i,j,k) fraccionarios; ct(a,b)->HU.
        // invertirB: z hacia arriba (sagital/coronal). escalaB: alto del voxel relativo al ancho. cruces != null: máscara de estructuras por intersección de contornos axiales.
        static byte[] Dibujar(VMS.TPS.Common.Model.API.Image img, Dosis dosis, int a0, int a1, int b0, int b1, double escalaB, bool invertirB,
            Func<double, double, double[]> mapa, Func<double, double, double> ct,
            Func<Structure, int, List<double>> cruces, List<Structure> estructuras, int kAxial, double[] niveles)
        {
            int na = a1 - a0 + 1, nb = b1 - b0 + 1;
            int E = ESCALA * SUPER;
            int w = na * E, h = (int)Math.Round(nb * escalaB * E); h -= h % SUPER;
            var px = new int[w * h];
            var lv = new int[w * h];
            var colores = Colorear(niveles.Length);
            Func<int, double> aDe = x => a0 + (x + 0.5) / E - 0.5;
            Func<int, double> bDe = y => invertirB ? b1 - (y + 0.5) / (escalaB * E) + 0.5 : b0 + (y + 0.5) / (escalaB * E) - 0.5;
            double ox = img.Origin.x, oy = img.Origin.y, oz = img.Origin.z, xr = img.XRes, yr = img.YRes, zr = img.ZRes; // ESAPI tiene afinidad de hilo
            System.Threading.Tasks.Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    double a = aDe(x), b = bDe(y);
                    int g = (int)Math.Max(0, Math.Min(255, (ct(a, b) + 160) / 400.0 * 255)); // ventana 400 / nivel 40
                    px[y * w + x] = Color.FromArgb(g, g, g).ToArgb();
                    var m = mapa(a, b);
                    double rel = dosis.En(ox + m[0] * xr, oy + m[1] * yr, oz + m[2] * zr);
                    int n = 0; while (n < niveles.Length && rel >= niveles[n]) n++;
                    lv[y * w + x] = n;
                }
            });
            // curvas de isodosis: solo el borde donde cambia el nivel (color del umbral más alto), sin relleno
            for (int y = 0; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                {
                    int l = lv[y * w + x], r = lv[y * w + x + 1], d = lv[(y + 1) * w + x];
                    int mx = Math.Max(l, Math.Max(r, d)), mn = Math.Min(l, Math.Min(r, d));
                    if (mx == mn) continue;
                    Marca(px, w, h, x, y, 3, colores[mx - 1].ToArgb());
                }
            // contornos de estructuras en sagital/coronal: máscara por plano axial, borde en píxeles de salida
            if (cruces != null)
                foreach (var s in estructuras)
                {
                    var masc = new double[na, nb]; // cobertura de cada voxel por el interior (0..1), luego se interpola
                    for (int k = b0; k <= b1; k++)
                    {
                        var c = cruces(s, k);
                        for (int n = 0; n + 1 < c.Count; n += 2)
                            for (int a = Math.Max(a0, (int)Math.Floor(c[n] + 0.5)); a <= Math.Min(a1, (int)Math.Ceiling(c[n + 1] - 0.5)); a++)
                                masc[a - a0, k - b0] += Math.Max(0, Math.Min(a + 0.5, c[n + 1]) - Math.Max(a - 0.5, c[n]));
                    }
                    // suavizado [1 2 1]/4 (2 pasadas, en ambos ejes): quita la escalera entre cortes
                    for (int pasada = 0; pasada < 2; pasada++)
                    {
                        var t = (double[,])masc.Clone();
                        for (int i = 0; i < na; i++)
                            for (int j = 0; j < nb; j++)
                                masc[i, j] = (t[Math.Max(i - 1, 0), j] + 2 * t[i, j] + t[Math.Min(i + 1, na - 1), j]) / 4;
                        t = (double[,])masc.Clone();
                        for (int i = 0; i < na; i++)
                            for (int j = 0; j < nb; j++)
                                masc[i, j] = (t[i, Math.Max(j - 1, 0)] + 2 * t[i, j] + t[i, Math.Min(j + 1, nb - 1)]) / 4;
                    }
                    // caja de píxeles donde la máscara no es nula (el resto no se evalúa: ahorra tiempo)
                    int ya = h, yb = -1, xa = w, xb = -1;
                    for (int i = 0; i < na; i++)
                        for (int j = 0; j < nb; j++)
                            if (masc[i, j] > 0.01)
                            {
                                int x0 = (int)((i - 1.5) * E), x1 = (int)((i + 1.5) * E) + 1;
                                int jj = invertirB ? (b1 - (j + b0)) : j; // fila aprox. en voxeles desde arriba
                                int y0 = (int)((jj - 1.5) * escalaB * E), y1 = (int)((jj + 1.5) * escalaB * E) + 1;
                                xa = Math.Min(xa, x0); xb = Math.Max(xb, x1); ya = Math.Min(ya, y0); yb = Math.Max(yb, y1);
                            }
                    xa = Math.Max(0, xa); ya = Math.Max(0, ya); xb = Math.Min(w - 1, xb); yb = Math.Min(h - 1, yb);
                    int col = Color.FromArgb(s.Color.R, s.Color.G, s.Color.B).ToArgb();
                    // interior = cobertura interpolada >= 0.5 (borde suave entre cortes)
                    var dentro = new bool[w * h];
                    for (int y = ya; y <= yb; y++)
                        for (int x = xa; x <= xb; x++)
                            dentro[y * w + x] = Bil((i, j) => masc[i, j], aDe(x) - a0, bDe(y) - b0, 0, na - 1, 0, nb - 1) >= 0.5;
                    for (int y = 0; y < h - 1; y++)
                        for (int x = 0; x < w - 1; x++)
                        {
                            bool i = dentro[y * w + x];
                            if (i != dentro[y * w + x + 1] || i != dentro[(y + 1) * w + x]) Marca(px, w, h, x, y, 2, col);
                        }
                }
            using (var grande = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (var bmp = new Bitmap(w / SUPER, h / SUPER, PixelFormat.Format32bppArgb))
            {
                var bd = grande.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(px, 0, bd.Scan0, px.Length);
                grande.UnlockBits(bd);
                using (var g0 = Graphics.FromImage(bmp))
                {
                    g0.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g0.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g0.DrawImage(grande, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, w, h, GraphicsUnit.Pixel);
                }
                // contornos axiales como polígonos
                if (kAxial >= 0)
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        gr.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        foreach (var s in estructuras)
                        {
                            if (s.IsEmpty) continue;
                            using (var pen = new Pen(Color.FromArgb(s.Color.R, s.Color.G, s.Color.B), 2))
                                foreach (var cont in s.GetContoursOnImagePlane(kAxial))
                                {
                                    var pts = cont.Select(v => new PointF((float)(((v.x - img.Origin.x) / img.XRes - a0 + 0.5) * ESCALA), (float)(((v.y - img.Origin.y) / img.YRes - b0 + 0.5) * ESCALA))).ToArray();
                                    if (pts.Length > 2) gr.DrawPolygon(pen, pts);
                                }
                        }
                    }
                // leyenda (solo axial): dosis en cGy de cada curva
                if (kAxial >= 0)
                    using (var gr = Graphics.FromImage(bmp))
                    using (var fuente = new Font("Arial", 11, FontStyle.Bold))
                    {
                        int fila = 20, ancho = 120, alto = fila * (niveles.Length + 1) + 8, x0 = 6, y0 = 6;
                        gr.FillRectangle(new SolidBrush(Color.FromArgb(200, 0, 0, 0)), x0, y0, ancho, alto);
                        gr.DrawString("Dosis [cGy]", fuente, Brushes.White, x0 + 6, y0 + 4);
                        for (int i = niveles.Length - 1, r = 1; i >= 0; i--, r++)
                        {
                            using (var pen = new Pen(colores[i], 3)) gr.DrawLine(pen, x0 + 6, y0 + 4 + r * fila + 9, x0 + 30, y0 + 4 + r * fila + 9);
                            gr.DrawString(niveles[i].ToString("0.#"), fuente, Brushes.White, x0 + 38, y0 + 4 + r * fila);
                        }
                    }
                // JPEG q90: imagen de CT en grises, ~3-4 veces más liviana que PNG de 32 bits
                var jpg = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                using (var ep = new EncoderParameters(1))
                using (var ms = new MemoryStream())
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    bmp.Save(ms, jpg, ep); return ms.ToArray();
                }
            }
        }
    }
}
