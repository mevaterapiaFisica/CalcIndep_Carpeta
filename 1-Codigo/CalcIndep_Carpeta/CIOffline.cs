using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Newtonsoft.Json;

namespace CalcIndep_Carpeta
{
    // Recalcula offline (sin Eclipse) el calculo independiente de fotones sobre los PlanSnapshot del set de
    // referencia y lo compara con el sesgo historico de los _CI.txt.
    //   CalcIndep_Carpeta.exe --ci-offline [--set <dir>] [--csv <archivo>] [--silencioso]
    public static class CIOffline
    {
        const string SetDefault = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\SetReferencia";

        class Fila
        {
            public string Plan, Curso, Equipo, Centro, Campo, Energia, Estado = "ok";
            public int NPuntos;
            public double UMtps, UMindep, SesgoCalc, SesgoHist, SesgoAbsCalc, SesgoAbsHist, Dif = double.NaN;
        }

        static string Arg(string[] a, string nombre)
        {
            int i = Array.IndexOf(a, nombre);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static double D(string s) { return double.Parse(s.Trim(), CultureInfo.InvariantCulture); }
        static bool Valido(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        public static void Ejecutar(string[] args)
        {
            string set = Arg(args, "--set") ?? SetDefault;
            string csv = Arg(args, "--csv") ?? Path.Combine(set, "ci_offline.csv");
            var haces = Haz.LeerArchivo();
            var form = new Form_CI(); // solo para usar CalcularFotones (no se muestra)
            var filas = new List<Fila>();

            foreach (string archivo in Directory.GetFiles(set, "*.json"))
            {
                var snap = JsonConvert.DeserializeObject<PlanSnapshot>(File.ReadAllText(archivo, Encoding.UTF8));
                if (snap.EsSuma || snap.Etapas.Count != 1) continue;
                string ci = snap.Historicos.Where(k => k.Key.EndsWith("_CI.txt")).Select(k => k.Value).FirstOrDefault();
                if (ci == null) continue;
                var etapa = snap.Etapas[0];

                foreach (string linea in ci.Replace("\r", "").Split('\n').Where(l => l.Trim() != ""))
                {
                    string[] p = linea.Split(';');
                    var f = new Fila { Plan = snap.PlanId, Curso = snap.CursoId, Equipo = etapa.Equipo, Centro = snap.Centro, Campo = p[0] };
                    filas.Add(f);
                    try
                    {
                        f.SesgoHist = D(p[1]); f.SesgoAbsHist = D(p[2]);
                        var campo = etapa.Campos.FirstOrDefault(c => c.Id == p[0] && !c.EsSetup);
                        if (campo == null) { f.Estado = "sin campo en snapshot"; continue; }
                        f.Energia = campo.Energia; f.UMtps = campo.UM;
                        if (!campo.Energia.Contains("X")) { f.Estado = "no fotones"; continue; }
                        if (campo.Cunas.Count > 0) { f.Estado = "con cuna (snapshot sin angulo/direccion)"; continue; }
                        var haz = Haz.seleccionarHaz(haces, campo.Equipo, campo.Energia);
                        if (haz == null) { f.Estado = "sin haz en Haces.csv"; continue; }
                        var cp0 = campo.CPs[0];
                        if (campo.CPs.Any(c => c.Laminas == null)) { f.Estado = "sin MLC"; continue; }
                        var puntos = campo.Puntos.Where(q => q.Localizacion != null && Valido(q.Localizacion.x)).ToList();
                        f.NPuntos = puntos.Count;
                        if (puntos.Count == 0) { f.Estado = "sin punto con localizacion"; continue; }

                        // el _CI.txt no dice que punto eligio el usuario: se prueban todos y se toma el que mas se parece
                        double mejor = double.PositiveInfinity;
                        string error = null;
                        foreach (var q in puntos)
                        {
                            try
                            {
                                var e = Entrada(etapa, campo, q, haz);
                                double x, z;
                                double um = form.CalcularFotones(e, out x, out z);
                                double sesgo = Math.Round(100 * (campo.UM - um) / campo.UM, 1);
                                double dif = sesgo - f.SesgoHist;
                                if (!Valido(dif)) { error = "resultado no numerico"; continue; }
                                if (Math.Abs(dif) < mejor)
                                {
                                    mejor = Math.Abs(dif);
                                    f.UMindep = um; f.SesgoCalc = sesgo; f.Dif = dif;
                                    f.SesgoAbsCalc = Math.Round(campo.UM - um, 1);
                                }
                            }
                            catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
                        }
                        if (double.IsNaN(f.Dif)) f.Estado = "error: " + error;
                    }
                    catch (Exception ex) { f.Estado = "error: " + ex.GetType().Name + ": " + ex.Message; }
                }
            }

            EscribirCsv(csv, filas);
            string resumen = Resumen(filas);
            File.WriteAllText(Path.ChangeExtension(csv, ".txt"), resumen, Encoding.UTF8);
            if (!args.Contains("--silencioso")) MessageBox.Show(resumen, "CI offline");
        }


        static CIFotonesEntrada Entrada(EtapaSnap etapa, CampoSnap campo, PuntoSnap q, Haz haz)
        {
            var cp0 = campo.CPs[0];
            return new CIFotonesEntrada
            {
                Energia = campo.Energia,
                Orientacion = etapa.Orientacion,
                Iso = new[] { campo.Isocentro.x, campo.Isocentro.y, campo.Isocentro.z },
                RefPos = new[] { q.Localizacion.x, q.Localizacion.y, q.Localizacion.z },
                Gantry = cp0.Gantry, Colimador = cp0.Colimador, Camilla = cp0.Camilla,
                Dmax = haz.Dmax, TrMLC = haz.tr_MLC, Tpr2010 = haz.TPR_20_10, Dose = haz.Dose,
                Wed = q.ProfEfectiva, Dfp = q.SSD, DosisCampo = q.DosisCampo,
                JX1 = cp0.X1, JX2 = cp0.X2, JY1 = cp0.Y1, JY2 = cp0.Y2,
                PesoMeterset = campo.CPs.Select(c => c.PesoMeterset).ToArray(),
                Laminas = campo.CPs.Select(c => A2D(c.Laminas)).ToList()
            };
        }

        // Barrido: calcula TODOS los campos de fotones con MLC y punto localizado del set (no solo los de _CI.txt)
        // para detectar excepciones (campos grandes, CPs impares, etc.). Salida: ci_barrido.csv
        public static void Barrido(string[] args)
        {
            string set = Arg(args, "--set") ?? SetDefault;
            string csv = Arg(args, "--csv") ?? Path.Combine(set, "ci_barrido.csv");
            var haces = Haz.LeerArchivo();
            var form = new Form_CI();
            var sb = new StringBuilder("Plan;Curso;Equipo;Campo;Energia;X;Y;CPs;Estado;Detalle\n");
            var ci = CultureInfo.InvariantCulture;
            int ok = 0, err = 0;
            var porMsg = new Dictionary<string, int>();
            foreach (string archivo in Directory.GetFiles(set, "*.json"))
            {
                var snap = JsonConvert.DeserializeObject<PlanSnapshot>(File.ReadAllText(archivo, Encoding.UTF8));
                if (snap.EsSuma) continue;
                foreach (var etapa in snap.Etapas)
                    foreach (var campo in etapa.Campos.Where(c => !c.EsSetup && c.Energia.Contains("X") && c.Cunas.Count == 0 && c.CPs.Count > 0 && c.CPs.All(k => k.Laminas != null)))
                    {
                        var haz = Haz.seleccionarHaz(haces, campo.Equipo, campo.Energia);
                        var q = campo.Puntos.FirstOrDefault(p => p.Localizacion != null && Valido(p.Localizacion.x));
                        if (haz == null || q == null || !Valido(campo.UM)) continue;
                        var cp0 = campo.CPs[0];
                        string estado = "ok", detalle = "";
                        try
                        {
                            double x, z;
                            var entrada = Entrada(etapa, campo, q, haz);
                            string jy = Arg(args, "--jaws-y"); // prueba de estres: fuerza mordazas Y simetricas (mm)
                            if (jy != null) { entrada.JY1 = -D(jy); entrada.JY2 = D(jy); }
                            string jx = Arg(args, "--jaws-x"); // idem para X
                            if (jx != null) { entrada.JX1 = -D(jx); entrada.JX2 = D(jx); }
                            double um = form.CalcularFotones(entrada, out x, out z);
                            if (!Valido(um)) { estado = "no numerico"; detalle = um.ToString(ci); }
                        }
                        catch (Exception ex)
                        {
                            estado = "error";
                            var fr = new System.Diagnostics.StackTrace(ex, true).GetFrames();
                            detalle = ex.GetType().Name + ": " + ex.Message + " @ " + string.Join(" < ", (fr ?? new System.Diagnostics.StackFrame[0]).Take(3).Select(f => f.GetMethod().Name + ":" + f.GetFileLineNumber()));
                        }
                        if (estado == "ok") ok++; else { err++; int n; porMsg.TryGetValue(estado + " " + detalle, out n); porMsg[estado + " " + detalle] = n + 1; }
                        sb.AppendLine(string.Join(";", snap.PlanId, snap.CursoId, campo.Equipo, campo.Id, campo.Energia,
                            (cp0.X2 - cp0.X1).ToString("0", ci), (cp0.Y2 - cp0.Y1).ToString("0", ci), campo.CPs.Count, estado, detalle.Replace(";", ",")));
                    }
            }
            File.WriteAllText(csv, sb.ToString(), Encoding.UTF8);
            var res = new StringBuilder("ok=" + ok + " problemas=" + err + "\n");
            foreach (var kv in porMsg.OrderByDescending(k => k.Value)) res.AppendLine(kv.Value + " x " + kv.Key);
            File.WriteAllText(Path.ChangeExtension(csv, ".txt"), res.ToString(), Encoding.UTF8);
            if (!args.Contains("--silencioso")) MessageBox.Show(res.ToString(), "CI barrido");
        }

        static float[,] A2D(float[][] a)
        {
            var r = new float[a.Length, a[0].Length];
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < a[i].Length; j++) r[i, j] = a[i][j];
            return r;
        }

        static void EscribirCsv(string ruta, List<Fila> filas)
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("Plan;Curso;Equipo;Centro;Campo;Energia;NPuntos;UMtps;UMindep;SesgoCalc;SesgoHist;Dif;SesgoAbsCalc;SesgoAbsHist;Estado\n");
            foreach (var f in filas)
                sb.Append(string.Join(";", f.Plan, f.Curso, f.Equipo, f.Centro, f.Campo, f.Energia, f.NPuntos,
                    f.UMtps.ToString("0.00", ci), f.UMindep.ToString("0.00", ci), f.SesgoCalc.ToString("0.0", ci), f.SesgoHist.ToString("0.0", ci),
                    Valido(f.Dif) ? f.Dif.ToString("0.0", ci) : "", f.SesgoAbsCalc.ToString("0.0", ci), f.SesgoAbsHist.ToString("0.0", ci), f.Estado)).Append('\n');
            File.WriteAllText(ruta, sb.ToString(), Encoding.UTF8);
        }

        static string Resumen(List<Fila> filas)
        {
            var sb = new StringBuilder();
            var ok = filas.Where(f => Valido(f.Dif)).ToList();
            sb.AppendLine("Filas _CI.txt: " + filas.Count + " | calculadas: " + ok.Count);
            foreach (var g in filas.Where(f => !Valido(f.Dif)).GroupBy(f => f.Estado.StartsWith("error") ? "error" : f.Estado))
                sb.AppendLine("  no calculadas - " + g.Key + ": " + g.Count());
            Func<double, int> n = t => ok.Count(f => Math.Abs(f.Dif) <= t);
            sb.AppendLine("|dif| <= 0.15 (redondeo): " + n(0.15) + "  <= 0.5: " + n(0.5) + "  <= 1: " + n(1) + "  <= 2: " + n(2) + "  mayor: " + (ok.Count - n(2)));
            sb.AppendLine("Por equipo (n, mediana |dif|, max |dif|):");
            foreach (var g in ok.GroupBy(f => f.Equipo))
            {
                var d = g.Select(f => Math.Abs(f.Dif)).OrderBy(x => x).ToList();
                sb.AppendLine("  " + g.Key + ": " + d.Count + ", " + d[d.Count / 2].ToString("0.0", CultureInfo.InvariantCulture) + ", " + d.Last().ToString("0.0", CultureInfo.InvariantCulture));
            }
            sb.AppendLine("Peores 15:");
            foreach (var f in ok.OrderByDescending(f => Math.Abs(f.Dif)).Take(15))
                sb.AppendLine("  " + f.Plan + " (" + f.Curso + ") " + f.Equipo + " " + f.Campo + " " + f.Energia + " calc=" + f.SesgoCalc.ToString("0.0", CultureInfo.InvariantCulture) + " hist=" + f.SesgoHist.ToString("0.0", CultureInfo.InvariantCulture) + " puntos=" + f.NPuntos);
            return sb.ToString();
        }
    }
}
