using System;
using System.Collections.Generic;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep_Carpeta
{
    // Entrada del calculo independiente de fotones, sin objetos de ESAPI ni UI:
    // permite correr el mismo calculo desde Eclipse (button_Calc_Click) y offline desde un PlanSnapshot (CIOffline).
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
        public List<float[,]> Laminas;         // LeafPositions de cada CP [banco, lamina]
        public double? CuniaAngulo;            // null = sin cuña
        public double CuniaDireccion;          // 0 = IN, 180 = OUT
    }

    public partial class Form_CI
    {
        // Calcula las UM independientes de un campo de fotones. Devuelve ademas la posicion (x, z) del punto en el
        // sistema del haz, que usa el dibujo del campo.
        public double CalcularFotones(CIFotonesEntrada e, out double x_calc, out double z_calc)
        {
            GSTT_6X = new double[31] { 0.150691, 0.168051, 0.18722, 0.208376, 0.231707, 0.257422, 0.285748, 0.316933, 0.351245, 0.388978, 0.430453, 0.476017, 0.52605, 0.580964, 0.64121, 0.707274, 0.77969, 0.859035, 0.945937, 1.04108, 1.145206, 1.259122, 1.383704, 1.519904, 1.668756, 1.831381, 2.008999, 2.202931, 2.414611, 2.645597, 2.897577 };
            Y_GSTT_6X = new double[31] { -200, -190, -180, -170, -160, -150, -140, -130, -120, -110, -100, -90, -80, -70, -60, -50, -40, -30, -20, -10, 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };

            GSTT_10X = new double[31] { 0.195441, 0.214977, 0.236228, 0.259328, 0.284425, 0.311673, 0.341242, 0.373311, 0.408074, 0.445738, 0.486525, 0.530673, 0.578438, 0.630093, 0.685931, 0.746266, 0.811433, 0.881793, 0.957731, 1.039658, 1.128016, 1.223276, 1.325944, 1.436558, 1.555697, 1.683978, 1.822059, 1.970646, 2.130494, 2.302406, 2.487244 };
            Y_GSTT_10X = new double[31] { -200, -190, -180, -170, -160, -150, -140, -130, -120, -110, -100, -90, -80, -70, -60, -50, -40, -30, -20, -10, 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };

            GSTT_15X = new double[31] { 0.214459, 0.234679, 0.256546, 0.280180, 0.305708, 0.333267, 0.363002, 0.395067, 0.429627, 0.466858, 0.506948, 0.550096, 0.596515, 0.646431, 0.700085, 0.757734, 0.819652, 0.886128, 0.957472, 1.034013, 1.116102, 1.204111, 1.298434, 1.399495, 1.507739, 1.623642, 1.747710, 1.880480, 2.022523, 2.174444, 2.336887 };
            Y_GSTT_15X = new double[31] { -200, -190, -180, -170, -160, -150, -140, -130, -120, -110, -100, -90, -80, -70, -60, -50, -40, -30, -20, -10, 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };

            // Coordenadas punto de calculo.
            double xc = e.RefPos[0] - e.Iso[0];
            double yc = e.RefPos[1] - e.Iso[1];
            double zc = e.RefPos[2] - e.Iso[2];

            double ang_gtry = (Math.PI / 180) * e.Gantry;
            double ang_coll = (Math.PI / 180) * e.Colimador;
            double ang_cam = (Math.PI / 180) * e.Camilla;

            //Corrijo por posicion del paciente en la TAC
            double x_posTac = 1;
            double y_posTac = 1;
            double z_posTac = 1;

            switch (e.Orientacion)
            {
                case "HeadFirstSupine":
                    x_posTac = 1;
                    y_posTac = 1;
                    z_posTac = 1;
                    break;
                case "HeadFirstProne":
                    x_posTac = -1;
                    y_posTac = -1;
                    z_posTac = 1;
                    break;
                case "FeetFirstSupine":
                    x_posTac = 1;
                    y_posTac = -1;
                    z_posTac = -1;
                    break;
                case "FeetFirstProne":
                    x_posTac = 1;
                    y_posTac = -1;
                    z_posTac = -1;
                    break;
            }
            xc = xc * x_posTac;
            yc = yc * y_posTac;
            zc = zc * z_posTac;

            double[,] Rot_cam = new double[3, 3] { { Math.Cos(ang_cam), 0, -Math.Sin(ang_cam) }, { 0, 1, 0 }, { Math.Sin(ang_cam), 0, Math.Cos(ang_cam) } };
            double[,] Rot_Gtry = new double[3, 3] { { Math.Cos(ang_gtry), Math.Sin(ang_gtry), 0 }, { -Math.Sin(ang_gtry), Math.Cos(ang_gtry), 0 }, { 0, 0, 1 } };
            double[,] Rot_coll = new double[3, 3] { { Math.Cos(ang_coll), 0, Math.Sin(ang_coll) }, { 0, 1, 0 }, { -Math.Sin(ang_coll), 0, Math.Cos(ang_coll) } };

            var Aux1 = Cross(Rot_coll, Rot_Gtry);
            var Aux2 = Cross(Aux1, Rot_cam);
            var Ccoords = CrossV(Aux2, new double[3] { xc, yc, zc });
            xc = Ccoords[0];
            yc = Ccoords[1];
            zc = Ccoords[2];
            x_calc = xc;
            z_calc = zc;

            double X1 = -Math.Ceiling(e.JX1);
            double X2 = Math.Ceiling(e.JX2);
            double Y1 = -Math.Ceiling(e.JY1);
            double Y2 = Math.Ceiling(e.JY2);
            float[,] field_tr = new float[(int)(Y1 + Y2), (int)(X1 + X2)];
            field_tr = Fill_Matrix(field_tr, 0);

            // Transmision acumulada del MLC ponderada por el meterset de cada CP
            int CP_number = e.PesoMeterset.Length;
            for (int idx = 0; idx < CP_number; idx++)
            {
                float[,] Leafs = e.Laminas[idx];
                float[,] fl_MLC = new float[400, 400];
                fl_MLC = Fill_Matrix(fl_MLC, (float)e.TrMLC);

                double curr_MeterSet = 0;
                int y0 = 0;

                if (idx % 2 == 0 && idx + 1 < CP_number)
                {
                    curr_MeterSet = (e.PesoMeterset[idx + 1] - e.PesoMeterset[idx]) / 2;
                }
                else if (idx > 0) // CP impares, o ultimo CP si la cantidad es impar (antes: idx + 1 fuera de rango)
                {
                    curr_MeterSet = (e.PesoMeterset[idx] - e.PesoMeterset[idx - 1]) / 2;
                }

                for (int l = 0; l < 60; l++)
                {
                    int Lx2 = Math.Max(Math.Min(200 + (int)Leafs[0, 59 - l], 400), 0);
                    int Lx1 = Math.Max(Math.Min(200 + (int)Leafs[1, 59 - l], 400), 0);

                    int width = 5;
                    if (l < 10 | l > 49)
                    {
                        width = 10;
                    }
                    for (int y = y0; y < y0 + width; y++)
                    {
                        for (int x = Lx2; x < Lx1; x++)
                            fl_MLC[y, x] = 1;
                    }
                    y0 = y0 + width;
                }
                // ponytail: la matriz de transmision queda desplazada 1 mm (filas y columnas) y con la ultima fila/columna en 0
                // (Multiply_subMatrix). Medido 2026-11-25 sobre 601 campos: corregirlo no mejora el acuerdo con el TPS
                // (desvio 3.02 -> 3.08) y mueve 51 campos mas de 1%, asi que se deja como esta (ver Insumos/PlanActualizacion.md).
                var MM = Multiply_subMatrix(fl_MLC, (float)curr_MeterSet, 200 - (int)Y2 + 1, 200 + (int)Y1, 200 - (int)X1 + 1, 200 + (int)X2);

                if (idx == 0)
                {
                    field_tr = MM;
                }
                else
                {
                    field_tr = Add_Matrix(field_tr, MM);
                }
            }

            // Cuña
            if (e.CuniaAngulo.HasValue)
            {
                double W_ang = (Math.PI / 180) * e.CuniaAngulo.Value;
                double W_ori = e.CuniaDireccion;
                double h_60 = Math.Tan(W_ang) / Math.Tan(Math.PI / 3);
                double h_0 = 1 - h_60;
                double MaxSTT = 0;
                float[] STT_60 = new float[(int)(Y1 + Y2)];
                STT_60 = Fill_Array(STT_60, 1);
                switch (W_ori)
                {
                    case 0:  //IN
                        for (int i = 0; i < (STT_60.Length - 5); i++)
                        {
                            double yy = -Y1 + 0.5 + i;
                            switch (e.Energia)
                            {
                                case "6X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_6X, GSTT_6X, yy, 1);
                                    break;
                                case "10X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_10X, GSTT_10X, yy, 1);
                                    break;
                                case "15X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_15X, GSTT_15X, yy, 1);
                                    break;
                            }
                            if (i == 0)
                            {
                                MaxSTT = STT_60[i];
                            }
                            else
                            {
                                if (STT_60[i] > MaxSTT)
                                    MaxSTT = STT_60[i];
                            }
                        }
                        for (int i = (STT_60.Length - 5); i < (STT_60.Length); i++)
                        {
                            STT_60[i] = (float)MaxSTT;
                        }
                        break;
                    case 180:  // OUT
                        for (int i = 5; i < (STT_60.Length); i++)
                        {
                            double yy = -Y1 + 0.5 + i;
                            switch (e.Energia)
                            {
                                case "6X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_6X, GSTT_6X, yy, -1);
                                    break;
                                case "10X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_10X, GSTT_10X, yy, -1);
                                    break;
                                case "15X":
                                    STT_60[i] = (float)Interp1D(Y_GSTT_15X, GSTT_15X, yy, -1);
                                    break;
                            }
                            if (STT_60[i] > MaxSTT)
                                MaxSTT = STT_60[i];
                        }
                        for (int i = 0; i < (5); i++)
                        {
                            STT_60[i] = (float)MaxSTT;
                        }
                        break;
                }
                double STT_0 = 0;
                switch (e.Energia)
                {
                    case "6X":
                        STT_0 = (float)Interp1D(Y_GSTT_6X, GSTT_6X, 0, 1);
                        break;
                    case "10X":
                        STT_0 = (float)Interp1D(Y_GSTT_10X, GSTT_10X, 0, 1);
                        break;
                    case "15X":
                        STT_0 = (float)Interp1D(Y_GSTT_15X, GSTT_15X, 0, 1);
                        break;
                }
                float[] STT_aux = Multiply_Array(STT_60, (float)h_60);
                float[] STT = Add_Array(STT_aux, (float)(STT_0 * h_0));
                double Max_STT = 0;
                for (int j = 0; j < STT.Length; j++)
                {
                    if (STT[j] > Max_STT)
                        Max_STT = STT[j];
                }
                STT = Multiply_Array(STT, (float)(1 / Max_STT));

                for (int i = 0; i < field_tr.GetLength(0); i++)
                {
                    for (int j = 0; j < field_tr.GetLength(1); j++)
                    {
                        field_tr[i, j] = STT[field_tr.GetLength(0) - i - 1] * field_tr[i, j];
                    }
                }
            }

            double[] poli_TPR = new double[6] { 1, e.Tpr2010, Math.Pow(e.Tpr2010, 2), Math.Pow(e.Tpr2010, 3), Math.Pow(e.Tpr2010, 4), Math.Pow(e.Tpr2010, 5) };
            return Calculo_Fotones(poli_TPR, e.Energia, e.Wed, e.Dfp, X1, X2, Y1, Y2, field_tr, e.Dmax, e.Tpr2010, e.Dose, e.DosisCampo,
                new VVector(e.Iso[0], e.Iso[1], e.Iso[2]), new VVector(e.RefPos[0], e.RefPos[1], e.RefPos[2]), xc, yc, zc);
        }
    }
}
