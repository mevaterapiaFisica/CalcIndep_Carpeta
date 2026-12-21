using System;
using System.Linq;

namespace CalcIndep.Core
{
    // Estructuras del DVH del informe que se tildan por defecto (regla del usuario, 2026-12-21).
    public static class EstructurasInforme
    {
        static readonly string[] No = { "opti", "ring", "!", "and", "sub", "couch", "acc", "mip", "avg" };
        static readonly string[] Si = { "gtv", "ctv", "itv", "prv", "ptv" };

        // 1) No: empieza con "z" o contiene alguno de No. 2) Si (lo que no es 1): contiene alguno de Si, o es tipo DICOM ORGAN.
        public static bool PorDefecto(string id, string tipoDicom)
        {
            string s = (id ?? "").ToLowerInvariant();
            if (s.StartsWith("z") || No.Any(s.Contains)) return false;
            return Si.Any(s.Contains) || string.Equals(tipoDicom, "ORGAN", StringComparison.OrdinalIgnoreCase);
        }
    }
}
