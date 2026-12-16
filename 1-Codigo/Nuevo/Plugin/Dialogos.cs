using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CalcIndep.Plugin
{
    // Diálogos chicos con el aspecto común (reemplazan los MessageBox grises). owner puede ser null (se centra en pantalla).
    internal static class Dialogos
    {
        static Window Ventana(Window owner, string titulo)
        {
            var w = new Window
            {
                Title = titulo, SizeToContent = SizeToContent.WidthAndHeight, MaxWidth = 560, MinWidth = 340, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };
            if (owner != null && owner.IsLoaded) w.Owner = owner;
            Estilo.Aplicar(w);
            w.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { w.DialogResult = false; } };
            return w;
        }

        static TextBlock Mensaje(string t) { return new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Estilo.Texto, Margin = new Thickness(0, 0, 0, 14) }; }

        static StackPanel Botones(params Button[] b)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var x in b) { x.Margin = new Thickness(10, 0, 0, 0); x.MinWidth = 90; sp.Children.Add(x); }
            return sp;
        }

        // aviso con un solo botón
        public static void Informar(Window owner, string mensaje, string titulo)
        {
            var w = Ventana(owner, titulo);
            var ok = new Button { Content = "Aceptar", IsDefault = true };
            Estilo.Primario(ok);
            ok.Click += (s, e) => w.DialogResult = true;
            var sp = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
            sp.Children.Add(Mensaje(mensaje)); sp.Children.Add(Botones(ok));
            w.Content = sp;
            w.ShowDialog();
        }

        // pregunta de dos respuestas; true si elige la afirmativa (Esc = no)
        public static bool Preguntar(Window owner, string titulo, string mensaje, string si, string no)
        {
            var w = Ventana(owner, titulo);
            var bSi = new Button { Content = si, IsDefault = true };
            var bNo = new Button { Content = no, IsCancel = true };
            Estilo.Primario(bSi);
            bSi.Click += (s, e) => w.DialogResult = true;
            var sp = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
            sp.Children.Add(Mensaje(mensaje)); sp.Children.Add(Botones(bNo, bSi));
            w.Content = sp;
            return w.ShowDialog() == true;
        }

        // elegir una opción entre varias (tarjetas); devuelve el índice o -1 si se cancela. detalles puede ser null.
        public static int Elegir(Window owner, string titulo, string mensaje, IList<string> opciones, IList<string> detalles, string aceptar)
        {
            var w = Ventana(owner, titulo);
            int elegida = 0;
            var tarjetas = new List<System.Windows.Controls.Border>();
            Action pintar = () =>
            {
                for (int i = 0; i < tarjetas.Count; i++)
                {
                    bool sel = i == elegida;
                    tarjetas[i].BorderBrush = sel ? Estilo.Accion : Estilo.Borde;
                    tarjetas[i].BorderThickness = new Thickness(sel ? 2 : 1);
                    tarjetas[i].Background = sel ? Estilo.AccionClaro : System.Windows.Media.Brushes.White;
                    tarjetas[i].Padding = sel ? new Thickness(11, 8, 11, 8) : new Thickness(12, 9, 12, 9);
                }
            };
            var lista = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            for (int i = 0; i < opciones.Count; i++)
            {
                int k = i;
                var contenido = new StackPanel();
                contenido.Children.Add(new TextBlock { Text = opciones[i], FontWeight = FontWeights.SemiBold });
                if (detalles != null && i < detalles.Count && !string.IsNullOrEmpty(detalles[i]))
                    contenido.Children.Add(new TextBlock { Text = detalles[i], FontSize = 11, Foreground = Estilo.Suave, TextWrapping = TextWrapping.Wrap });
                var t = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 6), Child = contenido, Cursor = Cursors.Hand };
                t.MouseLeftButtonUp += (s, e) => { elegida = k; pintar(); };
                t.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) { elegida = k; w.DialogResult = true; } };
                tarjetas.Add(t); lista.Children.Add(t);
            }
            pintar();
            var ok = new Button { Content = aceptar, IsDefault = true };
            var cancelar = new Button { Content = "Cancelar", IsCancel = true };
            Estilo.Primario(ok);
            ok.Click += (s, e) => w.DialogResult = true;
            var sp = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
            sp.Children.Add(Mensaje(mensaje)); sp.Children.Add(lista); sp.Children.Add(Botones(cancelar, ok));
            w.Content = sp;
            return w.ShowDialog() == true ? elegida : -1;
        }
    }
}
