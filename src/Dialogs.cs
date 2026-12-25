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
        static Window Make(string title, UIElement body, double w)
        {
            var win = new Window { Title = title, Width = w, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = Theme.Font, FontSize = 13, Content = body };
            win.Owner = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(x => x.IsActive) ?? Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(x => x.IsVisible);
            win.WindowStartupLocation = win.Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            win.Res(Control.BackgroundProperty, "Menu").Res(Control.ForegroundProperty, "Text"); win.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
            win.SourceInitialized += (s, e) => { var d = Theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(new WindowInteropHelper(win).Handle, 20, ref d, 4); };
            return win;
        }
        static Button Btn(string t, bool accent, Action a) { var b = new Button { Content = t, Style = (Style)Application.Current.Resources[accent ? "AccentBtn" : "Bordered"], MinWidth = 96, Margin = new Thickness(8, 0, 0, 0), IsDefault = accent }; b.Click += (s, e) => a(); return b; }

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

        public static bool Options()
        {
            var ok = false; Window w = null; var p = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            CheckBox C(string t, bool v) { var c = new CheckBox { Content = t, IsChecked = v, Margin = new Thickness(0, 0, 0, 10), VerticalContentAlignment = VerticalAlignment.Center }; p.Children.Add(c); return c; }
            p.Children.Add(new TextBlock { Text = "Exibição", FontSize = 16, Margin = new Thickness(0, 0, 0, 12) });
            var hid = C("Mostrar arquivos, pastas e unidades ocultos", Settings.ShowHidden); var ext = C("Mostrar as extensões dos nomes de arquivos", Settings.ShowExt); var chk = C("Usar caixas de seleção para selecionar itens", Settings.Checks); var cmp = C("Diminuir o espaço entre itens (exibição compacta)", Settings.Compact); var st = C("Mostrar barra de status", Settings.Status);
            p.Children.Add(new TextBlock { Text = "Tema", FontSize = 16, Margin = new Thickness(0, 8, 0, 8) }); var th = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) }; var cur = Settings.Get("tema") ?? "sistema"; var rs = new List<RadioButton>();
            foreach (var n in new[] { "Sistema", "Claro", "Escuro" }) { var r = new RadioButton { Content = n, IsChecked = cur == n.ToLowerInvariant(), Margin = new Thickness(0, 0, 18, 0) }; r.Res(Control.ForegroundProperty, "Text"); rs.Add(r); th.Children.Add(r); } p.Children.Add(th);
            var bs = new DockPanel(); var win = new Button { Content = "Opções do Windows...", Style = (Style)Application.Current.Resources["Bordered"] }; win.Click += (s, e) => System.Diagnostics.Process.Start("rundll32.exe", "shell32.dll,Options_RunDLL 0"); DockPanel.SetDock(win, Dock.Left); bs.Children.Add(win);
            var rt = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; rt.Children.Add(Btn("OK", true, () => { ok = true; w.Close(); })); rt.Children.Add(Btn("Cancelar", false, () => w.Close())); bs.Children.Add(rt); p.Children.Add(bs);
            w = Make("Configurações", p, 500); w.ShowDialog(); if (!ok) return false;
            Settings.ShowHidden = hid.IsChecked == true; Settings.ShowExt = ext.IsChecked == true; Settings.Checks = chk.IsChecked == true; Settings.Compact = cmp.IsChecked == true; Settings.Status = st.IsChecked == true;
            Settings.Set("tema", rs.First(r => r.IsChecked == true).Content.ToString().ToLowerInvariant()); Settings.Save(); App.LoadTheme(); return true;
        }
    }
}
