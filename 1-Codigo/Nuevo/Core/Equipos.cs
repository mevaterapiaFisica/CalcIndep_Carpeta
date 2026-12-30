using System;
using System.Collections.Generic;
using System.Linq;

namespace CalcIndep.Core
{
    public class Equipo
    {
        public string Id;            // TreatmentUnit.Id
        public string Nombre;
        public string Centro;
        public bool DicomRT;         // opera por archivos DICOM RT (no ARIA)
        public bool Corrimientos;
        public bool GuardaImagenes;
        public bool Igrt;            // ofrece la opción manual IGRT
        public bool Exactrac;          // automático en RC/SBRT
        public bool ExactracOpcional;  // se ofrece como tarea opcional
        public bool Luna;
        public bool Rc;              // detecta radiocirugía
        public bool Sbrt;            // detecta SBRT
        public bool RcExigeOrigenCero;
    }

    public static class Equipos
    {
        public const double UmbralRcCGy = 390;
        public const double UmbralSbrtCGy = 590;

        // ponytail: tabla en código; pasar a archivo (Equipos.csv nuevo) cuando haya que editarla sin recompilar.
        // Viamonte queda afuera hasta tener DicomID. Quilmes, fuera de alcance por ahora.
        public static readonly IReadOnlyList<Equipo> Todos = new List<Equipo>
        {
            new Equipo { Id="Equipo1",       Nombre="Central Equipo1", Centro="Central", Igrt=true, ExactracOpcional=true },
            new Equipo { Id="Equipo 2 6EX",  Nombre="Central Equipo2", Centro="Central", DicomRT=true, Corrimientos=true, GuardaImagenes=true },
            new Equipo { Id="Equipo3",       Nombre="Central Equipo3", Centro="Central", Igrt=true, Luna=true, Sbrt=true },
            new Equipo { Id="D-2300CD",      Nombre="Central Equipo4", Centro="Central", Igrt=true, Exactrac=true, Rc=true, Sbrt=true, RcExigeOrigenCero=true },
            new Equipo { Id="CL21EX",        Nombre="Medrano",         Centro="Medrano", DicomRT=true, Corrimientos=true, GuardaImagenes=true },
            new Equipo { Id="PBA_6EX_730",   Nombre="Cetro",           Centro="Cetro", DicomRT=true, Corrimientos=true, GuardaImagenes=true },
            new Equipo { Id="CRC_EQ1",       Nombre="Castelar Equipo1", Centro="Castelar", DicomRT=true, Corrimientos=true, GuardaImagenes=true },
            new Equipo { Id="Varian-600C",   Nombre="Castelar Equipo2", Centro="Castelar", DicomRT=true, Corrimientos=true, GuardaImagenes=true },
            new Equipo { Id="SJ1HY",         Nombre="San Justo Equipo1", Centro="San Justo", GuardaImagenes=true, Igrt=true },
            new Equipo { Id="Varian 21 EX",  Nombre="San Justo Equipo2", Centro="San Justo", DicomRT=true, Corrimientos=true, Rc=true, Sbrt=true },
        };

        public static Equipo Buscar(string id)
        {
            return Todos.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }
}
