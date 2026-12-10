using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;
using LegacyEquipo = CalcIndep_Carpeta.Equipo;

namespace CalcIndep.Plugin
{
    // Corrimientos RefToIso -> planilla de Google (o archivo local si no hay red) / txt en equipos sin RefToIso.
    // Cálculo en Core.Corrimientos; acá solo se confirma y se envía.
    public static class EtapaCorrimientos
    {
        public static bool Ejecutar(Patient paciente, PlanSetup plan, Window owner)
        {
            string unidad = plan.Beams.First().TreatmentUnit.Id;
            var eq = Equipos.Buscar(unidad);
            if (eq == null || !eq.Corrimientos) { MessageBox.Show(owner, "Este equipo no lleva corrimientos.", "Corrimientos"); return false; }

            var isos = CalcIndep_Carpeta.crearPPF.listaIsos(plan).Select(v => new Vec3(v.x, v.y, v.z)).ToList();
            var cs = Corrimientos.Calcular(isos, plan.TreatmentOrientation.ToString());
            if (cs.Count == 0) { MessageBox.Show(owner, "Todos los isocentros coinciden con la referencia: no hace falta cargar corrimientos.", "Corrimientos"); return true; }

            var legacy = LegacyEquipo.seleccionarEquipo(plan);
            bool hoja = !string.IsNullOrEmpty(legacy.HojaRefToIso) && legacy.HojaRefToIso != "null";
            var resumen = new StringBuilder("Plan " + plan.Id + " (" + paciente.Id + ")\n");
            foreach (var c in cs)
                resumen.AppendLine("Iso " + c.NumeroIso + ":  X " + Math.Round(c.Mm.X, 1) + "  Y " + Math.Round(c.Mm.Y, 1) + "  Z " + Math.Round(c.Mm.Z, 1) + " mm");
            resumen.AppendLine().Append(hoja ? "Se cargan en la planilla RefToIso: " + legacy.HojaRefToIso : "El equipo no tiene RefToIso: se generan archivos txt en la carpeta del paciente.");
            resumen.Append("\n\n¿Continuar?");
            if (MessageBox.Show(owner, resumen.ToString(), "Corrimientos", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return false;

            try
            {
                foreach (var c in cs)
                {
                    if (hoja)
                        CalcIndep_Carpeta.CargaEnGoogleDrive.SubirADriveOGuardarLocal(
                            Corrimientos.FilaPlanilla(paciente.Id, paciente.LastName, paciente.FirstName, plan.Id, c, DateTime.Today), legacy);
                    else
                    {
                        string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, plan.Course.Id, plan.Id, unidad);
                        string archivo = Path.Combine(carpeta, paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id + "_ISO" + c.NumeroIso + ".txt");
                        File.WriteAllLines(archivo, Corrimientos.Texto(paciente.LastName, paciente.FirstName, paciente.MiddleName ?? "", paciente.Id, c, DateTime.Now));
                    }
                }
                MessageBox.Show(owner, "Corrimientos cargados: " + cs.Count, "Corrimientos"); return true;
            }
            catch (Exception ex) { MessageBox.Show(owner, "No se pudieron cargar los corrimientos:\n" + ex, "Corrimientos"); return false; }
        }
    }
}
