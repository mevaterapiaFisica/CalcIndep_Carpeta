using System.Linq;

namespace CalcIndep.Core
{
    // Port de Plan.ObtenerTecnica / esRadioCirugia / esSBRT (Proyecto Chequeos), con equipo y umbrales en la tabla de equipos.
    public static class DetectorTecnica
    {
        public static Tecnica Detectar(PlanInfo p)
        {
            if (p.CamposTratamiento == 0) return Tecnica.Indefinida;
            var eq = Equipos.Buscar(p.EquipoId);
            bool srs = p.Energia == "6X-SRS";
            bool vmat = p.MlcPlanType == "VMAT";

            if (p.Energia != null && p.Energia.Contains("E")) return Tecnica.Electrones;
            if (EsRc(p, eq, srs, vmat)) return srs ? Tecnica.RC_HazSRS : Tecnica.RC_VMAT;
            if (EsSbrt(p, eq, srs, vmat)) return srs ? Tecnica.SBRT_HazSRS : Tecnica.SBRT_VMAT;
            if (p.MlcPlanType == "DoseDynamic" && p.PuntosControl > 10) return Tecnica.IMRT;
            if (vmat) return Tecnica.VMAT;
            if (p.TecnicaCampo == "ARC")
                return p.PlanId != null && p.PlanId.ToUpper().Contains("TBI") && p.Jaws400 ? Tecnica.TBI : Tecnica.Arcos3DC;
            return Tecnica.Static3DC;
        }

        static bool EsRc(PlanInfo p, Equipo eq, bool srs, bool vmat)
        {
            if (eq == null || !eq.Rc) return false;
            if (eq.RcExigeOrigenCero && !p.OrigenImagenEnCero) return false;
            if (srs) return true;
            return vmat && p.DosisPorFraccionCGy > Equipos.UmbralRcCGy && TieneCerebro(p);
        }

        static bool EsSbrt(PlanInfo p, Equipo eq, bool srs, bool vmat)
        {
            if (eq == null || !eq.Sbrt) return false;
            return srs || (vmat && p.DosisPorFraccionCGy > Equipos.UmbralSbrtCGy);
        }

        static bool TieneCerebro(PlanInfo p)
        {
            return p.Estructuras.Any(s => s.Contains("Brain") || s.Contains("Cerebro"));
        }

        // Mama: PTV_WB_eval / PTV_CW_eval en el structure set (EsTtodeMama).
        public static bool EsMama(PlanInfo p)
        {
            return p.Estructuras.Any(s => { var l = s.ToLower(); return l.Contains("ptv_wb_eval") || l.Contains("ptv_cw_eval"); });
        }
    }
}
