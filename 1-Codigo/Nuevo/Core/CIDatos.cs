using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CalcIndep.Core
{
    // Tablas del CI de fotones, leídas de CIDatos.txt (recurso embebido). Formato: "nombre dim1 [dim2]" + valores por fila.
    public static class CIDatos
    {
        static readonly Dictionary<string, double[]> vec = new Dictionary<string, double[]>();
        static readonly Dictionary<string, double[,]> mat = new Dictionary<string, double[,]>();

        static CIDatos()
        {
            var asm = typeof(CIDatos).Assembly;
            using (var r = new StreamReader(asm.GetManifestResourceStream("CIDatos.txt")))
                Leer(r);
        }

        static void Leer(TextReader r)
        {
            string linea;
            while ((linea = r.ReadLine()) != null)
            {
                if (linea.Length == 0 || linea[0] == '#') continue;
                var p = linea.Split(' ');
                var dims = p.Skip(1).Select(int.Parse).ToArray();
                int filas = dims.Length == 2 ? dims[0] : 1, cols = dims[dims.Length - 1];
                var m = new double[filas, cols];
                for (int i = 0; i < filas; i++)
                {
                    var v = r.ReadLine().Split(' ');
                    if (v.Length != cols) throw new InvalidDataException(p[0] + ": fila " + i + " con " + v.Length + " valores, se esperaban " + cols);
                    for (int j = 0; j < cols; j++) m[i, j] = double.Parse(v[j], CultureInfo.InvariantCulture);
                }
                if (dims.Length == 2) mat[p[0]] = m;
                else
                {
                    var a = new double[cols];
                    for (int j = 0; j < cols; j++) a[j] = m[0, j];
                    vec[p[0]] = a;
                }
            }
        }

        public static double[] V(string nombre) { return vec[nombre]; }
        public static double[,] M(string nombre) { return mat[nombre]; }
    }
}
