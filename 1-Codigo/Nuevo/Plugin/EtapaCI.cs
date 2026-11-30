using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Cálculo independiente de fotones 3DC sobre el plan CI: un renglón por campo, punto de referencia elegible.
    // Cálculo en Core.CIFotones (validado contra el set de referencia). Salida: _CI.txt en la carpeta del plan CI.
    // Pendiente: informe PDF/impresión del CI (hoy lo hace el programa actual).
    public class EtapaCI : Window
    {
        class Fila
        {
            public Beam Campo;
            public ComboBox Punto = new ComboBox { Width = 130, Margin = new Thickness(2) };
            public TextBlock Indep = new TextBlock(), Rel = new TextBlock(), Abs = new TextBlock(), Nota = new TextBlock();
            public double? SesgoRel, SesgoAbs, UmIndep;
        }

        readonly Patient paciente;
        readonly PlanSetup plan;
        readonly List<Fila> filas = new List<Fila>();
        readonly Button guardar = new Button { Content = "Guardar _CI.txt", Width = 120, Margin = new Thickness(0, 8, 8, 0), IsEnabled = false };

        public static void Ejecutar(Patient paciente, PlanSetup clinico, Window owner)
        {
            var candidatos = clinico.Id.Contains("CI") ? new List<PlanSetup> { clinico } : LectorPlan.CandidatosCI(clinico);
            if (candidatos.Count == 0) { MessageBox.Show(owner, "No hay un plan CI en el curso (ID con \"CI\" y los mismos campos).", "Cálculo independiente"); return; }
            PlanSetup ci = candidatos[0];
            if (candidatos.Count > 1)
            {
                var elegido = new Window { Title = "Plan CI", Width = 300, SizeToContent = SizeToContent.Height, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var lista = new ListBox { ItemsSource = candidatos.Select(p => p.Id).ToList(), SelectedIndex = 0, Margin = new Thickness(8) };
                var ok = new Button { Content = "Aceptar", Margin = new Thickness(8) };
                ok.Click += (s, e) => elegido.DialogResult = true;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "Hay más de un plan CI. Elegir:", Margin = new Thickness(8, 8, 8, 0) });
                sp.Children.Add(lista); sp.Children.Add(ok);
                elegido.Content = sp;
                if (elegido.ShowDialog() != true) return;
                ci = candidatos[lista.SelectedIndex];
            }
            new EtapaCI(paciente, ci) { Owner = owner }.ShowDialog();
        }

        EtapaCI(Patient paciente, PlanSetup plan)
        {
            this.paciente = paciente; this.plan = plan;
            Title = "Cálculo independiente - " + plan.Id;
            Width = 760; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var grid = new Grid { Margin = new Thickness(12) };
            string[] cab = { "Campo", "Energía", "UM Eclipse", "Punto de referencia", "UM indep", "Sesgo %", "Sesgo cGy", "" };
            for (int c = 0; c < cab.Length; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var t = new TextBlock { Text = cab[c], FontWeight = FontWeights.Bold, Margin = new Thickness(4) };
                Grid.SetColumn(t, c); grid.Children.Add(t);
            }
            grid.RowDefinitions.Add(new RowDefinition());
            foreach (var b in plan.Beams.Where(b => !b.IsSetupField))
            {
                var f = new Fila { Campo = b };
                filas.Add(f);
                grid.RowDefinitions.Add(new RowDefinition());
                int r = filas.Count;
                bool fotones = b.EnergyModeDisplayName.Contains("X") && b.Technique.Id == "STATIC";
                Poner(grid, new TextBlock { Text = b.Id, Margin = new Thickness(4) }, r, 0);
                Poner(grid, new TextBlock { Text = b.EnergyModeDisplayName, Margin = new Thickness(4) }, r, 1);
                Poner(grid, new TextBlock { Text = b.Meterset.Value.ToString("0.00"), Margin = new Thickness(4) }, r, 2);
                Poner(grid, f.Punto, r, 3);
                foreach (var t in new[] { f.Indep, f.Rel, f.Abs, f.Nota }) t.Margin = new Thickness(4);
                Poner(grid, f.Indep, r, 4); Poner(grid, f.Rel, r, 5); Poner(grid, f.Abs, r, 6); Poner(grid, f.Nota, r, 7);
                if (!fotones)
                {
                    f.Punto.IsEnabled = false;
                    f.Nota.Text = b.EnergyModeDisplayName.Contains("X") ? "no es 3DC estático: sin CI" : "electrones: CI externo";
                    continue;
                }
                var puntos = b.FieldReferencePoints.Where(p => !double.IsNaN(p.RefPointLocation.x)).ToList();
                f.Punto.ItemsSource = puntos;
                f.Punto.DisplayMemberPath = "ReferencePoint";
                f.Punto.SelectedItem = puntos.FirstOrDefault(p => p.IsPrimaryReferencePoint) ?? puntos.FirstOrDefault();
                f.Punto.SelectionChanged += (s, e) => { Calcular(f); Actualizar(); };
                if (puntos.Count == 0) f.Nota.Text = "sin punto con posición física";
                else Calcular(f);
            }
            var panel = new StackPanel();
            panel.Children.Add(grid);
            var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 12, 12) };
            guardar.Click += (s, e) => Guardar();
            botones.Children.Add(guardar);
            var cerrar = new Button { Content = "Cerrar", Width = 90, Margin = new Thickness(0, 8, 0, 0) };
            cerrar.Click += (s, e) => Close();
            botones.Children.Add(cerrar);
            panel.Children.Add(botones);
            Content = panel;
            Actualizar();
        }

        static void Poner(Grid g, UIElement e, int fila, int col) { Grid.SetRow(e, fila); Grid.SetColumn(e, col); g.Children.Add(e); }

        void Calcular(Fila f)
        {
            f.UmIndep = f.SesgoRel = f.SesgoAbs = null;
            f.Indep.Text = f.Rel.Text = f.Abs.Text = f.Nota.Text = "";
            var p = f.Punto.SelectedItem as FieldReferencePoint;
            if (p == null) return;
            try
            {
                var b = f.Campo;
                var haz = CalcIndep_Carpeta.Haz.seleccionarHaz(b);
                if (haz == null) { f.Nota.Text = "sin datos del haz en Haces.csv"; return; }
                var cp = b.ControlPoints;
                var cunia = b.Wedges.FirstOrDefault();
                var e = new CIFotonesEntrada
                {
                    Energia = b.EnergyModeDisplayName,
                    Orientacion = plan.TreatmentOrientation.ToString(),
                    Iso = new[] { b.IsocenterPosition.x, b.IsocenterPosition.y, b.IsocenterPosition.z },
                    RefPos = new[] { p.RefPointLocation.x, p.RefPointLocation.y, p.RefPointLocation.z },
                    Gantry = cp[0].GantryAngle, Colimador = cp[0].CollimatorAngle, Camilla = cp[0].PatientSupportAngle,
                    Dmax = haz.Dmax, TrMLC = haz.tr_MLC, Tpr2010 = haz.TPR_20_10, Dose = haz.Dose,
                    Wed = p.EffectiveDepth, Dfp = p.SSD, DosisCampo = p.FieldDose.Dose,
                    JX1 = cp[0].JawPositions.X1, JX2 = cp[0].JawPositions.X2, JY1 = cp[0].JawPositions.Y1, JY2 = cp[0].JawPositions.Y2,
                    PesoMeterset = cp.Select(c => c.MetersetWeight).ToArray(),
                    Laminas = cp.Select(c => c.LeafPositions).ToList(),
                    CuniaAngulo = cunia != null ? (double?)cunia.WedgeAngle : null,
                    CuniaDireccion = cunia != null ? cunia.Direction : 0
                };
                double x, z, borde;
                double um = CIFotones.Calcular(e, out x, out z, out borde);
                if (double.IsNaN(um) || double.IsInfinity(um)) { f.Nota.Text = "resultado no numérico"; return; }
                double eclipse = b.Meterset.Value;
                f.UmIndep = um; f.SesgoAbs = eclipse - um; f.SesgoRel = 100 * (eclipse - um) / eclipse;
                f.Indep.Text = um.ToString("0.00");
                f.Rel.Text = f.SesgoRel.Value.ToString("0.00");
                f.Abs.Text = f.SesgoAbs.Value.ToString("0.00");
                var color = CIFotones.Clasificar(f.SesgoRel.Value, f.SesgoAbs.Value);
                var pincel = color == Semaforo.Verde ? Brushes.Green : color == Semaforo.Amarillo ? Brushes.DarkGoldenrod : Brushes.Red;
                f.Rel.Foreground = f.Abs.Foreground = pincel;
                if (borde <= 3)
                {
                    f.Nota.Text = borde == 0 ? "punto en el borde del campo: resultado poco confiable" : "punto a " + borde + " mm del borde: poco confiable";
                    f.Nota.Foreground = Brushes.Red;
                }
            }
            catch (Exception ex) { f.Nota.Text = ex.Message; }
        }

        // Se puede guardar cuando todos los campos de fotones tienen resultado.
        void Actualizar()
        {
            var calculables = filas.Where(f => f.Punto.IsEnabled).ToList();
            guardar.IsEnabled = calculables.Count > 0 && calculables.All(f => f.SesgoRel.HasValue);
        }

        void Guardar()
        {
            try
            {
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id,
                    plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                string archivo = Path.Combine(carpeta, paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id + "_CI.txt");
                // mismo formato que el programa actual: campo;sesgo%;sesgo cGy (redondeados a 0.1, separador decimal de la cultura actual)
                File.WriteAllLines(archivo, filas.Where(f => f.SesgoRel.HasValue)
                    .Select(f => f.Campo.Id + ";" + Math.Round(f.SesgoRel.Value, 1) + ";" + Math.Round(f.SesgoAbs.Value, 1)));
                MessageBox.Show(this, "Se guardó:\n" + archivo, Title);
            }
            catch (Exception ex) { MessageBox.Show(this, "No se pudo guardar:\n" + ex, Title); }
        }
    }
}
