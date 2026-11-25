using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Newtonsoft.Json;
using VMS.TPS.Common.Model.API;

namespace CalcIndep_Carpeta
{
    // Modo batch del EXE (solo lectura sobre Eclipse): abre cada paciente de una lista, serializa los planes
    // que tienen carpeta historica a JSON (PlanSnapshot) y cierra el paciente.
    //   CalcIndep_Carpeta.exe --minar [--n 300] [--raiz <Pacientes>] [--salida <dir>] [--forzar] [--usuario u --clave c]
    // Reanudable: la lista queda en <salida>\lista.txt y los JSON existentes se saltean (salvo --forzar).
    public static class Minado
    {
        const string RaizDefault = @"\\ARIAMEVADB-SVR\va_data$\Pacientes";
        const string SalidaDefault = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\SetReferencia";
        static readonly Regex IdEnCarpeta = new Regex(@"(\d+-\d+-\d+)$");           // "APELLIDO, NOMBRE-1-121246-0"
        static readonly Regex CarpetaPlan = new Regex(@"^(.*) \((.*)\)$");           // "planId (cursoId)"
        static string logPath;

        static string Arg(string[] a, string nombre)
        {
            int i = Array.IndexOf(a, nombre);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static void Log(string msg)
        {
            File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + Environment.NewLine, Encoding.UTF8);
        }

        static string Limpio(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        // ---- seleccion de pacientes ----
        class Item { public string Centro, Carpeta, Id; }

        static List<Item> CargarOCrearLista(string raiz, string salida, int n)
        {
            string archivo = Path.Combine(salida, "lista.txt");
            if (File.Exists(archivo))
                return File.ReadAllLines(archivo, Encoding.UTF8).Where(l => l.Contains('\t'))
                    .Select(l => l.Split('\t')).Select(p => new Item { Centro = p[0], Carpeta = p[1], Id = p[2] }).ToList();

            // los N pacientes con carpeta modificada mas recientemente, entre todas las carpetas de centro ("0*")
            var lista = new DirectoryInfo(raiz).GetDirectories("0*")
                .SelectMany(c => c.GetDirectories().Select(p => new { Centro = c.Name, Dir = p }))
                .Where(x => IdEnCarpeta.IsMatch(x.Dir.Name))
                .OrderByDescending(x => x.Dir.LastWriteTime)
                .Take(n)
                .Select(x => new Item { Centro = x.Centro, Carpeta = x.Dir.Name, Id = IdEnCarpeta.Match(x.Dir.Name).Groups[1].Value })
                .ToList();
            File.WriteAllLines(archivo, lista.Select(i => i.Centro + "\t" + i.Carpeta + "\t" + i.Id), Encoding.UTF8);
            return lista;
        }

        // ---- progreso ----
        class Progreso : Form
        {
            Label lbl = new Label { Dock = DockStyle.Top, Height = 40 };
            ProgressBar barra = new ProgressBar { Dock = DockStyle.Top, Height = 24 };
            Button cancelar = new Button { Text = "Cancelar", Dock = DockStyle.Bottom };
            public bool Cancelado;
            public Progreso(int max)
            {
                Text = "Minado de planes"; Width = 560; Height = 150; StartPosition = FormStartPosition.CenterScreen;
                barra.Maximum = Math.Max(1, max);
                cancelar.Click += (s, e) => { Cancelado = true; cancelar.Enabled = false; };
                Controls.Add(cancelar); Controls.Add(barra); Controls.Add(lbl);
                Show();
            }
            public void Set(int i, string texto)
            {
                barra.Value = Math.Min(i, barra.Maximum); lbl.Text = texto; System.Windows.Forms.Application.DoEvents();
            }
        }

        // ---- principal ----
        public static void Ejecutar(string[] args)
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            string raiz = Arg(args, "--raiz") ?? RaizDefault;
            string salida = Arg(args, "--salida") ?? SalidaDefault;
            int n = int.Parse(Arg(args, "--n") ?? "300");
            bool forzar = args.Contains("--forzar");
            Directory.CreateDirectory(salida);
            logPath = Path.Combine(salida, "minado_log.txt");

            int ok = 0, saltados = 0, errores = 0, noEncontrados = 0;
            VMS.TPS.Common.Model.API.Application app = null;
            try
            {
                var lista = CargarOCrearLista(raiz, salida, n);
                Log("INICIO Eclipse " + PlanSnapshotExtractor.Version + ", " + lista.Count + " pacientes. Por centro: " +
                    string.Join(", ", lista.GroupBy(i => i.Centro).Select(g => g.Key + "=" + g.Count())));
#pragma warning disable 618 // 15.6+ ignora usuario/clave (usa el usuario de Windows); 13.6 los necesita
                app = VMS.TPS.Common.Model.API.Application.CreateApplication(Arg(args, "--usuario") ?? "", Arg(args, "--clave") ?? "");
#pragma warning restore 618
                var prog = new Progreso(lista.Count);

                for (int k = 0; k < lista.Count && !prog.Cancelado; k++)
                {
                    var it = lista[k];
                    prog.Set(k, (k + 1) + "/" + lista.Count + "  " + it.Centro + "  " + it.Carpeta);
                    string dirPaciente = Path.Combine(raiz, it.Centro, it.Carpeta);
                    Patient pac = null;
                    try
                    {
                        // planes con carpeta historica: "planId (cursoId)" (planId con ':' '\' '/' reemplazados por '_')
                        var carpetas = Directory.GetDirectories(dirPaciente)
                            .Select(d => new { Dir = d, M = CarpetaPlan.Match(Path.GetFileName(d)) }).Where(x => x.M.Success)
                            .Select(x => new { x.Dir, PlanId = x.M.Groups[1].Value, CursoId = x.M.Groups[2].Value }).ToList();
                        var pendientes = carpetas.Where(c => forzar || !File.Exists(RutaJson(salida, it.Id, c.PlanId, c.CursoId))).ToList();
                        saltados += carpetas.Count - pendientes.Count;
                        if (pendientes.Count == 0) continue;

                        pac = app.OpenPatientById(it.Id);
                        if (pac == null) { Log("NO ENCONTRADO paciente " + it.Id); noEncontrados++; continue; }

                        foreach (var c in pendientes)
                        {
                            try
                            {
                                Course curso = pac.Courses.FirstOrDefault(x => x.Id == c.CursoId);
                                PlanningItem plan = null;
                                if (curso != null)
                                    plan = (PlanningItem)curso.PlanSetups.FirstOrDefault(p => Limpio2(p.Id) == c.PlanId)
                                        ?? curso.PlanSums.FirstOrDefault(p => Limpio2(p.Id) == c.PlanId);
                                if (plan == null) { Log("NO ENCONTRADO plan '" + c.PlanId + "' curso '" + c.CursoId + "' de " + it.Id); noEncontrados++; continue; }

                                var snap = PlanSnapshotExtractor.Extraer(pac, curso, plan, it.Centro);
                                LeerHistoricos(c.Dir, snap);
                                File.WriteAllText(RutaJson(salida, it.Id, c.PlanId, c.CursoId), JsonConvert.SerializeObject(snap, Formatting.None), Encoding.UTF8);
                                ok++;
                            }
                            catch (Exception ex) { errores++; Log("ERROR " + it.Id + " " + c.PlanId + " (" + c.CursoId + "): " + ex); }
                        }
                    }
                    catch (Exception ex) { errores++; Log("ERROR paciente " + it.Id + ": " + ex); }
                    finally
                    {
                        try { if (pac != null) app.ClosePatient(); } catch (Exception ex) { Log("ERROR cerrando " + it.Id + ": " + ex.Message); }
                    }
                }
                prog.Close();
            }
            catch (Exception ex) { Log("ERROR FATAL: " + ex); errores++; MessageBox.Show("Error: " + ex.Message + "\nVer " + logPath); }
            finally { if (app != null) app.Dispose(); }

            string resumen = "ok=" + ok + " saltados=" + saltados + " no_encontrados=" + noEncontrados + " errores=" + errores;
            Log("FIN " + resumen);
            MessageBox.Show("Minado terminado.\n" + resumen + "\nSalida: " + salida);
        }

        // misma regla que IO.crearCarpetaPaciente para nombrar la carpeta del plan
        static string Limpio2(string planId) { return planId.Replace(':', '_').Replace('\\', '_').Replace('/', '_'); }

        static string RutaJson(string salida, string id, string planId, string cursoId)
        {
            return Path.Combine(salida, Limpio(id + "_" + planId + "_" + cursoId) + ".json");
        }

        // salidas que la version actual genero en esa carpeta (PPF, CI, corrimientos): linea base real
        static void LeerHistoricos(string dir, PlanSnapshot snap)
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f).ToLower();
                if ((ext == ".txt" || ext == ".ppf" || ext == ".patmove") && new FileInfo(f).Length < 500000)
                    snap.Historicos[Path.GetFileName(f)] = File.ReadAllText(f, Encoding.Default);
                else
                    snap.OtrosArchivos.Add(Path.GetFileName(f));
            }
        }
    }
}
