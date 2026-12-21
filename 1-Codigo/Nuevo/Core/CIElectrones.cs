using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace CalcIndep.Core
{
    public class CIElectronesEntrada
    {
        public string Equipo = "Varian_Trilogy"; // clave en CIElectronesDatos.txt
        public double EnergiaMeV;
        public string Aplicador;                 // "A06", "A10", "A15", "A20", "A25" (ApplicatorID)
        public double SsdMm, WedMm;              // SSD del campo y profundidad radiológica del punto
        public double X, Y;                      // mm, posición del punto en el sistema del haz (CIGeometria.PuntoEnHaz: x y z)
        public double[] BloqueX, BloqueY;        // BlockData del RP (mm, plano del iso); null = sin bloque
        public bool BloqueAbertura;              // BlockType APERTURE (la polilínea es el hueco); si no, SHIELDING
        public double ThetaGrados;               // oblicuidad 0..60
        public double Densidad = 1;              // g/cm3 en el punto
        public double DosisCGy;                  // dosis del campo en el punto (por fracción)
    }

    // Port de UMindep_PPF_Patmove_v11.m (bloque "Codigo de calculo para electrones", F. Lisa). Tablas: CIElectronesDatos.txt
    // (export de data_electrones2023.mat; solo Varian_Trilogy y la tabla de oblicuidad).
    public static class CIElectrones
    {
        const double Tolerancia = 5, ToleranciaCGy = 2.5;
        static Dictionary<string, double[,]> datos;

        // Verde: |sesgo| <= 5 %; amarillo: más de 5 % pero <= 2.5 cGy; rojo: el resto (igual que el MATLAB).
        public static Semaforo Clasificar(double sesgoPorciento, double sesgoCGy)
        {
            if (Math.Abs(sesgoPorciento) <= Tolerancia) return Semaforo.Verde;
            return Math.Abs(sesgoCGy) <= ToleranciaCGy ? Semaforo.Amarillo : Semaforo.Rojo;
        }

        static Dictionary<string, double[,]> Datos()
        {
            if (datos != null) return datos;
            var d = new Dictionary<string, double[,]>();
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CIElectronesDatos.txt"))
            using (var r = new StreamReader(s))
            {
                string l;
                while ((l = r.ReadLine()) != null)
                {
                    var p = l.Split('\t'); if (p.Length < 4) continue;
                    int nf = int.Parse(p[1]), nc = int.Parse(p[2]);
                    var m = new double[nf, nc];
                    var v = p[3].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < nf; i++) for (int j = 0; j < nc; j++) m[i, j] = double.Parse(v[i * nc + j], CultureInfo.InvariantCulture);
                    d[p[0]] = m;
                }
            }
            return datos = d;
        }

        public static bool TieneDatos(string equipo, double energiaMeV)
        {
            return Datos().ContainsKey(equipo + "/E_" + energiaMeV.ToString(CultureInfo.InvariantCulture) + "MeV/DoseRate_de_referencia");
        }

        // interp1 de MATLAB (lineal, NaN fuera de rango) sobre columnas c0 (x) y c1 (y), desde la fila f0
        static double Interp1(double[,] t, int f0, int c0, int c1, double x)
        {
            int n = t.GetLength(0);
            for (int i = f0; i < n - 1; i++)
                if (x >= t[i, c0] && x <= t[i + 1, c0])
                    return t[i, c1] + (t[i + 1, c1] - t[i, c1]) * (x - t[i, c0]) / (t[i + 1, c0] - t[i, c0]);
            return double.NaN;
        }

        static double Redondear(double x) { return Math.Round(x, MidpointRounding.AwayFromZero); } // round de MATLAB

        // Punto dentro del polígono (cruces de rayo); suficiente para poly2mask salvo píxeles justo sobre el borde.
        static bool Dentro(double px, double py, double[] xs, double[] ys)
        {
            bool in_ = false;
            for (int i = 0, j = xs.Length - 1; i < xs.Length; j = i++)
                if ((ys[i] > py) != (ys[j] > py) && px < (xs[j] - xs[i]) * (py - ys[i]) / (ys[j] - ys[i]) + xs[i]) in_ = !in_;
            return in_;
        }

        // Factor de conformación: kernel de salida ponderado por la fluencia (apertura/plomo) sobre el plano del iso.
        static double Cof(double[,] kernel, int mitad, double cx, double cy, CIElectronesEntrada e, double escalaBloque)
        {
            int n = 2 * mitad + 1;
            double[] bx = null, by = null;
            if (e.BloqueX != null)
            {
                bx = new double[e.BloqueX.Length]; by = new double[e.BloqueX.Length];
                for (int i = 0; i < bx.Length; i++) { bx[i] = e.BloqueX[i] * escalaBloque; by[i] = e.BloqueY[i] * escalaBloque; }
            }
            double num = 0, den = 0;
            for (int iy = -mitad; iy <= mitad; iy++)
                for (int ix = -mitad; ix <= mitad; ix++)
                {
                    double d = Math.Sqrt((ix - cx) * (ix - cx) + (iy - cy) * (iy - cy));
                    double k = Interp1(kernel, 0, 0, 1, d);
                    if (double.IsNaN(k)) throw new InvalidOperationException("Punto fuera del rango del kernel de salida (distancia " + Math.Round(d) + " mm)");
                    den += k;
                    if (bx == null) { num += k; continue; }
                    bool hueco = Dentro(ix, iy, bx, by);
                    if (hueco == e.BloqueAbertura) num += k;
                }
            return num / den;
        }

        // Devuelve cGy/UM en el punto; las UM independientes son DosisCGy / resultado.
        public static double TasaDosis(CIElectronesEntrada e, out string aviso)
        {
            aviso = "";
            var d = Datos();
            string en = "E_" + e.EnergiaMeV.ToString(CultureInfo.InvariantCulture) + "MeV";
            string b = e.Equipo + "/" + en + "/";
            if (!d.ContainsKey(b + "DoseRate_de_referencia")) throw new NotSupportedException("Sin datos para " + e.Equipo + " a " + e.EnergiaMeV + " MeV");
            if (e.SsdMm < 1000 || e.SsdMm > 1400) throw new NotSupportedException("SSD fuera de límites (válido entre 100 y 140 cm)");

            string cono = e.Aplicador; int mitad, idxAplic;
            switch (cono)
            {
                case "A06": cono = "A6"; mitad = 50; idxAplic = 0; break;
                case "A10": mitad = 70; idxAplic = 1; break;
                case "A15": mitad = 95; idxAplic = 2; break;
                case "A20": mitad = 120; idxAplic = 3; break;
                case "A25": mitad = 145; idxAplic = 4; break;
                default: throw new NotSupportedException("Aplicador sin datos: " + e.Aplicador);
            }
            double[,] pdd = d[b + "PDDs/" + cono];
            double[,] coef = d[b + "SSDextendida/Coeficientes_del_ajuste/" + cono];
            if (pdd.Length == 0) throw new NotSupportedException("Sin PDD del aplicador " + e.Aplicador + " a " + e.EnergiaMeV + " MeV");
            if (e.WedMm < 0 || e.WedMm > pdd[pdd.GetLength(0) - 1, 0]) throw new NotSupportedException("Profundidad radiológica fuera de rango (máx " + pdd[pdd.GetLength(0) - 1, 0] / 10 + " cm)");

            double rp; int col;
            switch ((int)e.EnergiaMeV)
            {
                case 6: rp = 29.9; col = 1; break;
                case 9: rp = 44.9; col = 2; break;
                case 12: rp = 59.9; col = 3; break;
                case 15: rp = 74.9; col = 4; break;
                case 16: rp = 79.8; col = 5; break;
                case 18: rp = 89.8; col = 6; break;
                case 20: rp = 99.8; col = 7; break;
                case 22: rp = 109.8; col = 8; break;
                default: throw new NotSupportedException("Energía sin Rp: " + e.EnergiaMeV);
            }

            double dr = d[b + "DoseRate_de_referencia"][0, 0] * Interp1(pdd, 0, 0, 1, e.WedMm) / 100;       // PDD
            dr *= d[b + "Factores_de_Cono"][1, idxAplic];                                                     // factor de cono
            double dssd = e.SsdMm / 10 - 100;                                                                 // SSD extendida
            if (dssd > 0 && coef.Length < 2) throw new NotSupportedException("Sin coeficientes de SSD extendida para " + e.Aplicador);
            double fs = dssd == 0 ? 1 : coef[0, 0] * dssd * dssd + coef[0, 1] * dssd + 1;
            dr /= fs * fs;

            double cx = Redondear(e.X), cy = Redondear(e.Y);                                                  // conformación (COF)
            var k100 = d[b + "Kernels/Output_Kernel/Calculado_por_fiteo/SSD_100cm"];
            var k110 = d[b + "Kernels/Output_Kernel/Calculado_por_fiteo/SSD_110cm"];
            double cof;
            if (e.SsdMm == 1000) cof = Cof(k100, mitad, cx, cy, e, 1);
            else if (e.SsdMm < 1100)
            {
                double c100 = Cof(k100, mitad, cx, cy, e, 1), c110 = Cof(k110, mitad, cx, cy, e, 1.1); // el plomo se agranda 10 % a SSD 110
                // ponytail: el .m original pondera al revés (c100 + (c110-c100)*(110-ssd)/10, da c110 a SSD 100): acá lineal correcta
                cof = c100 + (c110 - c100) * (e.SsdMm / 10 - 100) / 10;
            }
            else cof = Cof(k110, mitad, cx, cy, e, 1.1);
            dr *= cof;

            double t = e.ThetaGrados;                                                                         // oblicuidad
            if (t < 0 || t > 60) throw new NotSupportedException("Ángulo de oblicuidad fuera de 0-60°");
            if (t > 0)
            {
                string o = "info_adicional/tabla_de_oblicuidad/Obliquity_factors_";
                double[] ang = { 0, 30, 45, 60 };
                int k = t <= 30 ? 0 : t <= 45 ? 1 : 2;
                double[,] a = d[o + ang[k]], bb = d[o + ang[k + 1]];
                double f = (t - ang[k]) / (ang[k + 1] - ang[k]);
                var tabla = new double[a.GetLength(0), a.GetLength(1)];
                for (int i = 0; i < tabla.GetLength(0); i++) for (int j = 0; j < tabla.GetLength(1); j++) tabla[i, j] = a[i, j] + (bb[i, j] - a[i, j]) * f;
                if (t == 30 || t == 45 || t == 60) tabla = d[o + t.ToString(CultureInfo.InvariantCulture)];
                double of = Interp1(tabla, 1, 0, col, e.WedMm / rp);
                if (double.IsNaN(of)) throw new InvalidOperationException("Profundidad relativa fuera de la tabla de oblicuidad");
                dr *= of;
            }

            dr *= e.Densidad < 0.795 ? 1.039 : Math.Pow(e.Densidad, -0.17);                                  // dosis al medio
            if (e.SsdMm > 1200 && e.EnergiaMeV < 12) aviso = "El cálculo puede ser limitado con bajas energías y SSD extendidas";
            return dr;
        }
    }
}
