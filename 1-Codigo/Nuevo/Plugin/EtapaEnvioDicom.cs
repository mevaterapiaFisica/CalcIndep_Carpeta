using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using DicomExport.Core;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Envía RP + RS (+ CT para Exactrac) del plan a un destino DICOM remoto por C-MOVE del daemon de ARIA.
    // Exactrac (Equipo4, AE PROXY; Equipo1, AE BRAINLAB_PROXY): CT + RS + RP. Luna/SGRT (Equipo3, AE LUNA3D): RS + RP.
    // Requiere que el destino esté registrado en el daemon y DicomExport_config.ini (AE_EXACTRAC / AE_EXACTRAC_EQ1 / AE_LUNA).
    public static class EtapaEnvioDicom
    {
        public static bool Ejecutar(Patient paciente, PlanSetup plan, Window owner, bool luna, CalcIndep.Core.Equipo equipo)
        {
            string nombre = luna ? "Luna" : "Exactrac";
            if (!ExportarAria.Disponible) { Avisos.Mostrar(owner, "Falta DicomExport_config.ini en\n" + ExportarAria.IniPath, nombre); return false; }
            var ss = plan.StructureSet;
            if (ss == null || ss.Image == null) { Avisos.Mostrar(owner, "El plan no tiene structure set con imagen.", nombre); return false; }
            // ESAPI solo en el hilo de UI
            var uids = new PlanUids { RpUid = plan.UID, RsUid = ss.UID, CtSeriesUid = ss.Image.Series.UID };
            var opciones = new ExportOptions { RP = true, RS = true, CT = !luna };
            var cfg = NetworkConfig.Load(ExportarAria.IniPath);
            string ae = luna ? cfg.AeLuna : equipo != null && equipo.Id == "Equipo1" ? cfg.AeExactracEq1 : cfg.AeExactrac;

            var vp = owner as VentanaPrincipal;
            var disp = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            Action<string> escribir = m => disp.BeginInvoke(new Action(() => { if (vp != null) vp.LogEscribir(m); }));
            if (vp != null) vp.LogInicio(null);
            escribir("Enviando " + (luna ? "RS + RP" : "CT + RS + RP") + " de " + plan.Id + " a " + nombre + " (destino del daemon: " + ae + ")...");
            bool ok = false; Exception error = null;
            var frame = new System.Windows.Threading.DispatcherFrame();
            Task.Run(() => { ok = new DicomExporter(cfg, escribir).Enviar(uids, opciones, ae); })
                .ContinueWith(t => { error = t.Exception == null ? null : t.Exception.GetBaseException(); disp.BeginInvoke(new Action(() => frame.Continue = false)); });
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            if (error != null) { Avisos.Mostrar(owner, "No se pudo enviar a " + nombre + ":\n" + error.Message, nombre); return false; }
            if (!ok) { Avisos.Mostrar(owner, "El envío no se completó: el daemon o el destino rechazaron objetos de " + nombre + ".\nRevisá el log y que el destino " + ae + " esté registrado en el DICOM Daemon.", nombre); return false; }
            escribir("Envío a " + nombre + " confirmado por el daemon.");
            return true;
        }
    }
}
