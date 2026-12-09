using System.Linq;
using System.Windows;
using System.Windows.Controls;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Suma de planes: cada plan se trabaja con la ventana normal (PPF, corrimientos, CI, imágenes, DICOM por plan,
    // este último en subcarpeta); el informe es uno solo para toda la suma.
    public class VentanaSuma : Window
    {
        public VentanaSuma(Patient paciente, PlanSum suma)
        {
            Title = "Suma de planes - " + suma.Id;
            Width = 460; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var planes = suma.PlanSetups.ToList();
            var lista = new ListBox { Margin = new Thickness(0, 4, 0, 8), SelectedIndex = 0,
                ItemsSource = planes.Select(p => p.Id + "  ·  " + p.ApprovalStatus + "  ·  " + p.Beams.Count(b => !b.IsSetupField) + " campos").ToList() };
            Button abrir = new Button { Content = "Abrir el plan seleccionado...", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6) };
            abrir.Click += (s, e) => { if (lista.SelectedIndex >= 0) new Ventana(paciente, planes[lista.SelectedIndex], true) { Owner = this }.ShowDialog(); };
            lista.MouseDoubleClick += (s, e) => abrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Button informe = new Button { Content = "Informe de la suma...", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6) };
            informe.Click += (s, e) => EtapaInforme.Ejecutar(paciente, suma, EtapaInforme.TecnicaDe(suma), this);
            Button cerrar = new Button { Content = "Cerrar", Width = 90, HorizontalAlignment = HorizontalAlignment.Right };
            cerrar.Click += (s, e) => Close();
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock { Text = paciente.LastName + ", " + paciente.FirstName + "  (" + paciente.Id + ")", FontWeight = FontWeights.Bold });
            panel.Children.Add(new TextBlock { Text = "Planes de la suma (doble clic para abrir):", Margin = new Thickness(0, 8, 0, 0) });
            panel.Children.Add(lista); panel.Children.Add(abrir); panel.Children.Add(informe); panel.Children.Add(cerrar);
            Content = panel;
        }
    }
}
