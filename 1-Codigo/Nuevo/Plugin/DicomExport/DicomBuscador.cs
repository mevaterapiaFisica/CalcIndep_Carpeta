using System;
using System.Collections.Generic;
using System.Linq;
using EvilDICOM.Core;
using EvilDICOM.Core.Element;
using EvilDICOM.Core.Helpers;
using EvilDICOM.Network;
using EvilDICOM.Network.DIMSE.IOD;
using EvilDICOM.Network.Enums;

namespace DicomExport.Core
{
    /// <summary>Serie de RT Images hallada en el daemon (agrupa las imágenes por SeriesInstanceUID).</summary>
    public class SerieRI
    {
        public string SeriesUid { get; set; }
        /// <summary>SOPInstanceUID del RT Plan referenciado por las imágenes.</summary>
        public string PlanUid { get; set; }
        public int NumImagenes { get; set; }
        /// <summary>Fecha/hora (ContentDate + ContentTime) de la última imagen.</summary>
        public System.DateTime Fecha { get; set; }
        public List<int> Campos { get; set; } = new List<int>();
        /// <summary>(SOPInstanceUID, RTImageLabel) de cada imagen; la etiqueta puede venir vacía si el daemon no la devuelve.</summary>
        public List<KeyValuePair<string, string>> Imagenes { get; set; } = new List<KeyValuePair<string, string>>();

        public override string ToString()
        {
            return Fecha.ToString("yyyy-MM-dd HH:mm") + " | " + NumImagenes + " img | " + SeriesUid;
        }

        /// <summary>
        /// Elige la serie con exactamente <paramref name="numImagenes"/> imágenes (al menos, si <paramref name="exacto"/> es false) (y plan <paramref name="planUid"/> si se indica).
        /// Sin fecha: la más reciente. Con fecha: la de día más cercano. Null si ninguna cumple.
        /// </summary>
        public static SerieRI Elegir(IEnumerable<SerieRI> series, string planUid, int numImagenes, System.DateTime? fecha = null, bool exacto = true)
        {
            var c = series.Where(s => (exacto ? s.NumImagenes == numImagenes : s.NumImagenes >= numImagenes) && (string.IsNullOrEmpty(planUid) || s.PlanUid == planUid));
            return fecha == null
                ? c.OrderByDescending(s => s.Fecha).FirstOrDefault()
                : c.OrderBy(s => Math.Abs((s.Fecha.Date - fecha.Value.Date).TotalDays)).ThenByDescending(s => s.Fecha).FirstOrDefault();
        }
    }

    public class EstudioInfo
    {
        public string StudyId { get; set; }
        public string StudyUid { get; set; }
    }

    public class PlanInfo
    {
        public string Label { get; set; }
        public string PlanUid { get; set; }
    }

    /// <summary>Consulta (C-FIND, solo lectura) las RT Images de un estudio. No requiere VMSFD ni ESAPI. Bloquea: llamar fuera del hilo de UI.</summary>
    public class DicomBuscador
    {
        private const int FIND_TIMEOUT_MS = 120000;
        private readonly NetworkConfig _net;

        public DicomBuscador(NetworkConfig net) { _net = net; }

        /// <summary>
        /// Una sola consulta a nivel IMAGE sobre el estudio (el filtro por fecha del daemon no funciona);
        /// agrupa por serie y ordena por fecha ascendente.
        /// </summary>
        public List<SerieRI> BuscarSeriesRI(string patientId, string studyUid)
        {
            var finder = Finder();
            var q = new CFindImageIOD { QueryLevel = QueryLevel.IMAGE };
            q.Elements.Add(new LongString(TagHelper.PatientID, patientId));
            q.Elements.Add(new UniqueIdentifier(TagHelper.StudyInstanceUID, studyUid));
            q.Elements.Add(new UniqueIdentifier(TagHelper.SeriesInstanceUID, ""));
            q.Elements.Add(new UniqueIdentifier(TagHelper.SOPInstanceUID, ""));
            q.Elements.Add(new CodeString(TagHelper.Modality, "RTIMAGE"));
            q.Elements.Add(new ShortString(TagHelper.RTImageLabel, ""));   // RTImageLabel
            q.Elements.Add(new EvilDICOM.Core.Element.Date(TagHelper.ContentDate, ""));
            q.Elements.Add(new EvilDICOM.Core.Element.Time(TagHelper.ContentTime, ""));
            var seq = new Sequence { Tag = TagHelper.ReferencedRTPlanSequence };
            var item = new DICOMObject();
            item.Add(new UniqueIdentifier(TagHelper.ReferencedSOPInstanceUID, ""));
            seq.Items.Add(item);
            q.Elements.Add(seq);

            var res = Correr(() => finder.Find(q).ToList());

            return res.Select(r => new DICOMObject(r.Elements))
                .GroupBy(d => Texto(d, "0020000E"))
                .Where(g => g.Key.Length > 0)
                .Select(g => new SerieRI
                {
                    SeriesUid = g.Key,
                    PlanUid = Texto(g.First(), "00081155"),
                    NumImagenes = g.Count(),
                    Fecha = g.Max(d => Fecha(d)),
                    Campos = g.Select(d => Texto(d, "300C0006")).Where(t => t.Length > 0).Select(int.Parse).OrderBy(n => n).ToList(),
                    Imagenes = g.Select(d => new KeyValuePair<string, string>(Texto(d, "00080018"), Texto(d, "30020002"))).ToList()
                })
                .OrderBy(s => s.Fecha).ToList();
        }

        /// <summary>Estudios del paciente (StudyId = nombre visible en ARIA, p. ej. "1.DQA3_e-").</summary>
        public List<EstudioInfo> BuscarEstudios(string patientId)
        {
            return Correr(() => Finder().FindStudies(patientId)
                .Select(s => new EstudioInfo { StudyId = s.StudyId, StudyUid = s.StudyInstanceUID }).ToList());
        }

        /// <summary>Planes del estudio (Label = Id del plan en ARIA, p. ej. "3.MVD-OBI").</summary>
        public List<PlanInfo> BuscarPlanes(string patientId, string studyUid)
        {
            return Correr(() =>
            {
                var finder = Finder();
                var estudios = finder.FindStudies(patientId).Where(s => s.StudyInstanceUID == studyUid);
                var series = estudios.SelectMany(e => finder.FindSeries(e)).Where(s => (s.Modality ?? "").ToUpperInvariant().Contains("PLAN")).ToList();
                return finder.FindPlans(series).Select(p => new PlanInfo { Label = p.PlanLabel, PlanUid = p.SOPInstanceUID }).ToList();
            });
        }

        private EvilDICOM.Network.SCUOps.CFinder Finder()
        {
            var scu = new DICOMSCU(new Entity(_net.AeLocal, _net.IpLocal, 0));
            return scu.GetCFinder(new Entity(_net.AeAria, _net.IpDaemon, _net.PortDaemon));
        }

        // EvilDICOM bloquea indefinidamente si el daemon no responde.
        private static T Correr<T>(Func<T> f)
        {
            T res = default(T);
            var task = System.Threading.Tasks.Task.Run(() => { res = f(); });
            if (!task.Wait(FIND_TIMEOUT_MS)) throw new TimeoutException("C-FIND sin respuesta en " + FIND_TIMEOUT_MS / 1000 + "s");
            if (task.IsFaulted) throw task.Exception.GetBaseException();
            return res;
        }

        private static string Texto(DICOMObject d, string tag)
        {
            var e = d.FindFirst(tag);
            return e == null || e.DData == null ? "" : e.DData.ToString().Trim();
        }

        // EvilDICOM entrega ContentDate y ContentTime como DateTime (fecha / hora del día).
        private static System.DateTime Fecha(DICOMObject d)
        {
            var f = d.FindFirst("00080023");
            var h = d.FindFirst("00080033");
            var fecha = f != null && f.DData is System.DateTime ? (System.DateTime)f.DData : System.DateTime.MinValue;
            var hora = h != null && h.DData is System.DateTime ? ((System.DateTime)h.DData).TimeOfDay : TimeSpan.Zero;
            return fecha.Date + hora;
        }
    }
}
