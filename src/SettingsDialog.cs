using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Explorador
{
    /// <summary>Configurações: abas Geral e Personalização. A aparência muda ao vivo; Cancelar desfaz.</summary>
    static class SettingsDialog
    {
        static readonly string[] Colors_ = { "#0067C0", "#00B7C3", "#107C10", "#FFB900", "#F7630C", "#E81123", "#E3008C", "#8764B8", "#69797E" };
        static bool openNow; static int lastTab;

        public static bool Show(int startTab = -1)
        {
            if (openNow) return false; openNow = true; try { return Run(startTab < 0 ? lastTab : startTab); } finally { openNow = false; }
        }

        static bool Run(int startTab)
        {
            var before = Look.Snapshot(); var ok = false; Window w = null; var root = new DockPanel { Margin = new Thickness(22, 14, 22, 18) };
            // aplica no máximo uma vez por quadro, para o controle deslizante ficar suave
            var queued = false; void Live() { if (queued) return; queued = true; w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { queued = false; App.LoadTheme(); w.FontFamily = Theme.Font; Dialogs.Frame(w); })); }

            // seletor flutuante, um só para as duas cores
            ColorPicker picker = null; void Pick(string key)
            {
                if (picker == null) { picker = new ColorPicker(w, (k, done) => { Live(); if (done) Personal(); }); picker.Closed += (s, e) => { picker = null; if (w.IsVisible) w.Activate(); }; picker.Target(key); picker.Show(); return; }
                picker.Target(key); picker.Minimize(false); picker.Activate();
            }

            // ----- Geral -----
            var gen = new StackPanel(); CheckBox C(Panel p, string t, bool v) { var c = new CheckBox { Content = t, IsChecked = v, Margin = new Thickness(0, 0, 8, 10) }; p.Children.Add(c); return c; }
            Head(gen, "Exibição"); var hid = C(gen, "Mostrar arquivos, pastas e unidades ocultos", Settings.ShowHidden); var ext = C(gen, "Mostrar as extensões dos nomes de arquivos", Settings.ShowExt); var chk = C(gen, "Usar caixas de seleção para selecionar itens", Settings.Checks); var cmp = C(gen, "Diminuir o espaço entre itens (exibição compacta)", Settings.Compact); var st = C(gen, "Mostrar barra de status", Settings.Status);
            var win = Small("Opções do Windows...", () => System.Diagnostics.Process.Start("rundll32.exe", "shell32.dll,Options_RunDLL 0")); win.HorizontalAlignment = HorizontalAlignment.Left; win.Margin = new Thickness(0, 8, 0, 0); gen.Children.Add(win);

            // ----- Personalização -----
            var per = new StackPanel(); void Personal()
            {
                per.Children.Clear(); picker?.Sync();
                Head(per, "Tema"); var themes = new WrapPanel(); foreach (var t in Look.Themes) themes.Children.Add(ThemeCard(t, () => { Look.Set("tema", t.id); Live(); Personal(); })); per.Children.Add(themes);
                Head(per, "Cor de destaque"); per.Children.Add(Swatches("destaque", "Cor do Windows", () => { Live(); Personal(); }, () => Pick("destaque")));
                Head(per, "Cor das pastas"); per.Children.Add(Swatches("pastas", "Original", () => { Live(); Personal(); }, () => Pick("pastas")));

                Head(per, "Transparência"); var can = Look.CanEffect;
                per.Children.Add(Chips(new[] { ("mica", "Mica"), ("acrilico", "Acrílico"), ("nenhum", "Sem transparência") }, can ? Look.Get("efeito") : "nenhum", can, v => { Look.Set("efeito", v); Live(); Personal(); }));
                Note(per, can ? "Mica usa as cores do papel de parede. Acrílico desfoca o que está atrás da janela. Os dois param na economia de energia." : "Este recurso exige o Windows 11 versão 22H2 ou mais recente.");
                if (can && !Look.SystemOn) { Note(per, "Os \"Efeitos de transparência\" estão desligados no seu Windows. Ligue essa opção para usar Mica e Acrílico aqui."); var o = Small("Abrir opção do Windows...", () => System.Diagnostics.Process.Start("ms-settings:colors")); o.HorizontalAlignment = HorizontalAlignment.Left; o.Margin = new Thickness(0, 0, 0, 12); per.Children.Add(o); }
                Slide(per, "Guias e barras", "t.barras", 0, 100, Look.Effect, Live); Slide(per, "Painéis laterais", "t.paineis", 0, 100, Look.Effect, Live); Slide(per, "Lista de arquivos", "t.lista", 0, 100, Look.Effect, Live);

                Head(per, "Imagem de fundo da lista"); var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) }; var img = Look.Get("imagem");
                bar.Children.Add(Small("Escolher imagem...", () => { var d = new Microsoft.Win32.OpenFileDialog { Title = "Escolher imagem de fundo", Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.jfif" }; if (d.ShowDialog(w) != true) return; Look.Set("imagem", d.FileName); if (Look.Image() == null) { Look.Set("imagem", img); Dialogs.Error("Não foi possível abrir essa imagem."); return; } Live(); Personal(); }));
                if (img != "") { var rm = Small("Remover", () => { Look.Set("imagem", ""); Live(); Personal(); }); rm.Margin = new Thickness(8, 0, 0, 0); bar.Children.Add(rm); var n = Ui.Label(System.IO.Path.GetFileName(img), 12, "Text2"); n.Margin = new Thickness(12, 0, 0, 0); n.MaxWidth = 180; bar.Children.Add(n); }
                per.Children.Add(bar); Slide(per, "Intensidade da imagem", "imagem.op", 5, 100, img != "", Live);

                Head(per, "Texto"); var fonts = new[] { "", "Segoe UI", "Calibri", "Verdana", "Georgia", "Comic Sans MS", "Consolas" }; var have = new HashSet<string>(Fonts.SystemFontFamilies.Select(f => f.Source), StringComparer.OrdinalIgnoreCase);
                per.Children.Add(Chips(fonts.Where(f => f == "" || have.Contains(f)).Select(f => (f, f == "" ? "Padrão" : f)).ToArray(), Look.Get("fonte"), true, v => { Look.Set("fonte", v); Live(); Personal(); }, true)); Slide(per, "Tamanho do texto da lista", "texto", 90, 130, true, Live);

                Head(per, "Forma"); var rd = C(per, "Cantos arredondados", Look.Round); rd.Click += (s, e) => { Look.Set("cantos", rd.IsChecked == true ? "1" : "0"); Live(); };
                var rs = Small("Restaurar aparência padrão", () => { Look.Reset(); Live(); Personal(); }); rs.HorizontalAlignment = HorizontalAlignment.Left; rs.Margin = new Thickness(0, 10, 0, 4); per.Children.Add(rs);
            }
            Personal();

            // ----- abas e botões -----
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Height = 470, Margin = new Thickness(0, 0, -14, 0) }; var tabs = new StackPanel { Orientation = Orientation.Horizontal }; var names = new[] { "Geral", "Personalização" }; var icons = new[] { "Settings", "Wallpaper" }; var heads = new List<Border>();
            void Tab(int i) { lastTab = i; for (int k = 0; k < heads.Count; k++) heads[k].Res(Border.BorderBrushProperty, k == i ? "AccentLine" : "Menu"); var c = i == 0 ? gen : per; c.Margin = new Thickness(0, 0, 18, 0); sv.Content = c; sv.ScrollToTop(); }
            for (int i = 0; i < names.Length; i++) { var k = i; var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(Icons.Make(icons[i], 16)); var l = Ui.Label(names[i], 13); l.Margin = new Thickness(8, 0, 0, 1); p.Children.Add(l); var b = Ui.Button(p, null, () => Tab(k), double.NaN, 34); b.Padding = new Thickness(12, 0, 12, 0); System.Windows.Automation.AutomationProperties.SetName(b, names[i]); var h = new Border { Child = b, BorderThickness = new Thickness(0, 0, 0, 2), Padding = new Thickness(0, 0, 0, 3), Margin = new Thickness(0, 0, 6, 0) }; heads.Add(h); tabs.Children.Add(h); }
            var line = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 4) }; line.Res(Border.BackgroundProperty, "Line"); DockPanel.SetDock(tabs, Dock.Top); DockPanel.SetDock(line, Dock.Top); root.Children.Add(tabs); root.Children.Add(line);
            var rt = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; rt.Children.Add(Dialogs.Btn("OK", true, () => { ok = true; w.Close(); })); rt.Children.Add(Dialogs.Btn("Cancelar", false, () => w.Close())); DockPanel.SetDock(rt, Dock.Bottom); root.Children.Add(rt); root.Children.Add(sv);
            Tab(startTab); w = Dialogs.Make("Configurações", root, 580); var sys = Look.SystemOn; w.Activated += (s, e) => { if (sys != Look.SystemOn) { sys = Look.SystemOn; Live(); Personal(); } }; w.ShowDialog();
            if (!ok) { Look.Load(before); App.LoadTheme(); return false; }
            Settings.ShowHidden = hid.IsChecked == true; Settings.ShowExt = ext.IsChecked == true; Settings.Checks = chk.IsChecked == true; Settings.Compact = cmp.IsChecked == true; Settings.Status = st.IsChecked == true; Settings.Save(); App.LoadTheme(); return true;
        }

        // ================= peças =================
        static void Head(Panel p, string t) => p.Children.Add(new TextBlock { Text = t, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 10) });
        static void Note(Panel p, string t) { var n = Ui.Label(t, 12, "Text2"); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(0, 6, 0, 10); p.Children.Add(n); }
        static Button Small(string t, Action a) { var b = new Button { Content = t, Style = (Style)Application.Current.Resources["Bordered"] }; b.Click += (s, e) => a(); return b; }

        static UIElement ThemeCard((string id, string name, bool? dark, string[] c) t, Action pick)
        {
            Brush B(string s) => (Brush)new BrushConverter().ConvertFromString(s); var sel = Look.Current.id == t.id;
            UIElement Mini(bool dark, string[] c)
            {
                c = c ?? (dark ? new[] { "#1C1C1C", "#2B2B2B", "#191919", "", "", "#3A3A3A" } : new[] { "#E8E8E8", "#F7F7F7", "#FFFFFF", "", "", "#E5E5E5" }); var g = new Grid { Background = B(c[2]) }; g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) }); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) }); g.RowDefinitions.Add(new RowDefinition());
                var a = new Border { Background = B(c[0]) }; var b = new Border { Background = B(c[1]) }; Grid.SetRow(b, 1); var x = new StackPanel { Margin = new Thickness(8, 6, 0, 0) }; Grid.SetRow(x, 2); foreach (var n in new[] { 46, 34, 40 }) x.Children.Add(new Border { Height = 3, Width = n, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4), Background = B(dark ? "#88FFFFFF" : "#66000000") }); g.Children.Add(a); g.Children.Add(b); g.Children.Add(x); return g;
            }
            var pic = new Grid { Width = 112, Height = 58, ClipToBounds = true }; if (t.dark == null) { pic.ColumnDefinitions.Add(new ColumnDefinition()); pic.ColumnDefinitions.Add(new ColumnDefinition()); var l = Mini(false, null); var r = Mini(true, null); Grid.SetColumn(r, 1); pic.Children.Add(l); pic.Children.Add(r); } else pic.Children.Add(Mini(t.dark.Value, t.c));
            var frame = new Border { Child = pic, BorderThickness = new Thickness(2) }; frame.Res(Border.BorderBrushProperty, sel ? "AccentLine" : "Line"); var s_ = new StackPanel(); s_.Children.Add(frame); var lb = Ui.Label(t.name, 12); lb.HorizontalAlignment = HorizontalAlignment.Center; lb.Margin = new Thickness(0, 4, 0, 0); if (sel) lb.FontWeight = FontWeights.SemiBold; s_.Children.Add(lb);
            var btn = Ui.Button(s_, null, pick, double.NaN, 90); btn.Padding = new Thickness(4); btn.Margin = new Thickness(0, 0, 4, 4); System.Windows.Automation.AutomationProperties.SetName(btn, "Tema " + t.name + (sel ? ", selecionado" : "")); return btn;
        }

        static UIElement Swatches(string key, string none, Action changed, Action wheel)
        {
            var p = new WrapPanel(); var cur = Look.Get(key); void Set(string v) { Look.Set(key, v); changed(); }
            var d = Chip(none, cur == "", () => Set("")); d.Margin = new Thickness(0, 0, 10, 6); p.Children.Add(d);
            foreach (var c in Colors_)
            {
                var on = cur.Equals(c, StringComparison.OrdinalIgnoreCase); var g = new Grid { Width = 26, Height = 26 }; g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = (Brush)new BrushConverter().ConvertFromString(c) }); if (on) { var k = Icons.Make("Check", 16); System.Windows.Documents.TextElement.SetForeground(k, Brushes.White); var h = new Grid(); System.Windows.Documents.TextElement.SetForeground(h, Brushes.White); h.Children.Add(k); g.Children.Add(h); }
                var b = Ui.Button(g, c, () => Set(c), 28, 34); p.Children.Add(b);
            }
            var box = new TextBox { Text = cur, Width = 70, Height = 30, Padding = new Thickness(6, 0, 6, 0), BorderThickness = new Thickness(1), Margin = new Thickness(4, 2, 0, 0), ToolTip = "Outra cor, no formato #RRGGBB (Enter para aplicar)", MaxLength = 7 }; box.Res(Control.BackgroundProperty, "Field").Res(Control.BorderBrushProperty, "Line"); System.Windows.Automation.AutomationProperties.SetName(box, "Outra cor em hexadecimal");
            void Commit() { var t = box.Text.Trim(); if (t != "" && t[0] != '#') t = "#" + t; if (t.Equals(Look.Get(key), StringComparison.OrdinalIgnoreCase)) return; if (t == "" || System.Text.RegularExpressions.Regex.IsMatch(t, "^#[0-9a-fA-F]{6}$")) Set(t); else box.Res(Control.BorderBrushProperty, "Warn"); }
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } }; 
            var hint = Ui.Label("#RRGGBB", 12, "Text2"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(11, 1, 0, 0); hint.Visibility = cur == "" ? Visibility.Visible : Visibility.Collapsed; box.TextChanged += (s, e) => hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            var bg = new Grid(); bg.Children.Add(box); bg.Children.Add(hint); p.Children.Add(bg);
            var more = Ui.Button(new Image { Source = ColorPicker.Wheel, Width = 22, Height = 22 }, "Abrir seletor de cores", wheel, 32, 32); more.Margin = new Thickness(4, 1, 0, 0); System.Windows.Automation.AutomationProperties.SetName(more, key == "pastas" ? "Abrir seletor de cor das pastas" : "Abrir seletor de cor de destaque"); p.Children.Add(more); return p;
        }

        static Button Chip(string t, bool on, Action a) { var b = Small(t, a); b.Height = 32; if (on) { b.Style = (Style)Application.Current.Resources["AccentBtn"]; System.Windows.Automation.AutomationProperties.SetName(b, t + ", selecionado"); } return b; }
        static UIElement Chips((string v, string t)[] o, string cur, bool enabled, Action<string> pick, bool fonts = false) { var p = new WrapPanel { IsEnabled = enabled }; if (!enabled) p.Opacity = .5; foreach (var x in o) { var b = Chip(x.t, x.v == cur, () => pick(x.v)); b.Margin = new Thickness(0, 0, 8, 6); if (fonts && x.v != "") b.FontFamily = new FontFamily(x.v); p.Children.Add(b); } return p; }

        static void Slide(Panel p, string label, string key, int min, int max, bool enabled, Action changed)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6), IsEnabled = enabled }; foreach (var x in new[] { 180.0, -1, 48 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
            var l = Ui.Label(label, 12.5); var v = Ui.Label(Look.Int(key, min, max) + "%", 12.5, "Text2"); v.HorizontalAlignment = HorizontalAlignment.Right; var s = new Slider { Minimum = min, Maximum = max, Value = Look.Int(key, min, max), SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1 }; System.Windows.Automation.AutomationProperties.SetName(s, label);
            s.ValueChanged += (o, e) => { Look.Set(key, ((int)s.Value).ToString()); v.Text = (int)s.Value + "%"; changed(); }; Grid.SetColumn(s, 1); Grid.SetColumn(v, 2); g.Children.Add(l); g.Children.Add(s); g.Children.Add(v); if (!enabled) g.Opacity = .6; p.Children.Add(g);
        }
    }
}
