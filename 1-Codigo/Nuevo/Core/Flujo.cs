using System.Collections.Generic;

namespace CalcIndep.Core
{
    public class EtapaFlujo
    {
        public Etapa Etapa { get; set; }
        public Modo Modo { get; set; }
        public bool Habilitada { get; set; } = true;   // false: el estado del plan no alcanza
        public string Nota { get; set; } = "";
    }

    // Matriz técnica x equipo -> etapas y modo (Insumos/Fase2_Flujos.md §3 y §7).
    public static class Flujo
    {
        public static List<EtapaFlujo> Proponer(Tecnica t, Equipo eq, EstadoPlan estado, bool mama, bool luna = false, bool igrt = false)
        {
            var l = new List<EtapaFlujo>();
            if (igrt && eq != null && eq.Igrt) t = Tecnica.IGRT;
            bool rc = t == Tecnica.RC_HazSRS || t == Tecnica.RC_VMAT;
            bool sbrt = t == Tecnica.SBRT_HazSRS || t == Tecnica.SBRT_VMAT;

            Add(l, Etapa.Chequeos, Modo.Auto);
            // electrones: CI propio con las tablas del Equipo 4 (Eq3 y Medrano mapeados a él hasta cargar las suyas); el resto sigue en MATLAB
            bool ciElectrones = eq != null && (eq.Id == "D-2300CD" || eq.Id == "Equipo3" || eq.Id == "CL21EX");
            Add(l, Etapa.CalculoIndep, t == Tecnica.Static3DC ? Modo.Guiado : t == Tecnica.Electrones ? (ciElectrones ? Modo.Guiado : Modo.Manual) : Modo.NoAplica,
                t == Tecnica.Electrones && !ciElectrones ? "MATLAB, informe jpg" : "");
            Add(l, Etapa.Dicom, eq != null && eq.DicomRT ? Modo.Auto : Modo.NoAplica);
            Add(l, Etapa.Exactrac, eq != null && eq.Exactrac && (rc || sbrt) ? Modo.Auto : eq != null && eq.ExactracOpcional ? Modo.Guiado : Modo.NoAplica, "CT + RS + RP");
            Add(l, Etapa.Luna, luna && eq != null && eq.Luna ? Modo.Guiado : Modo.NoAplica, "opcional; RS + RP");
            Add(l, Etapa.Ppf, Modo.Auto, "orden de campos guiado");
            Add(l, Etapa.Corrimientos, eq != null && eq.Corrimientos ? Modo.Auto : Modo.NoAplica);
            Add(l, Etapa.Imagenes, Imagenes(t, eq, mama), mama ? "mama: posicionamiento automático" : "");
            Add(l, Etapa.Informe, Modo.Guiado);
            Add(l, Etapa.ReportEclipse, Modo.Manual);
            Add(l, Etapa.Sitramed, Modo.Manual, "PPF + informe");

            bool aprobado = estado == EstadoPlan.PlanningApproved || estado == EstadoPlan.TreatmentApproved;
            foreach (var e in l)
                if (e.Etapa != Etapa.Chequeos && e.Modo != Modo.NoAplica && !aprobado)
                { e.Habilitada = false; e.Nota = (e.Nota + " requiere PlanningApproved").Trim(); }
            return l;
        }

        static Modo Imagenes(Tecnica t, Equipo eq, bool mama)
        {
            if (eq == null || !eq.GuardaImagenes) return Modo.NoAplica;
            if (mama) return Modo.Auto;
            switch (t)
            {
                case Tecnica.Static3DC: case Tecnica.Arcos3DC: case Tecnica.Electrones: return Modo.Auto;
                case Tecnica.IMRT: return Modo.Guiado;
                default: return Modo.NoAplica;
            }
        }

        static void Add(List<EtapaFlujo> l, Etapa e, Modo m, string nota = "")
        {
            l.Add(new EtapaFlujo { Etapa = e, Modo = m, Nota = m == Modo.NoAplica ? "" : nota });
        }
    }
}
