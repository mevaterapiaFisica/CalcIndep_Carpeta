using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CalcIndep.Plugin
{
    // Aspecto común de todas las ventanas (colores, botones, campos) y franja del flujo para las ventanas secundarias.
    // Todo en código (sin XAML) para no depender de BAML dentro de Eclipse. Propuesta: Insumos/.. artefacto "Ventanas secundarias".
    internal static class Estilo
    {
        public static Brush Rgb(byte r, byte g, byte b) { var p = new SolidColorBrush(Color.FromRgb(r, g, b)); p.Freeze(); return p; }
        public static readonly Brush Accion = Rgb(0x0F, 0x76, 0x6E), AccionOscuro = Rgb(0x0F, 0x4C, 0x4A), AccionClaro = Rgb(0xF2, 0xF9, 0xF9);
        public static readonly Brush Ok = Rgb(0x16, 0xA3, 0x4A), OkClaro = Rgb(0xE3, 0xF5, 0xE8), OkTexto = Rgb(0x14, 0x53, 0x2D);
        public static readonly Brush Aviso = Rgb(0xD9, 0x77, 0x06), AvisoClaro = Rgb(0xFF, 0xF4, 0xD6), AvisoBorde = Rgb(0xD9, 0x9A, 0x00), AvisoTexto = Rgb(0x7A, 0x4A, 0x00);
        public static readonly Brush Error = Rgb(0xB4, 0x23, 0x18), ErrorClaro = Rgb(0xFD, 0xE8, 0xE6), ErrorTexto = Rgb(0x8A, 0x1C, 0x12);
        public static readonly Brush Texto = Rgb(0x1C, 0x2B, 0x2D), Suave = Rgb(0x5B, 0x6F, 0x72), Panel = Rgb(0xF7, 0xFA, 0xFA), Fondo = Rgb(0xEE, 0xF2, 0xF2);
        public static readonly Brush Borde = Rgb(0xC5, 0xD2, 0xD3), BordeSuave = Rgb(0xDD, 0xE6, 0xE6), Deshabilitado = Rgb(0xE3, 0xE8, 0xE8), TextoDeshab = Rgb(0x8A, 0x9A, 0x9C);

        static Style normal, primario, campo;

        // fondo, tipografía y estilos de botón y campo de texto para toda la ventana (y para sus hijas)
        public static void Aplicar(Window w)
        {
            w.Background = Brushes.White;
            w.FontFamily = new FontFamily("Segoe UI");
            w.FontSize = 13;
            w.Foreground = Texto;
            if (normal == null) Crear();
            w.Resources[typeof(Button)] = normal;
            w.Resources[typeof(TextBox)] = campo;
            w.Resources.MergedDictionaries.Add(Plantillas.Diccionario);
        }

        // ventana secundaria: aspecto común + franja del flujo arriba y posición a la derecha de la principal
        public static void Preparar(Window w)
        {
            Aplicar(w);
            w.Loaded += (s, e) =>
            {
                var vp = w.Owner as VentanaPrincipal;
                if (vp == null) return;
                vp.Atenuar(true);
                w.Closed += (s2, e2) => vp.Atenuar(false);
                var franja = Franja(vp);
                var c = w.Content as UIElement;
                if (franja != null && c != null)
                {
                    w.Content = null;
                    var dock = new DockPanel();
                    DockPanel.SetDock(franja, Dock.Top);
                    dock.Children.Add(franja); dock.Children.Add(c);
                    w.Content = dock;
                }
                Mover(w, vp);
            };
        }

        // corrida hacia la derecha para que la lista de tareas de la principal siga a la vista
        static void Mover(Window w, Window owner)
        {
            if (owner.WindowState != WindowState.Normal) return;
            var area = SystemParameters.WorkArea;
            w.UpdateLayout();
            double ancho = w.ActualWidth, alto = w.ActualHeight;
            double izq = Math.Min(owner.Left + owner.ActualWidth * 0.38, area.Right - ancho);
            double arr = Math.Min(owner.Top + 30, area.Bottom - alto);
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = Math.Max(area.Left, izq);
            w.Top = Math.Max(area.Top, arr);
        }

        public static void Primario(Button b)
        {
            if (normal == null) Crear();
            b.Style = primario;
        }

        // texto de sección en mayúsculas pequeñas
        public static TextBlock Encabezado(string t)
        {
            return new TextBlock { Text = t.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Suave, Margin = new Thickness(0, 0, 0, 4) };
        }

        // franja con el estado de todas las tareas: hechas en verde, la actual en ámbar, el resto en gris
        static FrameworkElement Franja(VentanaPrincipal vp)
        {
            List<Tuple<string, int>> chips = vp.Chips();
            if (chips.Count == 0) return null;
            var wrap = new WrapPanel { Margin = new Thickness(12, 7, 12, 7) };
            wrap.Children.Add(new TextBlock { Text = "Flujo · " + chips.Count(c => c.Item2 == 1) + " de " + chips.Count, Foreground = Brushes.White, Opacity = 0.75, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            foreach (var c in chips)
            {
                int e = c.Item2;
                Brush fondo = e == 1 ? Ok : e == 2 ? Aviso : e == 3 ? Error : Rgb(0x2F, 0x6B, 0x69);
                string marca = e == 1 ? "✓ " : e == 2 ? "● " : e == 3 ? "! " : "";
                wrap.Children.Add(new Border
                {
                    Background = fondo, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 1, 5, 1),
                    Child = new TextBlock { Text = marca + c.Item1, Foreground = Brushes.White, FontSize = 11, FontWeight = e == 2 ? FontWeights.Bold : FontWeights.Normal, Opacity = e == 0 ? 0.8 : 1 }
                });
            }
            return new Border { Background = AccionOscuro, Child = wrap };
        }

        static void Crear()
        {
            normal = EstiloBoton(Brushes.White, Texto, Borde, Rgb(0xF2, 0xF6, 0xF6), Borde);
            primario = EstiloBoton(Accion, Brushes.White, Accion, AccionOscuro, AccionOscuro);
            primario.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));

            campo = new Style(typeof(TextBox));
            campo.Setters.Add(new Setter(Control.BorderBrushProperty, Borde));
            campo.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            campo.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 5, 7, 5)));
            campo.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            var borde = new FrameworkElementFactory(typeof(Border), "borde");
            borde.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borde.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borde.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            borde.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(Control.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            host.SetValue(Control.BorderThicknessProperty, new Thickness(0));
            borde.AppendChild(host);
            campo.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(TextBox)) { VisualTree = borde }));
            campo.Triggers.Add(new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true, Setters = { new Setter(Control.BorderBrushProperty, Accion) } });
        }

        static Style EstiloBoton(Brush fondo, Brush texto, Brush borde, Brush fondoHover, Brush bordeHover)
        {
            var s = new Style(typeof(Button));
            s.Setters.Add(new Setter(Control.BackgroundProperty, fondo));
            s.Setters.Add(new Setter(Control.ForegroundProperty, texto));
            s.Setters.Add(new Setter(Control.BorderBrushProperty, borde));
            s.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            s.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 6, 14, 6)));
            s.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
            s.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));
            var b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            b.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            b.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            b.AppendChild(cp);
            s.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = b }));
            s.Triggers.Add(new Trigger { Property = UIElement.IsMouseOverProperty, Value = true, Setters = { new Setter(Control.BackgroundProperty, fondoHover), new Setter(Control.BorderBrushProperty, bordeHover) } });
            s.Triggers.Add(new Trigger { Property = UIElement.IsEnabledProperty, Value = false, Setters = { new Setter(Control.BackgroundProperty, Deshabilitado), new Setter(Control.ForegroundProperty, TextoDeshab), new Setter(Control.BorderBrushProperty, Deshabilitado), new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Arrow) } });
            return s;
        }
    }
}
