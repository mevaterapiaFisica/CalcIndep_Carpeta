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
    // Ventana única: sirve igual para un plan o para los planes de una suma.
    // Flujo: se acepta la técnica (autodetectada, editable) -> corren las etapas automáticas -> las guiadas quedan
    // esperando ("Completar"); cada etapa hecha se pinta de verde.
    // ponytail: armada en código, sin XAML, para no depender de resources BAML dentro de Eclipse.
    public class VentanaPrincipal : Window
    {
        enum Est { Pendiente, Hecha, Falla }

        class Fila
        {
            public Etapa Etapa; public string Nombre; public Modo Modo; public string Nota; public Func<bool> Correr;
        }

        readonly Patient paciente;
        readonly List<PlanSetup> planes;
        readonly PlanSum suma;                 // null si se abrió un plan suelto
        readonly bool esSuma;
        readonly List<PlanInfo> infos;
        readonly Equipo equipo;
        readonly ComboBox cbTecnica = new ComboBox { MinWidth = 220, Margin = new Thickness(0, 0, 10, 0) };
        readonly CheckBox chkLuna = new CheckBox { Content = "Enviar a Luna (SGRT)", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly CheckBox chkIgrt = new CheckBox { Content = "IGRT (selección manual)", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Button btnAceptar = new Button { Content = "Aceptar flujo y arrancar", Padding = new Thickness(14, 6, 14, 6), FontWeight = FontWeights.Bold };
        readonly Button btnCambiar = new Button { Content = "Cambiar técnica", Padding = new Thickness(10, 6, 10, 6), Visibility = Visibility.Collapsed };
        readonly StackPanel lista = new StackPanel();
        readonly TextBlock progreso = new TextBlock { Margin = new Thickness(0, 10, 0, 4), FontWeight = FontWeights.Bold };
        readonly TextBox txtChequeos = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 120 };
        readonly Dictionary<Etapa, Est> estado = new Dictionary<Etapa, Est>();
        readonly Dictionary<string, List<Beam>> ordenes = new Dictionary<string, List<Beam>>();
        bool confirmado;
        bool ocupado;

        static readonly Brush Verde = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
        static readonly Brush VerdeClaro = new SolidColorBrush(Color.FromRgb(0xE3, 0xF5, 0xE8));
        static readonly Brush Ambar = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
        static readonly Brush AmbarClaro = new SolidColorBrush(Color.FromRgb(0xFD, 0xEC, 0xC8));
        static readonly Brush Gris = new SolidColorBrush(Color.FromRgb(0x7D, 0x8E, 0x90));

        // Punto de entrada: verifica la aprobación de TODOS los planes antes de abrir; si no, avisa y no abre.
        public static void Abrir(Patient paciente, List<PlanSetup> planes, PlanSum suma)
        {
            var malos = planes.Where(p => { string s = p.ApprovalStatus.ToString(); return s != "PlanningApproved" && s != "TreatmentApproved"; }).ToList();
            if (malos.Count > 0)
            {
                MessageBox.Show("El programa solo corre con planes en estado PlanningApproved o TreatmentApproved.\n\nNo cumplen:\n" +
                    string.Join("\n", malos.Select(p => p.Id + ": " + p.ApprovalStatus)), "Armado de carpeta");
                return;
            }
            new VentanaPrincipal(paciente, planes, suma).ShowDialog();
        }

        VentanaPrincipal(Patient paciente, List<PlanSetup> planes, PlanSum suma)
        {
            this.paciente = paciente; this.planes = planes; this.suma = suma;
            esSuma = suma != null;
            infos = planes.Select(LectorPlan.Leer).ToList();
            equipo = Equipos.Buscar(infos[0].EquipoId);
            Title = "Armado de carpeta" + (esSuma ? " - suma " + suma.Id : " - " + planes[0].Id);
            Width = 720; Height = 780;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var raiz = new DockPanel { Margin = new Thickness(14) };
            var datos = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            datos.Children.Add(new TextBlock { Text = paciente.LastName + ", " + paciente.FirstName + "  (" + paciente.Id + ")", FontSize = 16, FontWeight = FontWeights.Bold });
            datos.Children.Add(new TextBlock { Text = esSuma
                ? "Suma " + suma.Id + ": " + string.Join(", ", planes.Select(p => p.Id))
                : "Plan " + infos[0].PlanId + " · " + infos[0].CamposTratamiento + " campos" });
            datos.Children.Add(new TextBlock { Text = equipo != null ? "Equipo " + equipo.Nombre + " (" + equipo.Centro + ") · " + planes[0].ApprovalStatus : "Equipo '" + infos[0].EquipoId + "' no está en la tabla de equipos" });
            if (!esSuma)
            {
                var ci = LectorPlan.CandidatosCI(planes[0]);
                datos.Children.Add(new TextBlock { Text = "Plan CI en el curso: " + (ci.Count == 0 ? "ninguno" : string.Join(", ", ci.Select(p => p.Id))) });
            }
            DockPanel.SetDock(datos, Dock.Top); raiz.Children.Add(datos);

            var tec = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            tec.Children.Add(new TextBlock { Text = "Técnica detectada (editable):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            cbTecnica.ItemsSource = Enum.GetValues(typeof(Tecnica));
            cbTecnica.SelectedItem = DetectorTecnica.Detectar(infos[0]);
            cbTecnica.SelectionChanged += (s, e) => Refrescar();
            tec.Children.Add(cbTecnica);
            if (equipo != null && equipo.Luna) { chkLuna.Click += (s, e) => Refrescar(); tec.Children.Add(chkLuna); }
            if (equipo != null && equipo.Igrt) { chkIgrt.Click += (s, e) => Refrescar(); tec.Children.Add(chkIgrt); }
            btnAceptar.Click += (s, e) => Aceptar();
            btnCambiar.Click += (s, e) => CambiarTecnica();
            tec.Children.Add(btnAceptar); tec.Children.Add(btnCambiar);
            DockPanel.SetDock(tec, Dock.Top); raiz.Children.Add(tec);

            DockPanel.SetDock(progreso, Dock.Top); raiz.Children.Add(progreso);

            var pie = new StackPanel();
            pie.Children.Add(new TextBlock { Text = "Chequeos:", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 2) });
            pie.Children.Add(txtChequeos);
            var cerrar = new Button { Content = "Cerrar", Width = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            cerrar.Click += (s, e) => Close();
            pie.Children.Add(cerrar);
            DockPanel.SetDock(pie, Dock.Bottom); raiz.Children.Add(pie);

            raiz.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = raiz;
            Refrescar();
        }

        Tecnica Tec { get { return (Tecnica)cbTecnica.SelectedItem; } }

        List<Fila> Filas()
        {
            var flujo = Flujo.Proponer(Tec, equipo, infos[0].Estado, DetectorTecnica.EsMama(infos[0]), chkLuna.IsChecked == true, chkIgrt.IsChecked == true);
            var r = new List<Fila>();
            Action<Etapa, string, Func<bool>> add = (et, nombre, correr) =>
            {
                var f = flujo.Single(x => x.Etapa == et);
                if (f.Modo == Modo.NoAplica) return;
                r.Add(new Fila { Etapa = et, Nombre = nombre, Modo = f.Modo, Nota = f.Nota, Correr = correr });
            };
            add(Etapa.Chequeos, "Chequeos", Chequeos);
            add(Etapa.Corrimientos, "Corrimientos", () => PorPlan(p => EtapaCorrimientos.Ejecutar(paciente, p, this)));
            add(Etapa.Ppf, "PPF", GenerarPpf);
            add(Etapa.Imagenes, "DRR e imágenes", () => PorPlan(p => EtapaImagenes.Ejecutar(paciente, p, this, () => Orden(p))));
            add(Etapa.CalculoIndep, "Cálculo independiente", () => PorPlan(p => EtapaCI.Ejecutar(paciente, p, this)));
            add(Etapa.Informe, "Informe", Informe);
            add(Etapa.Dicom, "Mover DICOM", () => PorPlan(p => EtapaDicom.Ejecutar(paciente, p, this, esSuma)));
            return r;
        }

        // ---- UI ----
        void Refrescar()
        {
            var filas = Filas();
            lista.Children.Clear();
            int hechas = 0, total = 0;
            foreach (var f in filas)
            {
                Est e; if (!estado.TryGetValue(f.Etapa, out e)) e = Est.Pendiente;
                bool manual = f.Modo == Modo.Manual;
                if (!manual) { total++; if (e == Est.Hecha) hechas++; }
                lista.Children.Add(CrearFila(f, e, manual));
            }
            progreso.Text = "Tareas: " + hechas + " de " + total + (confirmado ? "" : " (sin arrancar)");
            cbTecnica.IsEnabled = !confirmado;
            chkLuna.IsEnabled = chkIgrt.IsEnabled = !confirmado;
            btnAceptar.Visibility = confirmado ? Visibility.Collapsed : Visibility.Visible;
            btnCambiar.Visibility = confirmado ? Visibility.Visible : Visibility.Collapsed;
        }

        UIElement CrearFila(Fila f, Est e, bool manual)
        {
            bool hecha = e == Est.Hecha;
            Brush punto = hecha ? Verde : (confirmado && !manual ? Ambar : Gris);
            string tag = manual ? "Manual" : hecha ? "Hecha" : !confirmado ? "Pendiente" : f.Modo == Modo.Auto ? (e == Est.Falla ? "Sin completar" : "En espera") : "Espera tus datos";
            var g = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = hecha ? Verde : Brushes.White, BorderBrush = punto, BorderThickness = new Thickness(2),
                Child = new TextBlock { Text = hecha ? "✓" : "", Foreground = Brushes.White, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            g.Children.Add(dot);

            var nombre = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nombre.Children.Add(new TextBlock { Text = f.Nombre, FontWeight = FontWeights.SemiBold });
            string sub = (f.Modo == Modo.Auto ? "automática" : f.Modo == Modo.Guiado ? "guiada" : "manual") + (string.IsNullOrEmpty(f.Nota) ? "" : " · " + f.Nota);
            nombre.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = Gris });
            Grid.SetColumn(nombre, 1); g.Children.Add(nombre);

            var etiqueta = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = hecha ? VerdeClaro : (confirmado && !manual ? AmbarClaro : Brushes.Transparent),
                Child = new TextBlock { Text = tag, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = hecha ? Verde : (confirmado && !manual ? Ambar : Gris) } };
            Grid.SetColumn(etiqueta, 2); g.Children.Add(etiqueta);

            if (confirmado && !manual)
            {
                var b = new Button { Content = hecha ? "Repetir" : f.Modo == Modo.Guiado ? "Completar" : "Reintentar", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 4, 0), IsEnabled = !ocupado };
                b.Click += (s, ev) => Correr(f);
                Grid.SetColumn(b, 3); g.Children.Add(b);
            }
            return new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xE6, 0xE6)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 4, 6), Child = g };
        }

        void Aceptar()
        {
            if (equipo == null) { MessageBox.Show(this, "El equipo '" + infos[0].EquipoId + "' no está en la tabla de equipos.", Title); return; }
            confirmado = true; estado.Clear();
            // el orden de campos se pide una sola vez (por plan) y lo usan PPF, imágenes y posicionamiento
            foreach (var p in planes)
                if (Orden(p) == null) { confirmado = false; ordenes.Clear(); Refrescar(); return; }
            Refrescar();
            foreach (var f in Filas().Where(x => x.Modo == Modo.Auto))
            {
                if (!Correr(f)) { /* queda "Sin completar": se reintenta con el botón */ }
            }
        }

        void CambiarTecnica()
        {
            if (estado.Count > 0 && MessageBox.Show(this, "Se pierde el estado de las tareas hechas. ¿Cambiar la técnica?", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            confirmado = false; estado.Clear(); Refrescar();
        }

        bool Correr(Fila f)
        {
            if (ocupado) return false;
            ocupado = true;
            bool ok = false;
            try { ok = f.Correr(); }
            catch (Exception ex) { MessageBox.Show(this, f.Nombre + ":\n" + ex, Title); }
            finally { ocupado = false; }
            estado[f.Etapa] = ok ? Est.Hecha : Est.Falla;
            Refrescar();
            return ok;
        }

        // ---- etapas ----
        // corre la etapa en cada plan; hecha solo si todos terminaron bien
        bool PorPlan(Func<PlanSetup, bool> accion)
        {
            foreach (var p in planes) if (!accion(p)) return false;
            return true;
        }

        bool Chequeos()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in planes)
            {
                string t;
                try { t = CalcIndep_Carpeta.Chequeos.chequeos(p, esSuma).Trim(); }
                catch (Exception ex) { t = "Error en chequeos: " + ex; }
                if (esSuma) sb.AppendLine("== " + p.Id + " ==");
                sb.AppendLine(t.Length == 0 ? "Sin observaciones." : t);
            }
            txtChequeos.Text = sb.ToString().Trim();
            return true;
        }

        bool Informe()
        {
            if (!esSuma) return EtapaInforme.Ejecutar(paciente, planes[0], Tec, this);
            var r = MessageBox.Show(this, "¿Informe de la suma?\n\nSí: un informe de la suma.\nNo: un informe por plan.", Title, MessageBoxButton.YesNoCancel);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return EtapaInforme.Ejecutar(paciente, suma, Tec, this);
            return PorPlan(p => EtapaInforme.Ejecutar(paciente, p, Tec, this));
        }

        // orden de tratamiento de los campos (ESAPI solo da el de creación): una vez por plan
        List<Beam> Orden(PlanSetup plan)
        {
            List<Beam> o;
            if (ordenes.TryGetValue(plan.Id, out o)) return o;
            var campos = plan.Beams.Where(b => !b.IsSetupField).ToList();
            if (campos.Count > 1)
            {
                var v = new OrdenCamposVentana(plan) { Owner = this };
                if (v.ShowDialog() != true) return null;
                campos = v.Orden;
            }
            ordenes[plan.Id] = campos;
            return campos;
        }

        bool GenerarPpf()
        {
            var hechos = new List<string>();
            try
            {
                foreach (var plan in planes)
                {
                    string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id,
                        plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                    string archivo = Path.Combine(carpeta, paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id + ".PPF");
                    File.WriteAllLines(archivo, CalcIndep_Carpeta.crearPPF.ppfCompleto(paciente, plan, Orden(plan)));
                    hechos.Add(archivo);
                }
                MessageBox.Show(this, "Se creó el archivo PPF:\n" + string.Join("\n", hechos), Title);
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, "No se pudo crear el PPF:\n" + ex, Title); return false; }
        }
    }
}
