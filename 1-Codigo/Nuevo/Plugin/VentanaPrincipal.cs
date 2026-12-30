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
    // Flujo: chequeos visibles al abrir -> se acepta la técnica (autodetectada, editable) -> corren las etapas automáticas ->
    // las guiadas y el orden de campos esperan que el usuario las pida; cada etapa hecha se pinta de verde.
    // En modo manual no corre nada solo: el usuario ejecuta las tareas que quiera (PPF, DRR y posicionamiento igual piden el orden).
    // ponytail: armada en código, sin XAML, para no depender de resources BAML dentro de Eclipse.
    public class VentanaPrincipal : Window
    {
        enum Est { Pendiente, Hecha, Falla }

        class Fila
        {
            public string Clave, Nombre, Nota, Desc; public Modo Modo; public Func<bool> Correr; public bool Opc;   // Opc: opcional, no cuenta en el progreso
        }

        const string Orden_ = "Orden";

        readonly Patient paciente;
        readonly List<PlanSetup> planes;
        readonly PlanSum suma;                 // null si se abrió un plan suelto
        readonly bool esSuma;
        readonly List<PlanInfo> infos;
        readonly Equipo equipo;
        readonly ComboBox cbTecnica = new ComboBox { MinWidth = 200, Margin = new Thickness(0, 0, 10, 0) };
        readonly CheckBox chkLuna = new CheckBox { Content = "Enviar a Luna (SGRT)", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly CheckBox chkIgrt = new CheckBox { Content = "IGRT (selección manual)", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Button btnAceptar = new Button { Content = "Iniciar automático", Padding = new Thickness(14, 6, 14, 6), FontWeight = FontWeights.Bold };
        readonly Button btnManual = new Button { Content = "Iniciar manual", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(6, 0, 0, 0) };
        readonly Button btnCambiar = new Button { Content = "Cambiar técnica", Padding = new Thickness(10, 6, 10, 6), Visibility = Visibility.Collapsed };
        readonly StackPanel lista = new StackPanel();
        readonly StackPanel detalle = new StackPanel();
        readonly TextBlock progreso = new TextBlock { Margin = new Thickness(0, 10, 0, 4), FontWeight = FontWeights.Bold };
        readonly Dictionary<string, Est> estado = new Dictionary<string, Est>();
        readonly HashSet<string> agregadas = new HashSet<string>();     // tareas "No aplica" que el usuario pidió sumar
        readonly Dictionary<string, OrdenCamposPanel> paneles = new Dictionary<string, OrdenCamposPanel>();
        readonly Dictionary<string, List<Beam>> ordenes = new Dictionary<string, List<Beam>>();
        readonly StackPanel editorOrden = new StackPanel();
        TabControl tabsOrden = new TabControl();
        string seleccion;
        bool confirmado;
        bool manual;                           // paso a paso: nada corre solo, cada tarea la pide el usuario
        bool ocupado;

        // velo que atenúa la ventana principal mientras hay una secundaria abierta (cuenta de ventanas, por si se anidan)
        readonly Border velo = new Border { Background = new SolidColorBrush(Color.FromArgb(0x66, 0x1C, 0x2B, 0x2D)), Visibility = Visibility.Collapsed };
        int secundarias;
        internal void Atenuar(bool on)
        {
            secundarias = Math.Max(0, secundarias + (on ? 1 : -1));
            velo.Visibility = secundarias > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static Brush Rgb(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
        static readonly Brush Verde = Rgb(0x16, 0xA3, 0x4A);
        static readonly Brush VerdeClaro = Rgb(0xE3, 0xF5, 0xE8);
        static readonly Brush Ambar = Rgb(0xD9, 0x77, 0x06);
        static readonly Brush AmbarClaro = Rgb(0xFD, 0xEC, 0xC8);
        static readonly Brush Gris = Rgb(0x7D, 0x8E, 0x90);
        static readonly Brush Borde = Rgb(0xDD, 0xE6, 0xE6);

        // Punto de entrada: verifica la aprobación de TODOS los planes antes de abrir; si no, avisa y no abre.
        public static void Abrir(Patient paciente, List<PlanSetup> planes, PlanSum suma)
        {
            var malos = planes.Where(p => { string s = p.ApprovalStatus.ToString(); return s != "PlanningApproved" && s != "TreatmentApproved"; }).ToList();
            if (malos.Count > 0)
            {
                Dialogos.Informar(null, "El programa solo corre con planes en estado PlanningApproved o TreatmentApproved.\n\nNo cumplen:\n" +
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
            Width = 1100; Height = 780;
            Estilo.Aplicar(this); Estilo.Primario(btnAceptar);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // ---- izquierda ----
            var izq = new DockPanel { Margin = new Thickness(14) };
            var datos = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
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
            DockPanel.SetDock(datos, Dock.Top); izq.Children.Add(datos);

            DockPanel.SetDock(BannerChequeos(), Dock.Top); izq.Children.Add(BannerChequeos_);

            var tec = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            tec.Children.Add(new TextBlock { Text = "Técnica detectada (editable):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            cbTecnica.ItemsSource = Enum.GetValues(typeof(Tecnica));
            cbTecnica.SelectedItem = DetectorTecnica.Detectar(infos[0]);
            cbTecnica.SelectionChanged += (s, e) => Refrescar();
            tec.Children.Add(cbTecnica);
            if (equipo != null && equipo.Luna) { chkLuna.Click += (s, e) => Refrescar(); tec.Children.Add(chkLuna); }
            if (equipo != null && equipo.Igrt) { chkIgrt.Click += (s, e) => Refrescar(); tec.Children.Add(chkIgrt); }
            btnAceptar.Click += (s, e) => Aceptar(false);
            btnManual.Click += (s, e) => Aceptar(true);
            btnCambiar.Click += (s, e) => CambiarTecnica();
            tec.Children.Add(btnAceptar); tec.Children.Add(btnManual); tec.Children.Add(btnCambiar);
            DockPanel.SetDock(tec, Dock.Top); izq.Children.Add(tec);

            DockPanel.SetDock(progreso, Dock.Top); izq.Children.Add(progreso);
            var cerrar = new Button { Content = "Cerrar", Width = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            cerrar.Click += (s, e) => Close();
            Closing += (s, e) => { if (ocupado) e.Cancel = true; };   // no se corta una tarea a medias (C-MOVE)
            DockPanel.SetDock(cerrar, Dock.Bottom); izq.Children.Add(cerrar);
            izq.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

            // ---- derecha: detalle de la tarea elegida ----
            foreach (var p in planes) paneles[p.Id] = new OrdenCamposPanel(p);
            var der = new Border { Background = Rgb(0xF7, 0xFA, 0xFA), BorderBrush = Borde, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(16),
                Child = new ScrollViewer { Content = detalle, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            g.Children.Add(izq);
            Grid.SetColumn(der, 1); g.Children.Add(der);
            var raiz = new Grid();
            raiz.Children.Add(g); raiz.Children.Add(velo);
            Content = raiz;
            Refrescar();
        }

        // ---- chequeos: se corren al abrir y quedan siempre a la vista; con observaciones, banner ámbar grande ----
        Border BannerChequeos_;
        bool hayObs;
        readonly CheckBox chkRevisados = new CheckBox { Content = "Evalué las observaciones de los chequeos (obligatorio para avanzar)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 0) };
        Border BannerChequeos()
        {
            var sb = new System.Text.StringBuilder();
            bool hay = false;
            // en una suma Chequeos.chequeos recibe la PlanSum y ya recorre las etapas (con el Id de cada una en el texto)
            string t;
            try { t = CalcIndep_Carpeta.Chequeos.chequeos(esSuma ? (PlanningItem)suma : planes[0], esSuma).Trim(); }
            catch (Exception ex) { t = "Error en chequeos: " + ex; }
            if (t.Length > 0) hay = true;
            sb.AppendLine(t.Length == 0 ? "Sin observaciones." : t);
            var cuerpo = new StackPanel();
            cuerpo.Children.Add(new TextBlock { Text = hay ? "⚠ Chequeos: hay observaciones, revisarlas antes de seguir" : "✓ Chequeos: sin observaciones",
                FontWeight = FontWeights.Bold, FontSize = hay ? 14 : 12, Foreground = hay ? Rgb(0x92, 0x40, 0x0E) : Verde });
            if (hay)
                cuerpo.Children.Add(new TextBox { Text = sb.ToString().Trim(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 170, Margin = new Thickness(0, 6, 0, 0),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.White, BorderThickness = new Thickness(0) });
            hayObs = hay;
            if (hay)
            {
                chkRevisados.Click += (s, e) => Refrescar();
                cuerpo.Children.Add(chkRevisados);
            }
            BannerChequeos_ = new Border { Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(hay ? 2 : 1),
                BorderBrush = hay ? Ambar : Verde, Background = hay ? AmbarClaro : VerdeClaro, Child = cuerpo };
            return BannerChequeos_;
        }

        Tecnica Tec { get { return (Tecnica)cbTecnica.SelectedItem; } }
        bool Hecha(string clave) { Est e; return estado.TryGetValue(clave, out e) && e == Est.Hecha; }
        static bool NecesitaOrden(string clave) { return clave == "Ppf" || clave == "Imagenes" || clave == "Posic"; }
        bool Bloqueada(Fila f) { return NecesitaOrden(f.Clave) && !Hecha(Orden_); }

        List<Fila> Filas()
        {
            var flujo = Flujo.Proponer(Tec, equipo, infos[0].Estado, DetectorTecnica.EsMama(infos[0]), chkLuna.IsChecked == true, chkIgrt.IsChecked == true);
            var r = new List<Fila>();
            Action<string, string, string, Modo, string, Func<bool>> add = (clave, nombre, desc, modo, nota, correr) =>
            {
                if (modo == Modo.NoAplica && agregadas.Contains(clave) && correr != null) modo = Modo.Guiado;
                r.Add(new Fila { Clave = clave, Nombre = nombre, Desc = desc, Modo = modo, Nota = modo == Modo.NoAplica ? "" : nota, Correr = correr });
            };
            Func<Etapa, EtapaFlujo> F = e => flujo.Single(x => x.Etapa == e);
            add(Orden_, "Orden de campos", "Orden real de tratamiento de los campos (ESAPI solo conoce el de creación). Se confirma una vez y lo usan PPF, imágenes y posicionamiento.", Modo.Guiado, "lo usan PPF e imágenes", null);
            add("Corrimientos", "Corrimientos", "Calcula el corrimiento de cada isocentro respecto de la referencia y lo carga en la planilla RefToIso (o en un txt si el equipo no la tiene).", F(Etapa.Corrimientos).Modo, F(Etapa.Corrimientos).Nota, () => PorPlan(p => EtapaCorrimientos.Ejecutar(paciente, p, this)));
            add("Ppf", "PPF", "Genera el archivo PPF del plan con el orden de campos confirmado.", F(Etapa.Ppf).Modo, F(Etapa.Ppf).Nota, GenerarPpf);
            add("Imagenes", "DRR de los campos", "Guarda el DRR de cada campo con láminas y reglilla en la carpeta de imágenes del equipo.", F(Etapa.Imagenes).Modo == Modo.NoAplica ? Modo.NoAplica : Modo.Auto, F(Etapa.Imagenes).Nota, () => PorPlan(p => EtapaImagenes.Ejecutar(paciente, p, this, () => Orden(p))));
            // mandatorio solo en electrones o Static3D de mama (estructura PTV_WB_Eval / PTV_CW_Eval); en el resto es opcional
            bool posicObl = Tec == Tecnica.Electrones || (Tec == Tecnica.Static3DC && DetectorTecnica.EsMama(infos[0]));
            add("Posic", "Posicionamiento 3D", "Abre el posicionamiento 3D (contorno de los campos sobre la piel).", F(Etapa.Imagenes).Modo == Modo.NoAplica || !posicObl ? Modo.NoAplica : Modo.Guiado,   // fuera de electrones/mama arranca deshabilitada (Agregar)
                DetectorTecnica.EsMama(infos[0]) ? "mama: campos tildados" : "", () => PorPlan(p => EtapaImagenes.Posicionar(paciente, p, this)));
            r.Last().Opc = !posicObl;
            // siempre opcional: arranca deshabilitada y se suma con "Agregar"
            add("Capturas", "Capturas extra", "Suma a las imágenes del plan capturas sueltas del paciente (carpeta Imagenes del programa), con nombre a elección.", Modo.NoAplica, "", () => EtapaImagenes.Capturas(paciente, planes[0], this));
            r.Last().Opc = true;
            add("CI", "Cálculo independiente", "Calcula el CI (fotones: contra el plan CI del curso; electrones: sobre el plan, con el bloque del RP) y genera el PDF y el _CI.txt.", F(Etapa.CalculoIndep).Modo, F(Etapa.CalculoIndep).Nota, () => PorPlan(p => Tec == Tecnica.Electrones ? EtapaCIElectrones.Ejecutar(paciente, p, this) : EtapaCI.Ejecutar(paciente, p, this)));
            add("Informe", "Informe", esSuma ? "Informe con dosis, isodosis e imágenes. En una suma se elige entre el informe de la suma o uno por plan." : "Informe con dosis, isodosis e imágenes.", F(Etapa.Informe).Modo, F(Etapa.Informe).Nota, Informe);
            add("Dicom", "Mover DICOM", "Mueve RP y los DRR (RI) a 1 - Inicios (sin CT, RD ni RS)" + (esSuma ? " (una subcarpeta por plan)." : "."), F(Etapa.Dicom).Modo, F(Etapa.Dicom).Nota, () => PorPlan(p => EtapaDicom.Ejecutar(paciente, p, this, esSuma)));
            add("Exactrac", "Enviar a Exactrac", "Envía CT, RS y RP del plan a Exactrac (destino del daemon de ARIA según el equipo).", F(Etapa.Exactrac).Modo, F(Etapa.Exactrac).Nota,   // sin Exactrac no hay "Agregar"
                equipo != null && (equipo.Exactrac || equipo.ExactracOpcional) ? () => PorPlan(p => EtapaEnvioDicom.Ejecutar(paciente, p, this, false, equipo)) : (Func<bool>)null);
            r.Last().Opc = equipo != null && equipo.ExactracOpcional;
            add("Luna", "Enviar a Luna (SGRT)", "Envía RS y RP del plan a Luna (destino LUNA3D del daemon de ARIA).", F(Etapa.Luna).Modo, F(Etapa.Luna).Nota,
                equipo != null && equipo.Luna ? () => PorPlan(p => EtapaEnvioDicom.Ejecutar(paciente, p, this, true, equipo)) : (Func<bool>)null);
            // orden = secuencia del flujo: automáticas libres, orden de campos (intervención), automáticas que dependen de él,
            // otras obligatorias a mano, opcionales, y al final las que no aplican (OrderBy es estable)
            Func<Fila, int> grupo = f => f.Modo == Modo.NoAplica ? 5 : f.Opc ? 4 : f.Clave == Orden_ ? 1
                : f.Modo == Modo.Auto ? (NecesitaOrden(f.Clave) ? 2 : 0) : 3;
            return r.OrderBy(grupo).ToList();
        }

        // ---- UI ----
        void Refrescar()
        {
            var filas = Filas();
            lista.Children.Clear();
            int hechas = 0, total = 0;
            foreach (var f in filas)
            {
                if (f.Modo != Modo.NoAplica && f.Modo != Modo.Manual && !f.Opc) { total++; if (Hecha(f.Clave)) hechas++; }
                lista.Children.Add(CrearFila(f));
            }
            progreso.Text = "Tareas: " + hechas + " de " + total + (confirmado ? "" : " (sin arrancar)");
            cbTecnica.IsEnabled = !confirmado;
            chkLuna.IsEnabled = chkIgrt.IsEnabled = !confirmado;
            btnAceptar.IsEnabled = btnManual.IsEnabled = !hayObs || chkRevisados.IsChecked == true;
            chkRevisados.IsEnabled = !confirmado;
            btnAceptar.Visibility = btnManual.Visibility = confirmado ? Visibility.Collapsed : Visibility.Visible;
            btnCambiar.Visibility = confirmado ? Visibility.Visible : Visibility.Collapsed;
            ArmarDetalle(filas);
        }

        UIElement CrearFila(Fila f)
        {
            Est e; estado.TryGetValue(f.Clave, out e);
            bool hecha = e == Est.Hecha;
            bool activa = f.Modo == Modo.Auto || f.Modo == Modo.Guiado;
            bool bloq = Bloqueada(f);
            bool espera = confirmado && !manual && activa && !hecha;
            Brush punto = hecha ? Verde : (espera ? Ambar : Gris);
            string tag = f.Modo == Modo.NoAplica ? "No aplica" : f.Modo == Modo.Manual ? "Manual" : hecha ? "Hecha" : !confirmado ? "Pendiente"
                : bloq ? "Espera el orden" : e == Est.Falla ? "Sin completar" : manual ? "Pendiente" : f.Modo == Modo.Auto ? "En curso" : "Espera tus datos";

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });

            g.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = hecha ? Verde : Brushes.White, BorderBrush = punto, BorderThickness = new Thickness(2),
                Child = new TextBlock { Text = hecha ? "✓" : "", Foreground = Brushes.White, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });

            var nombre = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nombre.Children.Add(new TextBlock { Text = f.Nombre, FontWeight = FontWeights.SemiBold });
            string sub = f.Modo == Modo.NoAplica ? "" : (f.Modo == Modo.Auto && !manual ? "automática" : f.Opc ? "opcional" : activa ? "la pedís vos" : "manual") + (string.IsNullOrEmpty(f.Nota) ? "" : " · " + f.Nota);
            if (sub.Length > 0) nombre.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = Gris });
            Grid.SetColumn(nombre, 1); g.Children.Add(nombre);

            Brush fg = hecha ? Verde : (espera ? Ambar : Gris);
            var etiqueta = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = hecha ? VerdeClaro : (espera ? AmbarClaro : Brushes.Transparent),
                Child = new TextBlock { Text = tag, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = fg } };
            Grid.SetColumn(etiqueta, 2); g.Children.Add(etiqueta);

            Button b = null;
            if (confirmado && f.Modo == Modo.NoAplica && f.Correr != null)
            {
                b = new Button { Content = "Agregar" };
                b.Click += (s, ev) => { agregadas.Add(f.Clave); seleccion = f.Clave; Refrescar(); };
            }
            else if (confirmado && activa && !bloq)
            {
                b = new Button { Content = f.Clave == Orden_ ? (hecha ? "Ver" : "Completar") : hecha ? "Repetir" : e == Est.Falla ? "Reintentar" : f.Modo == Modo.Guiado ? "Completar" : "Ejecutar" };
                b.Click += (s, ev) => { seleccion = f.Clave; if (f.Clave == Orden_) Refrescar(); else Correr(f); };
            }
            if (b != null) { b.Padding = new Thickness(8, 4, 8, 4); b.Margin = new Thickness(0, 0, 4, 0); b.IsEnabled = !ocupado; Grid.SetColumn(b, 3); g.Children.Add(b); }

            var borde = new Border { BorderBrush = seleccion == f.Clave ? Rgb(0x0F, 0x76, 0x6E) : Borde, BorderThickness = new Thickness(seleccion == f.Clave ? 2 : 1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 6, 4, 6), Margin = new Thickness(0, 0, 0, 5), Child = g, Opacity = f.Modo == Modo.NoAplica ? 0.65 : 1, Background = Brushes.White };
            borde.MouseLeftButtonUp += (s, ev) => { seleccion = f.Clave; Refrescar(); };
            return borde;
        }

        void ArmarDetalle(List<Fila> filas)
        {
            detalle.Children.Clear();
            detalle.Children.Add(new TextBlock { Text = "DETALLE", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Gris });
            List<string> avG; if (avisos.TryGetValue("_", out avG)) detalle.Children.Add(CajaAvisos(avG));
            var f = filas.FirstOrDefault(x => x.Clave == seleccion);
            if (f == null)
            {
                detalle.Children.Add(Texto(confirmado ? "Elegí una tarea para ver qué hace. Lo que pide datos se completa acá o abre su propia ventana, siempre a pedido tuyo."
                    : "Revisá los chequeos y la técnica, y aceptá el flujo. Corren solas las tareas automáticas; el resto lo pedís vos desde la lista."));
                return;
            }
            detalle.Children.Add(new TextBlock { Text = f.Nombre, FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 6) });
            detalle.Children.Add(Texto(f.Desc));
            List<string> av;
            if (avisos.TryGetValue(f.Clave, out av)) detalle.Children.Add(CajaAvisos(av));
            System.Text.StringBuilder lg;
            if (logs.TryGetValue(f.Clave, out lg))
            {
                if (ocupado && claveActual == f.Clave) detalle.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 0, 0, 6) });
                var tb = new TextBox { Text = lg.ToString(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 11, MaxHeight = 260,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 8) };
                tb.ScrollToEnd();
                if (ocupado && claveActual == f.Clave) logVivo = tb;
                detalle.Children.Add(tb);
            }
            if (f.Clave == Orden_)
            {
                if (!confirmado) return;
                foreach (TabItem ti in tabsOrden.Items) ti.Content = null;   // soltar los paneles antes de reubicarlos
                tabsOrden = new TabControl();
                editorOrden.Children.Clear();
                if (planes.Count == 1) editorOrden.Children.Add(paneles[planes[0].Id]);
                else
                {
                    var tabs = tabsOrden;
                    foreach (var p in planes) tabs.Items.Add(new TabItem { Header = p.Id, Content = paneles[p.Id] });
                    editorOrden.Children.Add(tabs);
                }
                detalle.Children.Add(editorOrden);
                var ok = new Button { Content = Hecha(Orden_) ? "Actualizar orden" : "Confirmar orden", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 10, 0, 0), FontWeight = FontWeights.Bold, IsEnabled = !ocupado };
                Estilo.Primario(ok);
                ok.Click += (s, e) => ConfirmarOrden();
                detalle.Children.Add(ok);
                return;
            }
            if (!confirmado) return;
            if (f.Modo == Modo.NoAplica) { detalle.Children.Add(Texto(f.Opc ? "Tarea opcional, deshabilitada. Se suma con \"Agregar\" en la lista." : "No aplica a esta técnica y equipo. Se puede sumar con \"Agregar\" en la lista.")); return; }
            if (f.Modo == Modo.Manual) { detalle.Children.Add(Texto("Se hace a mano fuera de este programa.")); return; }
            if (Bloqueada(f)) { detalle.Children.Add(Texto("Primero confirmá el orden de campos.")); return; }
            Est e2; estado.TryGetValue(f.Clave, out e2);
            var run = new Button { Content = e2 == Est.Hecha ? "Repetir" : "Ejecutar", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 10, 0, 0), FontWeight = FontWeights.Bold, IsEnabled = !ocupado };
            Estilo.Primario(run);
            run.Click += (s, e) => Correr(f);
            detalle.Children.Add(run);
        }

        // estado de cada tarea para la franja de las ventanas secundarias: 0 pendiente, 1 hecha, 2 en curso, 3 falló
        static readonly Dictionary<string, string> Cortos = new Dictionary<string, string>
        { { "Orden", "Orden" }, { "Corrimientos", "Corrim." }, { "Ppf", "PPF" }, { "Imagenes", "DRR" }, { "Posic", "Posic." }, { "Capturas", "Capturas" }, { "CI", "CI" }, { "Informe", "Informe" }, { "Dicom", "DICOM" } };

        internal List<Tuple<string, int>> Chips()
        {
            var r = new List<Tuple<string, int>>();
            foreach (var f in Filas().Where(x => x.Modo != Modo.NoAplica && x.Modo != Modo.Manual))
            {
                Est e; estado.TryGetValue(f.Clave, out e);
                int s = f.Clave == claveActual ? 2 : e == Est.Hecha ? 1 : e == Est.Falla ? 3 : 0;
                string corto; r.Add(Tuple.Create(Cortos.TryGetValue(f.Clave, out corto) ? corto : f.Nombre, s));
            }
            return r;
        }

        // avisos de las etapas: se muestran en el detalle de la tarea en curso en vez de una ventana emergente
        readonly Dictionary<string, List<string>> avisos = new Dictionary<string, List<string>>();
        string claveActual;

        internal bool Avisar(string msg)
        {
            if (claveActual == null) return false;
            List<string> l;
            if (!avisos.TryGetValue(claveActual, out l)) avisos[claveActual] = l = new List<string>();
            l.Add(msg);
            return true;
        }

        UIElement CajaAvisos(List<string> l)
        {
            return new Border
            {
                Background = Rgb(0xFF, 0xF4, 0xD6), BorderBrush = Rgb(0xD9, 0x9A, 0x00), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBox { Text = string.Join("\n\n", l), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontWeight = FontWeights.SemiBold, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
        }

        static TextBlock Texto(string t) { return new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Rgb(0x4B, 0x5F, 0x62), Margin = new Thickness(0, 0, 0, 6) }; }

        // ---- acciones ----
        void Aceptar(bool aMano)
        {
            if (hayObs && chkRevisados.IsChecked != true) return;
            if (equipo == null) { avisos["_"] = new List<string> { "El equipo '" + infos[0].EquipoId + "' no está en la tabla de equipos." }; seleccion = null; ArmarDetalle(Filas()); return; }
            confirmado = true; manual = aMano; estado.Clear(); seleccion = manual ? null : Orden_;
            Refrescar();
            CorrerAutos();
        }

        void CambiarTecnica()
        {
            if (estado.Count > 0 && !Dialogos.Preguntar(this, "Armado de carpeta", "¿Cambiar la técnica?\nSe pierde el estado de las tareas hechas.", "Cambiar técnica", "Seguir con esta")) return;
            confirmado = false; estado.Clear(); agregadas.Clear(); seleccion = null; Refrescar();
        }

        void ConfirmarOrden()
        {
            foreach (var p in planes) ordenes[p.Id] = paneles[p.Id].Orden;
            estado[Orden_] = Est.Hecha;
            Refrescar();
            CorrerAutos();
        }

        // corre las automáticas que todavía no se intentaron y ya tienen lo que necesitan (las que fallaron esperan "Reintentar")
        void CorrerAutos()
        {
            if (manual) return;
            foreach (var f in Filas().Where(x => x.Modo == Modo.Auto && x.Correr != null))
            {
                Est e;
                if (Bloqueada(f) || (estado.TryGetValue(f.Clave, out e) && e != Est.Pendiente)) continue;
                Correr(f);
            }
            // el flujo se detuvo: el foco pasa a la próxima tarea obligatoria que pide intervención (salvo que haya un aviso a la vista)
            if (ocupado || (seleccion != null && avisos.ContainsKey(seleccion))) return;
            var sig = Filas().FirstOrDefault(x => x.Modo == Modo.Guiado && !x.Opc && x.Correr != null && !Hecha(x.Clave) && !Bloqueada(x) || x.Clave == Orden_ && !Hecha(Orden_));
            if (sig != null && sig.Clave != seleccion) { seleccion = sig.Clave; Refrescar(); }
        }

        bool Correr(Fila f)
        {
            if (ocupado) return false;
            ocupado = true;
            bool ok = false;
            avisos.Remove(f.Clave); logs.Remove(f.Clave); claveActual = f.Clave;
            try { ok = f.Correr(); }
            catch (Exception ex) { Avisar(f.Nombre + ":\n" + ex); }
            finally { ocupado = false; }
            claveActual = null; logVivo = null;
            if (avisos.ContainsKey(f.Clave)) seleccion = f.Clave;   // que el aviso se vea en el detalle
            estado[f.Clave] = ok ? Est.Hecha : Est.Falla;
            Refrescar();
            if (ok && confirmado) CorrerAutos();   // el flujo sigue solo hasta la próxima intervención humana
            return ok;
        }

        // ---- log en vivo de una tarea larga (exportación DICOM): va al panel de detalle, sin ventana ----
        readonly Dictionary<string, System.Text.StringBuilder> logs = new Dictionary<string, System.Text.StringBuilder>();
        TextBox logVivo;

        internal void LogInicio(string titulo)
        {
            if (claveActual == null) return;
            System.Text.StringBuilder sb;
            if (!logs.TryGetValue(claveActual, out sb)) logs[claveActual] = sb = new System.Text.StringBuilder();
            if (titulo != null) sb.AppendLine(titulo);
            seleccion = claveActual;
            Refrescar();
        }

        internal void LogEscribir(string m)
        {
            System.Text.StringBuilder sb;
            if (claveActual == null || !logs.TryGetValue(claveActual, out sb)) return;
            sb.AppendLine(m);
            if (logVivo != null) { logVivo.AppendText(m + "\n"); logVivo.ScrollToEnd(); }
        }

        // ---- etapas ----
        // corre la etapa en cada plan; hecha solo si todos terminaron bien
        bool PorPlan(Func<PlanSetup, bool> accion)
        {
            foreach (var p in planes) if (!accion(p)) return false;
            return true;
        }

        bool Informe()
        {
            if (!esSuma) return EtapaInforme.Ejecutar(paciente, planes[0], Tec, this);
            int r = Dialogos.Elegir(this, "Informe", "La suma tiene " + planes.Count + " planes. ¿Qué informe querés?", new[] { "Uno de la suma", "Uno por plan" }, new[] { "Dosis total y un solo DVH.", planes.Count + " informes, uno tras otro." }, "Continuar");
            if (r < 0) return false;
            if (r == 0) return EtapaInforme.Ejecutar(paciente, suma, Tec, this);
            return PorPlan(p => EtapaInforme.Ejecutar(paciente, p, Tec, this));
        }

        List<Beam> Orden(PlanSetup plan)
        {
            List<Beam> o;
            return ordenes.TryGetValue(plan.Id, out o) ? o : plan.Beams.Where(b => !b.IsSetupField).ToList();
        }

        bool GenerarPpf()
        {
            try
            {
                CalcIndep_Carpeta.crearPPF.RedondearAngulos = true;   // el PPF del plugin lleva gantry, colimador y camilla en enteros
                foreach (var plan in planes)
                {
                    string carpeta = CalcIndep_Carpeta.IO.crearCarpetaPaciente(paciente.LastName, paciente.FirstName, paciente.Id,
                        plan.Course.Id, plan.Id, plan.Beams.First().TreatmentUnit.Id);
                    string archivo = Path.Combine(carpeta, paciente.LastName.ToUpper() + ", " + paciente.FirstName.ToUpper() + "-" + paciente.Id + ".PPF");
                    File.WriteAllLines(archivo, CalcIndep_Carpeta.crearPPF.ppfCompleto(paciente, plan, Orden(plan)));
                }
                return true;
            }
            catch (Exception ex) { Avisar("No se pudo crear el PPF:\n" + ex); return false; }
        }
    }

    // Etapas: aviso en el detalle de la tarea si el dueño es la ventana principal; si no, ventana emergente
    internal static class Avisos
    {
        public static void Mostrar(Window owner, string msg, string titulo)
        {
            var vp = owner as VentanaPrincipal;
            if (vp != null && vp.Avisar(msg)) return;
            Dialogos.Informar(owner, msg, titulo);
        }
    }
}
