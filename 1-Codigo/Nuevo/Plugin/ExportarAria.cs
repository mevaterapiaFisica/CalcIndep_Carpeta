using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DicomExport.Core;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Exporta RP y la serie de RT Images (DRR) del plan desde el daemon de ARIA (C-MOVE, DicomExport.Core) a una
    // carpeta temporal, una subcarpeta por tipo (RP, RI). Reemplaza el export manual a "5 - Para Asignar".
    // Se activa si existe DicomExport_config.ini en la carpeta del programa (plantilla: Insumos\DicomExport_config.ini).
    public static class ExportarAria
    {
        // Se busca junto a la DLL del plugin y, si no, en la carpeta de datos (RutaPrograma, la del Haces.csv)
        public static string IniPath
        {
            get
            {
                string aqui = Path.Combine(Path.GetDirectoryName(typeof(ExportarAria).Assembly.Location), "DicomExport_config.ini");
                return File.Exists(aqui) ? aqui : Path.Combine(EtapaInforme.RutaPrograma, "DicomExport_config.ini");
            }
        }
        public static bool Disponible { get { return File.Exists(IniPath); } }

        // Devuelve la carpeta temporal (el llamador la borra) o null si falló o se canceló.
        public static string Exportar(Patient paciente, PlanSetup plan, Window owner, bool soloRP = false)
        {
            // ESAPI solo en el hilo de UI: los UIDs se leen acá, la red corre en otro hilo
            string rp = plan.UID, pid = paciente.Id;
            var ss = plan.StructureSet;
            if (ss == null || ss.Image == null) { Avisos.Mostrar(owner, "El plan no tiene structure set con imagen.", "DICOM"); return null; }
            var uids = new PlanUids { RpUid = rp, RsUid = ss.UID, CtSeriesUid = ss.Image.Series.UID };
            string study = ss.Image.Series.Study.UID;
            var setupIds = new System.Collections.Generic.HashSet<string>(plan.Beams.Where(b => b.IsSetupField).Select(b => b.Id));

            var cfg = NetworkConfig.Load(IniPath);
            string temp = Path.Combine(Path.GetTempPath(), "CalcIndepDicom_" + Guid.NewGuid().ToString("N"));
            var destinos = new ExportDestinos { RP = Path.Combine(temp, "RP"), RI = Path.Combine(temp, "RI") };
            var opciones = new ExportOptions { RP = true, RI = !soloRP };   // DicomRT: solo RP + DRR; sin CT, RD ni RS

            // sin ventana: el log y el progreso van al panel de detalle de la tarea; la UI sigue viva mientras corre el C-MOVE
            var vp = owner as VentanaPrincipal;
            var disp = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            Action<string> escribir = m => disp.BeginInvoke(new Action(() => { if (vp != null) vp.LogEscribir(m); }));
            if (vp != null) vp.LogInicio(null);
            Exception error = null;
            var frame = new System.Windows.Threading.DispatcherFrame();
            Task.Run(() =>
            {
                escribir("Config: " + IniPath);
                escribir("Equipo local: " + cfg.AeLocal + " (" + cfg.IpLocal + ")" + (cfg.LocalFound ? " · config.local.ini" : " · sin config.local.ini, valores del ini compartido"));
                escribir("Buscando las imágenes de referencia del plan...");
                var series = soloRP ? new System.Collections.Generic.List<SerieRI>() : new DicomBuscador(cfg).BuscarSeriesRI(pid, study);
                var serie = SerieRI.Elegir(series, rp, 0, null, false);
                if (soloRP) { }
                else if (serie == null) escribir("[WARN] no se encontró serie de RT Images para este plan");
                else
                {
                    // solo los DRR de los campos de setup ("<campo>-DRR"); si el daemon no devuelve etiquetas o no coincide ninguna, se trae la serie entera
                    var setup = serie.Imagenes.Where(i => i.Value.EndsWith("-DRR") && setupIds.Contains(i.Value.Substring(0, i.Value.Length - 4))).Select(i => i.Key).ToList();
                    if (setup.Count > 0) { uids.RiUids.AddRange(setup); escribir("DRR de setup: " + setup.Count + " de " + serie.NumImagenes + " imágenes de la serie"); }
                    else { uids.RiSeriesUids.Add(serie.SeriesUid); escribir("[WARN] sin etiquetas de DRR de setup en el daemon: se trae la serie entera"); }
                }
                new DicomExporter(cfg, escribir).Exportar(uids, opciones, destinos, null);
            }).ContinueWith(t =>
            {
                error = t.Exception == null ? null : t.Exception.GetBaseException();
                disp.BeginInvoke(new Action(() => frame.Continue = false));
            });
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            if (error != null)
            {
                Avisos.Mostrar(owner, "No se pudo exportar desde ARIA:\n" + error.Message, "DICOM");
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
                return null;
            }
            return Directory.Exists(temp) ? temp : null;
        }
    }
}
