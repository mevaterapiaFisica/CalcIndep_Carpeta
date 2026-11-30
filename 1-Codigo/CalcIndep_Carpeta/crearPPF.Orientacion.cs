using VMS.TPS.Common.Model.API;

namespace CalcIndep_Carpeta
{
    // Conversión de escalas de ángulo. Archivo aparte para que el plugin nuevo y los chequeos lo compartan sin arrastrar crearPPF entero.
    public static partial class crearPPF
    {
        public static double IECaVarian(double valorIEC, bool esIEC)
        {
            if (esIEC)
            {
                return valorIEC;
            }
            if (valorIEC <= 180)
            {
                return 180 - valorIEC;
            }
            else
            {
                return 540 - valorIEC;
            }
        }

        public static bool EquipoEsIEC(Beam campo)
        {
            return Equipo.seleccionarEquipo(campo.TreatmentUnit.Id).EsNormaIEC;
        }
    }
}
