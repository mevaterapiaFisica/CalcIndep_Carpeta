using System;
using System.Globalization;

namespace CalcIndep.Core
{
    // Textos y formatos del informe físico (antes repartidos en crearInforme y crearInformeSuma).
    public static class InformeFormato
    {
        // Opciones del tipo de tratamiento (se elige de la lista) y la preseleccionada según la técnica.
        // Textos de IMRT/VMAT/3DC/SRS/SBRT/IGRT: los de DatosPlanSuma.cs del programa original.
        const string Rc = "de radiocirugía estereotáxica craneal (SRS)", Sbrt = "de radioterapia estereotáxica extracreaneal (SBRT)",
            Igrt = "guiado por imágenes (IGRT)", Tbi = "de irradiación corporal total (TBI)";
        public static readonly string[] Tipos = { "tridimensional conformado (3DC)", "de intensidad modulada (IMRT)", "de intensidad modulada (IMRT) en modalidad VMAT", "con haces de electrones", Rc, Sbrt, Igrt, Tbi };
        public static string TipoTratamiento(Tecnica t)
        {
            switch (t)
            {
                case Tecnica.IMRT: return Tipos[1];
                case Tecnica.VMAT: return Tipos[2];
                case Tecnica.Electrones: return Tipos[3];
                case Tecnica.RC_HazSRS: case Tecnica.RC_VMAT: return Rc;
                case Tecnica.SBRT_HazSRS: case Tecnica.SBRT_VMAT: return Sbrt;
                case Tecnica.IGRT: return Igrt;
                case Tecnica.TBI: return Tbi;
                default: return Tipos[0];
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
