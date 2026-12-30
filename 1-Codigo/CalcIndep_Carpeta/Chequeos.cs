using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VMS.TPS.Common.Model.Types;
using VMS.TPS.Common.Model.API;

namespace CalcIndep_Carpeta
{
    public static class Chequeos
    {
        public static string camilla(PlanSetup plan)
        {
            bool noHayCamilla = true;
            string texto = "";
            foreach (Structure estructura in plan.StructureSet.Structures)
            {
                if (estructura.DicomType == "SUPPORT")
                {
                    noHayCamilla = false;
                    if (!coincidenciaCamillas(estructura.Name, plan.Beams.First().TreatmentUnit.Id, plan))
                    {
                        texto += "\nLa camilla no es la adecuada para el equipo elegido";
                        break;
                    }
                }
            }
            if (noHayCamilla)
            {
                texto += "\nNo tiene camilla";
            }
            return texto;
        }

        public static string origen(PlanSetup plan)
        {
            string texto = "";
            if (plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0)))
            {
                texto += "\nRevisar las coordenadas de la referencia";
            }
            return texto;
        }

        public static string isoCercaDeOrigen(PlanSetup plan)
        {
            string texto = "";
            double distanciaChica = 20;
            if (plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0))) return texto; // sin referencia cargada: ya avisa origen()
            double d = distanciaMaxima(plan.StructureSet.Image.UserOrigin, plan.Beams.First().IsocenterPosition);
            if (d > 0.01 && d < distanciaChica)
            {
                texto += "\nEl isocentro está muy cerca de la referencia. Evaluar la posibilidad de planificar en referencia";
            }
            return texto;
        }


        public static string referencePointTieneLocalizacion(PlanSetup plan)
        {
            string texto = "";
            foreach (FieldReferencePoint punto in plan.Beams.First().FieldReferencePoints)
            {
                if (punto.IsPrimaryReferencePoint)
                {
                    if (!double.IsNaN(punto.RefPointLocation.x) && !double.IsNaN(punto.RefPointLocation.y) && !double.IsNaN(punto.RefPointLocation.z))
                    {
                        texto += "\nEl punto de referencia tiene ubicación física";
                    }
                }
            }
            return texto;
        }
        public static string merge(PlanSetup plan)
        {
            string texto = "";
            if (plan.Beams.Any(c => c.ControlPoints.Count > 2)) return texto; // hay campos dinamicos: no se evalua (criterio de Proyecto Chequeos)
            var campos = plan.Beams.Where(c => c.MLCPlanType != MLCPlanType.VMAT && c.MLCPlanType != MLCPlanType.ArcDynamic && !c.IsSetupField && c.Wedges.Count() == 0 && c.Applicator == null).ToList();
            bool fusionables = false;
            for (int i = 0; i < campos.Count && !fusionables; i++)
            {
                for (int j = i + 1; j < campos.Count; j++)
                {
                    if (camposFusionables(campos[i], campos[j]))
                    {
                        fusionables = true;
                        break;
                    }
                }
            }
            if (fusionables)
            {
                texto += "\nEs posible que se puedan fusionar algunos campos";
            }
            return texto;
        }

        public static string comparaIsosPlanSuma(PlanSum planSuma)
        {
            string texto = "";
            var etapas = planSuma.PlanSetups.ToList();
            for (int i = 0; i < etapas.Count; i++)
            {
                for (int j = i + 1; j < etapas.Count; j++)
                {
                    if (isosDiferentes(etapas[i], etapas[j]))
                    {
                        texto += "\nLos planes " + etapas[i].Id + " y " + etapas[j].Id + " tienen isos similares.\nEvaluar la utilización de un mismo iso";
                    }
                }
            }
            return texto;
        }

        public static string comparaIsosEnUnPlan(PlanSetup plan)
        {
            string texto = "";
            foreach (Beam campo in plan.Beams)
            {
                if (distanciaMaxima(plan.Beams.First().IsocenterPosition, campo.IsocenterPosition) > 0.01)
                {
                    texto += "\nEl plan tiene más de un isocentro";
                    if (campo.TreatmentUnit.Id == "D-2300CD" || campo.TreatmentUnit.Id == "Equipo1" || campo.TreatmentUnit.Id == "Equipo3" || campo.TreatmentUnit.Id == "EQ2_iX_827")
                    {
                        texto += ". No será posible realizar el 2D/2D match en el equipo. Se sugiere separar en dos planes";
                    }
                    break;
                }
            }
            return texto;
        }

        public static string hayTratamientoAprobado(PlanSetup planActual)
        {
            string texto = "";
            Patient paciente = planActual.Course.Patient;
            foreach (Course curso in paciente.Courses)
            {
                 foreach (PlanSetup plan in curso.PlanSetups)
                {
                    if (plan.Id != planActual.Id && plan.Course.Id != planActual.Course.Id)
                    {
                        if (plan.ApprovalStatus == PlanSetupApprovalStatus.TreatmentApproved)
                        {
                            texto += "\n" + curso.Id + " - " + plan.Id + ": el plan tiene el tratamiento aprobado";
                        }
                    }
                }
            }
            return texto;
        }

        public static string tomografiaVieja(PlanSetup plan)
        {
            string texto = "";
            if (plan.Series.Study.CreationDateTime != null)
            {
                DateTime fechaTomo = (DateTime)plan.StructureSet.Image.CreationDateTime;
                if ((DateTime.Today - fechaTomo).Days - 30 > 0)
                {
                    texto += "\nEl estudio tomográfico tiene más de 1 mes. Revisar si es el correcto";
                }
            }
            return texto;
        }


        public static string estructuraNombreCursoCorrecta(PlanSetup plan)
        {
            string texto = "";
            Regex estructura = new Regex(@"^C[0-9]_[a-zA-Z]{3}[0-9]{2}$");
            {
                if (!estructura.IsMatch(plan.Course.Id))
                {
                    texto += "\nRevisar el formato de nombre del curso (por ejemplo C0_Sep19)";
                }
            }
            return texto;
        }

        public static string advertenciaTiempoVMAT(PlanSetup plan)
        {
            string texto = "";
            if (plan.Beams.First().MLCPlanType==MLCPlanType.VMAT)
            {
                texto += "\nPlan VMAT: Recordar poner tiempos por arco de al menos 2 minutos";
            }
            return texto;
        }

        public static string orientacionArcos(PlanSetup planSetup)
        {
            string texto = "";
            List<double> longitudes = new List<double>();
            if (planSetup.Beams.Any(c=>c.Technique.Id=="ARC"))
            {
                longitudes = planSetup.Beams.Where(c => c.Technique.Id == "ARC").Select(c => crearPPF.IECaVarian(c.ControlPoints.Last().GantryAngle, crearPPF.EquipoEsIEC(c)) - crearPPF.IECaVarian(c.ControlPoints.First().GantryAngle,crearPPF.EquipoEsIEC(c))).ToList();
                if (Math.Abs(longitudes.Sum()) > longitudes.Select(l => Math.Abs(l)).Max())
                {
                    texto += "\nRevisar la orientación de los arcos. Es posible que no sea la ópitma";
                }
            }
            return texto;
        }

        public static string UMporGrado(Beam campo)
        {
            string texto = "";
            if (campo.Technique.Id == "ARC" && campo.MLCPlanType != MLCPlanType.VMAT) //solo arcos conformados, no vmat
            {
                if (campo.Meterset.Value / campo.ArcLength >= 20)
                {
                    texto += "\n" + campo.Id + ": UM/longitud de arco es mayor a 20 (" + (campo.Meterset.Value / campo.ArcLength).ToString() + ")";
                }
                else if ((campo.ArcLength * campo.DoseRate) / (campo.Meterset.Value * 60) >= 4.2)
                {
                    texto += "\n" + campo.Id + ": pocas UMs para esa longitud de arco y Dose Rate";
                }
            }
            return texto;
        }

        public static string doseRate(Beam campo)
        {
            // maximo del equipo en Equipos.csv; los equipos de 600 usan 400 en 3D (todo lo que no es VMAT, SRS ni IMRT dinamico)
            double esperado;
            if (campo.EnergyModeDisplayName == "6X-SRS") esperado = 1000;
            else if (campo.MLCPlanType == MLCPlanType.VMAT) esperado = 600;
            else
            {
                esperado = Equipo.seleccionarEquipo(campo.TreatmentUnit.Id).DoseRate;
                if (esperado == 600 && campo.MLCPlanType != MLCPlanType.DoseDynamic) esperado = 400;
            }
            return campo.DoseRate != esperado ? "\n" + campo.Id + ": el DoseRate no es el indicado (" + campo.DoseRate + ", esperado " + esperado + ")" : "";
        }

        public static string UMporSubField(Beam campo)
        {
            string texto = "";
            if (campo.ControlPoints.Count < 10)
            {
                for (int i = 1; i < campo.ControlPoints.Count; i++)
                {
                    if (Math.Round(campo.ControlPoints[i].MetersetWeight - campo.ControlPoints[i - 1].MetersetWeight, 2) != 0 &&
                        Math.Round(campo.Meterset.Value * (campo.ControlPoints[i].MetersetWeight - campo.ControlPoints[i - 1].MetersetWeight), 0) < 10)

                    {
                        texto += "\n" + campo.Id + ": el campo o uno de sus subcampos tiene menos de 10UM";
                        break;
                    }
                }
            }
            return texto;

        }

        public static string UMminimaParaCuna(Beam campo)
        {
            string texto = "";
            if (campo.Wedges.Count() > 0 && Math.Round(campo.Meterset.Value, 0) < 20)
            {
                texto += "\n" + campo.Id + ": las UM son insuficientes para tener cuña dinámica";
            }
            return texto;

        }

        public static string tamanoXenVMAT(Beam campo)
        {
            string texto = "";
            if (campo.MLCPlanType == MLCPlanType.VMAT && (-campo.ControlPoints.First().JawPositions.X1 + campo.ControlPoints.First().JawPositions.X2) > 160)
            {
                texto += "\n" + campo.Id + ": X es mayor a 16cm";
            }
            return texto;
        }

        // Gantry en escala Varian (geometria fija, no depende de la norma del equipo): 90 = lado derecho del paciente, 270 = lado izquierdo
        static double iecAVarian(double iec) { return iec <= 180 ? 180 - iec : 540 - iec; }

        // VMAT con el iso a mas de 3cm de la referencia: solo avisa si el arco pasa por el lado del iso (un arco parcial que no cruza no avisa)
        public static string isoEnArcos(Beam campo, PlanSetup plan)
        {
            string texto = "";
            if (plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0)) || campo.MLCPlanType != MLCPlanType.VMAT) return texto;
            double dx = campo.IsocenterPosition.x - plan.StructureSet.Image.UserOrigin.x;
            var gantrys = campo.ControlPoints.Select(c => iecAVarian(c.GantryAngle)).ToList();
            if ((dx >= 30.5 && gantrys.Max() > 235) || (dx <= -30.5 && gantrys.Min() < 135))
                texto += "\n" + campo.Id + ": el iso está desplazado más de 3cm lateralmente y el arco pasa por el lado del iso. Evaluar un arco parcial";
            return texto;
        }

        // Campos fijos con el iso a mas de 5cm de la referencia: la incidencia debe quedar del lado contrario (lateralizar)
        public static string camposQueRequierenLateralizar(Beam campo, PlanSetup plan)
        {
            string texto = "";
            if (plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0)) || campo.Technique.Id == "ARC" || campo.MLCPlanType == MLCPlanType.VMAT) return texto;
            double dx = campo.IsocenterPosition.x - plan.StructureSet.Image.UserOrigin.x;
            double g = iecAVarian(campo.ControlPoints.First().GantryAngle);
            if ((dx > 50 && g > 270) || (dx < -50 && g < 90))
                texto += "\n" + campo.Id + ": el iso está a más de 5cm lateral de la referencia y el campo incide del lado del iso. Evaluar lateralizar";
            return texto;
        }

        public static string tamanoCampoMinimo(Beam campo)
        {
            string texto = "";
            if (campo.EnergyModeDisplayName != "6X-SRS")
            {
                if ((-campo.ControlPoints.First().JawPositions.X1 + campo.ControlPoints.First().JawPositions.X2) < 30 || (-campo.ControlPoints.First().JawPositions.Y1 + campo.ControlPoints.First().JawPositions.Y2) < 30)
                {
                    texto += "\n" + campo.Id + ": el campo es menor a 3cm";
                }
            }
            return texto;
        }

        #region chequeos nuevos

        public static string planNoAprobado(PlanSetup plan)
        {
            string texto = "";
            if (plan.Id.Contains("CI"))
            {
                foreach (PlanSetup planAp in plan.Course.PlanSetups)
                {
                    if (planAp.ApprovalStatus == PlanSetupApprovalStatus.PlanningApproved || planAp.ApprovalStatus == PlanSetupApprovalStatus.TreatmentApproved)
                    {
                        return texto;
                    }
                }
                texto += "\nEn el curso no hay ningún plan aprobado";
                return texto;

            }
            else if (plan.ApprovalStatus != PlanSetupApprovalStatus.PlanningApproved && plan.ApprovalStatus != PlanSetupApprovalStatus.TreatmentApproved)
            {
                texto += "\n" + plan.Id + ": el plan no está aprobado";
            }
            return texto;
        }

        static bool gantryEs(Beam b, double angulo) { return Math.Abs(b.ControlPoints.First().GantryAngle - angulo) < 0.5; }

        public static string tieneCamposSetUp(PlanSetup plan)
        {
            string texto = "";
            var setup = plan.Beams.Where(b => b.IsSetupField).ToList();
            if (setup.Count == 0) return "\nEl plan no tiene campos de Set Up";
            foreach (Beam campo in setup)
                if (campo.ReferenceImage == null || !campo.ReferenceImage.Id.Contains("DRR"))
                    texto += "\nEl campo de Set Up " + campo.Id + " no tiene imagen DRR";

            string equipo = plan.Beams.First().TreatmentUnit.Id;
            bool permitePosterior = equipo == "D-2300CD" || equipo == "Equipo3"; // Eq3 y Eq4 pueden tener campo de set up posterior
            bool anterior = setup.Any(b => gantryEs(b, 0) || (permitePosterior && gantryEs(b, 180)));
            bool lateral = setup.Any(b => gantryEs(b, 270) || gantryEs(b, 90));
            if (!anterior || !lateral)
            {
                texto += "\nFalta el campo de Set Up " + (!anterior && !lateral ? "anterior y lateral" : !anterior ? "anterior" : "lateral");
                return texto;
            }
            // lateral del lado del iso (a mas de 3cm de la referencia)
            if (!plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0)))
            {
                double dx = plan.Beams.First().IsocenterPosition.x - plan.StructureSet.Image.UserOrigin.x;
                if (dx < -30 && !setup.Any(b => permitePosterior ? gantryEs(b, 180) : gantryEs(b, 270)))
                    texto += "\nEl iso está a más de 3cm a la derecha: el campo de Set Up lateral no es el correcto";
                else if (dx > 30 && !setup.Any(b => gantryEs(b, 90)))
                    texto += "\nEl iso está a más de 3cm a la izquierda: el campo de Set Up lateral no es el correcto";
            }
            return texto;
        }

        // ---- portados de Proyecto Chequeos (2026-12) ----

        // TBI: "TBI" en el ID del plan o campos con mordazas 40x40
        static bool esTBI(PlanSetup plan)
        {
            if (plan.Id.ToUpper().Contains("TBI")) return true;
            return plan.Beams.Any(b => !b.IsSetupField && b.ControlPoints.First().JawPositions.X1 == -200 && b.ControlPoints.First().JawPositions.X2 == 200
                && b.ControlPoints.First().JawPositions.Y1 == -200 && b.ControlPoints.First().JawPositions.Y2 == 200);
        }

        // Tabla de tolerancia: todos los campos con la misma tabla y coherente con la tecnica que se puede deducir del plan.
        // (La tecnica exacta -IGRT/RC/SBRT/pediatrico/camilla especial- no se conoce aca: T1, T_IGRT y T_CamEspecial se aceptan en fotones;
        //  T_IGRT se exige con haz SRS.)
        public static string tablaTolerancia(PlanSetup plan)
        {
            var campos = plan.Beams.ToList();
            var tablas = campos.Select(b => b.ToleranceTableLabel ?? "").Distinct().ToList();
            if (tablas.Any(string.IsNullOrEmpty)) return "\nHay campos sin tabla de tolerancia";
            if (tablas.Count > 1) return "\nLos campos tienen distintas tablas de tolerancia (" + string.Join(", ", tablas) + ")";
            string tabla = tablas[0];
            var tratamiento = campos.Where(b => !b.IsSetupField).ToList();
            if (tratamiento.Count == 0) return "";
            string energia = tratamiento.First().EnergyModeDisplayName ?? "";
            string[] esperadas;
            if (energia.Contains("E")) esperadas = new[] { "T_Elec" };
            else if (esTBI(plan)) esperadas = new[] { "T_TBI" };
            else if (energia == "6X-SRS") esperadas = new[] { "T_IGRT" };
            else esperadas = new[] { "T1", "T_IGRT", "T_CamEspecial" };
            return esperadas.Contains(tabla) ? "" : "\nLa tabla de tolerancia (" + tabla + ") no parece la indicada (esperada: " + string.Join(" o ", esperadas) + ")";
        }

        public static string normalizacionDelPlan(PlanSetup plan)
        {
            double n = plan.PlanNormalizationValue;
            if (double.IsNaN(n) || (n >= 95 && n <= 105)) return "";
            return "\nLa normalización del plan es " + Math.Round(n, 1) + "% (fuera de 95-105%)";
        }

        // En TBI los arcos se calculan cada 1 grado
        public static string calculoCada1gradoTBI(PlanSetup plan)
        {
            string texto = "";
            if (!esTBI(plan)) return texto;
            foreach (Beam campo in plan.Beams.Where(b => !b.IsSetupField && b.Technique.Id == "ARC"))
            {
                var log = campo.CalculationLogs.FirstOrDefault(l => l.Category == "Dose");
                if (log == null) texto += "\n" + campo.Id + ": no hay log de cálculo de dosis para verificar el intervalo de ángulo";
                else if (!log.MessageLines.Any(l => l.Contains("with maximum angle interval of 1.00 degrees")))
                    texto += "\n" + campo.Id + ": el cálculo no es cada 1 grado";
            }
            return texto;
        }

        // Si hay estructura Bolus, todos los campos de tratamiento deben tener el bolus asignado
        public static string bolusLinkeado(PlanSetup plan)
        {
            if (!plan.StructureSet.Structures.Any(s => (s.Name ?? "").IndexOf("Bolus", StringComparison.OrdinalIgnoreCase) >= 0)) return "";
            var sin = plan.Beams.Where(b => !b.IsSetupField && b.Boluses.Count() == 0).Select(b => b.Id).ToList();
            return sin.Count == 0 ? "" : "\nHay estructura Bolus pero no está asignado en: " + string.Join(", ", sin);
        }

        // Exactrac (Equipo4 y Equipo1) no admite CT de 400 cortes o mas
        public static string masDe400Cortes(PlanSetup plan)
        {
            string eq = plan.Beams.First().TreatmentUnit.Id; if (eq != "D-2300CD" && eq != "Equipo1") return "";
            int cortes = plan.StructureSet.Image.Series.Images.Count() - 1;
            return cortes >= 400 ? "\nLa CT tiene " + (cortes + 1) + " cortes (Exactrac no admite 400 o más)" : "";
        }

        public static string referenciaPrimaria(PlanSetup plan)
        {
            string texto = "";
            var punto = plan.PrimaryReferencePoint;
            if (!plan.Beams.First().FieldReferencePoints.Any(f => f.IsPrimaryReferencePoint) || punto == null)
                return "\nEl plan no tiene punto de referencia primario";
            foreach (Course curso in plan.Course.Patient.Courses)
                foreach (PlanSetup otro in curso.PlanSetups)
                    if (otro.ApprovalStatus == PlanSetupApprovalStatus.TreatmentApproved && (otro.Id != plan.Id || otro.Course.Id != plan.Course.Id)
                        && otro.PrimaryReferencePoint != null && otro.PrimaryReferencePoint.Id == punto.Id)
                        texto += "\nEl punto de referencia primario (" + punto.Id + ") tiene el mismo nombre que el del plan " + curso.Id + " - " + otro.Id + " (tratamiento aprobado)";
            return texto;
        }

        public static string planesEnDiferenteEquipo(PlanSum planSum)
        {
            string texto = "";
            string IdEquipo = planSum.PlanSetups.First().Beams.First().TreatmentUnit.Id;
            foreach (PlanSetup plan in planSum.PlanSetups)
            {
                foreach (Beam campo in plan.Beams)
                {
                    if (!campo.TreatmentUnit.Id.Equals(IdEquipo))
                    {
                        texto += "\nEl plan suma contiene campos en diferentes equipos de tratamiento";
                        return texto;
                    }
                }
            }
            return texto;
        }

        public static string campoConCunaFisica(Beam campo)
        {
            string texto = "";
            if (campo.Wedges.Count() > 0)
            {
                foreach (Wedge cuna in campo.Wedges)
                {
                    if (!cuna.Id.Contains("EDW"))
                    {
                        texto += "\n" + campo.Id + " contiene una cuña física";
                    }
                }
            }
            return texto;
        }

        public static string dynamicMLC(Beam campo)
        {
            if (campo.ControlPoints.Count > 2)
            {
                float[] valores = new float[campo.ControlPoints.Count()];
                int cantidadLaminas = campo.ControlPoints[0].LeafPositions.GetLength(1);
                for (int i = 0; i < cantidadLaminas; i++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        for (int cp = 0; cp < campo.ControlPoints.Count(); cp++)
                        {
                            valores[cp] = Math.Abs(campo.ControlPoints[cp].LeafPositions[j, i]);
                        }
                        var max = valores.Max();
                        var min = valores.Min();
                        if (max - min >= 1)
                        {
                            return "";
                        }
                    }
                }
                return "\n" + campo.Id + " el movimiento en todas las láminas es menor a 1mm";
            }
            return "";
        }
        #endregion




        public static string chequeosPorCampo(PlanSetup plan)
        {
            // un solo mensaje por problema: los campos con el mismo mensaje se agrupan ("A, B: mensaje")
            var grupos = new List<KeyValuePair<string, List<string>>>();
            foreach (Beam campo in plan.Beams)
            {
                if (campo.IsSetupField) continue;
                string r = UMporGrado(campo) + doseRate(campo) + UMporSubField(campo) + UMminimaParaCuna(campo) + tamanoXenVMAT(campo)
                    + isoEnArcos(campo, plan) + camposQueRequierenLateralizar(campo, plan) + tamanoCampoMinimo(campo) + campoConCunaFisica(campo) + dynamicMLC(campo);
                foreach (string linea in r.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string msg = linea.Substring(campo.Id.Length).TrimStart(':', ' '); // todos los mensajes empiezan con el Id del campo
                    var g = grupos.FirstOrDefault(x => x.Key == msg);
                    if (g.Value == null) grupos.Add(g = new KeyValuePair<string, List<string>>(msg, new List<string>()));
                    g.Value.Add(campo.Id);
                }
            }
            return string.Concat(grupos.Select(g => "\n" + string.Join(", ", g.Value) + ": " + g.Key));
        }

        public static string chequeos(PlanningItem plan, bool esPlanSuma)
        {
            string texto = "";
            if (!esPlanSuma)
            {
                texto += camilla((PlanSetup)plan);
                texto += origen((PlanSetup)plan);
                texto += isoCercaDeOrigen((PlanSetup)plan);
                texto += referencePointTieneLocalizacion((PlanSetup)plan);
                texto += merge((PlanSetup)plan);
                texto += chequeosPorCampo((PlanSetup)plan);
                texto += comparaIsosEnUnPlan((PlanSetup)plan);
                texto += estructuraNombreCursoCorrecta((PlanSetup)plan);
                texto += tomografiaVieja((PlanSetup)plan);
                texto += planNoAprobado((PlanSetup)plan);
                texto += hayTratamientoAprobado((PlanSetup)plan);
                texto += advertenciaTiempoVMAT((PlanSetup)plan);
                texto += orientacionArcos((PlanSetup)plan);
                texto += tieneCamposSetUp((PlanSetup)plan);
                texto += tablaTolerancia((PlanSetup)plan);
                texto += normalizacionDelPlan((PlanSetup)plan);
                texto += calculoCada1gradoTBI((PlanSetup)plan);
                texto += bolusLinkeado((PlanSetup)plan);
                texto += masDe400Cortes((PlanSetup)plan);
                texto += referenciaPrimaria((PlanSetup)plan);
            }
            else
            {
                //chequeos que hay que hacer para todos los planes
                foreach (PlanSetup etapa in ((PlanSum)plan).PlanSetups)
                {
                    string aux = "";
                    aux += isoCercaDeOrigen(etapa);
                    aux += referencePointTieneLocalizacion(etapa);
                    aux += merge(etapa);
                    aux += chequeosPorCampo(etapa);
                    aux += comparaIsosEnUnPlan(etapa);
                    aux += planNoAprobado(etapa);
                    aux += advertenciaTiempoVMAT(etapa);
                    aux += orientacionArcos((PlanSetup)etapa);
                    aux += tieneCamposSetUp(etapa);
                    aux += tablaTolerancia(etapa);
                    aux += normalizacionDelPlan(etapa);
                    aux += calculoCada1gradoTBI(etapa);
                    aux += bolusLinkeado(etapa);
                    aux += masDe400Cortes(etapa);
                    aux += referenciaPrimaria(etapa);
                    if (aux != "")
                    {
                        texto += "\n" + etapa.Id + ": " + aux + "\n";
                    }
                }
                //chequeos que hay que hacer una vez sola
                PlanSetup primerPlan = ((PlanSum)plan).PlanSetups.First();
                texto += camilla(primerPlan);
                texto += origen(primerPlan);
                texto += estructuraNombreCursoCorrecta(primerPlan);
                texto += tomografiaVieja(primerPlan);
                texto += hayTratamientoAprobado(primerPlan);
                //chequeos en el plan Suma
                texto += comparaIsosPlanSuma((PlanSum)plan);
                texto += planesEnDiferenteEquipo((PlanSum)plan);
            }

            return texto;

        }

        #region metodos auxiliares
        public static bool coincidenciaCamillas(string camilla, string equipo, PlanSetup plan)
        {
            if (equipo != "D-2300CD")
            {
                string esperada = Equipo.seleccionarEquipo(equipo).Camilla;
                return !string.IsNullOrEmpty(esperada) && camilla.Contains(esperada);
            }
            if (camilla.Contains("BrainLAB")) return esRadioCirugia(plan) == camilla.Contains("H&N Extension");
            return camilla.Contains("ICT") && esRadioCirugia(plan); // BL_ICT
        }

        public static bool camposFusionables(Beam campo1, Beam campo2)
        {
            if (campo1.ControlPoints.First().GantryAngle != campo2.ControlPoints.First().GantryAngle)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().CollimatorAngle != campo2.ControlPoints.First().CollimatorAngle)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().PatientSupportAngle != campo2.ControlPoints.First().PatientSupportAngle)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().JawPositions.X1 != campo2.ControlPoints.First().JawPositions.X1)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().JawPositions.X2 != campo2.ControlPoints.First().JawPositions.X2)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().JawPositions.Y1 != campo2.ControlPoints.First().JawPositions.Y1)
            {
                return false;
            }
            else if (campo1.ControlPoints.First().JawPositions.Y2 != campo2.ControlPoints.First().JawPositions.Y2)
            {
                return false;
            }
            else if (campo1.EnergyModeDisplayName != campo2.EnergyModeDisplayName)
            {
                return false;
            }
            else
            {
                return true;
            }
        }

        public static double distanciaMaxima(VVector punto1, VVector punto2)
        {
            double difX = Math.Abs(punto1.x - punto2.x);
            double difY = Math.Abs(punto1.y - punto2.y);
            double difZ = Math.Abs(punto1.z - punto2.z);
            return Math.Max(difX, Math.Max(difY, difZ));
        }

        public static bool isosDiferentes(PlanSetup plan1, PlanSetup plan2)
        {
            if (distanciaMaxima(plan1.Beams.First().IsocenterPosition, plan2.Beams.First().IsocenterPosition) > 0.01 &&
                distanciaMaxima(plan1.Beams.First().IsocenterPosition, plan2.Beams.First().IsocenterPosition) < 20)
            {
                return true;
            }
            else
            {
                return false;
            }
        }
        public static bool esRadioCirugia(PlanSetup plan)
        {
            if (plan.Beams.First().TreatmentUnit.Id == "D-2300CD" && plan.StructureSet.Image.UserOrigin.Equals(new VVector(0, 0, 0))) //es en el equipo4
            {
                if (plan.Beams.First().EnergyModeDisplayName == "6X-SRS") //haz SRS
                {
                    return true;
                }
                else if (plan.Beams.First().MLCPlanType == MLCPlanType.VMAT && plan.GetPrescribedDosePerFraction().Dose > 390) //es VMAt y el origen es dicom y la dosis prescripta es >390cGy
                {
                    if (plan.StructureSet.Structures.Any(s => s.Id.Contains("Brain")) || plan.StructureSet.Structures.Any(s => s.Id.Contains("Cerebro"))) //hay alguna estructura que contiene Brain o cerebro
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        #endregion
    }


}
/*
 
- UM mínimas para cuñas dinámicas (habría que ver bien cuáles son los constraints, ver si está en la documentación o probar)

- En VMAT el x del Iso está a más de 3cm LISTO
- RefTiene Ubicacion física LISTO
- Limite de referencePoint vs Prescripcion
- Muchos isos en un plan LISTO
- VMAT x>18cm LISTO


    BEAMS:
    - Límite UM/deg para arcos LISTO
    - El dose rate es el correcto para ese equipo y técnica? LISTO

    - El iso de plan1 y boost son diferentes? LISTO
    - ¿Tiene camilla? ¿Es la correcta? LISTO
- Puso el origen en referencia? (creo que se puede hacer, tengo que probarlo) LISTO
- El iso está muy cerca de la ref? LISTO
- ¿Falta hacer merge de campos? LISTO

    FALTA (06-09-19)
    - orden de campo (Rafa)
    - El plan está aprobado (para chequeo de armado) LISTO
    - Prescripción y restricción del reference point

    */
