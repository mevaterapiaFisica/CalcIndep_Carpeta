using System;
using System.Linq;
using System.Windows;
using VMS.TPS.Common.Model.API;

namespace VMS.TPS
{
    // Punto de entrada que Eclipse invoca (script ESAPI compilado como DLL).
    public class Script
    {
        static bool resolver;
        // Eclipse no aplica redirecciones de versión a la DLL: si una dependencia pide otra versión (p.ej. Bcl.AsyncInterfaces 7 vs 8), se carga la de la carpeta del plugin.
        static void ResolverDlls()
        {
            if (resolver) return; resolver = true;
            string dir = System.IO.Path.GetDirectoryName(typeof(Script).Assembly.Location);
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string f = System.IO.Path.Combine(dir, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
                return System.IO.File.Exists(f) ? System.Reflection.Assembly.LoadFrom(f) : null;
            };
        }

        public void Execute(ScriptContext context)
        {
            ResolverDlls();
            CalcIndep_Carpeta.Haz.pathEnergias = CalcIndep.Plugin.EtapaInforme.Dato("Haces.csv");
            CalcIndep_Carpeta.Equipo.pathEquipos = CalcIndep.Plugin.EtapaInforme.Dato("Equipos.csv");
            var faltan = CalcIndep.Plugin.EtapaInforme.DatosFaltantes();
            if (faltan.Count > 0) CalcIndep.Plugin.Dialogos.Informar(null, "Faltan archivos en\n" + CalcIndep.Plugin.EtapaInforme.RutaPrograma + "\n\n" + string.Join("\n", faltan), "Armado de carpeta");
            if (context.CurrentUser != null) CalcIndep.Plugin.EtapaCI.Usuario = context.CurrentUser.Name ?? context.CurrentUser.Id;
            if (context.PlanSetup == null)
            {
                // plan abierto como suma: ventana con los planes (cada uno con la ventana normal) e informe de la suma
                var sumas = context.PlanSumsInScope.ToList();
                if (sumas.Count == 0) { CalcIndep.Plugin.Dialogos.Informar(null, "Abrir un plan o una suma de planes antes de lanzar el script.", "Armado de carpeta"); return; }
                var suma = sumas[0];
                if (sumas.Count > 1)
                {
                    int k = CalcIndep.Plugin.Dialogos.Elegir(null, "Suma de planes", "Seleccionar la suma de planes.", sumas.Select(x => x.Id).ToList(), null, "Aceptar");
                    if (k < 0) return;
                    suma = sumas[k];
                }
                CalcIndep.Plugin.VentanaPrincipal.Abrir(context.Patient, suma.PlanSetups.ToList(), suma);
                return;
            }
            CalcIndep.Plugin.VentanaPrincipal.Abrir(context.Patient, new System.Collections.Generic.List<PlanSetup> { context.PlanSetup }, null);
        }
    }
}
