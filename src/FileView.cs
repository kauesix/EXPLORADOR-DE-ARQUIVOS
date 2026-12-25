using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Explorador
{
    enum ViewMode { XLarge, Large, Medium, Small, List, Details, Tiles, Content }

    class Column { public string Key, Title; public double Width; public bool Right; }

    /// <summary>
    /// Lista de arquivos desenhada à mão: só o que está na tela é desenhado, então pastas com
    /// dezenas de milhares de itens continuam rápidas. Cobre os oito modos de exibição, grupos,
    /// colunas, seleção por laço, arrastar e soltar, digitação para localizar e renomear no lugar.
    /// </summary>
    class FileView : Grid
    {
        class Group { public string Title; public int Start, Count; public bool Collapsed; public double Y, H; public ViewMode Mode; public int Cols; public double CellW, CellH; }

        public List<Item> Items = new List<Item>();
        readonly List<Group> groups = new List<Group>();
        public ViewMode Mode = ViewMode.Details;
        public string SortKey = "nome", GroupKey = ""; public bool SortDesc, GroupDesc;
        public List<Column> Columns = new List<Column>();
        public string Empty = "Esta pasta está vazia."; public bool Loading, HomeView;
        public string DropFolder; // destino ao soltar no espaço vazio
        public int Focus1 = -1; int anchor, hover = -1, dropOn = -1, hoverHeader = -1; bool showFocus;
        readonly HashSet<string> collapsed = new HashSet<string>();

        readonly Surface surf; readonly ScrollBar vbar, hbar; readonly TextBox edit; readonly Canvas overlay;
        double offX, offY, targetY, extentW, extentH; bool animating;
        static double K => Look.Scale;
        double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;

        public event Action SelectionChanged, ViewChanged, Interacted;
        public event Action<Item> Activated, MiddleClicked;
        public event Action<bool> MenuRequested; // true = Shift pressionado
        public event Action<Item, string> RenameCommitted;
        public event Action<IDataObject, string, DragDropEffects> Dropped;
        public Action<ContextMenu> HeaderMenu;

        class Surface : FrameworkElement
        {
            public FileView V; protected override void OnRender(DrawingContext dc) => V.Draw(dc);
            protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);
            class Peer : System.Windows.Automation.Peers.FrameworkElementAutomationPeer
            {
                public Peer(Surface s) : base(s) { }
                protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.List;
                protected override string GetNameCore() { var v = ((Surface)Owner).V; return v.Focus1 >= 0 && v.Focus1 < v.Items.Count ? v.Items[v.Focus1].Name : "Exibição de Itens, " + v.Items.Count + " itens"; }
            }
        }

        public FileView()
        {
            Background = null; ClipToBounds = true;
            surf = new Surface { V = this, Focusable = true, FocusVisualStyle = null, AllowDrop = true, SnapsToDevicePixels = true };
            TextOptions.SetTextFormattingMode(surf, TextFormattingMode.Display);
            vbar = new ScrollBar { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Arrow };
            hbar = new ScrollBar { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Arrow };
            overlay = new Canvas();
            edit = new TextBox { Visibility = Visibility.Collapsed, FontFamily = Theme.Font, FontSize = 12, Padding = new Thickness(1, 0, 1, 1), BorderThickness = new Thickness(1) };
            edit.Res(Control.BackgroundProperty, "Field").Res(Control.BorderBrushProperty, "Accent"); overlay.Children.Add(edit);
            Children.Add(surf); Children.Add(overlay); Children.Add(vbar); Children.Add(hbar);
            vbar.Scroll += (s, e) => { animating = false; offY = targetY = vbar.Value; Repaint(); }; hbar.Scroll += (s, e) => { offX = hbar.Value; Repaint(); };
            surf.SizeChanged += (s, e) => Relayout();
            surf.MouseLeftButtonDown += LeftDown; surf.MouseMove += Move; surf.MouseLeftButtonUp += LeftUp; surf.MouseLeave += (s, e) => { if (hover != -1 || hoverHeader != -1) { hover = hoverHeader = -1; Repaint(); } };
            surf.MouseRightButtonDown += RightDown; surf.MouseRightButtonUp += (s, e) => { e.Handled = true; if (HeaderHit(e.GetPosition(surf), out _, out _)) { ShowHeaderMenu(); return; } MenuRequested?.Invoke(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); };
            surf.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { var i = Hit(e.GetPosition(surf)); if (i >= 0) { e.Handled = true; MiddleClicked?.Invoke(Items[i]); } } };
            MouseWheel += Wheel; surf.KeyDown += Key_; surf.TextInput += TypeFind; surf.GotKeyboardFocus += (s, e) => Repaint(); surf.LostKeyboardFocus += (s, e) => Repaint();
            surf.LostMouseCapture += (s, e) => EndMarquee();
            surf.DragOver += DragOver_; surf.DragLeave += (s, e) => { dropOn = -1; Repaint(); }; surf.Drop += Drop_;
            edit.KeyDown += EditKey; edit.LostKeyboardFocus += (s, e) => EndRename(true);
            edit.TextChanged += (s, e) => SizeEditor();
            IconCache.Loaded += Repaint; Theme.Changed += Relayout;
            Columns = DefaultColumns("");
        }
        public void Detach() { IconCache.Loaded -= Repaint; Theme.Changed -= Relayout; CompositionTarget.Rendering -= Animate; }
        public void Repaint() => surf.InvalidateVisual();
        public void FocusList() => surf.Focus();
        public bool ListFocused => surf.IsKeyboardFocused;
        public bool Renaming => edit.Visibility == Visibility.Visible;

        // ================= colunas =================
        public static readonly Column[] AllColumns =
        {
            new Column { Key = "nome", Title = "Nome", Width = 300 }, new Column { Key = "data", Title = "Data de modificação", Width = 150 }, new Column { Key = "tipo", Title = "Tipo", Width = 170 },
            new Column { Key = "tamanho", Title = "Tamanho", Width = 100, Right = true }, new Column { Key = "criacao", Title = "Data de criação", Width = 150 }, new Column { Key = "pasta", Title = "Caminho da pasta", Width = 300 },
            new Column { Key = "original", Title = "Local Original", Width = 260 }, new Column { Key = "exclusao", Title = "Data de Exclusão", Width = 150 }, new Column { Key = "ext", Title = "Extensão de arquivo", Width = 120 },
        };
        static Column Clone(string k) { var c = AllColumns.First(x => x.Key == k); return new Column { Key = c.Key, Title = c.Title, Width = c.Width, Right = c.Right }; }
        public static List<Column> DefaultColumns(string kind)
        {
            var k = kind == "bin" ? "nome original exclusao tamanho tipo data" : kind == "search" ? "nome pasta data tipo tamanho" : kind == "home" ? "nome data pasta" : "nome data tipo tamanho";
            return k.Split(' ').Select(Clone).ToList();
        }
        public string ColumnState { get => string.Join(",", Columns.Select(c => c.Key + ":" + (int)c.Width)); set { try { var l = value.Split(',').Select(p => { var a = p.Split(':'); var c = Clone(a[0]); c.Width = Math.Max(40, int.Parse(a[1])); return c; }).ToList(); if (l.Count > 0) Columns = l; } catch (Exception e) when (e is FormatException || e is InvalidOperationException || e is IndexOutOfRangeException) { } } }
        static string Cell(Item i, string k, bool home)
        {
            switch (k)
            {
                case "data": return home ? Friendly(i.Modified) : Shell.FmtDate(i.Modified); case "tipo": return i.Type; case "tamanho": return i.IsFolder ? "" : Shell.FmtKB(i.Size);
                case "criacao": return Shell.FmtDate(i.Created); case "pasta": case "original": return i.Where; case "exclusao": return Shell.FmtDate(i.Deleted); case "ext": return i.Ext; default: return i.Name;
            }
        }
        static string Friendly(DateTime d) => d.Date == DateTime.Today ? "Hoje às " + d.ToString("t") : d.Date == DateTime.Today.AddDays(-1) ? "Ontem às " + d.ToString("t") : Shell.FmtDate(d);

        // ================= ordenar e agrupar =================
        static int Cmp(Item a, Item b, string k)
        {
            switch (k)
            {
                case "data": return a.Modified.CompareTo(b.Modified); case "criacao": return a.Created.CompareTo(b.Created); case "exclusao": return a.Deleted.CompareTo(b.Deleted);
                case "tipo": return string.Compare(a.Type, b.Type, StringComparison.CurrentCultureIgnoreCase); case "tamanho": return a.Size.CompareTo(b.Size);
                case "pasta": case "original": return Native.StrCmpLogicalW(a.Where ?? "", b.Where ?? ""); case "ext": return string.CompareOrdinal(a.Ext, b.Ext); default: return Native.StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
            }
        }
        static bool DescByDefault(string k) => k == "data" || k == "tamanho" || k == "criacao" || k == "exclusao";
        int Compare(Item a, Item b)
        {
            // Como no Explorer: pastas primeiro na direção natural da coluna (data e tamanho são decrescentes por padrão), por último na inversa.
            if (a.IsFolder != b.IsFolder && GroupKey != "data" && GroupKey != "criacao") return a.IsFolder == (SortDesc == DescByDefault(SortKey)) ? -1 : 1;
            var c = Cmp(a, b, SortKey); if (SortDesc) c = -c;
            return c != 0 ? c : Cmp(a, b, "nome");
        }
        static KeyValuePair<int, string> GroupOf(Item i, string key)
        {
            KeyValuePair<int, string> G(int n, string s) => new KeyValuePair<int, string>(n, s);
            switch (key)
            {
                case "nome":
                    var ch = i.Name.Length > 0 ? char.ToUpperInvariant(i.Name.Normalize(System.Text.NormalizationForm.FormD)[0]) : ' ';
                    return char.IsDigit(ch) ? G(1, "0 - 9") : ch >= 'A' && ch <= 'H' ? G(2, "A - H") : ch >= 'I' && ch <= 'P' ? G(3, "I - P") : ch >= 'Q' && ch <= 'Z' ? G(4, "Q - Z") : char.IsLetter(ch) ? G(5, "Outras letras") : G(0, "Outros");
                case "data": case "criacao":
                    var d = (key == "data" ? i.Modified : i.Created).Date; var t = DateTime.Today; var wk = t.AddDays(-(int)t.DayOfWeek);
                    return d > t ? G(9, "Data futura") : d == t ? G(8, "Hoje") : d == t.AddDays(-1) ? G(7, "Ontem") : d >= wk ? G(6, "No início desta semana") : d >= wk.AddDays(-7) ? G(5, "Semana passada") : d.Year == t.Year && d.Month == t.Month ? G(4, "No início deste mês")
                        : d >= new DateTime(t.Year, t.Month, 1).AddMonths(-1) ? G(3, "Mês passado") : d.Year == t.Year ? G(2, "No início deste ano") : G(1, "Há muito tempo");
                case "mes": var m = i.Modified; return G(m.Year * 12 + m.Month, m.ToString("MMMM 'de' yyyy"));
                case "tamanho":
                    if (i.IsFolder) return G(-1, "Não especificado"); var s = i.Size;
                    return s <= 0 ? G(0, "Vazio (0 KB)") : s <= 16384 ? G(1, "Minúsculo (0 - 16 KB)") : s <= 1 << 20 ? G(2, "Pequeno (16 KB - 1 MB)") : s <= 128L << 20 ? G(3, "Médio (1 - 128 MB)") : s <= 1L << 30 ? G(4, "Grande (128 MB - 1 GB)") : s <= 4L << 30 ? G(5, "Muito grande (1 - 4 GB)") : G(6, "Gigantesco (> 4 GB)");
                case "tipo": return G(0, i.Type); case "home": return i.IsFolder ? G(0, "Acesso rápido") : G(1, "Recentes");
                case "pc": return i.IsFs || i.IsDrive ? G(0, "Dispositivos e unidades") : G(1, "Outros dispositivos"); default: return G(0, null);
            }
        }

        public void SetItems(List<Item> list, bool keep)
        {
            HashSet<string> sel = null; string foc = null;
            if (keep) { sel = new HashSet<string>(Items.Where(i => i.Selected).Select(i => i.Path), StringComparer.OrdinalIgnoreCase); foc = Focus1 >= 0 && Focus1 < Items.Count ? Items[Focus1].Path : null; }
            else { offX = offY = targetY = 0; collapsed.Clear(); }
            Items = list; if (keep) foreach (var i in Items) i.Selected = sel.Contains(i.Path);
            Resort(foc); if (!keep) Focus1 = -1; anchor = Math.Max(0, Focus1);
            SelectionChanged?.Invoke();
        }
        public void Resort(string focusPath = null)
        {
            if (focusPath == null && Focus1 >= 0 && Focus1 < Items.Count) focusPath = Items[Focus1].Path;
            groups.Clear(); if (!HomeView) Items.Sort(Compare);
            if (GroupKey == "" || Mode == ViewMode.List && !HomeView) groups.Add(new Group { Count = Items.Count, Mode = Mode });
            else
            {
                var gs = Items.GroupBy(i => GroupOf(i, GroupKey)); var desc = GroupDesc || GroupKey == "data" || GroupKey == "criacao" || GroupKey == "mes";
                gs = desc && !(GroupDesc && (GroupKey == "data" || GroupKey == "criacao")) ? gs.OrderByDescending(g => g.Key.Key) : gs.OrderBy(g => g.Key.Key).ThenBy(g => g.Key.Value, StringComparer.CurrentCultureIgnoreCase);
                var n = new List<Item>(Items.Count);
                foreach (var g in gs) { var s = n.Count; n.AddRange(g); groups.Add(new Group { Title = g.Key.Value, Start = s, Count = n.Count - s, Collapsed = collapsed.Contains(g.Key.Value), Mode = HomeView ? (g.Key.Key == 0 ? ViewMode.Tiles : ViewMode.Details) : Mode }); }
                Items = n;
            }
            if (focusPath != null) Focus1 = Items.FindIndex(i => Loc.Same(i.Path, focusPath)); else if (Focus1 >= Items.Count) Focus1 = -1;
            hover = -1; Relayout();
        }

        // ================= layout =================
        bool Header => Mode == ViewMode.Details && !HomeView; const double HeadH = 32, GroupH = 38, Pad = 10;
        double Top => Header ? HeadH : 0; double ViewH => Math.Max(0, surf.ActualHeight - Top - (hbar.Visibility == Visibility.Visible ? 14 : 0)); double ViewW => Math.Max(50, surf.ActualWidth - 14);
        static int IconSize(ViewMode m) { switch (m) { case ViewMode.XLarge: return 256; case ViewMode.Large: return 96; case ViewMode.Medium: case ViewMode.Tiles: return 48; case ViewMode.Content: return 32; default: return 16; } }
        double ColsW => Columns.Sum(c => c.Width);

        public void Relayout()
        {
            double y = GroupKey == "" ? (Header ? 0 : 8) : 0, w = ViewW; extentW = 0;
            foreach (var g in groups)
            {
                g.Y = y; var head = g.Title != null ? GroupH : 0;
                switch (g.Mode)
                {
                    case ViewMode.Details: g.CellH = Math.Round((Settings.Compact ? 24 : 32) * Math.Max(1, K)); g.CellW = HomeView ? w - 2 * Pad : ColsW; if (!HomeView) extentW = ColsW + 2 * Pad; break;
                    case ViewMode.Content: g.CellH = Math.Round(60 * Math.Max(1, K)); g.CellW = w - 2 * Pad; break;
                    case ViewMode.List: case ViewMode.Small: g.CellH = Math.Round((Settings.Compact ? 24 : 30) * Math.Max(1, K)); g.CellW = NameW(g); break;
                    case ViewMode.Tiles: g.CellH = Math.Round((HomeView ? 76 : 70) * Math.Max(1, K)); g.CellW = Math.Round(262 * Math.Max(1, K)); break;
                    case ViewMode.Medium: g.CellW = 112; g.CellH = 70 + 34 * Math.Max(1, K); break;
                    case ViewMode.Large: g.CellW = 124; g.CellH = 118 + 34 * Math.Max(1, K); break;
                    default: g.CellW = 276; g.CellH = 278 + 34 * Math.Max(1, K); break;
                }
                g.Cols = g.Mode == ViewMode.Details || g.Mode == ViewMode.Content ? 1 : Math.Max(1, (int)((w - 2 * Pad) / g.CellW));
                if (g.Mode == ViewMode.List)
                {
                    var rows = Math.Max(1, (int)((surf.ActualHeight - 26) / g.CellH)); g.Cols = rows; // na lista, Cols guarda linhas por coluna
                    g.H = rows * g.CellH; extentW = Math.Ceiling(g.Count / (double)rows) * g.CellW + 2 * Pad; y += Math.Min(g.H, surf.ActualHeight - 26);
                }
                else { g.H = head + (g.Collapsed ? 0 : Math.Ceiling(g.Count / (double)g.Cols) * g.CellH) + (g.Title != null && !g.Collapsed ? 8 : 0); y += g.H; }
            }
            extentH = Mode == ViewMode.List && !HomeView ? 0 : y + 12;
            hbar.Visibility = extentW > w + 1 ? Visibility.Visible : Visibility.Collapsed; hbar.Maximum = Math.Max(0, extentW - w); hbar.ViewportSize = w; hbar.LargeChange = w * .9; hbar.Margin = new Thickness(0, 0, 14, 0);
            offX = Math.Min(offX, hbar.Maximum); hbar.Value = offX;
            vbar.Maximum = Math.Max(0, extentH - ViewH); vbar.ViewportSize = Math.Max(1, ViewH); vbar.LargeChange = ViewH * .9; vbar.Visibility = vbar.Maximum > 0 ? Visibility.Visible : Visibility.Collapsed; vbar.Margin = new Thickness(0, Top, 0, 0);
            offY = Math.Max(0, Math.Min(offY, vbar.Maximum)); targetY = Math.Max(0, Math.Min(targetY, vbar.Maximum)); if (!animating) targetY = offY; vbar.Value = offY; Repaint();
        }
        double NameW(Group g)
        {
            if (g.Mode == ViewMode.Small) return 230; var n = 0; string s = "";
            for (int i = g.Start; i < g.Start + g.Count; i++) if (Items[i].Name.Length > n) { n = Items[i].Name.Length; s = Items[i].Name; }
            return Math.Max(120, Math.Min(360, Txt(s, 12, Theme.Text).WidthIncludingTrailingWhitespace * 1.08 + 52));
        }
        Group GroupAt(int i) => groups.FirstOrDefault(g => i >= g.Start && i < g.Start + g.Count);
        Rect RectOf(int i) => RectOf(GroupAt(i), i);
        Rect RectOf(Group g, int i)
        {
            if (g == null) return Rect.Empty; int k = i - g.Start; double x0 = Pad - offX, y0 = Top + g.Y + (g.Title != null ? GroupH : 0) - offY;
            if (g.Mode == ViewMode.List) return new Rect(x0 + k / g.Cols * g.CellW, y0 + k % g.Cols * g.CellH, g.CellW, g.CellH);
            return new Rect(x0 + k % g.Cols * g.CellW, y0 + k / g.Cols * g.CellH, g.CellW, g.CellH);
        }
        /// <summary>Área clicável: em ícones e detalhes há folga para poder iniciar o laço entre os itens.</summary>
        Rect Body(Group g, Rect r) => g.Mode == ViewMode.Details || g.Mode == ViewMode.Content ? new Rect(r.X, r.Y + (Settings.Compact ? 0 : 1), r.Width, r.Height - (Settings.Compact ? 0 : 2)) : new Rect(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
        int Hit(Point p)
        {
            if (p.Y < Top) return -1;
            foreach (var g in groups)
            {
                if (g.Collapsed) continue; double x = p.X - Pad + offX, y = p.Y - Top + offY - g.Y - (g.Title != null ? GroupH : 0); if (x < 0 || y < 0) continue; int k;
                if (g.Mode == ViewMode.List) { int c = (int)(x / g.CellW), r = (int)(y / g.CellH); if (r >= g.Cols) continue; k = c * g.Cols + r; }
                else { int c = (int)(x / g.CellW), r = (int)(y / g.CellH); if (c >= g.Cols) continue; k = r * g.Cols + c; }
                if (k < g.Count && Body(g, RectOf(g, g.Start + k)).Contains(p)) return g.Start + k;
            }
            return -1;
        }
        Group HitGroup(Point p) => p.Y < Top ? null : groups.FirstOrDefault(g => g.Title != null && p.Y - Top + offY >= g.Y && p.Y - Top + offY < g.Y + GroupH);
        public void EnsureVisible(int i)
        {
            if (i < 0 || i >= Items.Count) return; var g = GroupAt(i); if (g == null) return;
            if (g.Collapsed) { g.Collapsed = false; collapsed.Remove(g.Title); Relayout(); }
            var r = RectOf(g, i); r.Offset(0, offY - targetY);
            if (g.Mode == ViewMode.List) { if (r.Left < 0) offX += r.Left - Pad; else if (r.Right > ViewW) offX += r.Right - ViewW + Pad; offX = Math.Max(0, Math.Min(offX, hbar.Maximum)); hbar.Value = offX; }
            else { var t = targetY; if (r.Top < Top) t += r.Top - Top - (i == 0 ? 60 : 0); else if (r.Bottom > Top + ViewH) t += r.Bottom - Top - ViewH; if (t != targetY) { animating = false; offY = targetY = Math.Max(0, Math.Min(t, vbar.Maximum)); vbar.Value = offY; } }
            Repaint();
        }
        public double ScrollPos { get => offY; set { animating = false; offY = targetY = Math.Max(0, Math.Min(value, vbar.Maximum)); vbar.Value = offY; Repaint(); } }

        // ================= desenho =================
        FormattedText Txt(string s, double size, Brush b, double maxW = 0, int lines = 1, bool bold = false, TextAlignment al = TextAlignment.Left)
        {
            var t = new FormattedText(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Theme.Bold : Theme.Face, size * K, b, null, TextFormattingMode.Display, Dpi) { Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = lines, TextAlignment = al };
            if (maxW > 0) t.MaxTextWidth = maxW; return t;
        }
        static void Glyph(DrawingContext dc, string n, Rect r, Brush b) { dc.PushTransform(new MatrixTransform(r.Width / 20, 0, 0, r.Height / 20, r.X, r.Y)); dc.DrawGeometry(b, null, Icons.Geo(n)); dc.Pop(); }

        void Draw(DrawingContext dc)
        {
            double W = surf.ActualWidth, H = surf.ActualHeight; if (W <= 0 || H <= 0) return;
            // o fundo (cor, transparência ou imagem) é da janela
            if (Items.Count == 0) { var t = Txt(Loading ? "Trabalhando nisso..." : Empty, 12.5, Theme.Text2, W - 20, 3, false, TextAlignment.Center); dc.DrawText(t, new Point(10, Top + 24)); }
            dc.PushClip(new RectangleGeometry(new Rect(0, Top, W, Math.Max(0, H - Top))));
            foreach (var g in groups)
            {
                double gy = Top + g.Y - offY; if (gy > H) break; if (gy + g.H < Top && g.Mode != ViewMode.List) continue;
                if (g.Title != null)
                {
                    Glyph(dc, g.Collapsed ? "ChevR" : "ChevD", new Rect(Pad + 2, gy + 14, 12, 12), Theme.Text2);
                    var t = Txt(g.Title, 12.5, Theme.Text, 0, 1, HomeView); dc.DrawText(t, new Point(Pad + 22, gy + 11));
                    if (!HomeView) { var c = Txt("(" + g.Count + ")", 12, Theme.Text2); dc.DrawText(c, new Point(Pad + 28 + t.Width, gy + 11)); }
                }
                if (g.Collapsed || g.Count == 0) continue;
                int first, last;
                if (g.Mode == ViewMode.List) { first = Math.Max(0, (int)((offX - Pad) / g.CellW)) * g.Cols; last = ((int)((offX + W) / g.CellW) + 1) * g.Cols; }
                else { var y0 = gy + (g.Title != null ? GroupH : 0); first = Math.Max(0, (int)((Top - y0) / g.CellH)) * g.Cols; last = ((int)((H - y0) / g.CellH) + 1) * g.Cols; }
                for (int k = first; k < Math.Min(last, g.Count); k++) DrawItem(dc, g, g.Start + k);
            }
            if (marquee) { var r = MarqueeRect(); dc.DrawRectangle(Theme.Marquee, new Pen(Theme.MarqueeLine, 1), r); }
            dc.Pop();
            if (Header) DrawHeader(dc, W);
        }

        void DrawHeader(DrawingContext dc, double W)
        {
            double x = Pad - offX;
            for (int i = 0; i < Columns.Count; i++)
            {
                var c = Columns[i]; var r = new Rect(x, 0, c.Width, HeadH - 1);
                if (hoverHeader == i) dc.DrawRoundedRectangle(Theme.Hover, null, new Rect(r.X, 3, r.Width - 1, HeadH - 6), Theme.Radius, Theme.Radius);
                var lead = i == 0 ? (Settings.Checks ? 32 : 10) : 8;
                if (c.Width > 24) { var t = Txt(c.Title, 12, Theme.Text2, Math.Max(10, c.Width - lead - 8), 1, false, c.Right ? TextAlignment.Right : TextAlignment.Left); dc.DrawText(t, new Point(x + lead, (HeadH - t.Height) / 2)); }
                if (SortKey == c.Key) Glyph(dc, SortDesc ? "ChevD" : "ChevU", new Rect(x + c.Width / 2 - 5, -1, 10, 10), Theme.Text2);
                x += c.Width; dc.DrawRectangle(Theme.Line, null, new Rect(x - 1, 8, 1, HeadH - 16));
            }
            if (Settings.Checks && Items.Count > 0) DrawCheck(dc, new Point(Pad + 6 - offX, (HeadH - 16) / 2), SelectedCount == Items.Count);
        }
        void DrawCheck(DrawingContext dc, Point p, bool on)
        {
            var r = new Rect(p.X, p.Y, 16, 16); dc.DrawRoundedRectangle(on ? Theme.Accent : Theme.Bg, new Pen(on ? (Brush)Application.Current.Resources["AccentLine"] : Theme.Text2, 1), r, 3, 3);
            if (on) Glyph(dc, "Check", new Rect(p.X + 2, p.Y + 2, 12, 12), (Brush)Application.Current.Resources["OnAccent"]);
        }

        void DrawItem(DrawingContext dc, Group g, int i)
        {
            var it = Items[i]; var cell = RectOf(g, i); var r = Body(g, cell); var m = g.Mode; if (r.Bottom < Top || r.Top > surf.ActualHeight) return;
            var bg = i == dropOn ? Theme.Selected : it.Selected ? (hover == i ? Theme.SelHover : Theme.Selected) : hover == i ? Theme.Hover : null;
            if (bg != null) dc.DrawRoundedRectangle(bg, null, r, Theme.Radius, Theme.Radius);
            if (showFocus && i == Focus1 && surf.IsKeyboardFocused) { var f = r; f.Inflate(-.5, -.5); dc.DrawRoundedRectangle(null, new Pen(Theme.Text2, 1), f, Theme.Radius, Theme.Radius); }
            var dim = it.Hidden || FileOps.CutPaths.Count > 0 && FileOps.CutPaths.Contains(it.Path); int s = IconSize(m);
            var editing = Renaming && editItem == it;
            if (m == ViewMode.Details || m == ViewMode.Small || m == ViewMode.List)
            {
                double x = r.X + (Settings.Checks ? 32 : 10); var iy = r.Y + (r.Height - 16) / 2;
                DrawIcon(dc, it, new Rect(x, iy, 16, 16), dim); x += 24;
                if (m != ViewMode.Details || HomeView && Columns.Count == 0) { if (!editing) { var t = Txt(it.Name, 12, Theme.Text, Math.Max(10, r.Right - x - 6)); dc.DrawText(t, new Point(x, r.Y + (r.Height - t.Height) / 2)); } }
                else
                {
                    double cx = r.X, scale = HomeView ? r.Width / Math.Max(1, ColsW) : 1;
                    foreach (var c in Columns)
                    {
                        var first = c.Key == "nome"; var cw = c.Width * scale; var tx = first && cx == r.X ? x : cx + 8; var w = cx + cw - tx - 8;
                        if (w > 8 && !(first && editing) && cx < surf.ActualWidth) { var str = Cell(it, c.Key, HomeView); if (!string.IsNullOrEmpty(str)) { var t = Txt(str, 12, first ? Theme.Text : Theme.Text2, w, 1, false, c.Right ? TextAlignment.Right : TextAlignment.Left); dc.DrawText(t, new Point(tx, r.Y + (r.Height - t.Height) / 2)); } }
                        cx += cw;
                    }
                }
            }
            else if (m == ViewMode.Tiles || m == ViewMode.Content)
            {
                double pad = Settings.Checks && m == ViewMode.Content ? 34 : 10; DrawIcon(dc, it, new Rect(r.X + pad, r.Y + (r.Height - s) / 2, s, s), dim); double x = r.X + pad + s + 10, w = r.Right - x - 8;
                if (m == ViewMode.Content)
                {
                    if (!editing) { var a = Txt(it.Name, 12.5, Theme.Text, Math.Max(20, w * .5)); dc.DrawText(a, new Point(x, r.Y + 11)); }
                    dc.DrawText(Txt("Tipo: " + it.Type, 12, Theme.Text2, Math.Max(20, w * .5)), new Point(x, r.Y + 11 + 20 * K));
                    dc.DrawText(Txt("Data de modificação: " + Shell.FmtDate(it.Modified), 12, Theme.Text2, Math.Max(20, w * .45)), new Point(x + w * .55, r.Y + 11));
                    if (it.Size >= 0) dc.DrawText(Txt("Tamanho: " + Shell.FmtSize(it.Size), 12, Theme.Text2, Math.Max(20, w * .45)), new Point(x + w * .55, r.Y + 11 + 20 * K));
                    dc.DrawRectangle(Theme.Line, null, new Rect(r.X, cell.Bottom - 1, r.Width, 1));
                }
                else if (it.IsDrive)
                {
                    if (!editing) dc.DrawText(Txt(it.Name, 12, Theme.Text, w), new Point(x, r.Y + 8));
                    if (it.Total > 0)
                    {
                        var used = 1 - it.Free / (double)it.Total; var bar = new Rect(x, r.Y + 10 + 17 * K, w - 4, 12); dc.DrawRoundedRectangle(Theme.BarBg, null, bar, 2, 2);
                        dc.DrawRoundedRectangle(it.Free < it.Total * .1 ? (Brush)Application.Current.Resources["Warn"] : Theme.Accent, null, new Rect(bar.X, bar.Y, Math.Max(2, bar.Width * used), bar.Height), 2, 2);
                        dc.DrawText(Txt(Shell.FmtSize(it.Free) + " livre(s) de " + Shell.FmtSize(it.Total), 12, Theme.Text2, w), new Point(x, r.Y + 26 + 17 * K));
                    }
                }
                else
                {
                    var l3 = HomeView ? ParentName(it) : it.Size >= 0 ? Shell.FmtSize(it.Size) : null; var l2 = HomeView ? null : it.Type; var lh = 17 * K; var h = lh * (1 + (l2 != null ? 1 : 0) + (l3 != null ? 1 : 0)); var y = r.Y + (r.Height - h) / 2;
                    if (!editing) dc.DrawText(Txt(it.Name, 12, Theme.Text, w), new Point(x, y)); y += lh; if (l2 != null) { dc.DrawText(Txt(l2, 12, Theme.Text2, w), new Point(x, y)); y += lh; } if (l3 != null) dc.DrawText(Txt(l3, 12, Theme.Text2, w), new Point(x, y));
                }
            }
            else
            {
                DrawIcon(dc, it, new Rect(r.X + (r.Width - s) / 2, r.Y + 6, s, s), dim);
                if (!editing) dc.DrawText(Txt(it.Name, 12, Theme.Text, r.Width - 8, m == ViewMode.Medium ? 2 : 2, false, TextAlignment.Center), new Point(r.X + 4, r.Y + s + 11));
            }
            if (Settings.Checks && (it.Selected || hover == i) && !HomeView) DrawCheck(dc, CheckPos(g, r), it.Selected);
        }
        static string ParentName(Item i) { var p = System.IO.Path.GetDirectoryName(i.Path.TrimEnd('\\')); return p != null && Loc.Same(p, Known.Profile) ? "Armazenado localmente" : p ?? ""; }
        Point CheckPos(Group g, Rect r) => g.Mode == ViewMode.Details || g.Mode == ViewMode.Content || g.Mode == ViewMode.List || g.Mode == ViewMode.Small ? new Point(r.X + 6, r.Y + (r.Height - 16) / 2) : new Point(r.X + 4, r.Y + 4);

        void DrawIcon(DrawingContext dc, Item it, Rect box, bool dim)
        {
            var img = IconCache.Get(it, (int)Math.Round(box.Width * Dpi), box.Width >= 40);
            if (dim) dc.PushOpacity(.5);
            if (img == null) Glyph(dc, it.IsDrive ? "Drive" : it.IsFolder ? "Folder" : "Doc", box.Width > 48 ? new Rect(box.X + box.Width * .15, box.Y + box.Height * .15, box.Width * .7, box.Height * .7) : box, Theme.Text2);
            else
            {
                double w = img.Width, h = img.Height; if (img is System.Windows.Media.Imaging.BitmapSource b) { w = b.PixelWidth / Dpi; h = b.PixelHeight / Dpi; }
                var k = Math.Min(box.Width / w, box.Height / h); if (k > 1 && w >= box.Width * .55) k = Math.Min(k, 1.5); else if (k > 1 && it.IsImage) k = 1; w *= k; h *= k;
                dc.DrawImage(img, new Rect(Math.Round(box.X + (box.Width - w) / 2), Math.Round(box.Y + (box.Height > 90 && it.IsImage ? box.Height - h : (box.Height - h) / 2)), w, h));
            }
            if (it.Ext == ".lnk" && it.IsFs) { var q = Math.Max(8, Math.Min(18, box.Width * .38)); var a = new Rect(box.X, box.Bottom - q, q, q); dc.DrawRoundedRectangle(Brushes.White, new Pen(Theme.Line, .5), a, 1, 1); Glyph(dc, "Forward", a, Brushes.RoyalBlue); }
            if (dim) dc.Pop();
        }

        // ================= seleção =================
        public int SelectedCount => Items.Count(i => i.Selected);
        public List<Item> Selection => Items.Where(i => i.Selected).ToList();
        void Sel(Action a) { a(); SelectionChanged?.Invoke(); Repaint(); }
        public void SelectAll() => Sel(() => { foreach (var i in Items) i.Selected = true; });
        public void SelectNone() => Sel(() => { foreach (var i in Items) i.Selected = false; });
        public void Invert() => Sel(() => { foreach (var i in Items) i.Selected = !i.Selected; });
        void Only(int i) { foreach (var x in Items) x.Selected = false; if (i >= 0) Items[i].Selected = true; }
        void Range(int a, int b, bool add) { if (!add) foreach (var x in Items) x.Selected = false; for (int i = Math.Max(0, Math.Min(a, b)); i <= Math.Max(a, b) && i < Items.Count; i++) Items[i].Selected = true; }
        public bool SelectPaths(ICollection<string> paths, bool rename = false)
        {
            var set = new HashSet<string>(paths.Select(p => p.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase); var first = -1;
            for (int i = 0; i < Items.Count; i++) { Items[i].Selected = set.Contains(Items[i].Path.TrimEnd('\\')); if (Items[i].Selected && first < 0) first = i; }
            SelectionChanged?.Invoke(); if (first < 0) { Repaint(); return false; }
            Focus1 = anchor = first; EnsureVisible(first); if (rename) { FocusList(); BeginRename(); }
            return true;
        }

        // ================= mouse =================
        Point down; bool maybeDrag, marquee; int pendingSelect = -1; HashSet<Item> marqueeBase; Point marqueeStart; int resizeCol = -1; double resizeStart, resizeW; bool headerDown;
        DispatcherTimer renameTimer; DispatcherTimer autoScroll;

        bool HeaderHit(Point p, out int col, out bool edge)
        {
            col = -1; edge = false; if (!Header || p.Y >= HeadH) return false; double x = Pad - offX;
            for (int i = 0; i < Columns.Count; i++) { x += Columns[i].Width; if (Math.Abs(p.X - x) <= 5) { col = i; edge = true; return true; } if (p.X < x) { col = i; return true; } }
            return true;
        }
        void LeftDown(object s, MouseButtonEventArgs e)
        {
            Interacted?.Invoke(); if (Renaming) EndRename(true); surf.Focus(); renameTimer?.Stop(); var p = e.GetPosition(surf); down = p; showFocus = false; e.Handled = true;
            if (HeaderHit(p, out var col, out var edge))
            {
                if (Settings.Checks && p.X < Pad + 26 - offX) { if (SelectedCount == Items.Count) SelectNone(); else SelectAll(); return; }
                if (edge) { if (e.ClickCount == 2) { AutoSize(col); return; } resizeCol = col; resizeStart = p.X; resizeW = Columns[col].Width; surf.CaptureMouse(); }
                else headerDown = col >= 0; return;
            }
            var g = HitGroup(p); var i = Hit(p);
            if (i < 0 && g != null && !(Mode == ViewMode.List && !HomeView))
            {
                if (p.X < Pad + 22 || e.ClickCount == 2) { g.Collapsed = !g.Collapsed; if (g.Collapsed) collapsed.Add(g.Title); else collapsed.Remove(g.Title); Relayout(); }
                else { Sel(() => { Only(-1); for (int k = g.Start; k < g.Start + g.Count; k++) Items[k].Selected = true; }); }
                return;
            }
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (i >= 0)
            {
                if (e.ClickCount == 2 && !ctrl && !shift) { maybeDrag = false; Only(i); Focus1 = i; SelectionChanged?.Invoke(); Repaint(); Activated?.Invoke(Items[i]); return; }
                var body = Body(GroupAt(i), RectOf(i)); var ck = CheckPos(GroupAt(i), body);
                if (Settings.Checks && !HomeView && new Rect(ck.X - 3, ck.Y - 3, 22, 22).Contains(p)) { Sel(() => Items[i].Selected = !Items[i].Selected); Focus1 = anchor = i; return; }
                maybeDrag = true; pendingSelect = -1;
                if (shift) Sel(() => Range(anchor, i, ctrl));
                else if (ctrl) { Sel(() => Items[i].Selected = !Items[i].Selected); anchor = i; }
                else if (Items[i].Selected) { pendingSelect = i; anchor = i; }
                else { Sel(() => Only(i)); anchor = i; wasSelected = false; }
                if (pendingSelect == i) wasSelected = SelectedCount == 1;
                Focus1 = i;
            }
            else
            {
                marqueeBase = ctrl || shift ? new HashSet<Item>(Items.Where(x => x.Selected)) : new HashSet<Item>(); if (!ctrl && !shift && SelectedCount > 0) SelectNone();
                marqueeStart = new Point(p.X + offX, p.Y + offY); marquee = true; surf.CaptureMouse();
                autoScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; autoScroll.Tick += (a, b) => { var q = Mouse.GetPosition(surf); double d = q.Y < Top ? q.Y - Top : q.Y > surf.ActualHeight ? q.Y - surf.ActualHeight : 0; if (d != 0) { ScrollPos = offY + d; UpdateMarquee(q); } }; autoScroll.Start();
            }
            Repaint();
        }
        bool wasSelected; Point marqueeEnd;
        Rect MarqueeRect() { var a = new Point(marqueeStart.X - offX, marqueeStart.Y - offY); var b = marqueeEnd; return new Rect(new Point(Math.Round(a.X) + .5, Math.Round(a.Y) + .5), new Point(Math.Round(b.X) + .5, Math.Round(b.Y) + .5)); }
        void UpdateMarquee(Point p)
        {
            marqueeEnd = p; var r = MarqueeRect(); var ch = false; if (r.Width < 3 && r.Height < 3) return;
            foreach (var g in groups) for (int k = 0; k < g.Count && !g.Collapsed; k++) { var i = g.Start + k; var hit = Body(g, RectOf(g, i)).IntersectsWith(r); var want = hit ^ marqueeBase.Contains(Items[i]); if (Items[i].Selected != want) { Items[i].Selected = want; ch = true; } }
            if (ch) SelectionChanged?.Invoke(); Repaint();
        }
        void EndMarquee() { if (!marquee) return; marquee = false; autoScroll?.Stop(); Repaint(); }

        void Move(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(surf);
            if (resizeCol >= 0) { Columns[resizeCol].Width = Math.Max(40, resizeW + p.X - resizeStart); Relayout(); return; }
            if (marquee) { UpdateMarquee(p); return; }
            if (maybeDrag && e.LeftButton == MouseButtonState.Pressed && (Math.Abs(p.X - down.X) > SystemParameters.MinimumHorizontalDragDistance || Math.Abs(p.Y - down.Y) > SystemParameters.MinimumVerticalDragDistance)) { maybeDrag = false; pendingSelect = -1; StartDrag(); return; }
            var hh = HeaderHit(p, out var col, out var edge); surf.Cursor = hh && edge ? Cursors.SizeWE : null;
            var h = hh ? -1 : Hit(p); var c = hh && !edge ? col : -1;
            if (h != hover || c != hoverHeader) { hover = h; hoverHeader = c; surf.ToolTip = null; Repaint(); }
        }
        void LeftUp(object s, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(surf);
            if (resizeCol >= 0) { resizeCol = -1; surf.ReleaseMouseCapture(); ViewChanged?.Invoke(); return; }
            if (headerDown) { headerDown = false; if (HeaderHit(p, out var col, out var edge) && !edge && col >= 0) SortBy(Columns[col].Key); return; }
            if (marquee) { EndMarquee(); surf.ReleaseMouseCapture(); }
            if (pendingSelect >= 0 && pendingSelect < Items.Count && maybeDrag)
            {
                var i = pendingSelect; Sel(() => Only(i));
                if (wasSelected && NameRect(i).Contains(p) && !HomeView)
                {   // segundo clique lento no nome: renomear
                    renameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Native.GetDoubleClickTime() + 50) };
                    renameTimer.Tick += (a, b) => { renameTimer.Stop(); if (SelectedCount == 1 && Focus1 == i) BeginRename(); }; renameTimer.Start();
                }
            }
            pendingSelect = -1; maybeDrag = false;
        }
        void RightDown(object s, MouseButtonEventArgs e)
        {
            Interacted?.Invoke(); if (Renaming) EndRename(true); surf.Focus(); var p = e.GetPosition(surf); if (HeaderHit(p, out _, out _)) return; var i = Hit(p);
            if (i < 0) SelectNone(); else if (!Items[i].Selected) { Sel(() => Only(i)); Focus1 = anchor = i; }
        }
        void Wheel(object s, MouseWheelEventArgs e)
        {
            e.Handled = true; if (Renaming) EndRename(true);
            if (Keyboard.Modifiers == ModifierKeys.Control && !HomeView)
            {
                var o = new[] { ViewMode.Content, ViewMode.Tiles, ViewMode.Details, ViewMode.List, ViewMode.Small, ViewMode.Medium, ViewMode.Large, ViewMode.XLarge }; var k = Array.IndexOf(o, Mode) + Math.Sign(e.Delta);
                if (k >= 0 && k < o.Length) SetMode(o[k]); return;
            }
            if (Mode == ViewMode.List && !HomeView || Keyboard.Modifiers == ModifierKeys.Shift) { offX = Math.Max(0, Math.Min(hbar.Maximum, offX - e.Delta)); hbar.Value = offX; Repaint(); return; }
            targetY = Math.Max(0, Math.Min(vbar.Maximum, targetY - e.Delta / 120.0 * Math.Max(1, SystemParameters.WheelScrollLines) * 32));
            if (!animating) { animating = true; CompositionTarget.Rendering += Animate; }
        }
        void Animate(object s, EventArgs e)
        {
            if (animating) { offY += (targetY - offY) * .35; if (Math.Abs(targetY - offY) < .6) { offY = targetY; animating = false; } vbar.Value = offY; Repaint(); }
            if (!animating) CompositionTarget.Rendering -= Animate;
        }
        public void SetMode(ViewMode m) { Mode = m; offY = targetY = offX = 0; Resort(); if (Focus1 >= 0) EnsureVisible(Focus1); ViewChanged?.Invoke(); }
        public void SortBy(string k) { if (SortKey == k) SortDesc = !SortDesc; else { SortKey = k; SortDesc = DescByDefault(k); } Resort(); ViewChanged?.Invoke(); }
        public void SetSort(string k, bool d) { SortKey = k; SortDesc = d; Resort(); ViewChanged?.Invoke(); }
        public void SetGroup(string k, bool d) { GroupKey = k; GroupDesc = d; Resort(); ViewChanged?.Invoke(); }
        void AutoSize(int c) { var k = Columns[c].Key; var w = Items.Count == 0 ? 60 : Items.OrderByDescending(i => (Cell(i, k, false) ?? "").Length).Take(30).Max(i => Txt(Cell(i, k, false), 12, Theme.Text).WidthIncludingTrailingWhitespace); Columns[c].Width = Math.Max(60, w + (k == "nome" ? 60 : 24)); Relayout(); ViewChanged?.Invoke(); }
        void ShowHeaderMenu()
        {
            var m = Ui.Menu(); var fit = Ui.Item("Dimensionar Todas as Colunas para Caber", null, () => { for (int i = 0; i < Columns.Count; i++) AutoSize(i); }); m.Items.Add(fit); m.Items.Add(new Separator());
            foreach (var c in AllColumns)
            {
                var on = Columns.Any(x => x.Key == c.Key); if (!on && (c.Key == "original" || c.Key == "exclusao")) continue; var k = c.Key;
                m.Items.Add(Ui.Item(c.Title, null, () => { if (on) Columns.RemoveAll(x => x.Key == k); else Columns.Add(Clone(k)); Relayout(); ViewChanged?.Invoke(); }, null, k != "nome", on));
            }
            m.IsOpen = true;
        }

        // ================= arrastar e soltar =================
        static FileView dragSource;
        void StartDrag()
        {
            var sel = Selection; if (sel.Count == 0) return; DataObject d;
            if (sel.All(i => i.IsFs)) d = FileOps.MakeData(sel, false); else { var o = Shell.DataObjectOf(sel); if (o == null) return; d = new DataObject(o); }
            dragSource = this; try { DragDrop.DoDragDrop(surf, d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (System.Runtime.InteropServices.COMException e) { Log.Write("arrastar", e); } finally { dragSource = null; dropOn = -1; Repaint(); }
        }
        public static DragDropEffects EffectFor(DragEventArgs e, string dest)
        {
            if (dest == null) return DragDropEffects.None; var fs = Files(e.Data); var a = e.AllowedEffects;
            if (fs == null) return e.Data.GetDataPresent("Shell IDList Array") ? DragDropEffects.Copy : DragDropEffects.None;
            if (dest.StartsWith(Loc.Bin)) return DragDropEffects.Move;
            if (fs.Any(f => Loc.Same(f, dest) || dest.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
            var k = e.KeyStates; DragDropEffects w;
            if (k.HasFlag(DragDropKeyStates.AltKey) || k.HasFlag(DragDropKeyStates.ControlKey) && k.HasFlag(DragDropKeyStates.ShiftKey)) w = DragDropEffects.Link;
            else if (k.HasFlag(DragDropKeyStates.ControlKey)) w = DragDropEffects.Copy; else if (k.HasFlag(DragDropKeyStates.ShiftKey)) w = DragDropEffects.Move;
            else w = string.Equals(System.IO.Path.GetPathRoot(fs[0]), System.IO.Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase) ? DragDropEffects.Move : DragDropEffects.Copy;
            if (w == DragDropEffects.Move && Loc.Same(System.IO.Path.GetDirectoryName(fs[0].TrimEnd('\\')), dest)) return DragDropEffects.None;
            return (a & w) != 0 ? w : a & DragDropEffects.Copy;
        }
        public static string[] Files(IDataObject d) { try { return d.GetDataPresent(DataFormats.FileDrop) ? d.GetData(DataFormats.FileDrop) as string[] is var f && f != null && f.Length > 0 ? f : null : null; } catch (System.Runtime.InteropServices.COMException) { return null; } }
        string Target(Point p, out int on)
        {
            on = Hit(p); if (on >= 0 && Items[on].IsFolder && Items[on].IsFs && !(dragSource == this && Items[on].Selected)) return Items[on].Path;
            on = -1; return DropFolder;
        }
        void DragOver_(object s, DragEventArgs e)
        {
            var p = e.GetPosition(surf); var t = Target(p, out var on); e.Effects = EffectFor(e, t); e.Handled = true; if (e.Effects == DragDropEffects.None) on = -1;
            if (p.Y < Top + 24) ScrollPos = offY - 12; else if (p.Y > surf.ActualHeight - 24) ScrollPos = offY + 12;
            if (on != dropOn) { dropOn = on; Repaint(); }
        }
        void Drop_(object s, DragEventArgs e) { var t = Target(e.GetPosition(surf), out _); var f = EffectFor(e, t); dropOn = -1; Repaint(); e.Effects = f; e.Handled = true; if (f != DragDropEffects.None) Dropped?.Invoke(e.Data, t, f); }

        // ================= teclado =================
        string typed = ""; DateTime typedAt;
        void TypeFind(object s, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || Items.Count == 0 || e.Text == " " && typed == "") return; e.Handled = true;
            if ((DateTime.Now - typedAt).TotalMilliseconds > 1000) typed = ""; typedAt = DateTime.Now; var same = typed.Length > 0 && typed.All(c => c == typed[0]) && e.Text == typed.Substring(0, 1); if (!same) typed += e.Text;
            var start = typed.Length == 1 ? Focus1 + 1 : Math.Max(0, Focus1);
            for (int k = 0; k < Items.Count; k++) { var i = (start + k) % Items.Count; if (Items[i].Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) { GoTo(i, ModifierKeys.None); return; } }
        }
        void GoTo(int i, ModifierKeys m)
        {
            if (Items.Count == 0) return; i = Math.Max(0, Math.Min(Items.Count - 1, i)); showFocus = true;
            if (m.HasFlag(ModifierKeys.Shift)) Sel(() => Range(anchor, i, false)); else if (!m.HasFlag(ModifierKeys.Control)) { Sel(() => Only(i)); anchor = i; }
            Focus1 = i; EnsureVisible(i); Repaint();
        }
        void Key_(object s, KeyEventArgs e)
        {
            if (Items.Count == 0) return; var m = Keyboard.Modifiers; if (m.HasFlag(ModifierKeys.Alt)) return; var i = Focus1; var g = i >= 0 ? GroupAt(i) : groups[0]; if (g == null) return;
            var list = g.Mode == ViewMode.List; int col = list ? 1 : g.Cols, rowPage = Math.Max(1, (int)(ViewH / g.CellH) - 1); e.Handled = true;
            int To(int d) { if (i < 0) return 0; var n = i + d; // atravessa grupos mantendo a coluna
                if (!list && Math.Abs(d) == g.Cols && g.Cols > 1) { if (n >= g.Start + g.Count) { var gi = groups.IndexOf(g); if ((g.Count - 1) / g.Cols > (i - g.Start) / g.Cols) return g.Start + g.Count - 1; return gi + 1 < groups.Count ? groups[gi + 1].Start + Math.Min(groups[gi + 1].Count - 1, (i - g.Start) % g.Cols) : i; } if (n < g.Start) { var gi = groups.IndexOf(g); return gi > 0 ? groups[gi - 1].Start + groups[gi - 1].Count - 1 : i; } } return n; }
            switch (e.Key)
            {
                case Key.Down: GoTo(To(col), m); break; case Key.Up: GoTo(To(-col), m); break;
                case Key.Right: if (g.Mode == ViewMode.Details) { e.Handled = false; return; } GoTo(To(list ? g.Cols : 1), m); break; case Key.Left: if (g.Mode == ViewMode.Details) { e.Handled = false; return; } GoTo(To(list ? -g.Cols : -1), m); break;
                case Key.Home: GoTo(0, m); break; case Key.End: GoTo(Items.Count - 1, m); break; case Key.PageDown: GoTo(Math.Max(0, i) + rowPage * col, m); break; case Key.PageUp: GoTo(Math.Max(0, i) - rowPage * col, m); break;
                case Key.Space: if (typed != "" && (DateTime.Now - typedAt).TotalMilliseconds < 1000 && m == ModifierKeys.None) { e.Handled = false; return; } if (i >= 0) { Sel(() => Items[i].Selected = m != ModifierKeys.Control || !Items[i].Selected); anchor = i; } break;
                case Key.Apps: MenuRequested?.Invoke(false); break;
                default: e.Handled = false; break;
            }
        }
        public Point MenuPoint() { if (Focus1 < 0) return new Point(20, Top + 10); var r = RectOf(Focus1); return new Point(r.X + 30, Math.Min(r.Bottom, surf.ActualHeight - 20)); }

        // ================= renomear no lugar =================
        Item editItem; bool ending;
        Rect NameRect(int i)
        {
            var g = GroupAt(i); var r = Body(g, RectOf(g, i)); var s = IconSize(g.Mode); double lead = Settings.Checks ? 56 : 34;
            switch (g.Mode)
            {
                case ViewMode.Details: return new Rect(r.X + lead - 3, r.Y + (r.Height - 22) / 2, Math.Max(40, Columns[0].Width - lead - 4), 22);
                case ViewMode.List: case ViewMode.Small: return new Rect(r.X + lead - 3, r.Y + (r.Height - 22) / 2, r.Width - lead, 22);
                case ViewMode.Tiles: case ViewMode.Content: return new Rect(r.X + s + 17 + (g.Mode == ViewMode.Content && Settings.Checks ? 24 : 0), r.Y + 7, Math.Min(260, r.Width - s - 24), 22);
                default: return new Rect(r.X + 2, r.Y + s + 9, r.Width - 4, 36);
            }
        }
        public void BeginRename()
        {
            edit.FontFamily = Theme.Font; edit.FontSize = 12 * K;
            var i = Focus1 >= 0 && Focus1 < Items.Count && Items[Focus1].Selected ? Focus1 : Items.FindIndex(x => x.Selected); if (i < 0 || !Items[i].IsFs || HomeView) return;
            Focus1 = i; EnsureVisible(i); editItem = Items[i]; var g = GroupAt(i); var r = NameRect(i); var wrap = g.Mode <= ViewMode.Medium;
            edit.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap; edit.TextAlignment = wrap ? TextAlignment.Center : TextAlignment.Left;
            Canvas.SetLeft(edit, r.X); Canvas.SetTop(edit, r.Y); edit.MaxWidth = wrap ? r.Width : Math.Max(r.Width, surf.ActualWidth - r.X - 20); edit.MinWidth = 40; edit.Width = double.NaN; edit.MinHeight = 22;
            var n = editItem.IsDrive ? VolumeLabel(editItem.Path) : editItem.IsFolder ? editItem.Name : Settings.ShowExt || editItem.Name == editItem.FileName ? editItem.FileName : editItem.Name; if (editItem.Ext == ".lnk" || editItem.Ext == ".url") n = editItem.Name;
            edit.Text = n; edit.Visibility = Visibility.Visible; edit.Focus(); var ext = editItem.IsFolder ? "" : System.IO.Path.GetExtension(n); edit.Select(0, n.Length - (ext.Length < n.Length ? ext.Length : 0)); Repaint();
        }
        static string VolumeLabel(string r) { try { return new DriveInfo(r).VolumeLabel; } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }
        void SizeEditor()
        {   // caracteres proibidos: avisa como o Explorer e remove
            var bad = edit.Text.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|', '\n', '\r', '\t' }); if (bad < 0) return;
            var c = edit.CaretIndex; edit.Text = string.Concat(edit.Text.Split('\\', '/', ':', '*', '?', '"', '<', '>', '|', '\n', '\r', '\t')); edit.CaretIndex = Math.Max(0, Math.Min(edit.Text.Length, c - 1));
            var t = new ToolTip { Content = "Um nome de arquivo não pode conter nenhum dos seguintes caracteres:\n        \\ / : * ? \" < > |", PlacementTarget = edit, Placement = PlacementMode.Bottom, IsOpen = true };
            var d = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; d.Tick += (a, b) => { d.Stop(); t.IsOpen = false; }; d.Start();
        }
        void EditKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; EndRename(true); surf.Focus(); }
            else if (e.Key == Key.Escape) { e.Handled = true; EndRename(false); surf.Focus(); }
            else if (e.Key == Key.Tab) { e.Handled = true; var i = Focus1 + (Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); EndRename(true); surf.Focus(); if (i >= 0 && i < Items.Count) { Sel(() => Only(i)); Focus1 = anchor = i; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(BeginRename)); } }
        }
        void EndRename(bool commit)
        {
            if (!Renaming || ending) return; ending = true; var it = editItem; var t = edit.Text.Trim().TrimEnd('.'); edit.Visibility = Visibility.Collapsed; editItem = null; ending = false; Repaint();
            if (!commit || it == null) return;
            if (it.IsDrive) { if (t != VolumeLabel(it.Path)) RenameCommitted?.Invoke(it, t); return; }
            if (t == "") return; var cur = it.FileName; var ext = System.IO.Path.GetExtension(cur); string full;
            if (it.IsFolder) { if (t == it.Name) return; full = t; }
            else full = it.Ext == ".lnk" || it.Ext == ".url" || !Settings.ShowExt && it.Name != cur ? t + ext : t;
            if (full != cur) RenameCommitted?.Invoke(it, full);
        }
    }
}
