using System;
using System.Linq;
using CalcIndep.Core;

// Check mínimo del Core: devuelve código != 0 si algo falla. Correr: dotnet run --project Core.Tests
static class Program
{
    static int fallas;

    static void Esperar(bool ok, string que) { if (!ok) { fallas++; Console.WriteLine("FALLA: " + que); } }

    static PlanInfo Plan(string equipo, string energia = "6X", string mlc = "", int cps = 2, string tec = "STATIC",
        double dosis = 200, bool origen0 = false, params string[] estr)
    {
        return new PlanInfo { PlanId = "P", EquipoId = equipo, CamposTratamiento = 1, Energia = energia, MlcPlanType = mlc,
            PuntosControl = cps, TecnicaCampo = tec, DosisPorFraccionCGy = dosis, OrigenImagenEnCero = origen0,
            Estado = EstadoPlan.PlanningApproved, Estructuras = estr };
    }

    static int Main()
    {
        Esperar(DetectorTecnica.Detectar(Plan("Equipo1")) == Tecnica.Static3DC, "3DC estático");
        Esperar(DetectorTecnica.Detectar(Plan("Equipo3", "6E")) == Tecnica.Electrones, "electrones");
        Esperar(DetectorTecnica.Detectar(Plan("Equipo1", mlc: "DoseDynamic", cps: 40)) == Tecnica.IMRT, "IMRT");
        Esperar(DetectorTecnica.Detectar(Plan("Equipo1", tec: "ARC")) == Tecnica.Arcos3DC, "arco 3DC");
        // RC en Equipo4: exige origen DICOM y (VMAT >390 + cerebro) o haz SRS
        Esperar(DetectorTecnica.Detectar(Plan("D-2300CD", "6X-SRS", origen0: true)) == Tecnica.RC_HazSRS, "RC haz SRS Eq4");
        Esperar(DetectorTecnica.Detectar(Plan("D-2300CD", mlc: "VMAT", dosis: 500, origen0: true, estr: "Brain")) == Tecnica.RC_VMAT, "RC VMAT Eq4");
        Esperar(DetectorTecnica.Detectar(Plan("D-2300CD", mlc: "VMAT", dosis: 700)) == Tecnica.SBRT_VMAT, "SBRT VMAT Eq4 sin origen 0");
        Esperar(DetectorTecnica.Detectar(Plan("D-2300CD", mlc: "VMAT", dosis: 500)) == Tecnica.VMAT, "VMAT 500 sin cerebro");
        // San Justo Eq2 usa los mismos umbrales que Eq4
        Esperar(DetectorTecnica.Detectar(Plan("Varian 21 EX", mlc: "VMAT", dosis: 500, estr: "Cerebro")) == Tecnica.RC_VMAT, "RC VMAT SJ2");
        Esperar(DetectorTecnica.Detectar(Plan("Varian 21 EX", mlc: "VMAT", dosis: 700)) == Tecnica.SBRT_VMAT, "SBRT VMAT SJ2");
        Esperar(DetectorTecnica.Detectar(new PlanInfo()) == Tecnica.Indefinida, "sin campos");

        // estructuras del informe por defecto
        Esperar(EstructurasInforme.PorDefecto("PTV_6000", "PTV") && EstructurasInforme.PorDefecto("ptv alto", "") && EstructurasInforme.PorDefecto("Medula", "ORGAN") && EstructurasInforme.PorDefecto("PRV_Medula", "AVOIDANCE"), "estructuras: si");
        Esperar(!EstructurasInforme.PorDefecto("zPTV", "PTV") && !EstructurasInforme.PorDefecto("PTV_opti", "PTV") && !EstructurasInforme.PorDefecto("Ring_5000", "ORGAN") && !EstructurasInforme.PorDefecto("!Hígado", "ORGAN") && !EstructurasInforme.PorDefecto("Higado AND PTV", "ORGAN") && !EstructurasInforme.PorDefecto("Couch", "ORGAN") && !EstructurasInforme.PorDefecto("CT_MIP", "ORGAN"), "estructuras: no");
        Esperar(!EstructurasInforme.PorDefecto("Mama aux", "") && !EstructurasInforme.PorDefecto("Piel", "SUPPORT"), "estructuras: otras no");

        // flujo
        var f = Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("Equipo 2 6EX"), EstadoPlan.PlanningApproved, false);
        Esperar(f.Single(e => e.Etapa == Etapa.Dicom).Modo == Modo.Auto, "Dicom auto en equipo DicomRT");
        Esperar(f.Single(e => e.Etapa == Etapa.Corrimientos).Modo == Modo.Auto, "corrimientos en Eq2");
        Esperar(f.All(e => e.Habilitada), "todo habilitado con PlanningApproved");
        f = Flujo.Proponer(Tecnica.SBRT_VMAT, Equipos.Buscar("D-2300CD"), EstadoPlan.SinAprobar, false);
        Esperar(f.Single(e => e.Etapa == Etapa.Exactrac).Modo == Modo.Auto, "Exactrac en Eq4");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("Equipo1"), EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.Exactrac).Modo == Modo.Guiado, "Exactrac opcional en Eq1");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("Equipo3"), EstadoPlan.PlanningApproved, false, luna: true).Single(e => e.Etapa == Etapa.Luna).Modo == Modo.Auto, "Luna tildado = automatico");
        Esperar(f.Single(e => e.Etapa == Etapa.Corrimientos).Modo == Modo.NoAplica, "Eq4 sin corrimientos");
        Esperar(f.Single(e => e.Etapa == Etapa.Chequeos).Habilitada, "Chequeos siempre");
        Esperar(!f.Single(e => e.Etapa == Etapa.Ppf).Habilitada, "PPF bloqueado sin aprobar");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("SJ1HY"), EstadoPlan.TreatmentApproved, false, igrt: true)
            .Single(e => e.Etapa == Etapa.CalculoIndep).Modo == Modo.NoAplica, "IGRT manual desactiva CI");

        // modos de imágenes y CI por técnica (de ahí salen DRR y Posicionamiento en la ventana)
        var eq1 = Equipos.Buscar("Equipo 2 6EX");
        Esperar(Flujo.Proponer(Tecnica.IMRT, eq1, EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.Imagenes).Modo == Modo.Guiado, "imágenes IMRT guiado");
        Esperar(Flujo.Proponer(Tecnica.IMRT, eq1, EstadoPlan.PlanningApproved, true).Single(e => e.Etapa == Etapa.Imagenes).Modo == Modo.Auto, "imágenes mama auto");
        Esperar(Flujo.Proponer(Tecnica.Electrones, eq1, EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.Imagenes).Modo == Modo.Auto, "imágenes electrones auto");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, eq1, EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.CalculoIndep).Modo == Modo.Guiado, "CI en 3DC");
        Esperar(Flujo.Proponer(Tecnica.IMRT, eq1, EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.CalculoIndep).Modo == Modo.NoAplica, "sin CI en IMRT");
        Esperar(Flujo.Proponer(Tecnica.SBRT_HazSRS, Equipos.Buscar("D-2300CD"), EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.CalculoIndep).Modo == Modo.NoAplica, "SRS sin CI");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, null, EstadoPlan.PlanningApproved, false).Single(e => e.Etapa == Etapa.Dicom).Modo == Modo.NoAplica, "sin equipo no hay DICOM");

        // corrimientos
        var isos = new[] { new Vec3(0, 0, 0), new Vec3(10, -20, 30.04) };
        var cs = Corrimientos.Calcular(isos, "HeadFirstSupine");
        Esperar(cs.Count == 1 && cs[0].NumeroIso == 2, "iso en referencia se omite y el siguiente conserva su número (2)");
        var ff = Corrimientos.CorregirOrientacion(new Vec3(1, 2, 3), "FeetFirstSupine");
        Esperar(ff.X == -1 && ff.Y == 2 && ff.Z == -3, "FeetFirstSupine invierte x y z");
        var hp = Corrimientos.CorregirOrientacion(new Vec3(1, 2, 3), "HeadFirstProne");
        Esperar(hp.X == -1 && hp.Y == -2 && hp.Z == 3, "HeadFirstProne invierte x e y");
        var fila = Corrimientos.FilaPlanilla("1-2-3", "perez", "Ana", "Plan1", cs[0], new DateTime(2026, 11, 30));
        Esperar((string)fila[2] == "Iso 2" && (string)fila[4] == "Left" && (string)fila[6] == "Down" && (string)fila[8] == "Out" && (string)fila[9] == "11/30/2026",
            "fila de planilla: " + string.Join("|", fila));
        Esperar(Corrimientos.Texto("p", "a", "", "1", cs[0], DateTime.Now).Any(t => t.Contains("hacia TECHO")), "texto con sentido");

        Esperar(InformeFormato.TipoTratamiento(Tecnica.VMAT).Contains("VMAT") && InformeFormato.TipoTratamiento(Tecnica.Static3DC).Contains("3DC")
            && InformeFormato.TipoTratamiento(Tecnica.SBRT_HazSRS).Contains("SBRT") && InformeFormato.TipoTratamiento(Tecnica.SBRT_VMAT).Contains("SBRT")
            && InformeFormato.TipoTratamiento(Tecnica.RC_HazSRS).Contains("SRS") && InformeFormato.TipoTratamiento(Tecnica.RC_VMAT).Contains("SRS")
            && InformeFormato.TipoTratamiento(Tecnica.TBI).Contains("TBI"), "tipo de tratamiento del informe");
        Esperar(InformeFormato.TecnicaCampo(false, "DoseDynamic", 20) == "3D" && InformeFormato.TecnicaCampo(false, "DoseDynamic", 40) == "IMRT" && InformeFormato.TecnicaCampo(true, "", 2) == "Setup", "técnica de campo del informe");
        Esperar(InformeFormato.Tamano(-50, 60) == "11 (5/6)" || InformeFormato.Tamano(-50, 60).StartsWith("11"), "tamaño de campo: " + InformeFormato.Tamano(-50, 60));
        Esperar(InformeFormato.Gantry(180, 180) == "180" && InformeFormato.Gantry(181, 179) == "181->179", "gantry fijo o arco");
        CiRegresion.Correr(Esperar);
        CiElectrones.Correr(Esperar);

        Console.WriteLine(fallas == 0 ? "OK" : fallas + " fallas");
        return fallas;
    }
}
