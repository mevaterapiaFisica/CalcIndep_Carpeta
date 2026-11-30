using System;

namespace CalcIndep.Core
{
    // Interpolaciones del CI de fotones: copia literal de Form_CI.Interp1D/Interp2D (con las correcciones de nodo final).
    public static class Interpolacion
    {
        public static double Interp1D(double[] X, double[] Array, double yy, double sentido)
        {

            int ys = 0;
            double f;
            if (sentido == 1)
            {
                while (ys < X.Length - 1 && yy >= X[ys])
                {
                    ys++;
                }
                f = ((Array[ys] - Array[ys - 1]) / (sentido * X[ys] - sentido * X[ys - 1])) * (yy - sentido * X[ys - 1]) + Array[ys - 1];
            }
            else
            {
                while (ys < X.Length - 1 && yy <= sentido * X[ys])
                {
                    ys++;
                }
                f = ((Array[ys] - Array[ys - 1]) / (sentido * X[ys] - sentido * X[ys - 1])) * (yy - sentido * X[ys - 1]) + Array[ys - 1];

            }
            return f;
        }

        public static double Interp2D(double[] X, double[] Y, double[,] Matrix, double xx, double yy, int sentido = 0)
        {
            int xs = 0;
            int ys = 0;
            double f = 0;
            while (xs < X.Length - 1 && xx >= X[xs]) // sin pasar el ultimo nodo (xx == ultimo nodo, p.ej. campo de 400 mm)
            {
                xs++;
            }
            while (ys < Y.Length - 1 && yy >= Y[ys])
            {
                ys++;
            }
            switch (sentido)
            {
                case 0:
                    if (ys == 0)
                    {
                        f = (+(X[xs] - xx) * (yy) * Matrix[ys, xs - 1] + (xx - X[xs - 1]) * (yy) * Matrix[ys, xs]) / ((X[xs] - X[xs - 1]) * (Y[ys]));
                    }
                    else if (xs == 0)
                    {
                        f = ((xx) * (Y[ys] - yy) * Matrix[ys - 1, xs] + (xx) * (yy - Y[ys - 1]) * Matrix[ys, xs]) / ((X[xs]) * (Y[ys] - Y[ys - 1]));
                    }
                    else
                    {
                        f = ((X[xs] - xx) * (Y[ys] - yy) * Matrix[ys - 1, xs - 1] + (xx - X[xs - 1]) * (Y[ys] - yy) * Matrix[ys - 1, xs] + (X[xs] - xx) * (yy - Y[ys - 1]) * Matrix[ys, xs - 1] + (xx - X[xs - 1]) * (yy - Y[ys - 1]) * Matrix[ys, xs]) / ((X[xs] - X[xs - 1]) * (Y[ys] - Y[ys - 1]));
                    }
                    break;
                case 1:
                    if (ys == 0)
                    {
                        f = ((xx - X[xs - 1]) * (Y[ys] - yy) * Matrix[xs - 1, ys] + (xx - X[xs - 1]) * (yy) * Matrix[xs, ys]) / ((X[xs] - X[xs - 1]) * (Y[ys]));
                    }
                    else if (xs == 0)
                    {
                        f = ((X[xs] - xx) * (yy - Y[ys - 1]) * Matrix[xs, ys - 1] + (xx) * (yy - Y[ys - 1]) * Matrix[xs, ys]) / ((X[xs]) * (Y[ys] - Y[ys - 1]));
                    }
                    else
                    {
                        f = ((X[xs] - xx) * (Y[ys] - yy) * Matrix[xs - 1, ys - 1] + (xx - X[xs - 1]) * (Y[ys] - yy) * Matrix[xs - 1, ys] + (X[xs] - xx) * (yy - Y[ys - 1]) * Matrix[xs, ys - 1] + (xx - X[xs - 1]) * (yy - Y[ys - 1]) * Matrix[xs, ys]) / ((X[xs] - X[xs - 1]) * (Y[ys] - Y[ys - 1]));
                    }
                    break;
            }
            return f;
        }
    }
}
