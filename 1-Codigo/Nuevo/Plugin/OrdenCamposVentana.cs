using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CalcIndep_Carpeta;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Orden de campos del PPF (equivale a OrdenCampos.cs del programa actual), como panel embebido en la ventana principal.
    public class OrdenCamposPanel : StackPanel
    {
        readonly ListBox lista = new ListBox { Height = 200, DisplayMemberPath = "Id" };
        readonly ObservableCollection<Beam> campos;

        public List<Beam> Orden { get { return campos.ToList(); } }

        public OrdenCamposPanel(PlanSetup plan)
        {
            campos = new ObservableCollection<Beam>(plan.Beams.Where(b => !b.IsSetupField));
            lista.ItemsSource = campos;
            var fila = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            Children.Add(lista);
            fila.Children.Add(Boton("Subir", () => Mover(-1)));
            fila.Children.Add(Boton("Bajar", () => Mover(1)));
            fila.Children.Add(Boton("Horario", () => Reordenar(campos.OrderByDescending(Gantry).ThenBy(b => b.Id))));
            fila.Children.Add(Boton("Antihorario", () => Reordenar(campos.OrderBy(Gantry).ThenBy(b => b.Id))));
            Children.Add(fila);
        }

        static double Gantry(Beam b)
        {
            return crearPPF.IECaVarian(b.ControlPoints.First().GantryAngle, crearPPF.EquipoEsIEC(b));
        }

        static Button Boton(string texto, System.Action accion)
        {
            var b = new Button { Content = texto, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(8, 3, 8, 3) };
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
