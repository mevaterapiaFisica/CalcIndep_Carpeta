using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CalcIndep.Core;
using VMS.TPS.Common.Model.API;

namespace CalcIndep.Plugin
{
    // Esqueleto de la ventana: datos del plan, técnica detectada (editable) y flujo propuesto.
    // ponytail: armada en código, sin XAML, para no depender de resources BAML dentro de Eclipse; pasar a XAML si la carga real lo permite.
    public class Ventana : Window
    {
        readonly Patient paciente;
        readonly PlanSetup plan;
        readonly PlanInfo info;
        readonly Equipo equipo;
        readonly bool enSuma; // el plan se abrió desde una suma: DICOM va en subcarpeta por plan
        readonly ComboBox cbTecnica = new ComboBox { Margin = new Thickness(0, 4, 0, 4) };
        readonly CheckBox chkLuna = new CheckBox { Content = "Enviar a Luna (SGRT)", Margin = new Thickness(0, 2, 0, 2) };
        readonly CheckBox chkIgrt = new CheckBox { Content = "IGRT (selección manual)", Margin = new Thickness(0, 2, 0, 2) };
        readonly DataGrid grilla = new DataGrid { AutoGenerateColumns = true, IsReadOnly = true, Margin = new Thickness(0, 6, 0, 6) };

        readonly TextBox txtChequeos = new TextBox { IsReadOnly = true, Height = 110, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        public Ventana(Patient paciente, PlanSetup plan, bool enSuma = false)
        {
            this.enSuma = enSuma;
            this.paciente = paciente;
            this.plan = plan;
            info = LectorPlan.Leer(plan);
            equipo = Equipos.Buscar(info.EquipoId);
            Title = "Armado de carpeta (versión nueva)" + (enSuma ? " - plan de una suma" : "");
            Width = 640; Height = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock { Text = $"{paciente.LastName}, {paciente.FirstName}  ({paciente.Id})", FontWeight = FontWeights.Bold });
            panel.Children.Add(new TextBlock { Text = $"Plan {info.PlanId} · estado {info.Estado} · {info.CamposTratamiento} campos" });
            panel.Children.Add(new TextBlock { Text = equipo != null ? $"Equipo {equipo.Nombre} ({equipo.Centro})" : $"Equipo '{info.EquipoId}' no está en la tabla de equipos" });

            var ci = LectorPlan.CandidatosCI(plan);
            panel.Children.Add(new TextBlock { Text = "Plan CI en el curso: " + (ci.Count == 0 ? "ninguno" : string.Join(", ", ci.Select(p => p.Id))) });

            cbTecnica.ItemsSource = Enum.GetValues(typeof(Tecnica));
            cbTecnica.SelectedItem = DetectorTecnica.Detectar(info);
            cbTecnica.SelectionChanged += (s, e) => Refrescar();
            panel.Children.Add(new TextBlock { Text = "Técnica (detectada, editable):", Margin = new Thickness(0, 8, 0, 0) });
            panel.Children.Add(cbTecnica);

            if (equipo != null && equipo.Luna) { chkLuna.Click += (s, e) => Refrescar(); panel.Children.Add(chkLuna); }
            if (equipo != null && equipo.Igrt) { chkIgrt.Click += (s, e) => Refrescar(); panel.Children.Add(chkIgrt); }

            panel.Children.Add(grilla);
            panel.Children.Add(new TextBlock { Text = "Chequeos:", FontWeight = FontWeights.Bold });
            try { txtChequeos.Text = CalcIndep_Carpeta.Chequeos.chequeos(plan, false).Trim(); }
            catch (Exception ex) { txtChequeos.Text = "Error en chequeos: " + ex; }
            if (txtChequeos.Text.Length == 0) txtChequeos.Text = "Sin observaciones.";
            panel.Children.Add(txtChequeos);
            btnPpf = new Button { Content = "Generar PPF...", Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnPpf.Click += (s, e) => GenerarPpf();
            panel.Children.Add(btnPpf);
            btnCorr = new Button { Content = "Corrimientos...", Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnCorr.Click += (s, e) => EtapaCorrimientos.Ejecutar(paciente, plan, this);
            panel.Children.Add(btnCorr);
            btnCi = new Button { Content = "Cálculo independiente...", Width = 150, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnCi.Click += (s, e) => EtapaCI.Ejecutar(paciente, plan, this);
            panel.Children.Add(btnCi);
            btnInforme = new Button { Content = "Informe...", Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnInforme.Click += (s, e) => EtapaInforme.Ejecutar(paciente, plan, (Tecnica)cbTecnica.SelectedItem, this);
            panel.Children.Add(btnInforme);
            btnImg = new Button { Content = "Guardar imágenes...", Width = 150, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnImg.Click += (s, e) => EtapaImagenes.Ejecutar(paciente, plan, this, PedirOrden);
            panel.Children.Add(btnImg);
            btnDicom = new Button { Content = "DICOM...", Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            btnDicom.Click += (s, e) => EtapaDicom.Ejecutar(paciente, plan, this, enSuma);
            panel.Children.Add(btnDicom);
            var cerrar = new Button { Content = "Cerrar", Width = 90, HorizontalAlignment = HorizontalAlignment.Right };
            cerrar.Click += (s, e) => Close();
            panel.Children.Add(cerrar);
            Content = panel;
            Refrescar();
        }

        Button btnPpf, btnCorr, btnCi, btnInforme, btnImg, btnDicom;

        void Refrescar()
        {
            var t = (Tecnica)cbTecnica.SelectedItem;
            var flujo = Flujo.Proponer(t, equipo, info.Estado, DetectorTecnica.EsMama(info),
                chkLuna.IsChecked == true, chkIgrt.IsChecked == true);
            grilla.ItemsSource = flujo;
            if (btnCorr != null) btnCorr.IsEnabled = flujo.Single(e => e.Etapa == Etapa.Corrimientos).Modo != Modo.NoAplica && flujo.Single(e => e.Etapa == Etapa.Corrimientos).Habilitada;
            if (btnCi != null) { var ci = flujo.Single(e => e.Etapa == Etapa.CalculoIndep); btnCi.IsEnabled = ci.Modo != Modo.NoAplica && ci.Habilitada; }
            if (btnInforme != null) { var inf = flujo.Single(e => e.Etapa == Etapa.Informe); btnInforme.IsEnabled = inf.Modo != Modo.NoAplica && inf.Habilitada; }
            if (btnImg != null) { var im = flujo.Single(e => e.Etapa == Etapa.Imagenes); btnImg.IsEnabled = im.Modo != Modo.NoAplica && im.Habilitada; }
            if (btnDicom != null) { var dc = flujo.Single(e => e.Etapa == Etapa.Dicom); btnDicom.IsEnabled = dc.Modo != Modo.NoAplica && dc.Habilitada; }
            if (btnPpf != null) btnPpf.IsEnabled = flujo.Single(e => e.Etapa == Etapa.Ppf).Habilitada && equipo != null;
        }

        // orden de tratamiento de los campos: se pide una sola vez y lo usan PPF e imágenes
        List<Beam> ordenCampos;
        List<Beam> PedirOrden()
        {
            if (ordenCampos == null)
            {
                var o = new OrdenCamposVentana(plan) { Owner = this };
                if (o.ShowDialog() != true) return null;
                ordenCampos = o.Orden;
            }
            return ordenCampos;
        }

        void GenerarPpf()
        {
            try
            {
                var orden = PedirOrden();
                if (orden == null) return;
                string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id,
                    plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                string archivo = Path.Combine(carpeta, paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id + ".PPF");
                File.WriteAllLines(archivo, CalcIndep_Carpeta.crearPPF.ppfCompleto(paciente, plan, orden));
                MessageBox.Show("Se creó el archivo PPF:\n" + archivo, Title);
            }
            catch (Exception ex) { MessageBox.Show("No se pudo crear el PPF:\n" + ex, Title); }
        }
    }
}
