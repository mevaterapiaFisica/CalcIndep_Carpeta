using System.Collections.Generic;

namespace CalcIndep.Core
{
    public enum Tecnica { Static3DC, Arcos3DC, Electrones, IMRT, VMAT, RC_HazSRS, RC_VMAT, SBRT_HazSRS, SBRT_VMAT, IGRT, TBI, Indefinida }

    public enum EstadoPlan { SinAprobar, Revisado, PlanningApproved, TreatmentApproved, Rechazado, Retirado }

    public enum Etapa { Chequeos, CalculoIndep, Dicom, Exactrac, Luna, Ppf, Corrimientos, Imagenes, Informe, ReportEclipse, Sitramed }

    // A = automática, G = guiada (panel del usuario), M = manual (checklist final)
    public enum Modo { Auto, Guiado, Manual, NoAplica }

    // Todo lo que el detector y el planificador necesitan saber del plan, sin tocar ESAPI.
    public class PlanInfo
    {
        public string PlanId;
        public string EquipoId;                  // TreatmentUnit.Id
        public EstadoPlan Estado;
        public int CamposTratamiento;            // sin campos de setup
        public string Energia;                   // EnergyModeDisplayName del primer campo
        public string TecnicaCampo;              // Beam.Technique.Id del primer campo (ARC, STATIC...)
        public string MlcPlanType;               // "VMAT", "DoseDynamic", ...
        public int PuntosControl;                // del primer campo
        public bool Jaws400;                     // primer CP con jaws -200..200 (TBI)
        public double DosisPorFraccionCGy;
        public bool OrigenImagenEnCero;          // UserOrigin == (0,0,0): origen DICOM
        public IList<string> Estructuras = new List<string>();
    }
}
