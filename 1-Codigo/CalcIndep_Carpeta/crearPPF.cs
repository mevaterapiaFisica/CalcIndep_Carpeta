using System;
using System.Windows.Forms;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VMS.TPS.Common.Model.Types;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model;

namespace CalcIndep_Carpeta
{
    public static partial class crearPPF
    {
        // El programa en uso clínico no redondea; el plugin nuevo lo activa (gantry, colimador y camilla a entero en el PPF).
        public static bool RedondearAngulos = false;
        static double Ang(double iec, Beam campo)
        {
            double v = IECaVarian(iec, EquipoEsIEC(campo));
            return RedondearAngulos ? Math.Round(v, MidpointRounding.AwayFromZero) : v;
        }
#if NUEVO
        static string RutaPrograma { get { return Path.GetDirectoryName(typeof(crearPPF).Assembly.Location); } }   // junto a la DLL del plugin
#else
        static string RutaPrograma { get { return Properties.Settings.Default.PathPrograma; } }
#endif

        public static List<string> escribirHeader(Patient paciente, PlanSetup plan)
        {
            int numCampos = 0;
            foreach (Beam campo in plan.Beams)
            {
                if (!campo.IsSetupField)
                {
                    numCampos++;
                }
            }
            string medico = "";
            if (plan.ApprovalStatus == PlanSetupApprovalStatus.PlanningApproved)
            {
                medico = plan.PlanningApprover;
            }
            
            List<string> header = new List<string>();
            header = File.ReadAllLines(RutaPrograma + @"\" + "PPFheader.txt").ToList();
            header[5] += numCampos.ToString();
            header[6] += Math.Round(plan.GetPrescribedDosePerFraction().Dose, 0).ToString();
            header[7] += "100.0";
            header[8] += plan.GetNumberOfFractions().ToString();
            header[9] += Math.Round(plan.PlanNormalizationValue,1).ToString();
            //header[10]: sin completar
            header[12] += paciente.LastName + "^" + paciente.FirstName;
            header[13] += paciente.Id;
            header[15] += DateTime.Today.ToString("ddMMyyyy");
            header[16] += medico;
            header[19] += equipoSitra(plan);
            return header;
        }

        public static string EnergiaMaximaPlan(PlanSetup plan)
        {
            var campos = plan.Beams.Where(b => !b.IsSetupField);
            Beam primerCampo = campos.First();
            var energias = campos.Select(c => c.EnergyModeDisplayName).ToList();
            if (energias.Distinct().Count()>1)
            {
                return energias.OrderByDescending(s => ValorEnergia(s)).FirstOrDefault();
            }
            else
            {
                return energias.First();
            }
        }

        // "6X", "6X-SRS", "10X-FFF", "16E" -> 6, 6, 10, 16
        public static int ValorEnergia(string energia)
        {
            var m = System.Text.RegularExpressions.Regex.Match(energia ?? "", @"^\d+");
            return m.Success ? int.Parse(m.Value) : 0;
        }

        // fotones: 6X, 10X, 15X, 6X-SRS, FFF... ; electrones: 6E, 9E, 12E, 16E...
        public static bool EsFoton(string energia)
        {
            return energia != null && energia.Contains("X");
        }
        public static List<string> escribirCampo(Beam campo, PlanSetup plan, List<string> campoPPF)
        {
            double sumaPesos = 0;
            foreach (Beam c in plan.Beams)
            {
                sumaPesos += c.WeightFactor;
            }
            double factorPesos = plan.GetPrescribedDosePerFraction().Dose / (100 * sumaPesos);
            double y2 = Math.Round((campo.ControlPoints.First().JawPositions.Y2), 0);
            double y1 = Math.Round((-campo.ControlPoints.First().JawPositions.Y1), 0);
            double x2 = Math.Round((campo.ControlPoints.First().JawPositions.X2), 0);
            double x1 = Math.Round((-campo.ControlPoints.First().JawPositions.X1), 0);
            double tamX = Math.Round(x2 + x1, 0);
            double tamY = Math.Round(y2 + y1, 0);
            string haz = "";
            haz = EsFoton(campo.EnergyModeDisplayName) ? "PHOTON" : "ELECTRON";
            if (y2 == y1) //simetrico en Y
            {
                y1 = 0;
                y2 = 0;
            }

            if (x2 == x1) //simetrico en X
            {
                x1 = 0;
                x2 = 0;
            }
            //campo.
            string gantry = Ang(campo.ControlPoints[0].GantryAngle, campo).ToString();
            if (campo.ControlPoints.Last().GantryAngle != campo.ControlPoints.First().GantryAngle)
            {
                gantry += "->" + Ang(campo.ControlPoints.Last().GantryAngle, campo).ToString();
            }
            string cuna = "NONE";
            string orientacionCuna = "----";
            if (campo.Wedges.Count() > 0)
            {
                cuna = campo.Wedges.First().Id.Substring(0, 5);
                orientacionCuna = campo.Wedges.First().Id.Substring(5);
            }
            campoPPF.Add("[FIELD_" + campo.BeamNumber.ToString() + "]");
            campoPPF.Add(campo.Id);
            campoPPF.Add("ISO" + (posicionIsoEnLista(campo.IsocenterPosition, plan) + 1).ToString());
            campoPPF.Add(tamY.ToString());
            campoPPF.Add(tamX.ToString());
            campoPPF.Add(Ang(campo.ControlPoints[0].PatientSupportAngle, campo).ToString());
            campoPPF.Add(gantry);
            campoPPF.Add("0");
            campoPPF.Add(Ang(campo.ControlPoints[0].CollimatorAngle, campo).ToString());
            //campoPPF.Add()
            campoPPF.Add(Math.Round((campo.WeightFactor * factorPesos), 5).ToString());
            campoPPF.Add(cuna);
            campoPPF.Add(orientacionCuna);
            campoPPF.Add("Si");// falta ver si tiene MLC campoPPF.Add(campo.ControlPoints.First().LeafPositions)
            campoPPF.Add("1");
            campoPPF.Add(y2.ToString());
            campoPPF.Add(y1.ToString());
            campoPPF.Add(x1.ToString());
            campoPPF.Add(x2.ToString());
            campoPPF.Add(Math.Round(campo.SSD, 0).ToString());
            campoPPF.Add("0");
            campoPPF.Add(haz);
            campoPPF.Add(Math.Round(campo.Meterset.Value, 4).ToString());

            return campoPPF;
        }

#if !NUEVO // el plugin nuevo escribe el archivo con su propio flujo (usa IO/crearInforme del programa actual)
        public static void escribirPPFcompleto(Patient paciente, PlanSetup plan,List<Beam> camposOrdenados)
        {
            string nombreMasID = paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id;
            string pathDirectorio = IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, crearInforme.Curso(paciente, plan).Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
            File.WriteAllLines(pathDirectorio + @"\" + nombreMasID + ".PPF", ppfCompleto(paciente, plan, camposOrdenados));
        }
#endif

        // Contenido completo del PPF (sin escribir a disco); lo usa tambien el minado (PlanSnapshot).
        public static List<string> ppfCompleto(Patient paciente, PlanSetup plan, IEnumerable<Beam> camposOrdenados)
        {
            List<string> ppf = escribirHeader(paciente, plan);
            foreach (Beam campo in camposOrdenados)
            {
                ppf = escribirCampo(campo, plan, ppf);
            }
            ppf.Add("[Footer]");
            ppf.Add("");
            ppf.Add("");
            ppf.Add("Density correction ON");
            return ppf;
        }

        public static List<VVector> listaIsos(PlanSetup plan)
        {
            List<VVector> isos = new List<VVector>();
            foreach (Beam campo in plan.Beams)
            {
                bool agregar = true;
                VVector isoToRef = restaVectores(campo.IsocenterPosition, plan.StructureSet.Image.UserOrigin);
                foreach (VVector iso in isos)
                {

                    if (distanciaMaxima(isoToRef, iso) < 0.0001) //son el mismo punto
                    {
                        agregar = false;
                        break;
                    }
                }
                if (agregar)
                {
                    isos.Add(isoToRef);
                }
            }
            return isos;
        }

        public static double distanciaMaxima(VVector punto1, VVector punto2)
        {
            double difX = Math.Abs(punto1.x - punto2.x);
            double difY = Math.Abs(punto1.y - punto2.y);
            double difZ = Math.Abs(punto1.z - punto2.z);
            return Math.Max(difX, Math.Max(difY, difZ));
        }

        public static int posicionIsoEnLista(VVector iso, PlanSetup plan)
        {
            List<VVector> isosPlan = listaIsos(plan);
            VVector isoToRef = restaVectores(iso, plan.StructureSet.Image.UserOrigin);
            for (int i = 0; i < isosPlan.Count(); i++)
            {
                if (distanciaMaxima(isoToRef, isosPlan[i]) < 0.0001) //son el mismo punto
                {
                    return i;
                }
            }
            return -1;
        }

        public static string equipoSitra(PlanSetup plan)
        {
            Beam campo = plan.Beams.Where(b => !b.IsSetupField).First();
            Equipo equipo = Equipo.seleccionarEquipo(campo.TreatmentUnit.Id);
            string equipoSitra = equipo.PrefijoSitra;
            string energia = EnergiaMaximaPlan(plan);
            
            int valor = ValorEnergia(energia);
            if (EsFoton(energia))
            {
                equipoSitra += equipo.Centro == "San Justo" ? "_FOTONES" : "_Fotones";
                equipoSitra += "_" + valor.ToString("00") + "MV";
            }
            else
            {
                equipoSitra += "_Electrones_" + valor.ToString("00") + "MeV";
            }
        
            return equipoSitra;

        }
        public static VVector restaVectores(VVector v1, VVector v2)
        {
            VVector resta = new VVector();
            resta.x = v1.x - v2.x;
            resta.y = v1.y - v2.y;
            resta.z = v1.z - v2.z;
            return resta;
        }
    }

   



}
