using System;
using System.Collections.Generic;
using System.Linq;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep_Carpeta
{
    // Modelo "foto" de un plan: todo lo que usan los modulos (chequeos, PPF, CI, corrimientos, informe),
    // serializable a JSON. Semilla del modelo Core de la reescritura (ver Insumos/PlanActualizacion.md, Fase 1).
    public class Vec { public double x, y, z; }
    public class EstructuraSnap { public string Id, DicomType; }
    public class StructureSetSnap
    {
        public string Id;
        public Vec Origen;
        public DateTime? FechaImagen, FechaEstudio;
        public List<EstructuraSnap> Estructuras = new List<EstructuraSnap>();
    }
    public class PuntoSnap
    {
        public string Id;
        public bool EsPrimario;
        public Vec Localizacion; // NaN si no tiene localizacion
        public double ProfEfectiva, SSD, DosisCampo;
        public string UnidadDosis;
    }
    public class CPSnap
    {
        public int Indice;
        public double Gantry, Colimador, Camilla, PesoMeterset;
        public double X1, X2, Y1, Y2;
        public float[][] Laminas; // [banco][lamina]; vacio si no hay MLC
    }
    public class CampoSnap
    {
        public string Id, Equipo, Energia, Tecnica, MLCPlanType, DireccionGantry, Aplicador;
        public int Numero, TasaDosis;
        public bool EsSetup, TieneImagenReferencia;
        public double UM, Peso, SSD;
        public Vec Isocentro;
        public List<string> Cunas = new List<string>(), Boluses = new List<string>();
        public List<PuntoSnap> Puntos = new List<PuntoSnap>();
        public List<CPSnap> CPs = new List<CPSnap>();
    }
    public class EtapaSnap
    {
        public string Id, CursoId, Estado, Aprobador, Orientacion, Equipo, UnidadDosis, EquipoSitra, ErrorSalidas;
        public int? Fracciones;
        public double? DosisPorFraccion, Normalizacion;
        public StructureSetSnap StructureSet;
        public List<CampoSnap> Campos = new List<CampoSnap>();
        // Salidas de la version actual (linea base)
        public List<Vec> Isos = new List<Vec>(); // relativos a UserOrigin, como crearPPF.listaIsos
        public List<string> PPF;
    }
    public class PlanResumenSnap { public string Id, Estado; }
    public class CursoResumenSnap { public string Id; public List<PlanResumenSnap> Planes = new List<PlanResumenSnap>(); }
    public class PacienteSnap { public string Id, Apellido, Nombre, SegundoNombre; }

    public class PlanSnapshot
    {
        public string EclipseVersion, Centro, CursoId, PlanId;
        public DateTime FechaExtraccion = DateTime.Now;
        public bool EsSuma;
        public PacienteSnap Paciente;
        public List<EtapaSnap> Etapas = new List<EtapaSnap>();
        public List<CursoResumenSnap> CursosDelPaciente = new List<CursoResumenSnap>();
        public string ChequeosTexto; // salida de Chequeos.chequeos (linea base)
        public string ErrorChequeos;
        // Archivos que la version actual genero historicamente en la carpeta del plan (PPF, _CI.txt, _ISO*.txt...)
        public Dictionary<string, string> Historicos = new Dictionary<string, string>();
        public List<string> OtrosArchivos = new List<string>();
    }

    public static class PlanSnapshotExtractor
    {
#if ECLIPSE13_6
        public const string Version = "13.6";
#elif ECLIPSE15_6
        public const string Version = "15.6";
#else
        public const string Version = "18.2";
#endif

        // Las propiedades de ESAPI pueden lanzar o devolver null segun el plan: nunca cortar la extraccion por una.
        static T Try<T>(Func<T> f)
        {
            try { return f(); } catch { return default(T); }
        }

        static Vec V(VVector v) { return new Vec { x = v.x, y = v.y, z = v.z }; }

        public static PlanSnapshot Extraer(Patient pac, Course curso, PlanningItem plan, string centro)
        {
            var s = new PlanSnapshot
            {
                EclipseVersion = Version,
                Centro = centro,
                CursoId = curso.Id,
                PlanId = plan.Id,
                EsSuma = plan is PlanSum,
                Paciente = new PacienteSnap { Id = pac.Id, Apellido = pac.LastName, Nombre = pac.FirstName, SegundoNombre = pac.MiddleName }
            };

            foreach (Course c in pac.Courses)
            {
                var cs = new CursoResumenSnap { Id = c.Id };
                foreach (PlanSetup p in c.PlanSetups)
                    cs.Planes.Add(new PlanResumenSnap { Id = p.Id, Estado = p.ApprovalStatus.ToString() });
                s.CursosDelPaciente.Add(cs);
            }

            IEnumerable<PlanSetup> etapas = plan is PlanSum ? ((PlanSum)plan).PlanSetups : new[] { (PlanSetup)plan };
            foreach (PlanSetup p in etapas)
                s.Etapas.Add(Etapa(pac, p));

            try { s.ChequeosTexto = Chequeos.chequeos(plan, plan is PlanSum); }
            catch (Exception ex) { s.ErrorChequeos = ex.ToString(); }
            return s;
        }

        static EtapaSnap Etapa(Patient pac, PlanSetup p)
        {
            var e = new EtapaSnap
            {
                Id = p.Id,
                CursoId = Try(() => p.Course.Id),
                Estado = p.ApprovalStatus.ToString(),
                Aprobador = Try(() => p.PlanningApprover),
                Orientacion = Try(() => p.TreatmentOrientation.ToString()),
                Fracciones = Try(() => p.GetNumberOfFractions()),
                Normalizacion = Try(() => (double?)p.PlanNormalizationValue),
                Equipo = Try(() => p.Beams.First().TreatmentUnit.Id)
            };
            DoseValue? dpf = Try(() => (DoseValue?)p.GetPrescribedDosePerFraction());
            if (dpf.HasValue) { e.DosisPorFraccion = dpf.Value.Dose; e.UnidadDosis = dpf.Value.UnitAsString; }

            var ss = p.StructureSet;
            if (ss != null)
            {
                e.StructureSet = new StructureSetSnap
                {
                    Id = ss.Id,
                    Origen = Try(() => V(ss.Image.UserOrigin)),
                    FechaImagen = Try(() => ss.Image.CreationDateTime),
                    FechaEstudio = Try(() => p.Series.Study.CreationDateTime)
                };
                foreach (Structure st in ss.Structures)
                    e.StructureSet.Estructuras.Add(new EstructuraSnap { Id = st.Id, DicomType = st.DicomType });
            }

            foreach (Beam b in p.Beams)
                e.Campos.Add(Campo(b));

            try
            {
                foreach (VVector iso in crearPPF.listaIsos(p)) e.Isos.Add(V(iso));
                e.EquipoSitra = crearPPF.equipoSitra(p);
                // misma secuencia que crearPPF.escribirPPFcompleto, en el orden natural de los campos
                var ppf = crearPPF.escribirHeader(pac, p);
                foreach (Beam b in p.Beams.Where(x => !x.IsSetupField))
                    ppf = crearPPF.escribirCampo(b, p, ppf);
                e.PPF = ppf;
            }
            catch (Exception ex) { e.ErrorSalidas = ex.ToString(); }
            return e;
        }

        static CampoSnap Campo(Beam b)
        {
            var c = new CampoSnap
            {
                Id = b.Id,
                Numero = b.BeamNumber,
                EsSetup = b.IsSetupField,
                Equipo = Try(() => b.TreatmentUnit.Id),
                Energia = b.EnergyModeDisplayName,
                Tecnica = Try(() => b.Technique.Id),
                MLCPlanType = b.MLCPlanType.ToString(),
                DireccionGantry = Try(() => b.GantryDirection.ToString()),
                TasaDosis = b.DoseRate,
                UM = Try(() => b.Meterset.Value),
                Peso = b.WeightFactor,
                SSD = b.SSD,
                Isocentro = V(b.IsocenterPosition),
                Aplicador = Try(() => b.Applicator == null ? null : b.Applicator.Id),
                TieneImagenReferencia = b.ReferenceImage != null
            };
            foreach (Wedge w in b.Wedges) c.Cunas.Add(w.Id);
            foreach (Bolus bo in Try(() => b.Boluses.ToList()) ?? new List<Bolus>()) c.Boluses.Add(bo.Id);

            foreach (FieldReferencePoint fp in Try(() => b.FieldReferencePoints.ToList()) ?? new List<FieldReferencePoint>())
            {
                var pt = new PuntoSnap
                {
                    Id = Try(() => fp.ReferencePoint.Id),
                    EsPrimario = fp.IsPrimaryReferencePoint,
                    Localizacion = Try(() => V(fp.RefPointLocation)),
                    ProfEfectiva = Try(() => fp.EffectiveDepth),
                    SSD = Try(() => fp.SSD)
                };
                DoseValue? d = Try(() => (DoseValue?)fp.FieldDose);
                if (d.HasValue) { pt.DosisCampo = d.Value.Dose; pt.UnidadDosis = d.Value.UnitAsString; }
                c.Puntos.Add(pt);
            }

            int idx = 0; // ControlPoint.Index no existe en 13.6
            foreach (ControlPoint cp in b.ControlPoints)
            {
                var jaws = cp.JawPositions;
                var cs = new CPSnap
                {
                    Indice = idx++,
                    Gantry = cp.GantryAngle,
                    Colimador = cp.CollimatorAngle,
                    Camilla = cp.PatientSupportAngle,
                    PesoMeterset = cp.MetersetWeight,
                    X1 = jaws.X1, X2 = jaws.X2, Y1 = jaws.Y1, Y2 = jaws.Y2
                };
                float[,] lp = Try(() => cp.LeafPositions);
                if (lp != null && lp.Length > 0)
                {
                    cs.Laminas = new float[lp.GetLength(0)][];
                    for (int i = 0; i < lp.GetLength(0); i++)
                    {
                        cs.Laminas[i] = new float[lp.GetLength(1)];
                        for (int j = 0; j < lp.GetLength(1); j++) cs.Laminas[i][j] = lp[i, j];
                    }
                }
                c.CPs.Add(cs);
            }
            return c;
        }
    }
}
