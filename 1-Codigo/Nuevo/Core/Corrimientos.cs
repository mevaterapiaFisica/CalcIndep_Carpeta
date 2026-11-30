using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CalcIndep.Core
{
    public struct Vec3
    {
        public double X, Y, Z;
        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    // Desplazamiento de la referencia (User Origin) a un isocentro, ya corregido por orientación del paciente.
    public class Corrimiento
    {
        public int NumeroIso;       // posición del iso en la lista de isos del plan (1-based), igual que en el PPF
        public Vec3 Mm;             // corregido por orientación; x>=0 izquierda, y>=0 arriba/piso según el texto, z>=0 hacia afuera
    }

    // Orden de lógica que antes estaba repartida en crearPatMove: orientación en un solo lugar, numeración fiel a la lista de isos.
    public static class Corrimientos
    {
        const double ToleranciaRefMm = 0.01;

        // orientacion = PatientOrientation.ToString() de ESAPI. Válido para HeadFirstSupine sin cambios.
        public static Vec3 CorregirOrientacion(Vec3 v, string orientacion)
        {
            switch (orientacion)
            {
                case "FeetFirstSupine": return new Vec3(-v.X, v.Y, -v.Z);
                case "FeetFirstProne": return new Vec3(v.X, -v.Y, -v.Z);
                case "HeadFirstProne": return new Vec3(-v.X, -v.Y, v.Z);
                default: return v;
            }
        }

        // isos: relativos al User Origin, sin repetidos (como crearPPF.listaIsos). Los que coinciden con la referencia no necesitan corrimiento.
        public static List<Corrimiento> Calcular(IList<Vec3> isos, string orientacion)
        {
            var l = new List<Corrimiento>();
            for (int i = 0; i < isos.Count; i++)
            {
                var v = isos[i];
                if (Math.Abs(v.X) < ToleranciaRefMm && Math.Abs(v.Y) < ToleranciaRefMm && Math.Abs(v.Z) < ToleranciaRefMm) continue;
                l.Add(new Corrimiento { NumeroIso = i + 1, Mm = CorregirOrientacion(v, orientacion) });
            }
            return l;
        }

        static string Fmt(double v) { return Math.Round(v, 1).ToString(CultureInfo.CurrentCulture); }

        // Fila para la planilla RefToIso (A:K). Valores en cm.
        public static List<object> FilaPlanilla(string pacienteId, string apellido, string nombre, string planId, Corrimiento c, DateTime hoy)
        {
            Func<double, string> cm = mm => Math.Abs(Math.Round(mm / 10, 1)).ToString(CultureInfo.CurrentCulture);
            return new List<object>
            {
                pacienteId, apellido.ToUpper() + ", " + nombre + "_" + planId, "Iso " + c.NumeroIso,
                cm(c.Mm.X), c.Mm.X >= 0 ? "Left" : "Right",
                cm(c.Mm.Y), c.Mm.Y >= 0 ? "Up" : "Down",
                cm(c.Mm.Z), c.Mm.Z >= 0 ? "Out" : "In",
                hoy.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture), "Eclipse"
            };
        }

        // Texto para equipos sin RefToIso (mm, con sentido).
        public static List<string> Texto(string apellido, string nombre, string segundoNombre, string pacienteId, Corrimiento c, DateTime ahora)
        {
            string fecha = ahora.ToString("yyyy/MM/dd HH:mm", CultureInfo.CreateSpecificCulture("en-US")).Replace('-', '/');
            Func<double, string> abs = v => Fmt(Math.Abs(v));
            return new List<string>
            {
                "Paciente: " + apellido.ToUpper() + ", " + nombre.ToUpper() + " " + segundoNombre.ToUpper(),
                "HC: " + pacienteId,
                "Fecha: " + fecha,
                "", "",
                "Para pasar del User Origin al ISO mover el centro:",
                "",
                abs(c.Mm.X) + " mm hacia " + (c.Mm.X >= 0 ? "IZQUIERDA" : "DERECHA"),
                abs(c.Mm.Y) + " mm hacia " + (c.Mm.Y >= 0 ? "PISO" : "TECHO"),
                abs(c.Mm.Z) + " mm hacia " + (c.Mm.Z >= 0 ? "CABEZA" : "PIES"),
                "", "",
                "NOTA: corrimientos válidos para pacientes en posición FACE-UP y HEAD-FIRST"
            };
        }
    }
}
