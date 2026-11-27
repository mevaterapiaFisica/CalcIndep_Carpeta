using System.Windows;
using VMS.TPS.Common.Model.API;

namespace VMS.TPS
{
    // Punto de entrada que Eclipse invoca (script ESAPI compilado como DLL).
    public class Script
    {
        public void Execute(ScriptContext context)
        {
            if (context.PlanSetup == null)
            {
                MessageBox.Show("Abrir un plan (no una suma de planes) antes de lanzar el script.", "Armado de carpeta");
                return;
            }
            new CalcIndep.Plugin.Ventana(context.Patient, context.PlanSetup).ShowDialog();
        }
    }
}
