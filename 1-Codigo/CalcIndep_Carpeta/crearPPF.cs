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
    public static class crearPPF
    {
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
            header = File.ReadAllLines(Properties.Settings.Default.PathPrograma + @"\" + "PPFheader.txt").ToList();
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
                return energias.OrderByDescending(s => int.Parse(s.Substring(0, s.Length - 1))).FirstOrDefault();
            }
            else
            {
                return energias.First();
            }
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
            if (campo.EnergyModeDisplayName == "6X" || campo.EnergyModeDisplayName == "10X" || campo.EnergyModeDisplayName == "6X-SRS")    //FALTA SRS!!!!!!!!!!!!!!!!!!
            {
                haz = "PHOTON";
            }
            else
            {
                haz = "ELECTRON";
            }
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
            string gantry = IECaVarian(campo.ControlPoints[0].GantryAngle,EquipoEsIEC(campo)).ToString();
            if (campo.ControlPoints.Last().GantryAngle != campo.ControlPoints.First().GantryAngle)
            {
                gantry += "->" + IECaVarian(campo.ControlPoints.Last().GantryAngle, EquipoEsIEC(campo)).ToString();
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
            campoPPF.Add(IECaVarian(campo.ControlPoints[0].PatientSupportAngle, EquipoEsIEC(campo)).ToString());
            campoPPF.Add(gantry);
            campoPPF.Add("0");
            campoPPF.Add(IECaVarian(campo.ControlPoints[0].CollimatorAngle, EquipoEsIEC(campo)).ToString());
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

        public static void escribirPPFcompleto(Patient paciente, PlanSetup plan,List<Beam> camposOrdenados)
        {
            string nombreMasID = paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id;
            string pathDirectorio = IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id, crearInforme.Curso(paciente, plan).Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
            List<string> ppf = new List<string>();
            ppf = escribirHeader(paciente, plan);
            foreach (Beam campo in camposOrdenados)
            {
                ppf = escribirCampo(campo, plan, ppf);
            }
            ppf.Add("[Footer]");
            ppf.Add("");
            ppf.Add("");
            ppf.Add("Density correction ON");
            File.WriteAllLines(pathDirectorio + @"\" + nombreMasID + ".PPF", ppf);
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

        public static string equipoSitra(PlanSetup plan)
        {
            Beam campo = plan.Beams.Where(b => !b.IsSetupField).First();
            Equipo equipo = Equipo.seleccionarEquipo(campo.TreatmentUnit.Id);
            string equipoSitra = equipo.PrefijoSitra;
            string energia = EnergiaMaximaPlan(plan);
            
            if (energia.Contains("X"))
            {
                if (equipo.Centro== "San Justo")
                {
                    equipoSitra += "_FOTONES";
                }
                else
                {
                    equipoSitra += "_Fotones";
                }
                if(energia.Contains("6"))
                {
                    equipoSitra += "_06MV";
                }
                else if (energia.Contains("10"))
                {
                    equipoSitra += "_10MV";
                }
                else if (energia.Contains("15"))
                {
                    equipoSitra += "_15MV";
                }
            }
            else
            {
                equipoSitra += "_Electrones";
                if (energia.Contains("6"))
                {
                    equipoSitra += "_06MeV";
                }
                else if (energia.Contains("9"))
                {
                    equipoSitra += "_09MeV";
                }
                else if (energia.Contains("12"))
                {
                    equipoSitra += "_12MeV";
                }
            }
        
            return equipoSitra;

        }
        public static bool EquipoEsIEC(Beam campo)
        {
            return Equipo.seleccionarEquipo(campo.TreatmentUnit.Id).EsNormaIEC;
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
