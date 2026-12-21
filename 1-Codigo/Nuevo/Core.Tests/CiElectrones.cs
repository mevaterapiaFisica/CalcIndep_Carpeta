using System;
using CalcIndep.Core;

// Valores de referencia: MATLAB (copia del bloque de electrones de UMindep v11 con la interpolación 100-110 corregida)
// sobre data_electrones2023.mat. Tolerancia 0.2 %: poly2mask y el recorte de píxeles del borde difieren en décimas.
static class CiElectrones
{
    static CIElectronesEntrada E(double mev, string ap, double ssd, double wed, double x, double y, double[] bx, double[] by, bool abertura, double th, double rho)
    {
        return new CIElectronesEntrada { EnergiaMeV = mev, Aplicador = ap, SsdMm = ssd, WedMm = wed, X = x, Y = y, BloqueX = bx, BloqueY = by, BloqueAbertura = abertura, ThetaGrados = th, Densidad = rho };
    }

    public static void Correr(Action<bool, string> esperar)
    {
        var ang = new double[24]; var px = new double[24]; var py = new double[24]; var p2x = new double[24]; var p2y = new double[24];
        for (int i = 0; i < 24; i++) { ang[i] = i * 15 * Math.PI / 180; px[i] = 35 * Math.Cos(ang[i]) + 5; py[i] = 25 * Math.Sin(ang[i]) - 3; p2x[i] = 2 * px[i]; p2y[i] = 2 * py[i]; }
        var sqx = new double[] { -40, 40, 40, -40 }; var sqy = new double[] { -30, -30, 30, 30 };
        var casos = new[]
        {
            Tuple.Create(E(6, "A10", 1000, 20, 0, 0, null, null, true, 0, 1.0), 0.7805094417),
            Tuple.Create(E(9, "A15", 1000, 35, 3, -4, px, py, true, 0, 1.0), 0.5352549603),
            Tuple.Create(E(12, "A15", 1100, 50, 0, 0, px, py, true, 0, 1.0), 0.3822473213),
            Tuple.Create(E(12, "A20", 1000, 40, 0, 0, new double[] { 20, 60, 60, 20 }, sqy, false, 0, 0.5), 0.8288720356),
            Tuple.Create(E(15, "A25", 1050, 45, 7, 5, p2x, p2y, true, 20, 1.0), 0.7067711155),
            Tuple.Create(E(9, "A15", 1200, 30, 2, 2, px, py, true, 40, 0.3), 0.4057751876),
            Tuple.Create(E(18, "A20", 1100, 60, 0, 0, sqx, sqy, true, 50, 1.1), 0.4882941926),
            Tuple.Create(E(6, "A10", 1000, 20, 0, 0, null, null, true, 30, 1.0), 0.6381121506),
        };
        for (int i = 0; i < casos.Length; i++)
        {
            string aviso; double dr = CIElectrones.TasaDosis(casos[i].Item1, out aviso);
            esperar(Math.Abs(dr / casos[i].Item2 - 1) < 0.002, "CI electrones caso " + (i + 1) + ": " + dr + " vs MATLAB " + casos[i].Item2);
        }
        esperar(CIElectrones.Clasificar(4.9, 10) == Semaforo.Verde && CIElectrones.Clasificar(6, 2.4) == Semaforo.Amarillo && CIElectrones.Clasificar(6, 3) == Semaforo.Rojo, "tolerancias electrones");
    }
}
