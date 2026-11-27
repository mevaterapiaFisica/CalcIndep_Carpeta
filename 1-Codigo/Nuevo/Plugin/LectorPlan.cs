using System;
using System.Collections.Generic;
using System.Linq;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep.Plugin
{
    // Adaptador ESAPI -> Core. Único lugar que toca ESAPI; las diferencias de versión van con #if ECLIPSEx_y.
    public static class LectorPlan
    {
        public static PlanInfo Leer(PlanSetup plan)
        {
            var campos = plan.Beams.Where(b => !b.IsSetupField).ToList();
            var primero = campos.FirstOrDefault();
            var info = new PlanInfo
            {
                PlanId = plan.Id,
                EquipoId = (primero ?? plan.Beams.FirstOrDefault())?.TreatmentUnit.Id,
                Estado = Estado(plan.ApprovalStatus.ToString()),
                CamposTratamiento = campos.Count,
                DosisPorFraccionCGy = DosisPorFraccion(plan),
            };
            if (plan.StructureSet != null)
            {
                info.Estructuras = plan.StructureSet.Structures.Select(s => s.Id).ToList();
                var img = plan.StructureSet.Image;
                info.OrigenImagenEnCero = img != null && img.UserOrigin.Equals(new VVector(0, 0, 0));
            }
            if (primero != null)
            {
                info.Energia = primero.EnergyModeDisplayName;
                info.TecnicaCampo = primero.Technique.Id;
                info.MlcPlanType = primero.MLCPlanType.ToString();
                info.PuntosControl = primero.ControlPoints.Count;
                var j = primero.ControlPoints.First().JawPositions;
                info.Jaws400 = j.X1 == -200 && j.Y1 == -200 && j.X2 == 200 && j.Y2 == 200;
            }
            return info;
        }

        // Planes CI del mismo curso: Id con "CI" y misma cantidad de campos de tratamiento. Si hay más de uno, elige el usuario.
        public static List<PlanSetup> CandidatosCI(PlanSetup clinico)
        {
            int n = clinico.Beams.Count(b => !b.IsSetupField);
            return clinico.Course.PlanSetups
                .Where(p => p.Id != clinico.Id && p.Id.Contains("CI") && p.Beams.Count(b => !b.IsSetupField) == n)
                .ToList();
        }

        static EstadoPlan Estado(string s)
        {
            switch (s)
            {
                case "PlanningApproved": return EstadoPlan.PlanningApproved;
                case "TreatmentApproved": return EstadoPlan.TreatmentApproved;
                case "Reviewed": return EstadoPlan.Revisado;
                case "Rejected": return EstadoPlan.Rechazado;
                case "Retired": return EstadoPlan.Retirado;
                default: return EstadoPlan.SinAprobar;   // UnApproved y estados que 15.6+ agrega (Completed...) no habilitan etapas
            }
        }

        static double DosisPorFraccion(PlanSetup plan)
        {
            try
            {
#if ECLIPSE13_6
                return plan.UniqueFractionation.PrescribedDosePerFraction.Dose;
#else
                return plan.DosePerFraction.Dose;
#endif
            }
            catch (Exception) { return 0; }   // plan sin prescripción: no entra en RC/SBRT
        }
    }
}
