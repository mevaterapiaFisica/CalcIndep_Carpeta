using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CalcIndep.Core;
using Newtonsoft.Json;

// Regresión del CI de fotones: recalcula con Core.CIFotones el set de planes de referencia (snapshots JSON mineados
// en Eclipse 13.6, en la red) y compara con la salida del CI del programa actual (Datos\ci_base.csv, generado con
// CalcIndep_Carpeta.exe --ci-offline). Sin acceso a la red se omite.
static class CiRegresion
{
    const string Set = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\SetReferencia";
    const string Haces = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\Haces.csv";

    class Vec { public double x, y, z; }
    class Punto { public Vec Localizacion; public double ProfEfectiva, SSD, DosisCampo; }
    class CP { public double Gantry, Colimador, Camilla, PesoMeterset, X1, X2, Y1, Y2; public float[][] Laminas; }
    class Campo { public string Id, Equipo, Energia; public bool EsSetup; public double UM; public Vec Isocentro; public List<string> Cunas; public List<Punto> Puntos; public List<CP> CPs; }
    class Etapa { public string Orientacion, Equipo; public List<Campo> Campos; }
    class Snap { public string PlanId, CursoId; public bool EsSuma; public List<Etapa> Etapas; public Dictionary<string, string> Historicos; }

    static bool Valido(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

    // Campo abierto 10x10 sintético, 6X, punto a 10 cm de profundidad en el eje
    static CIFotonesEntrada Sintetica()
    {
        var l = new float[2, 60];
        for (int i = 0; i < 60; i++) { l[0, i] = -50; l[1, i] = 50; }
        return new CIFotonesEntrada
        {
            Energia = "6X", Orientacion = "HeadFirstSupine", Iso = new double[3], RefPos = new double[3],
            Dmax = 15, TrMLC = 0.016, Tpr2010 = 0.6727, Dose = 1, Wed = 100, Dfp = 900, DosisCampo = 100,
            JX1 = -50, JX2 = 50, JY1 = -50, JY2 = 50, PesoMeterset = new double[] { 0, 1 }, Laminas = new List<float[,]> { l, l }
        };
    }

    static void Basicas(Action<bool, string> esperar)
    {
        double x, z;
        double um = CIFotones.Calcular(Sintetica(), out x, out z);
        esperar(um > 80 && um < 200, "CI sintético 10x10 6X da UM razonables: " + um);
        double d0;
        CIFotones.Calcular(Sintetica(), out x, out z, out d0);
        esperar(d0 > 30, "punto central: lejos del borde (" + d0 + ")");
        var cerca = Sintetica(); cerca.RefPos = new[] { 49.0, 0, 0 };
        CIFotones.Calcular(cerca, out x, out z, out d0);
        esperar(d0 >= 1 && d0 <= 3, "punto a 1 mm del borde de X2 (" + d0 + ")");
        var enBorde = Sintetica(); enBorde.RefPos = new[] { 50.0, 0, 0 };
        CIFotones.Calcular(enBorde, out x, out z, out d0);
        esperar(d0 <= 1, "punto en el borde (" + d0 + ")");
        var srs = Sintetica(); srs.Energia = "SRS";
        try { CIFotones.Calcular(srs, out x, out z); esperar(false, "SRS debe fallar (sin tabla OAR)"); } catch (NotSupportedException) { }
        var mlc40 = Sintetica(); mlc40.Laminas = new List<float[,]> { new float[2, 40], new float[2, 40] };
        try { CIFotones.Calcular(mlc40, out x, out z); esperar(false, "MLC de 40 pares debe fallar"); } catch (NotSupportedException) { }
        var campo40 = Sintetica(); campo40.JX1 = -200; campo40.JX2 = 200; campo40.JY1 = -200; campo40.JY2 = 200;
        for (int i = 0; i < 2; i++) for (int j = 0; j < 60; j++) { campo40.Laminas[i][0, j] = -200; campo40.Laminas[i][1, j] = 200; }
        esperar(!double.IsNaN(CIFotones.Calcular(campo40, out x, out z)), "campo de 40x40 no falla");
        foreach (double dir in new[] { 0.0, 180.0 })
        {
            var cu = Sintetica(); cu.CuniaAngulo = 30; cu.CuniaDireccion = dir;
            double umCu = CIFotones.Calcular(cu, out x, out z);
            esperar(umCu > um && umCu < 3 * um, "cuña 30 (dir " + dir + ") aumenta las UM: " + umCu + " vs " + um);
        }
    }

    public static void Correr(Action<bool, string> esperar)
    {
        esperar(CIFotones.Clasificar(3.9, 10) == Semaforo.Verde && CIFotones.Clasificar(-5, 1.5) == Semaforo.Amarillo && CIFotones.Clasificar(5, 3) == Semaforo.Rojo, "semáforo CI");
        Basicas(esperar);
        if (!Directory.Exists(Set) || !File.Exists(Haces)) { Console.WriteLine("CI regresión: omitida (sin acceso al set de referencia)"); return; }
        var ci = CultureInfo.InvariantCulture;
        var haces = File.ReadAllLines(Haces).Skip(1).Select(l => l.Split(',')).ToList();
        // golden: filas "ok" del csv base, en orden
        var golden = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Datos", "ci_base.csv"), Encoding.UTF8).Skip(1)
            .Select(l => l.TrimStart('\uFEFF').Split(';')).Where(p => p[14] == "ok").ToList();

        var nuevo = new List<string[]>(); // plan, curso, campo, um, sesgo
        foreach (string archivo in Directory.GetFiles(Set, "*.json"))
        {
            var snap = JsonConvert.DeserializeObject<Snap>(File.ReadAllText(archivo, Encoding.UTF8));
            if (snap.EsSuma || snap.Etapas.Count != 1) continue;
            string txt = snap.Historicos.Where(k => k.Key.EndsWith("_CI.txt")).Select(k => k.Value).FirstOrDefault();
            if (txt == null) continue;
            var etapa = snap.Etapas[0];
            foreach (string linea in txt.Replace("\r", "").Split('\n').Where(l => l.Trim() != ""))
            {
                string[] p = linea.Split(';');
                double hist = double.Parse(p[1].Trim(), ci);
                var campo = etapa.Campos.FirstOrDefault(c => c.Id == p[0] && !c.EsSetup);
                if (campo == null || !campo.Energia.Contains("X") || campo.Cunas.Count > 0) continue;
                var h = haces.FirstOrDefault(x => x[1] == campo.Equipo && x[2] == campo.Energia);
                if (h == null || campo.CPs.Any(c => c.Laminas == null)) continue;
                var puntos = campo.Puntos.Where(q => q.Localizacion != null && Valido(q.Localizacion.x)).ToList();
                double mejor = double.PositiveInfinity, umMejor = 0, sesgoMejor = 0; bool hay = false;
                foreach (var q in puntos)
                {
                    try
                    {
                        var cp0 = campo.CPs[0];
                        var e = new CIFotonesEntrada
                        {
                            Energia = campo.Energia, Orientacion = etapa.Orientacion,
                            Iso = new[] { campo.Isocentro.x, campo.Isocentro.y, campo.Isocentro.z },
                            RefPos = new[] { q.Localizacion.x, q.Localizacion.y, q.Localizacion.z },
                            Gantry = cp0.Gantry, Colimador = cp0.Colimador, Camilla = cp0.Camilla,
                            Dmax = double.Parse(h[3], ci), TrMLC = double.Parse(h[4], ci), Tpr2010 = double.Parse(h[5], ci), Dose = double.Parse(h[6], ci),
                            Wed = q.ProfEfectiva, Dfp = q.SSD, DosisCampo = q.DosisCampo,
                            JX1 = cp0.X1, JX2 = cp0.X2, JY1 = cp0.Y1, JY2 = cp0.Y2,
                            PesoMeterset = campo.CPs.Select(c => c.PesoMeterset).ToArray(),
                            Laminas = campo.CPs.Select(c => A2D(c.Laminas)).ToList()
                        };
                        double x, z;
                        double um = CIFotones.Calcular(e, out x, out z);
                        double sesgo = Math.Round(100 * (campo.UM - um) / campo.UM, 1);
                        double dif = sesgo - hist;
                        if (!Valido(dif)) continue;
                        if (Math.Abs(dif) < mejor) { mejor = Math.Abs(dif); umMejor = um; sesgoMejor = sesgo; hay = true; }
                    }
                    catch (Exception) { }
                }
                if (hay) nuevo.Add(new[] { snap.PlanId, snap.CursoId, campo.Id, umMejor.ToString("0.00", ci), sesgoMejor.ToString("0.0", ci) });
            }
        }

        esperar(nuevo.Count == golden.Count, "CI regresión: " + nuevo.Count + " campos calculados, base " + golden.Count);
        int malos = 0;
        for (int i = 0; i < Math.Min(nuevo.Count, golden.Count); i++)
        {
            var n = nuevo[i]; var g = golden[i];
            bool igual = n[0] == g[0] && n[1] == g[1] && n[2] == g[4] && n[3] == g[8] && n[4] == g[9];
            if (!igual && malos++ < 5) Console.WriteLine("  distinto: " + string.Join(";", n) + "  base: " + g[0] + ";" + g[1] + ";" + g[4] + ";" + g[8] + ";" + g[9]);
        }
        esperar(malos == 0, "CI regresión: " + malos + " campos distintos de la base");
        Console.WriteLine("CI regresión: " + nuevo.Count + " campos comparados, " + malos + " distintos");
    }

    static float[,] A2D(float[][] a)
    {
        var r = new float[a.Length, a[0].Length];
        for (int i = 0; i < a.Length; i++)
            for (int j = 0; j < a[i].Length; j++) r[i, j] = a[i][j];
        return r;
    }
}
