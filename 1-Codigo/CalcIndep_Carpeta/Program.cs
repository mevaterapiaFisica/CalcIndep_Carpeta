using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CalcIndep_Carpeta
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // modo batch (solo EXE standalone): --minar ... ver Minado.cs
            if (args.Length > 0 && args[0] == "--minar")
            {
                Minado.Ejecutar(args);
                return;
            }
            // modo batch sin Eclipse: recalcula el CI de fotones sobre el set de referencia (ver CIOffline.cs)
            if (args.Length > 0 && args[0] == "--ci-offline")
            {
                CIOffline.Ejecutar(args);
                return;
            }
            if (args.Length > 0 && args[0] == "--ci-barrido")
            {
                CIOffline.Barrido(args);
                return;
            }
            //var equipos = Equipo.LeerArchivo();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }
}
