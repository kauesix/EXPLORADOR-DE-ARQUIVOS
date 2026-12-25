using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Explorador
{
    /// <summary>Barra de endereços: trilha clicável, menus de subpastas e modo de edição com sugestões.</summary>
    class AddressBar : Border
    {
        readonly StackPanel crumbs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) }; readonly TextBox box = new TextBox { Visibility = Visibility.Collapsed, FontSize = 12.5, Padding = new Thickness(8, 0, 8, 0) };
        readonly Popup pop; readonly ListBox list; string loc; bool closing;
        public event Action<string> Go, NewTab; public event Action<string> Submit; public event Action<IDataObject, string, DragDropEffects> Dropped;

        public AddressBar()
        {
            Height = 34; this.Res(CornerRadiusProperty, "Rad"); BorderThickness = new Thickness(1); this.Res(BackgroundProperty, "Field").Res(BorderBrushProperty, "FieldLine"); ClipToBounds = true;
            var g = new Grid { Background = Brushes.Transparent }; g.Children.Add(crumbs); g.Children.Add(box); Child = g; Cursor = Cursors.Arrow;
            MouseLeftButtonDown += (s, e) => { if (box.Visibility != Visibility.Visible) { e.Handled = true; Edit(); } }; SizeChanged += (s, e) => { if (e.WidthChanged) Show(loc); };
            list = new ListBox { MaxHeight = 320, BorderThickness = new Thickness(0), FontSize = 12.5 }; list.Res(Control.BackgroundProperty, "Menu").Res(Control.ForegroundProperty, "Text");
            var pb = new Border { Child = list, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(3) }; pb.Res(BackgroundProperty, "Menu").Res(BorderBrushProperty, "MenuLine");
            pop = new Popup { Child = pb, PlacementTarget = this, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = true }; g.Children.Add(pop);
            list.PreviewMouseLeftButtonUp += (s, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is string p) { Close(); Submit?.Invoke(p); } };
            box.LostKeyboardFocus += (s, e) => { if (!list.IsKeyboardFocusWithin) Close(); };
            box.TextChanged += (s, e) => { if (box.IsKeyboardFocused && !closing) Suggest(); };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; var t = list.SelectedItem as string ?? box.Text; if (!pop.IsOpen) t = box.Text; Close(); Submit?.Invoke(t); }
                else if (e.Key == Key.Escape) { e.Handled = true; if (pop.IsOpen) pop.IsOpen = false; else { Close(); Escaped?.Invoke(); } }
                else if (e.Key == Key.Down || e.Key == Key.Up) { e.Handled = true; if (!pop.IsOpen) Suggest(); var n = list.Items.Count; if (n > 0) { list.SelectedIndex = (list.SelectedIndex + (e.Key == Key.Down ? 1 : list.SelectedIndex < 0 ? 0 : n - 1) + n) % n; list.ScrollIntoView(list.SelectedItem); } }
                else if (e.Key == Key.Tab && pop.IsOpen && list.Items.Count > 0) { e.Handled = true; box.Text = (list.SelectedItem as string ?? (string)list.Items[0]).TrimEnd('\\') + "\\"; box.CaretIndex = box.Text.Length; }
            };
            System.Windows.Automation.AutomationProperties.SetName(box, "Barra de Endereços");
        }
        public event Action Escaped;

        static string Text(string l) => l == Loc.Home ? "Início" : l == Loc.Gallery ? "Galeria" : Loc.IsPath(l) ? l : Loc.Title(l);
        public void Edit() { closing = false; crumbs.Visibility = Visibility.Collapsed; box.Visibility = Visibility.Visible; box.Text = Text(loc); this.Res(BorderBrushProperty, "Accent"); box.Focus(); box.SelectAll(); }
        void Close() { closing = true; pop.IsOpen = false; box.Visibility = Visibility.Collapsed; crumbs.Visibility = Visibility.Visible; this.Res(BorderBrushProperty, "FieldLine"); }

        int gen;
        async void Suggest()
        {
            var my = ++gen; var t = Expand(box.Text); var i = t.LastIndexOf('\\'); if (i < 2 || t.StartsWith(@"\\")) { pop.IsOpen = false; return; } var dir = t.Substring(0, i + 1); var pre = t.Substring(i + 1);
            List<string> r; try { r = await System.Threading.Tasks.Task.Run(() => Shell.Find(dir, false).Where(f => (f.attr & 0x10) != 0 && Shell.Visible(f.attr) && f.name.StartsWith(pre, StringComparison.CurrentCultureIgnoreCase)).Select(f => dir + f.name).Take(60).ToList()); } catch (IOException) { return; }
            if (my != gen || closing) return; list.ItemsSource = r; list.SelectedIndex = -1; pop.Width = ActualWidth; pop.IsOpen = r.Count > 0;
        }
        /// <summary>Aceita variáveis (%TEMP%), "~", aspas e barras normais.</summary>
        public static string Expand(string s)
        {
            s = Environment.ExpandEnvironmentVariables((s ?? "").Trim().Trim('"')); if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) try { s = new Uri(s).LocalPath; } catch (UriFormatException) { }
            if (s == "~" || s.StartsWith("~\\") || s.StartsWith("~/")) s = Known.Profile + s.Substring(1);
            if (s.Length > 1 && s[1] == ':') s = s.Replace('/', '\\'); if (s.Length == 2 && s[1] == ':') s += "\\"; return s;
        }

        /// <summary>Trilha da raiz até a pasta atual; pastas conhecidas (Documentos, Downloads...) aparecem como raiz.</summary>
        public static List<KeyValuePair<string, string>> Chain(string l)
        {
            var r = new List<KeyValuePair<string, string>>(); var known = new[] { Known.Desktop, Known.Downloads, Known.Documents, Known.Pictures, Known.Music, Known.Videos, Known.OneDrive };
            for (var p = l; p != null && r.Count < 64; p = Loc.Parent(p)) { r.Insert(0, new KeyValuePair<string, string>(Loc.Title(p), p)); if (known.Any(k => k != null && Loc.Same(k, p))) break; }
            return r;
        }
        public void Show(string l)
        {
            loc = l; crumbs.Children.Clear(); if (l == null || ActualWidth < 60) return; if (box.Visibility == Visibility.Visible) Close();
            var chain = Chain(l); double avail = ActualWidth - 50, used = 0; var parts = new List<FrameworkElement>(); var hidden = new List<KeyValuePair<string, string>>();
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                var c = chain[i]; var row = new StackPanel { Orientation = Orientation.Horizontal }; var b = Ui.Button(Ui.Label(c.Key), null, () => Go?.Invoke(c.Value), double.NaN, 26); b.Padding = new Thickness(6, 0, 6, 1); ((TextBlock)b.Content).MaxWidth = Math.Max(60, avail - 40); b.AllowDrop = true;
                b.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; NewTab?.Invoke(c.Value); } };
                b.DragOver += (s, e) => { e.Effects = Loc.IsPath(c.Value) ? FileView.EffectFor(e, c.Value) : DragDropEffects.None; e.Handled = true; }; b.Drop += (s, e) => { var f = FileView.EffectFor(e, c.Value); e.Handled = true; if (f != DragDropEffects.None && Loc.IsPath(c.Value)) Dropped?.Invoke(e.Data, c.Value, f); };
                row.Children.Add(b); if (l != Loc.Home && l != Loc.Gallery) row.Children.Add(Chevron(c.Value, i + 1 < chain.Count ? chain[i + 1].Value : null)); row.Measure(new Size(double.PositiveInfinity, 40));
                if (used + row.DesiredSize.Width > avail && parts.Count > 0) { hidden = chain.Take(i + 1).ToList(); break; }
                used += row.DesiredSize.Width; parts.Insert(0, row);
            }
            if (hidden.Count > 0)
            {
                Button m = null; m = Ui.Button(Icons.Make("More", 14), "Mostrar pastas anteriores", () => Ui.Menu(Enumerable.Reverse(hidden).Select(h => (object)Ui.Item(h.Key, "Folder", () => Go?.Invoke(h.Value))).ToArray()).Below(m), 26, 26); crumbs.Children.Add(m);
            }
            else { var ic = Icons.Make(l == Loc.Home ? "Home" : l == Loc.Gallery ? "Gallery" : Loc.Same(l, Loc.Bin) ? "Bin" : Loc.Same(l, Loc.Network) ? "Network" : "Pc", 16); ic.Margin = new Thickness(6, 0, 4, 0); crumbs.Children.Add(ic); if (l != Loc.Home) { var v = Icons.Make("ChevR", 10, "Text2"); v.Margin = new Thickness(4, 0, 2, 0); crumbs.Children.Add(v); } }
            foreach (var p in parts) crumbs.Children.Add(p);
        }
        UIElement Chevron(string at, string next)
        {
            Button b = null; b = Ui.Button(Icons.Make("ChevR", 10, "Text2"), null, async () =>
            {
                List<Item> kids; try { kids = (await Sta.Run(() => Shell.List(at, null))).Where(i => i.IsFolder).ToList(); } catch (Exception e) { Log.Write("trilha", e); return; }
                if (!Loc.Same(at, Loc.ThisPC)) kids.Sort((x, y) => Native.StrCmpLogicalW(x.Name, y.Name)); if (kids.Count == 0) return;
                var m = Ui.Menu(kids.Take(300).Select(k => { var it = Ui.Item(k.Name, k.IsDrive ? "Drive" : "Folder", () => Go?.Invoke(k.Path)); if (next != null && Loc.Same(k.Path, next)) ((TextBlock)it.Header).FontWeight = FontWeights.SemiBold; return (object)it; }).ToArray()); m.MaxHeight = 480; m.Below(b);
            }, 18, 26); System.Windows.Automation.AutomationProperties.SetName(b, "Subpastas de " + Loc.Title(at)); return b;
        }
    }
}
