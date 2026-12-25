using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Explorador
{
    static class Dialogs
    {
        internal static Window Make(string title, UIElement body, double w)
        {
            var win = new Window { Title = title, Width = w, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = Theme.Font, FontSize = 13, Content = body };
            win.Owner = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(x => x.IsActive) ?? Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(x => x.IsVisible);
            win.WindowStartupLocation = win.Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            win.Res(Control.BackgroundProperty, "Menu").Res(Control.ForegroundProperty, "Text"); win.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
            win.SourceInitialized += (s, e) => Frame(win);
            return win;
        }
        /// <summary>Barra de título na cor do tema (Windows 11; antes disso só claro ou escuro).</summary>
        internal static void Frame(Window w)
        {
            var h = new WindowInteropHelper(w).Handle; var d = Theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(h, 20, ref d, 4);
            var c = ((System.Windows.Media.SolidColorBrush)Application.Current.Resources["Menu"]).Color; var rgb = c.R | c.G << 8 | c.B << 16; Native.DwmSetWindowAttribute(h, 35, ref rgb, 4);
        }
        internal static Button Btn(string t, bool accent, Action a) { var b = new Button { Content = t, Style = (Style)Application.Current.Resources[accent ? "AccentBtn" : "Bordered"], MinWidth = 96, Margin = new Thickness(8, 0, 0, 0), IsDefault = accent }; b.Click += (s, e) => a(); return b; }

        /// <returns>índice do botão escolhido ou -1.</returns>
        public static int Show(string title, string msg, params string[] buttons)
        {
            if (FileOps.Quiet) { Log.Write("autoteste", new Exception(msg)); return -1; }
            var r = -1; Window w = null; var p = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            p.Children.Add(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20) }); var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            for (int i = 0; i < buttons.Length; i++) { var k = i; bs.Children.Add(Btn(buttons[i], i == 0, () => { r = k; w.Close(); })); }
            p.Children.Add(bs); w = Make(title, p, 460); w.ShowDialog(); return r;
        }
        public static void Error(string msg, string title = "Explorador de Arquivos") => Show(title, msg, "OK");
        public static bool Confirm(string title, string msg) => Show(title, msg, "Sim", "Não") == 0;

        public static string Extract(string dest)
        {
            string r = null; Window w = null; var p = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            p.Children.Add(new TextBlock { Text = "Selecione um destino e extraia os arquivos", FontSize = 16, Margin = new Thickness(0, 0, 0, 14) }); p.Children.Add(new TextBlock { Text = "Os arquivos serão extraídos para esta pasta:", Margin = new Thickness(0, 0, 0, 6) });
            var t = new TextBox { Text = dest, Height = 32, Padding = new Thickness(6, 0, 6, 0), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 20) }; t.Res(Control.BackgroundProperty, "Field").Res(Control.BorderBrushProperty, "Line"); p.Children.Add(t);
            var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; bs.Children.Add(Btn("Extrair", true, () => { r = t.Text.Trim(); w.Close(); })); bs.Children.Add(Btn("Cancelar", false, () => w.Close())); p.Children.Add(bs);
            w = Make("Extrair Pastas Compactadas (em Zip)", p, 520); w.Loaded += (s, e) => { t.Focus(); t.SelectAll(); }; w.ShowDialog(); return string.IsNullOrEmpty(r) ? null : r;
        }
    }
}
