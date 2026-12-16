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
    // Exporta RP, RS, CT y la serie de RT Images (DRR) del plan desde el daemon de ARIA (C-MOVE, DicomExport.Core) a una
    // carpeta temporal, una subcarpeta por tipo (RP, RS, CT, RI). Reemplaza el export manual a "5 - Para Asignar".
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
        public static string Exportar(Patient paciente, PlanSetup plan, Window owner)
        {
            // ESAPI solo en el hilo de UI: los UIDs se leen acá, la red corre en otro hilo
            string rp = plan.UID, pid = paciente.Id;
            var ss = plan.StructureSet;
            if (ss == null || ss.Image == null) { Avisos.Mostrar(owner, "El plan no tiene structure set con imagen.", "DICOM"); return null; }
            var uids = new PlanUids { RpUid = rp, RsUid = ss.UID, CtSeriesUid = ss.Image.Series.UID };
            string study = ss.Image.Series.Study.UID;

            var cfg = NetworkConfig.Load(IniPath);
            string temp = Path.Combine(Path.GetTempPath(), "CalcIndepDicom_" + Guid.NewGuid().ToString("N"));
            var destinos = new ExportDestinos { RP = Path.Combine(temp, "RP"), RS = Path.Combine(temp, "RS"), CT = Path.Combine(temp, "CT"), RI = Path.Combine(temp, "RI") };
            var opciones = new ExportOptions { RP = true, RS = true, CT = true, RI = true };

            var log = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(10), MinHeight = 120 };
            var w = new Window { Title = "Exportando DICOM desde ARIA", Width = 520, Height = 260, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = log, WindowStyle = WindowStyle.ToolWindow };
            Estilo.Preparar(w);
            Action<string> escribir = m => w.Dispatcher.BeginInvoke(new Action(() => { log.AppendText(m + "\n"); log.ScrollToEnd(); }));
            Exception error = null;
            Task tarea = null;
            bool cerrada = false;
            w.Closing += (s, e) => { if (tarea != null && !tarea.IsCompleted) e.Cancel = true; };   // no se corta un C-MOVE a medias
            w.Loaded += (s, e) =>
            {
                tarea = Task.Run(() =>
                {
                    escribir("Config: " + IniPath);
                    escribir("Equipo local: " + cfg.AeLocal + " (" + cfg.IpLocal + ")" + (cfg.LocalFound ? " · config.local.ini" : " · sin config.local.ini, valores del ini compartido"));
                    escribir("Buscando las imágenes de referencia del plan...");
                    var series = new DicomBuscador(cfg).BuscarSeriesRI(pid, study);
                    var serie = SerieRI.Elegir(series, rp, 0, null, false);
                    if (serie != null) uids.RiSeriesUids.Add(serie.SeriesUid); else escribir("[WARN] no se encontró serie de RT Images para este plan");
                    new DicomExporter(cfg, escribir).Exportar(uids, opciones, destinos, null);
                }).ContinueWith(t =>
                {
                    error = t.Exception == null ? null : t.Exception.GetBaseException();
                    w.Dispatcher.BeginInvoke(new Action(() => { cerrada = true; w.Close(); }));
                });
            };
            w.ShowDialog();
            if (error != null || !cerrada)
            {
                Avisos.Mostrar(owner, "No se pudo exportar desde ARIA:\n" + (error == null ? "cancelado" : error.Message), "DICOM");
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
                return null;
            }
            return Directory.Exists(temp) ? temp : null;
        }
    }
}
