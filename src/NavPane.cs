using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Explorador
{
    /// <summary>Painel de navegação: Início, Galeria, OneDrive, itens fixados, Este Computador e Rede.</summary>
    class NavPane : ScrollViewer
    {
        class Node { public Item It; public string Loc, Title, Icon; public int Depth; public bool CanExpand, Expanded, Pinned, Section; public Border Row; public StackPanel Kids; public Node Parent; public TextBlock Chev; public FrameworkElement ChevIcon; public Image Img; }
        readonly StackPanel root = new StackPanel { Margin = new Thickness(6, 6, 6, 10) };
        readonly List<Node> all = new List<Node>(); string current;
        public event Action<Item, string> Navigate, NewTab; public event Action<Item, bool> Menu; public event Action<IDataObject, string, DragDropEffects> Dropped;

        public NavPane()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; Content = root; Focusable = false; this.Res(BackgroundProperty, "BgSide");
            IconCache.Loaded += RefreshIcons; Theme.Changed += AllIcons; System.Windows.Automation.AutomationProperties.SetName(this, "Painel de Navegação");
        }
        public void Detach() { IconCache.Loaded -= RefreshIcons; Theme.Changed -= AllIcons; }
        void AllIcons() { foreach (var n in all) { SetIcon(n); Paint(n, false); } }

        public async Task Reload()
        {
            var open = new HashSet<string>(all.Where(n => n.Expanded).Select(n => n.Loc)); var first = all.Count == 0;
            List<Item> pins, drives;
            try { pins = await Sta.Run(Shell.Pinned); drives = await Sta.Run(Shell.Drives); } catch (Exception e) { Log.Write("painel", e); return; }
            root.Children.Clear(); all.Clear();
            Add(root, new Node { Loc = Loc.Home, Title = "Início", Icon = "Home" }); Add(root, new Node { Loc = Loc.Gallery, Title = "Galeria", Icon = "Gallery" });
            if (Known.OneDrive is string od) Add(root, new Node { Loc = od, Title = "OneDrive", Icon = "Cloud", CanExpand = true, It = Shell.FromFile(od) });
            Sep(); foreach (var p in pins) Add(root, new Node { Loc = p.Path, Title = p.Name, It = p, Pinned = true });
            Sep(); var pc = new Node { Loc = Loc.ThisPC, Title = "Este Computador", Icon = "Pc", CanExpand = true, Section = true }; Add(root, pc); if (first || open.Contains(Loc.ThisPC)) await Expand(pc, drives);
            Add(root, new Node { Loc = Loc.Network, Title = "Rede", Icon = "Network", CanExpand = true }); Add(root, new Node { Loc = Loc.Bin, Title = "Lixeira", Icon = "Bin" });
            foreach (var n in all.ToList()) if (n != pc && !n.Expanded && open.Contains(n.Loc) && !n.Pinned && n.CanExpand) await Expand(n, null);
            Select(current);
        }
        void Sep() { var b = new Border { Height = 1, Margin = new Thickness(8, 8, 8, 8) }; b.Res(Border.BackgroundProperty, "Line"); root.Children.Add(b); }

        void Add(Panel to, Node n)
        {
            var g = new Grid { Margin = new Thickness(n.Depth * 14, 0, 0, 0) }; foreach (var w in new[] { 22.0, 26, -1, 20 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var chev = new Border { Background = Brushes.Transparent, Child = Icons.Make("ChevR", 11, "Text2"), Visibility = n.CanExpand ? Visibility.Visible : Visibility.Hidden }; n.ChevIcon = (FrameworkElement)chev.Child; chev.Child.RenderTransformOrigin = new Point(.5, .5);
            chev.MouseLeftButtonDown += async (s, e) => { e.Handled = true; if (n.Expanded) Collapse(n); else await Expand(n, null); };
            g.Children.Add(chev); var ic = new Grid { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left };
            n.Img = new Image { Width = 16, Height = 16 }; ic.Children.Add(Icons.Make(n.Icon ?? (n.It != null && n.It.IsDrive ? "Drive" : "Folder"), 16)); ic.Children.Add(n.Img); Grid.SetColumn(ic, 1); g.Children.Add(ic);
            var t = Ui.Label(n.Title, 12.5); Grid.SetColumn(t, 2); g.Children.Add(t);
            if (n.Pinned) { var p = Icons.Make("Pin", 12, "Text2"); Grid.SetColumn(p, 3); g.Children.Add(p); }
            n.Row = new Border { Height = Settings.Compact ? 26 : 32, Background = Brushes.Transparent, Child = g, AllowDrop = true };
            n.Row.Res(Border.CornerRadiusProperty, "Rad");
            n.Row.MouseEnter += (s, e) => Paint(n, true); n.Row.MouseLeave += (s, e) => Paint(n, false);
            n.Row.MouseLeftButtonDown += async (s, e) => { e.Handled = true; if (e.ClickCount == 2 && n.CanExpand) { if (n.Expanded) Collapse(n); else await Expand(n, null); return; } Navigate?.Invoke(n.It, n.Loc); };
            n.Row.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; NewTab?.Invoke(n.It, n.Loc); } };
            n.Row.MouseRightButtonUp += (s, e) => { e.Handled = true; Menu?.Invoke(n.It ?? new Item { Path = n.Loc, Name = n.Title, IsFolder = true }, n.Pinned); };
            n.Row.DragOver += (s, e) => { var d = Dest(n); e.Effects = FileView.EffectFor(e, d); e.Handled = true; if (e.Effects != DragDropEffects.None) n.Row.Res(Border.BackgroundProperty, "NavSel"); }; n.Row.DragLeave += (s, e) => Paint(n, false);
            n.Row.Drop += (s, e) => { var d = Dest(n); var f = FileView.EffectFor(e, d); Paint(n, false); e.Handled = true; if (f != DragDropEffects.None) Dropped?.Invoke(e.Data, d, f); };
            System.Windows.Automation.AutomationProperties.SetName(n.Row, n.Title);
            n.Kids = new StackPanel(); to.Children.Add(n.Row); to.Children.Add(n.Kids); all.Add(n); SetIcon(n); Paint(n, false);
        }
        static string Dest(Node n) => n.Loc == Loc.Bin ? Loc.Bin : n.It != null && n.It.IsFs ? n.It.Path : null;
        void Paint(Node n, bool hover) { var sel = current != null && Loc.Same(n.Loc, current) && n == all.FirstOrDefault(x => Loc.Same(x.Loc, current)); if (sel) n.Row.Res(Border.BackgroundProperty, "NavSel"); else if (hover) n.Row.Res(Border.BackgroundProperty, "Hover"); else n.Row.Background = Brushes.Transparent; }
        void SetIcon(Node n)
        {
            var px = (int)Math.Round(16 * VisualTreeHelper.GetDpi(this).PixelsPerDip);
            // Início e Galeria só existem como objetos do shell no Windows 11; nos demais fica o ícone vetorial
            var src = n.It != null ? IconCache.Get(n.It, px, false) : n.Loc == Loc.Home ? Theme.Build >= 22000 ? IconCache.GetPath("::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}", px) : null : n.Loc == Loc.Gallery ? Theme.Build >= 22621 ? IconCache.GetPath("::{E88865EA-0E1C-4E20-9AA6-EDCD0212C87C}", px) : null : IconCache.GetPath(n.Loc, px);
            n.Img.Source = src; ((Grid)n.Img.Parent).Children[0].Visibility = src == null ? Visibility.Visible : Visibility.Hidden;
        }
        void RefreshIcons() { foreach (var n in all) if (n.Img.Source == null) SetIcon(n); }

        async Task Expand(Node n, List<Item> kids)
        {
            n.Expanded = true; n.ChevIcon.RenderTransform = new RotateTransform(90);
            if (kids == null) try { var p = n.It?.Pidl; kids = await Sta.Run(() => Shell.List(n.Loc, p)); } catch (Exception e) { Log.Write("expandir", e); kids = new List<Item>(); }
            n.Kids.Children.Clear(); var d = kids.Where(i => i.IsFolder).ToList(); if (!Loc.Same(n.Loc, Loc.ThisPC)) d.Sort((a, b) => Native.StrCmpLogicalW(a.Name, b.Name));
            foreach (var i in d.Take(2000)) Add(n.Kids, new Node { Loc = i.Path, Title = i.Name, It = i, Depth = n.Depth + 1, CanExpand = true, Parent = n });
            if (d.Count == 0) ((FrameworkElement)n.ChevIcon.Parent).Visibility = Visibility.Hidden;
        }
        void Collapse(Node n) { n.Expanded = false; n.ChevIcon.RenderTransform = null; void Drop(Node x) { foreach (var c in all.Where(a => a.Parent == x).ToList()) { Drop(c); all.Remove(c); } } Drop(n); n.Kids.Children.Clear(); }
        public void Select(string loc) { current = loc; foreach (var n in all) Paint(n, false); }
    }
}
