using System;
using System.Linq;
using System.Windows;
using VMS.TPS.Common.Model.API;

namespace VMS.TPS
{
    // Punto de entrada que Eclipse invoca (script ESAPI compilado como DLL).
    public class Script
    {
        static bool resolver;
        // Eclipse no aplica redirecciones de versión a la DLL: si una dependencia pide otra versión (p.ej. Bcl.AsyncInterfaces 7 vs 8), se carga la de la carpeta del plugin.
        static void ResolverDlls()
        {
            if (resolver) return; resolver = true;
            string dir = System.IO.Path.GetDirectoryName(typeof(Script).Assembly.Location);
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string f = System.IO.Path.Combine(dir, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
                return System.IO.File.Exists(f) ? System.Reflection.Assembly.LoadFrom(f) : null;
            };
        }

        public void Execute(ScriptContext context)
        {
            ResolverDlls();
            if (context.CurrentUser != null) CalcIndep.Plugin.EtapaCI.Usuario = context.CurrentUser.Name ?? context.CurrentUser.Id;
            if (context.PlanSetup == null)
            {
                // plan abierto como suma: ventana con los planes (cada uno con la ventana normal) e informe de la suma
                var sumas = context.PlanSumsInScope.ToList();
                if (sumas.Count == 0) { MessageBox.Show("Abrir un plan o una suma de planes antes de lanzar el script.", "Armado de carpeta"); return; }
                var suma = sumas[0];
                if (sumas.Count > 1)
                {
                    var w = new Window { Title = "Suma de planes", Width = 320, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                    CalcIndep.Plugin.Estilo.Aplicar(w);
                    var lista = new System.Windows.Controls.ListBox { ItemsSource = sumas.Select(x => x.Id).ToList(), SelectedIndex = 0, Margin = new Thickness(8) };
                    var ok = new System.Windows.Controls.Button { Content = "Aceptar", Margin = new Thickness(8) };
                    ok.Click += (s, e) => w.DialogResult = true;
                    var sp = new System.Windows.Controls.StackPanel();
                    sp.Children.Add(new System.Windows.Controls.TextBlock { Text = "Elegir la suma:", Margin = new Thickness(8, 8, 8, 0) });
                    sp.Children.Add(lista); sp.Children.Add(ok);
                    w.Content = sp;
                    if (w.ShowDialog() != true) return;
                    suma = sumas[lista.SelectedIndex];
                }
                CalcIndep.Plugin.VentanaPrincipal.Abrir(context.Patient, suma.PlanSetups.ToList(), suma);
                return;
            }
            CalcIndep.Plugin.VentanaPrincipal.Abrir(context.Patient, new System.Collections.Generic.List<PlanSetup> { context.PlanSetup }, null);
        }
    }
}
