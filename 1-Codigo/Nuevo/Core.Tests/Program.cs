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

        // flujo
        var f = Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("Equipo 2 6EX"), EstadoPlan.PlanningApproved, false);
        Esperar(f.Single(e => e.Etapa == Etapa.Dicom).Modo == Modo.Auto, "Dicom auto en equipo DicomRT");
        Esperar(f.Single(e => e.Etapa == Etapa.Corrimientos).Modo == Modo.Auto, "corrimientos en Eq2");
        Esperar(f.All(e => e.Habilitada), "todo habilitado con PlanningApproved");
        f = Flujo.Proponer(Tecnica.SBRT_VMAT, Equipos.Buscar("D-2300CD"), EstadoPlan.SinAprobar, false);
        Esperar(f.Single(e => e.Etapa == Etapa.Exactrac).Modo == Modo.Auto, "Exactrac en Eq4");
        Esperar(f.Single(e => e.Etapa == Etapa.Corrimientos).Modo == Modo.NoAplica, "Eq4 sin corrimientos");
        Esperar(f.Single(e => e.Etapa == Etapa.Chequeos).Habilitada, "Chequeos siempre");
        Esperar(!f.Single(e => e.Etapa == Etapa.Ppf).Habilitada, "PPF bloqueado sin aprobar");
        Esperar(Flujo.Proponer(Tecnica.Static3DC, Equipos.Buscar("SJ1HY"), EstadoPlan.TreatmentApproved, false, igrt: true)
            .Single(e => e.Etapa == Etapa.CalculoIndep).Modo == Modo.NoAplica, "IGRT manual desactiva CI");

        Console.WriteLine(fallas == 0 ? "OK" : fallas + " fallas");
        return fallas;
    }
}
