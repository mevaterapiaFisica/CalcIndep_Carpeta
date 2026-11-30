using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CalcIndep_Carpeta;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Orden de campos del PPF (equivale a OrdenCampos.cs del programa actual).
    public class OrdenCamposVentana : Window
    {
        readonly ListBox lista = new ListBox { Height = 260, DisplayMemberPath = "Id" };
        readonly ObservableCollection<Beam> campos;

        public List<Beam> Orden { get { return campos.ToList(); } }

        public OrdenCamposVentana(PlanSetup plan)
        {
            Title = plan.Id + " - orden de campos";
            Width = 360; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            campos = new ObservableCollection<Beam>(plan.Beams.Where(b => !b.IsSetupField));
            lista.ItemsSource = campos;

            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(lista);
            panel.Children.Add(Boton("Subir", () => Mover(-1)));
            panel.Children.Add(Boton("Bajar", () => Mover(1)));
            panel.Children.Add(Boton("Horario", () => Reordenar(campos.OrderByDescending(Gantry).ThenBy(b => b.Id))));
            panel.Children.Add(Boton("Antihorario", () => Reordenar(campos.OrderBy(Gantry).ThenBy(b => b.Id))));
            var aceptar = Boton("Aceptar", () => { DialogResult = true; });
            aceptar.FontWeight = FontWeights.Bold;
            panel.Children.Add(aceptar);
            Content = panel;
        }

        static double Gantry(Beam b)
        {
            return crearPPF.IECaVarian(b.ControlPoints.First().GantryAngle, crearPPF.EquipoEsIEC(b));
        }

        static Button Boton(string texto, System.Action accion)
        {
            var b = new Button { Content = texto, Margin = new Thickness(0, 4, 0, 0) };
            b.Click += (s, e) => accion();
            return b;
        }

        void Mover(int delta)
        {
            int i = lista.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= campos.Count) return;
            campos.Move(i, j);
            lista.SelectedIndex = j;
        }

        void Reordenar(IEnumerable<Beam> nuevo)
        {
            var l = nuevo.ToList();
            campos.Clear();
            foreach (var b in l) campos.Add(b);
        }
    }
}
