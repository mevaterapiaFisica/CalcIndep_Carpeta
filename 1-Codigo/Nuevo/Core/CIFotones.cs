using System;
using System.Collections.Generic;

namespace CalcIndep.Core
{
    // Entrada del cálculo independiente de fotones, sin ESAPI ni UI.
    public class CIFotonesEntrada
    {
        public string Energia;                 // "6X", "10X", "15X", "SRS"
        public string Orientacion;             // PlanSetup.TreatmentOrientation.ToString()
        public double[] Iso, RefPos;           // mm, sistema DICOM del paciente
        public double Gantry, Colimador, Camilla; // CP[0], grados
        public double Dmax, TrMLC, Tpr2010, Dose; // del Haces.csv
        public double Wed, Dfp, DosisCampo;    // del punto de referencia del campo
        public double JX1, JX2, JY1, JY2;      // CP[0].JawPositions (mm, X1/Y1 negativos)
        public double[] PesoMeterset;          // MetersetWeight de cada CP
        public List<float[,]> Laminas;         // LeafPositions de cada CP [banco, lámina]
        public double? CuniaAngulo;            // null = sin cuña
        public double CuniaDireccion;          // 0 = IN, 180 = OUT
    }

    public enum Semaforo { Verde, Amarillo, Rojo }

    // Port de Form_CI.CalcularFotones + Calculo_Fotones (mismas operaciones, mismos float/double: validado contra el set).
    // Una sola rutina para todas las energías; lo que cambia por energía son las tablas (CIDatos.txt).
    public static class CIFotones
    {
        const double DFI = 1000;
        const double ToleranciaPorciento = 4, ToleranciaCGy = 2; // por campo

        // Verde: |sesgo| <= 4 %; amarillo: más de 4 % pero <= 2 cGy; rojo: el resto.
        public static Semaforo Clasificar(double sesgoPorciento, double sesgoCGy)
        {
            if (Math.Abs(sesgoPorciento) <= ToleranciaPorciento) return Semaforo.Verde;
            return Math.Abs(sesgoCGy) <= ToleranciaCGy ? Semaforo.Amarillo : Semaforo.Rojo;
        }

        class Tablas
        {
            public double[,] Pdd, Scp, Oar;
            public double[] TcPdd, ProfPdd, XScp, YScp, ProfOar, DistOar, Gstt, YGstt;
        }

        static readonly Dictionary<string, Tablas> porEnergia = new Dictionary<string, Tablas>();
        static readonly double[,] Sp = CIDatos.M("Sp"), TcEff = CIDatos.M("TC_eff");
        static readonly double[] TcSp = CIDatos.V("TC_Sp"), IcSp = CIDatos.V("IC_Sp"), JawShort = CIDatos.V("Jaw_Short"), JawLong = CIDatos.V("Jaw_Long");

        static CIFotones()
        {
            foreach (var en in new[] { "6X", "10X", "15X" })
                porEnergia[en] = new Tablas
                {
                    Pdd = CIDatos.M("PDD_GD_" + en), TcPdd = CIDatos.V("TC_PDD_GD_STD"), ProfPdd = CIDatos.V("prof_PDD_GD_STD"),
                    Scp = CIDatos.M("Scp_GD_" + en), XScp = CIDatos.V("X_Scp_GD_" + en), YScp = CIDatos.V("Y_Scp_GD_" + en),
                    Oar = CIDatos.M("OAR_GD_" + en), ProfOar = CIDatos.V("Prof_OAR_" + en), DistOar = CIDatos.V("Dist_OAR_" + en),
                    Gstt = CIDatos.V("GSTT_" + en), YGstt = CIDatos.V("Y_GSTT_" + en)
                };
            // SRS: el programa actual nunca cargó OAR_GD_6X_SRS (matriz de ceros) => UM infinitas. Sin Oar no se calcula (ver Calcular).
            porEnergia["SRS"] = new Tablas
            {
                Pdd = CIDatos.M("PDD_GD_6X_SRS"), TcPdd = CIDatos.V("TC_PDD_GD_SRS"), ProfPdd = CIDatos.V("prof_PDD_GD_SRS"),
                Scp = CIDatos.M("Scp_GD_6X_SRS"), XScp = CIDatos.V("X_Scp_GD_6X_SRS"), YScp = CIDatos.V("Y_Scp_GD_6X_SRS"),
                ProfOar = CIDatos.V("Prof_OAR_6X_SRS"), DistOar = CIDatos.V("Dist_OAR_6X_SRS")
            };
        }

        // Coeficientes del kernel (Ahnesjö/Storchi-like, "Photon pencil kernel parameterisation based on beam quality index"): polinomio de grado 5 en TPR20/10.
        static readonly double[] cA1 = { 0.0128018, -0.0577391, 0.1790839, -0.2467955, 0.1328192, -0.0194684 };
        static readonly double[] cA2 = { 16.7815028, -279.4672663, 839.0016549, -978.4915013, 470.5317337, -69.2485573 };
        static readonly double[] cA3 = { -0.0889669, -0.2587584, 0.7069203, -0.3654033, 0.0029760, -0.0003786 };
        static readonly double[] cA4 = { 0.0017089, -0.0169150, 0.0514650, -0.0639530, 0.0324490, -0.0049121 };
        static readonly double[] cA5 = { 0.1431447, -0.2134626, 0.5825546, -0.2969273, -0.0011436, 0.0002219 };
        static readonly double[] cB1 = { -42.7607523, 264.3424720, -633.4540368, 731.5311577, -402.5280374, 82.4936551 };
        static readonly double[] cB2 = { 0.2428359, -2.5029336, 7.6128101, -9.5273454, 4.8249840, -0.7097852 };
        static readonly double[] cB3 = { -0.0910420, -0.2621605, 0.7157244, -0.3664126, 0.0000930, -0.0000232 };
        static readonly double[] cB4 = { 0.0017284, -0.0172146, 0.0522109, -0.0643946, 0.0322177, -0.0047015 };
        static readonly double[] cB5 = { -30.4609625, 354.2866078, -1073.2952368, 1315.2670101, -656.3702845, 96.5983711 };
        static readonly double[] ca1 = { -26.3337419, 435.6865552, -1359.8342546, 1724.6602381, -972.7565415, 200.3468023 };
        static readonly double[] ca2 = { -0.0065985, 0.0242136, -0.0647001, 0.0265272, 0.0072169, -0.0020479 };
        static readonly double[] cb1 = { -80.7027159, 668.1710175, -2173.2445309, 3494.2393490, -2784.4670834, 881.2276510 };
        static readonly double[] cb2 = { 3.4685991, -41.2468479, 124.9729952, -153.2610078, 76.5242757, -11.2624113 };
        static readonly double[] cb3 = { -39.6550497, 277.7202038, -777.0749505, 1081.5724508, -747.1056558, 204.5432666 };
        static readonly double[] cb4 = { 0.6514859, -4.7179961, 13.6742202, -19.7521659, 14.1873606, -4.0478845 };
        static readonly double[] cb5 = { 0.4695047, -3.6644336, 10.0039321, -5.1195905, -0.0007387, 0.0002360 };

        static double Poli(double[] c, double[] p)
        {
            double s = c[0] * p[0];
            for (int i = 1; i < 6; i++) s += c[i] * p[i];
            return s;
        }

        static double[,] Producto(double[,] A, double[,] B)
        {
            var C = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    for (int k = 0; k < 3; k++) C[i, j] += A[i, k] * B[k, j];
            return C;
        }

        // Devuelve las UM independientes y la posición (x, z) del punto en el sistema del haz (la usa el dibujo del campo).
        public static double Calcular(CIFotonesEntrada e, out double xCalc, out double zCalc)
        {
            double borde;
            return Calcular(e, out xCalc, out zCalc, out borde);
        }

        // distBordeMm: distancia (mm, en el plano del iso) del punto al borde de la apertura (láminas/mordazas); 0 = en el borde o fuera
        // del campo, 99 = a más de 5 mm. Con el punto en el borde la UM indep cambia mucho con 1 mm de diferencia en la apertura.
        public static double Calcular(CIFotonesEntrada e, out double xCalc, out double zCalc, out double distBordeMm)
        {
            double xi, zi;
            return Calcular(e, out xCalc, out zCalc, out distBordeMm, out xi, out zi);
        }

        // xIso/zIso: posición (mm) del punto en el plano del isocentro, en coordenadas X/Y del campo (para dibujarlo sobre la apertura)
        public static double Calcular(CIFotonesEntrada e, out double xCalc, out double zCalc, out double distBordeMm, out double xIso, out double zIso)
        {
            Tablas t;
            if (!porEnergia.TryGetValue(e.Energia, out t)) throw new NotSupportedException("Energía sin tablas de CI: " + e.Energia);
            if (t.Oar == null) throw new NotSupportedException("CI de SRS no disponible: falta la tabla de perfiles fuera de eje (OAR) del 6X-SRS.");

            // Coordenadas del punto respecto al iso, corregidas por la posición del paciente en la TC
            double xc = e.RefPos[0] - e.Iso[0], yc = e.RefPos[1] - e.Iso[1], zc = e.RefPos[2] - e.Iso[2];
            double sx = 1, sy = 1, sz = 1;
            switch (e.Orientacion)
            {
                case "HeadFirstProne": sx = -1; sy = -1; sz = 1; break;
                case "FeetFirstSupine": sx = 1; sy = -1; sz = -1; break;
                case "FeetFirstProne": sx = 1; sy = -1; sz = -1; break;
            }
            xc *= sx; yc *= sy; zc *= sz;

            double ag = Math.PI / 180 * e.Gantry, ac = Math.PI / 180 * e.Colimador, am = Math.PI / 180 * e.Camilla;
            var rCam = new double[,] { { Math.Cos(am), 0, -Math.Sin(am) }, { 0, 1, 0 }, { Math.Sin(am), 0, Math.Cos(am) } };
            var rGtry = new double[,] { { Math.Cos(ag), Math.Sin(ag), 0 }, { -Math.Sin(ag), Math.Cos(ag), 0 }, { 0, 0, 1 } };
            var rColl = new double[,] { { Math.Cos(ac), 0, Math.Sin(ac) }, { 0, 1, 0 }, { -Math.Sin(ac), 0, Math.Cos(ac) } };
            var R = Producto(Producto(rColl, rGtry), rCam);
            var v = new[] { xc, yc, zc };
            var c = new double[3];
            for (int i = 0; i < 3; i++)
                for (int k = 0; k < 3; k++) c[i] += R[i, k] * v[k];
            xc = c[0]; yc = c[1]; zc = c[2];
            xCalc = xc; zCalc = zc;

            double X1 = -Math.Ceiling(e.JX1), X2 = Math.Ceiling(e.JX2), Y1 = -Math.Ceiling(e.JY1), Y2 = Math.Ceiling(e.JY2);
            float[,] fieldTr = TransmisionMlc(e, X1, X2, Y1, Y2);
            if (e.CuniaAngulo.HasValue) AplicarCunia(fieldTr, e, t, Y1, Y2);

            double tpr = e.Tpr2010;
            var poli = new double[] { 1, tpr, Math.Pow(tpr, 2), Math.Pow(tpr, 3), Math.Pow(tpr, 4), Math.Pow(tpr, 5) };
            return UmIndep(poli, t, e, X1, X2, Y1, Y2, fieldTr, xc, yc, zc, out distBordeMm, out xIso, out zIso);
        }

        // Transmisión acumulada del MLC ponderada por el meterset de cada CP; recorte a la apertura de las mordazas.
        static float[,] TransmisionMlc(CIFotonesEntrada e, double X1, double X2, double Y1, double Y2)
        {
            var fieldTr = new float[(int)(Y1 + Y2), (int)(X1 + X2)];
            int nCp = e.PesoMeterset.Length;
            var mlc = new float[400, 400];
            for (int idx = 0; idx < nCp; idx++)
            {
                float[,] hojas = e.Laminas[idx];
                if (hojas.GetLength(1) != 60) throw new NotSupportedException("MLC con " + hojas.GetLength(1) + " pares de láminas: solo se soportan 60 (Millennium 120).");
                for (int i = 0; i < 400; i++)
                    for (int j = 0; j < 400; j++) mlc[i, j] = (float)e.TrMLC;

                double meterset = 0;
                if (idx % 2 == 0 && idx + 1 < nCp) meterset = (e.PesoMeterset[idx + 1] - e.PesoMeterset[idx]) / 2;
                else if (idx > 0) meterset = (e.PesoMeterset[idx] - e.PesoMeterset[idx - 1]) / 2; // CP impares / último CP si la cantidad es impar

                int y0 = 0;
                for (int l = 0; l < 60; l++)
                {
                    int lx2 = Math.Max(Math.Min(200 + (int)hojas[0, 59 - l], 400), 0);
                    int lx1 = Math.Max(Math.Min(200 + (int)hojas[1, 59 - l], 400), 0);
                    int ancho = (l < 10 || l > 49) ? 10 : 5;
                    for (int y = y0; y < y0 + ancho; y++)
                        for (int x = lx2; x < lx1; x++) mlc[y, x] = 1;
                    y0 += ancho;
                }
                // filas = Y (de +Y2 a -Y1), columnas = X (de -X1 a +X2)
                int f0 = 200 - (int)Y2, c0 = 200 - (int)X1;
                float w = (float)meterset;
                for (int i = 0; i < fieldTr.GetLength(0); i++)
                    for (int j = 0; j < fieldTr.GetLength(1); j++)
                        fieldTr[i, j] = fieldTr[i, j] + (float)(mlc[f0 + i, c0 + j] * w);
            }
            return fieldTr;
        }

        static void AplicarCunia(float[,] fieldTr, CIFotonesEntrada e, Tablas t, double Y1, double Y2)
        {
            if (t.Gstt == null) throw new NotSupportedException("Sin tabla de cuña para " + e.Energia);
            double angulo = Math.PI / 180 * e.CuniaAngulo.Value;
            double h60 = Math.Tan(angulo) / Math.Tan(Math.PI / 3);
            double h0 = 1 - h60;
            double maxStt = 0;
            var stt60 = new float[(int)(Y1 + Y2)];
            for (int i = 0; i < stt60.Length; i++) stt60[i] = 1;
            int n = stt60.Length;
            switch ((int)e.CuniaDireccion)
            {
                case 0: // IN
                    for (int i = 0; i < n - 5; i++)
                    {
                        stt60[i] = (float)Interpolacion.Interp1D(t.YGstt, t.Gstt, -Y1 + 0.5 + i, 1);
                        if (i == 0 || stt60[i] > maxStt) maxStt = stt60[i];
                    }
                    for (int i = n - 5; i < n; i++) stt60[i] = (float)maxStt;
                    break;
                case 180: // OUT
                    for (int i = 5; i < n; i++)
                    {
                        stt60[i] = (float)Interpolacion.Interp1D(t.YGstt, t.Gstt, -Y1 + 0.5 + i, -1);
                        if (stt60[i] > maxStt) maxStt = stt60[i];
                    }
                    for (int i = 0; i < 5; i++) stt60[i] = (float)maxStt;
                    break;
            }
            double stt0 = (float)Interpolacion.Interp1D(t.YGstt, t.Gstt, 0, 1);
            var stt = new float[n];
            double max = 0;
            for (int i = 0; i < n; i++)
            {
                stt[i] = (float)(stt60[i] * (float)h60) + (float)(stt0 * h0);
                if (stt[i] > max) max = stt[i];
            }
            for (int i = 0; i < n; i++) stt[i] = stt[i] * (float)(1 / max);
            for (int i = 0; i < fieldTr.GetLength(0); i++)
                for (int j = 0; j < fieldTr.GetLength(1); j++)
                    fieldTr[i, j] = stt[fieldTr.GetLength(0) - i - 1] * fieldTr[i, j];
        }

        static double UmIndep(double[] poli, Tablas t, CIFotonesEntrada e, double X1, double X2, double Y1, double Y2, float[,] trMlc, double xCalc, double yCalc, double zCalc, out double distBordeMm, out double xIsoOut, out double zIsoOut)
        {
            double prof = DFI + yCalc - e.Dfp;
            double profCm = prof / 10;
            double a = Poli(ca1, poli) + Poli(ca2, poli) * profCm;
            double b = Poli(cb1, poli) * (1 - Math.Exp(Poli(cb2, poli) * Math.Sqrt(Math.Pow(profCm, 2) + Math.Pow(Poli(cb5, poli), 2)))) * Math.Exp(Poli(cb3, poli) * profCm + Poli(cb4, poli) * Math.Pow(profCm, 2));
            double A = Poli(cA1, poli) * (1 - Math.Exp(Poli(cA2, poli) * Math.Sqrt(Math.Pow(profCm, 2) + Math.Pow(Poli(cA5, poli), 2)))) * Math.Exp(Poli(cA3, poli) * profCm + Poli(cA4, poli) * Math.Pow(profCm, 2)) * a;
            double B = Poli(cB1, poli) * (1 - Math.Exp(Poli(cB2, poli) * Math.Sqrt(Math.Pow(profCm, 2) + Math.Pow(Poli(cB5, poli), 2)))) * Math.Exp(Poli(cB3, poli) * profCm + Poli(cB4, poli) * Math.Pow(profCm, 2)) * b;

            // Campo abierto simétrico
            double dosisAbierto = 0;
            for (int i = 0; i < Math.Ceiling(X1 + X2); i++)
                for (int j = 0; j < Math.Ceiling(Y1 + Y2); j++)
                {
                    double x = 0.5 - Math.Floor((X1 + X2) / 2) + i;
                    double y = 0.5 - Math.Floor((Y1 + Y2) / 2) + j;
                    double r = Math.Sqrt(x * x + y * y);
                    dosisAbierto += 10 * (A * Math.Exp(-a * r / 10) + B * Math.Exp(-b * r / 10)) / r;
                }

            // Campo conformado asimétrico
            double xIso = Math.Round(xCalc * DFI / (e.Dfp + prof));
            double zIso = Math.Round(zCalc * DFI / (e.Dfp + prof));
            xIsoOut = xIso; zIsoOut = zIso;
            double dosisMlc = 0;
            for (int i = 0; i < Math.Ceiling(X1 + X2); i++)
                for (int j = 0; j < Math.Ceiling(Y1 + Y2); j++)
                {
                    double x = (-X1 - xIso + 0.5) + i;
                    double y = (-Y2 + zIso + 0.5) + j;
                    double r = Math.Sqrt(x * x + y * y);
                    dosisMlc += trMlc[j, i] * (10 * (A * Math.Exp(-a * r / 10) + B * Math.Exp(-b * r / 10)) / r);
                }
            double fSp = dosisMlc / dosisAbierto;
            distBordeMm = DistanciaBorde(trMlc, (int)Math.Floor(Y2 - zIso - 0.5), (int)Math.Floor(X1 + xIso - 0.5));

            // Corrección fuera de eje, inhomogeneidad y factores de campo
            double rCal = Math.Sqrt(Math.Pow(xCalc, 2) + Math.Pow(zCalc, 2)) * (DFI + prof) / (e.Dfp + prof);
            double tcEq = Interpolacion.Interp2D(JawShort, JawLong, TcEff, Math.Min(X1 + X2, Y1 + Y2), Math.Max(X1 + X2, Y1 + Y2));
            double fOar = Interpolacion.Interp2D(t.DistOar, t.ProfOar, t.Oar, rCal, prof, 1) / 100;
            double distAgua = Math.Sqrt(Math.Pow(prof, 2) * (1 + (Math.Pow(xIso, 2) + Math.Pow(zIso, 2)) / Math.Pow(e.Dfp + prof, 2)));
            double magni = (e.Dfp + prof) / (DFI + e.Dmax);
            double fInh = Tmr(e.Wed, magni * tcEq, e.Dmax, t, e.Tpr2010) / Tmr(distAgua, magni * tcEq, e.Dmax, t, e.Tpr2010);
            double spInd = Interpolacion.Interp2D(IcSp, TcSp, Sp, e.Tpr2010, magni * tcEq) * Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, 100, 100) / Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, magni * tcEq, 100);

            double sc1 = Interpolacion.Interp2D(t.XScp, t.YScp, t.Scp, X1 + X2, Y1 + Y2);
            double sc2 = Interpolacion.Interp2D(IcSp, TcSp, Sp, e.Tpr2010, tcEq);
            double sc3 = Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, tcEq, 100);
            double sc4 = Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, 100, 50);
            double sc5 = Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, tcEq, 50);
            double sc6 = Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, 100, 100);
            double scInd = sc1 / sc2 * sc3 * sc4 / sc5 / sc6;

            double dr1 = Tmr(prof, magni * tcEq, e.Dmax, t, e.Tpr2010);
            double dr2 = spInd * scInd * fSp * fOar * fInh / Math.Pow(magni, 2);
            return e.DosisCampo / (e.Dose * dr1 * dr2);
        }

        // El punto cae en la esquina común de 4 píxeles (j0..j0+1, i0..i0+1). Busca el anillo más cercano con estado distinto (abierto/cerrado).
        static double DistanciaBorde(float[,] tr, int j0, int i0)
        {
            float umbral = 0;
            foreach (float v in tr) if (v > umbral) umbral = v;
            umbral /= 2;
            Func<int, int, bool> abierto = (j, i) => j >= 0 && i >= 0 && j < tr.GetLength(0) && i < tr.GetLength(1) && tr[j, i] >= umbral;
            bool s = abierto(j0, i0);
            if (abierto(j0 + 1, i0) != s || abierto(j0, i0 + 1) != s || abierto(j0 + 1, i0 + 1) != s) return 0;
            for (int r = 1; r <= 5; r++)
                for (int j = j0 - r; j <= j0 + 1 + r; j++)
                    for (int i = i0 - r; i <= i0 + 1 + r; i++)
                        if ((j < j0 - r + 1 || j > j0 + r || i < i0 - r + 1 || i > i0 + r) && abierto(j, i) != s) return r;
            return 99;
        }

        static double Tmr(double wed, double tc, double dmax, Tablas t, double tpr2010)
        {
            double tcDmax = tc * (DFI + dmax) / (DFI + wed);
            double tcIso = tc * DFI / (DFI + wed);
            double sp1 = Interpolacion.Interp2D(IcSp, TcSp, Sp, tpr2010, tcDmax) * Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, 100, 100) / Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, tcDmax, 100);
            double sp2 = Interpolacion.Interp2D(IcSp, TcSp, Sp, tpr2010, tc) * Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, 100, 100) / Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, tc, 100);
            double pddMed = Interpolacion.Interp2D(t.TcPdd, t.ProfPdd, t.Pdd, tcIso, wed);
            return (pddMed / 100) * (sp1 / sp2) * Math.Pow((DFI + wed) / (DFI + dmax), 2);
        }
    }
}
