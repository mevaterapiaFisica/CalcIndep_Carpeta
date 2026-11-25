using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep_Carpeta
{
    // ponytail: shim aislado para el breaking change de fraccionamiento entre versiones de ESAPI.
    // 13.6 expone PlanSetup.UniqueFractionation (NumberOfFractions/PrescribedDosePerFraction);
    // 15.6/18.2 aplanan esas mismas propiedades directo en PlanSetup.
    public static class EsapiCompat
    {
        public static int? GetNumberOfFractions(this PlanSetup plan)
        {
#if ECLIPSE13_6
            return plan.UniqueFractionation.NumberOfFractions;
#else
            return plan.NumberOfFractions;
#endif
        }

        public static DoseValue GetPrescribedDosePerFraction(this PlanSetup plan)
        {
#if ECLIPSE13_6
            return plan.UniqueFractionation.PrescribedDosePerFraction;
#else
            return plan.PrescribedDosePerFraction;
#endif
        }
    }
}
