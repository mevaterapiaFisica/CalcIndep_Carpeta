using System;
using System.Globalization;

namespace CalcIndep.Core
{
    // Textos y formatos del informe físico (antes repartidos en crearInforme y crearInformeSuma).
    public static class InformeFormato
    {
        // Texto del tipo de tratamiento, pre-detectado por técnica (el usuario lo puede editar).
        public static string TipoTratamiento(Tecnica t)
        {
            switch (t)
            {
                case Tecnica.IMRT: return "de intensidad modulada (IMRT)";
                case Tecnica.VMAT:
                case Tecnica.RC_VMAT:
                case Tecnica.SBRT_VMAT: return "de intensidad modulada (IMRT) en modalidad VMAT";
                case Tecnica.Electrones: return "con haces de electrones";
                default: return "tridimensional conformado (3DC)";
            }
        }

        // Técnica de un campo para la tabla de campos. Usa los puntos de control del propio campo (antes miraba los del primer campo del plan).
        public static string TecnicaCampo(bool esSetup, string mlcPlanType, int puntosControl)
        {
            if (esSetup) return "Setup";
            if (mlcPlanType == "DoseDynamic" && puntosControl > 30) return "IMRT";
            if (mlcPlanType == "VMAT") return "VMAT";
            return "3D";
        }

        static string N(double v) { return Math.Round(v, 1).ToString(CultureInfo.CurrentCulture); }

        // "tam (x1/x2)" en cm a partir de las posiciones de mordaza en mm (x1 negativa).
        public static string Tamano(double mordaza1Mm, double mordaza2Mm)
        {
            double a = Math.Round(-mordaza1Mm / 10, 1), b = Math.Round(mordaza2Mm / 10, 1);
            return N(a + b) + " (" + N(a) + "/" + N(b) + ")";
        }

        // Un solo ángulo si no se mueve el gantry, "inicio->fin" si es arco (ya en escala Varian/IEC del equipo).
        public static string Gantry(double inicio, double fin)
        {
            return inicio == fin ? N(inicio) : N(inicio) + "->" + N(fin);
        }
    }
}
