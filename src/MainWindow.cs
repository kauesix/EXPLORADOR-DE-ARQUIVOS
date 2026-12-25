using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Explorador
{
    class Entry { public string Loc; public byte[] Pidl; public double Scroll; public string Sel; }

    class Tab
    {
        public FileView View = new FileView(); public Entry Cur; public readonly List<Entry> Back = new List<Entry>(), Fwd = new List<Entry>();
        public Border Head; public TextBlock Title; public Grid IconHost; public FileSystemWatcher Watcher; public DispatcherTimer Debounce; public int Gen; public string Query; public CancellationTokenSource Cancel;
        public string Loc => Cur?.Loc;
    }

    partial class MainWindow : Window
    {
        readonly List<Tab> tabs = new List<Tab>(); Tab tab; readonly string startAt;
        readonly Border frame = new Border(); readonly StackPanel tabStrip = new StackPanel { Orientation = Orientation.Horizontal }; readonly Grid body = new Grid(), viewHost = new Grid(); readonly NavPane nav = new NavPane();
        readonly AddressBar addr = new AddressBar(); readonly TextBox search = new TextBox { FontSize = 12.5, Padding = new Thickness(8, 0, 4, 0) }; readonly TextBlock searchHint = Ui.Label("", 12.5, "Text2"); Border searchBorder;
        readonly StackPanel cmdLeft = new StackPanel { Orientation = Orientation.Horizontal }; readonly Border pane = new Border(); readonly TextBlock status = Ui.Label("", 12), statusSel = Ui.Label("", 12); readonly Grid statusBar = new Grid { Height = 28 };
        Button bBack, bFwd, bUp, bRef, bCut, bCopy, bPaste, bRename, bShare, bDelete, bNew, bSort, bView, bPane, bMax, bExtra, bExtra2, bvDet, bvIcon; ColumnDefinition colNav, colNavS, colPane, colPaneS; bool full; WindowState before;
        IntPtr hwnd; FileView V => tab.View;

        public MainWindow(string at)
        {
            startAt = at; Title = "Explorador de Arquivos"; Width = Settings.W; Height = Settings.H; MinWidth = 420; MinHeight = 300; FontFamily = Theme.Font; FontSize = 12.5; UseLayoutRounding = true;
            this.Res(ForegroundProperty, "Text").Res(BackgroundProperty, "Bg"); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            using (var s = GetType().Assembly.GetManifestResourceStream("app.ico")) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Build(); Loaded += OnLoaded; StateChanged += (s, e) => FixMax(); PreviewKeyDown += Keys_; PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; GoBack(); } else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; GoForward(); } };
            Activated += (s, e) => { if (tab != null) { UpdateCommands(); if (tab.Watcher == null && Loc.IsPath(tab.Loc) && tab.Query == null) _ = Reload(tab); } };
            Closing += (s, e) => { if (discard) return; if (WindowState == WindowState.Normal && !full) { Settings.W = ActualWidth; Settings.H = ActualHeight; } if (Settings.NavPane) Settings.NavW = colNav.ActualWidth; if (Settings.Pane != 0) Settings.PaneW = colPane.ActualWidth; Settings.Save(); };
            Closed += (s, e) => { foreach (var t in tabs) Dispose(t); nav.Detach(); FileOps.Changed -= OpsChanged; Theme.Changed -= DarkFrame; };
        }

        // ================= montagem da janela =================
        void Build()
        {
            var root = new Grid(); foreach (var h in new[] { 40.0, 48, 46, -1, 0 }) root.RowDefinitions.Add(new RowDefinition { Height = h < 0 ? new GridLength(1, GridUnitType.Star) : h == 0 ? GridLength.Auto : new GridLength(h) }); frame.Child = root; Content = frame;
            void At(UIElement e, int r) { Grid.SetRow(e, r); root.Children.Add(e); }
            // faixa de guias
            var top = new DockPanel(); top.Res(Panel.BackgroundProperty, "Strip"); var cap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch }; DockPanel.SetDock(cap, Dock.Right);
            Button Cap(string geo, string tip, Action a) { var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(geo), StrokeThickness = 1, SnapsToDevicePixels = true }; p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding { Path = new PropertyPath(ForegroundProperty), RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) }); var b = new Button { Style = (Style)Application.Current.Resources["Caption"], Content = p, ToolTip = tip }; b.Click += (s, e) => a(); WindowChrome.SetIsHitTestVisibleInChrome(b, true); System.Windows.Automation.AutomationProperties.SetName(b, tip); cap.Children.Add(b); return b; }
            var gear = Ui.Button(Icons.Make("Settings", 16), "Configurações", OpenSettings, 40, 30); gear.VerticalAlignment = VerticalAlignment.Center; gear.Margin = new Thickness(0, 0, 6, 0); WindowChrome.SetIsHitTestVisibleInChrome(gear, true); cap.Children.Add(gear);
            Cap("M0,5 H10", "Minimizar", () => WindowState = WindowState.Minimized); bMax = Cap("M0.5,0.5 H9.5 V9.5 H0.5 Z", "Maximizar", ToggleMax); Cap("M0,0 L10,10 M10,0 L0,10", "Fechar", Close).Tag = "close"; top.Children.Add(cap);
            var tabArea = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) }; tabArea.Children.Add(tabStrip); var add = Ui.Button(Icons.Make("Plus", 15), "Adicionar nova guia (Ctrl+T)", () => _ = AddTab(Loc.Home), 32, 28); add.Margin = new Thickness(4, 4, 0, 0); WindowChrome.SetIsHitTestVisibleInChrome(add, true); tabArea.Children.Add(add); top.Children.Add(tabArea); top.SizeChanged += (s, e) => SizeTabs(); At(top, 0);
            // navegação e endereço
            var bar = new DockPanel { Margin = new Thickness(8, 7, 10, 7) }; var bb = new Border { Child = bar }; bb.Res(Border.BackgroundProperty, "Bar");
            var nb = new StackPanel { Orientation = Orientation.Horizontal }; bBack = Ui.Button(Icons.Make("Back", 17), "Voltar (Alt+Seta para a esquerda)", GoBack, 36); bFwd = Ui.Button(Icons.Make("Forward", 17), "Avançar (Alt+Seta para a direita)", GoForward, 36); bUp = Ui.Button(Icons.Make("Up", 17), "Um nível acima (Alt+Seta para cima)", GoUp, 36); bRef = Ui.Button(Icons.Make("Refresh", 17), "Atualizar (F5)", RefreshAll, 36);
            foreach (var b in new[] { bBack, bFwd, bUp, bRef }) nb.Children.Add(b); nb.Margin = new Thickness(0, 0, 8, 0); bar.Children.Add(nb); bBack.ContextMenuOpening += (s, e) => e.Handled = true; bBack.MouseRightButtonUp += (s, e) => HistoryMenu(bBack, tab.Back, GoBack); bFwd.MouseRightButtonUp += (s, e) => HistoryMenu(bFwd, tab.Fwd, GoForward);
            searchBorder = new Border { Width = 240, Height = 34, BorderThickness = new Thickness(1), Margin = new Thickness(10, 0, 0, 0) }; searchBorder.Res(Border.CornerRadiusProperty, "Rad").Res(Border.BackgroundProperty, "Field").Res(Border.BorderBrushProperty, "FieldLine"); var sg = new Grid(); sg.ColumnDefinitions.Add(new ColumnDefinition()); sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); searchHint.Margin = new Thickness(10, 0, 0, 1); searchHint.IsHitTestVisible = false; sg.Children.Add(searchHint); sg.Children.Add(search);
            var sx = Ui.Button(Icons.Make("Search", 15, "Text2"), "Pesquisar", () => { if (tab.Query != null || search.Text != "") ClearSearch(); else search.Focus(); }, 30, 28); Grid.SetColumn(sx, 1); sg.Children.Add(sx); searchBorder.Child = sg; DockPanel.SetDock(searchBorder, Dock.Right); bar.Children.Add(searchBorder); bar.Children.Add(addr); At(bb, 1);
            System.Windows.Automation.AutomationProperties.SetName(search, "Caixa de Pesquisa"); var st = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; st.Tick += (s, e) => { st.Stop(); StartSearch(); };
            search.TextChanged += (s, e) => { searchHint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Hidden; sx.Content = Icons.Make(search.Text == "" ? "Search" : "Close", 14, "Text2"); if (search.IsKeyboardFocused) { st.Stop(); st.Start(); } };
            search.GotKeyboardFocus += (s, e) => searchBorder.Res(Border.BorderBrushProperty, "AccentLine"); search.LostKeyboardFocus += (s, e) => searchBorder.Res(Border.BorderBrushProperty, "FieldLine");
            search.KeyDown += (s, e) => { if (e.Key == Key.Enter) { st.Stop(); StartSearch(); e.Handled = true; } else if (e.Key == Key.Escape) { e.Handled = true; ClearSearch(); V.FocusList(); } else if (e.Key == Key.Down) { V.FocusList(); e.Handled = true; } };
            // barra de comandos
            var cmd = new DockPanel { Margin = new Thickness(8, 2, 8, 6) }; var cb = new Border { Child = cmd, BorderThickness = new Thickness(0, 0, 0, 1) }; cb.Res(Border.BackgroundProperty, "Bar").Res(Border.BorderBrushProperty, "Line");
            bPane = Text("Details", "Detalhes", false, "Mostrar ou ocultar o painel de detalhes (Alt+Shift+P)", () => SetPane(Settings.Pane == 1 ? 0 : 1)); DockPanel.SetDock(bPane, Dock.Right); cmd.Children.Add(bPane);
            bNew = Text("New", "Novo", true, "Criar um novo item no local atual", () => NewMenu().Below(bNew)); cmdLeft.Children.Add(bNew); SepV();
            bCut = Cmd("Cut", "Recortar (Ctrl+X)", () => Do("cut")); bCopy = Cmd("Copy", "Copiar (Ctrl+C)", () => Do("copy")); bPaste = Cmd("Paste", "Colar (Ctrl+V)", () => Do("paste")); bRename = Cmd("Rename", "Renomear (F2)", () => Do("rename")); bShare = Cmd("Share", "Compartilhar", () => Do("share")); bDelete = Cmd("Delete", "Excluir (Delete)", () => Do("delete")); SepV();
            bSort = Text("Sort", "Classificar", true, "Opções de classificação e agrupamento", () => SortMenu(true).Below(bSort)); bView = Text("View", "Visualizar", true, "Opções de layout e exibição", () => ViewMenu().Below(bView)); cmdLeft.Children.Add(bSort); cmdLeft.Children.Add(bView); SepV();
            bExtra = Text("Zip", "", false, null, null); bExtra2 = Text("Restore", "", false, null, null); cmdLeft.Children.Add(bExtra); cmdLeft.Children.Add(bExtra2); Button more = null; more = Cmd("More", "Ver mais", () => MoreMenu().Below(more));
            cmd.Children.Add(cmdLeft); cmd.SizeChanged += (s, e) => { var w = e.NewSize.Width; foreach (var b in new[] { bSort, bView, bPane, bNew }) ((StackPanel)b.Content).Children[1].Visibility = w < 720 ? Visibility.Collapsed : Visibility.Visible; }; At(cb, 2);
            // corpo
            body.ColumnDefinitions.Add(colNav = new ColumnDefinition()); body.ColumnDefinitions.Add(colNavS = new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 160 }); body.ColumnDefinitions.Add(colPaneS = new ColumnDefinition()); body.ColumnDefinitions.Add(colPane = new ColumnDefinition()); viewHost.Res(Panel.BackgroundProperty, "BgList"); viewHost.Children.Add(wall); pane.Res(Border.BackgroundProperty, "BgSide");
            void C(UIElement e, int c) { Grid.SetColumn(e, c); body.Children.Add(e); }
            GridSplitter Sp() { var s = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Focusable = false, Template = SplitterTemplate() }; return s; }
            C(nav, 0); C(Sp(), 1); C(viewHost, 2); C(Sp(), 3); C(pane, 4); At(body, 3); ApplyPanes();
            // barra de status
            statusBar.Res(Panel.BackgroundProperty, "BgList"); var sl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) }; statusSel.Margin = new Thickness(18, 0, 0, 0); sl.Children.Add(status); sl.Children.Add(statusSel); statusBar.Children.Add(sl);
            var sr = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) }; bvDet = Ui.Button(Icons.Make("Table", 15), "Exibir detalhes (Ctrl+Shift+6)", () => V.SetMode(ViewMode.Details), 28, 24); bvIcon = Ui.Button(Icons.Make("IcL", 15), "Exibir ícones grandes (Ctrl+Shift+2)", () => V.SetMode(ViewMode.Large), 28, 24); sr.Children.Add(bvDet); sr.Children.Add(bvIcon); statusBar.Children.Add(sr); At(statusBar, 4); statusBar.Visibility = Settings.Status ? Visibility.Visible : Visibility.Collapsed;
            nav.Navigate += (i, l) => _ = Navigate(l, i?.Pidl); nav.NewTab += (i, l) => _ = AddTab(l, i?.Pidl, false); nav.Dropped += OnDrop_; nav.Menu += NavMenu;
            addr.Go += l => _ = Navigate(l); addr.NewTab += l => _ = AddTab(l, null, false); addr.Submit += AddressSubmit; addr.Dropped += OnDrop_; addr.Escaped += () => V.FocusList();
        }
        static ControlTemplate SplitterTemplate() { var f = new FrameworkElementFactory(typeof(Border)); f.SetResourceReference(Border.BackgroundProperty, "BgSide"); var l = new FrameworkElementFactory(typeof(Border)); l.SetValue(WidthProperty, 1.0); l.SetResourceReference(Border.BackgroundProperty, "Line"); f.AppendChild(l); return new ControlTemplate(typeof(GridSplitter)) { VisualTree = f }; }
        void SepV() { var b = new Border { Width = 1, Margin = new Thickness(6, 8, 6, 8) }; b.Res(Border.BackgroundProperty, "Line"); cmdLeft.Children.Add(b); }
        Button Cmd(string icon, string tip, Action a) { var b = Ui.Button(Icons.Make(icon, 18), tip, a, 38); cmdLeft.Children.Add(b); return b; }
        static Button Text(string icon, string text, bool drop, string tip, Action a)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(Icons.Make(icon, 18, icon == "New" ? "AccentLine" : null)); var t = Ui.Label(text); t.Margin = new Thickness(7, 0, 0, 1); p.Children.Add(t); if (drop) { var c = Icons.Make("ChevD", 11, "Text2"); c.Margin = new Thickness(6, 1, 0, 0); p.Children.Add(c); }
            return Ui.Button(p, tip, a);
        }
        static void SetText(Button b, string icon, string text) { var p = (StackPanel)b.Content; p.Children.RemoveAt(0); p.Children.Insert(0, Icons.Make(icon, 18)); ((TextBlock)p.Children[1]).Text = text; System.Windows.Automation.AutomationProperties.SetName(b, text); }
        void ApplyPanes()
        {
            colNav.Width = Settings.NavPane ? new GridLength(Settings.NavW) : new GridLength(0); colNav.MinWidth = Settings.NavPane ? 90 : 0; colNavS.Width = new GridLength(Settings.NavPane ? 7 : 0);
            var p = Settings.Pane != 0; colPane.Width = p ? new GridLength(Settings.PaneW) : new GridLength(0); colPane.MinWidth = p ? 180 : 0; colPaneS.Width = new GridLength(p ? 7 : 0); bPane.Tag = Settings.Pane == 1 ? "on" : null;
        }
        void SetPane(int k) { if (Settings.Pane != 0 && colPane.ActualWidth > 0) Settings.PaneW = colPane.ActualWidth; if (Settings.NavPane && colNav.ActualWidth > 0) Settings.NavW = colNav.ActualWidth; Settings.Pane = k; ApplyPanes(); UpdatePane(); }

        async void OnLoaded(object s, RoutedEventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle; HwndSource.FromHwnd(hwnd).AddHook(WndProc); Native.AddClipboardFormatListener(hwnd); DarkFrame(); Theme.Changed += DarkFrame; FileOps.Changed += OpsChanged; FixMax();
            _ = nav.Reload(); var at = AddressBar.Expand(startAt); await AddTab(startAt.StartsWith("app:") ? startAt : File.Exists(at) && !Directory.Exists(at) ? Path.GetDirectoryName(at) : at);
        }
        readonly Image wall = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; string wallPath;
        /// <summary>Aplica o que não é só cor: moldura, efeito de transparência, imagem de fundo e fonte.</summary>
        void DarkFrame()
        {
            var d = Theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(hwnd, 20, ref d, 4); var r = Look.Round ? 2 : 1; Native.DwmSetWindowAttribute(hwnd, 33, ref r, 4); FontFamily = Theme.Font;
            viewHost.ClipToBounds = true; if (wallPath != Look.Get("imagem")) { wallPath = Look.Get("imagem"); wall.Source = Look.Image(); } wall.Opacity = Look.Int("imagem.op", 5, 100) / 100.0;
            if (!Look.CanEffect) return; var on = Look.Effect; var k = !on ? 1 : Look.Get("efeito") == "acrilico" ? 3 : 2;
            if (Native.DwmSetWindowAttribute(hwnd, 38, ref k, 4) != 0) on = false; // DWMWA_SYSTEMBACKDROP_TYPE
            var style = (long)Native.GetWindowLongPtr(hwnd, -16); var want = on ? style & ~0x80000L : style | 0x80000L; // sem WS_SYSMENU o Windows não desenha os próprios botões por trás dos nossos
            if (want != style) Native.SetWindowLongPtr(hwnd, -16, (IntPtr)want);
            var g = on ? new Thickness(-1) : new Thickness(0, 0, 0, 1); var ch = WindowChrome.GetWindowChrome(this); if (ch.GlassFrameThickness != g) { ch = (WindowChrome)ch.Clone(); ch.GlassFrameThickness = g; WindowChrome.SetWindowChrome(this, ch); }
            HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = on ? Colors.Transparent : ((SolidColorBrush)Theme.Bg).Color; if (on) Background = Brushes.Transparent; else this.Res(BackgroundProperty, "Bg");
        }
        void ToggleMax() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        void FixMax()
        {   // maximizada, a janela passa da borda da tela pela espessura da moldura: compensa
            var m = WindowState == WindowState.Maximized; var d = VisualTreeHelper.GetDpi(this).DpiScaleX; var b = m && !full ? (Native.GetSystemMetrics(32) + Native.GetSystemMetrics(92)) / d : 0; frame.Margin = new Thickness(b);
            ((System.Windows.Shapes.Path)bMax.Content).Data = Geometry.Parse(m ? "M0.5,2.5 H7.5 V9.5 H0.5 Z M2.5,2.5 V0.5 H9.5 V7.5 H7.5" : "M0.5,0.5 H9.5 V9.5 H0.5 Z"); bMax.ToolTip = m ? "Restaurar" : "Maximizar";
        }
        void ToggleFull() { full = !full; if (full) { before = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; } else { WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize; WindowState = before; } FixMax(); }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (ShellMenu.HandleMessage(msg, w, l, out var r)) { handled = true; return r; }
            switch (msg)
            {
                case 0x84: // WM_NCHITTEST: informar o botão maximizar habilita os layouts de encaixe do Windows 11
                    if (OverMax(l)) { handled = true; bMax.Tag = "hot"; return (IntPtr)9; }
                    if (bMax.Tag != null) bMax.Tag = null; break;
                case 0xA1: if ((int)w == 9) handled = true; break;
                case 0xA2: if ((int)w == 9) { handled = true; ToggleMax(); } break;
                case 0x2A2: bMax.Tag = null; break;
                case 0x31D: Dispatcher.BeginInvoke(new Action(ClipboardChanged)); break;
                case 0x1A: if (l != IntPtr.Zero && System.Runtime.InteropServices.Marshal.PtrToStringUni(l) == "ImmersiveColorSet") Dispatcher.BeginInvoke(new Action(App.LoadTheme)); break;
                case 0x219: if ((int)w == 0x8000 || (int)w == 0x8004) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DrivesChanged)); break;
            }
            return IntPtr.Zero;
        }
        bool OverMax(IntPtr l) { if (!bMax.IsVisible || !IsLoaded) return false; try { var p = bMax.PointFromScreen(new Point((short)((long)l & 0xFFFF), (short)(((long)l >> 16) & 0xFFFF))); return p.X >= 0 && p.Y >= (WindowState == WindowState.Maximized ? 0 : 5) && p.X < bMax.ActualWidth && p.Y < bMax.ActualHeight; } catch (InvalidOperationException) { return false; } }
        void ClipboardChanged() { if (FileOps.CutPaths.Count > 0) { var f = FileView.Files(SafeClip()); if (f == null || !f.Any(FileOps.CutPaths.Contains)) FileOps.CutPaths.Clear(); } if (tab == null) return; V.Repaint(); UpdateCommands(); }
        static IDataObject SafeClip() { try { return Clipboard.GetDataObject() ?? new DataObject(); } catch (System.Runtime.InteropServices.COMException) { return new DataObject(); } }
        void DrivesChanged() { _ = nav.Reload(); foreach (var t in tabs) if (Loc.Same(t.Loc, Loc.ThisPC)) _ = Reload(t); else if (Loc.IsPath(t.Loc) && !Directory.Exists(Path.GetPathRoot(t.Loc))) _ = Navigate(Loc.ThisPC, null, t); }
        void OpsChanged() { foreach (var t in tabs) if (t.Query == null) _ = Reload(t); UpdateCommands(); }

        // ================= guias =================
        async Task AddTab(string loc, byte[] pidl = null, bool activate = true)
        {
            var t = new Tab(); var v = t.View; v.Visibility = Visibility.Collapsed; viewHost.Children.Add(v);
            v.SelectionChanged += () => { if (t == tab) { UpdateStatus(); UpdateCommands(); UpdatePane(); } }; v.ViewChanged += () => { SaveView(t); if (t == tab) { UpdateStatus(); UpdateCommands(); } };
            v.Activated += i => Open(new List<Item> { i }); v.MiddleClicked += i => { if (i.IsFolder) _ = AddTab(i.Path, i.Pidl, false); }; v.MenuRequested += shift => ShowMenu(shift, !Mouse.RightButton.HasFlag(MouseButtonState.Pressed) && Keyboard.IsKeyDown(Key.Apps)); v.RenameCommitted += Rename; v.Dropped += OnDrop_;
            var g = new Grid { Margin = new Thickness(10, 0, 6, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); t.IconHost = new Grid { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left }; t.Title = Ui.Label("", 12); Grid.SetColumn(t.Title, 1); var x = Ui.Button(Icons.Make("Close", 11), "Fechar guia (Ctrl+W)", () => CloseTab(t), 24, 24); Grid.SetColumn(x, 2); g.Children.Add(t.IconHost); g.Children.Add(t.Title); g.Children.Add(x);
            t.Head = new Border { Child = g, Height = 33, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(8, 8, 0, 0), Margin = new Thickness(0, 7, 1, 0), Background = Brushes.Transparent, AllowDrop = true }; WindowChrome.SetIsHitTestVisibleInChrome(t.Head, true);
            var h = t.Head; double sx = 0; h.MouseLeftButtonDown += (s, e) => { Activate(t); sx = e.GetPosition(tabStrip).X; h.CaptureMouse(); e.Handled = true; }; h.MouseLeftButtonUp += (s, e) => h.ReleaseMouseCapture();
            h.MouseMove += (s, e) => { if (!h.IsMouseCaptured) return; var p = e.GetPosition(tabStrip).X; if (Math.Abs(p - sx) < 6 || h.ActualWidth < 1) return; var to = Math.Max(0, Math.Min(tabs.Count - 1, (int)(p / (h.ActualWidth + 1)))); var from = tabs.IndexOf(t); if (to != from) { tabs.RemoveAt(from); tabs.Insert(to, t); tabStrip.Children.Remove(h); tabStrip.Children.Insert(to, h); h.CaptureMouse(); } };
            h.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CloseTab(t); } }; h.MouseEnter += (s, e) => { if (t != tab) h.Res(Border.BackgroundProperty, "Hover"); }; h.MouseLeave += (s, e) => { if (t != tab) h.Background = Brushes.Transparent; };
            h.MouseRightButtonUp += (s, e) => { e.Handled = true; Ui.Menu(Ui.Item("Fechar guia", "Close", () => CloseTab(t), "Ctrl+W"), Ui.Item("Fechar outras guias", null, () => { foreach (var o in tabs.Where(o => o != t).ToList()) CloseTab(o); }, null, tabs.Count > 1), Ui.Item("Fechar guias à direita", null, () => { foreach (var o in tabs.Skip(tabs.IndexOf(t) + 1).ToList()) CloseTab(o); }, null, tabs.IndexOf(t) < tabs.Count - 1), new Separator(), Ui.Item("Duplicar guia", "NewTab", () => _ = AddTab(t.Loc, t.Cur.Pidl)), Ui.Item("Mover para nova janela", "NewWindow", () => { new MainWindow(t.Loc).Show(); CloseTab(t); }, null, tabs.Count > 1)).IsOpen = true; };
            var hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; hold.Tick += (s, e) => { hold.Stop(); Activate(t); }; h.DragEnter += (s, e) => hold.Start(); h.DragLeave += (s, e) => hold.Stop(); h.DragOver += (s, e) => { e.Effects = FileView.EffectFor(e, v.DropFolder); e.Handled = true; }; h.Drop += (s, e) => { hold.Stop(); var f = FileView.EffectFor(e, v.DropFolder); e.Handled = true; if (f != DragDropEffects.None) OnDrop_(e.Data, v.DropFolder, f); };
            var at = tab != null ? tabs.IndexOf(tab) + 1 : 0; if (activate) at = tabs.Count; tabs.Insert(at, t); tabStrip.Children.Insert(at, t.Head); t.Debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Debounce.Tick += (s, e) => { if (v.Renaming) return; t.Debounce.Stop(); _ = Reload(t); };
            t.Title.Text = "Carregando..."; t.View.Loading = true; if (activate || tab == null) Activate(t); SizeTabs(); if (!await Navigate(loc, pidl, t) && t.Cur == null) await Navigate(Loc.Home, null, t);
        }
        void SizeTabs() { var w = Math.Max(60, Math.Min(236, (ActualWidth - 276) / Math.Max(1, tabs.Count))); foreach (var t in tabs) t.Head.Width = w; }
        void Activate(Tab t)
        {
            if (tab == t) return; if (tab != null) { tab.View.Visibility = Visibility.Collapsed; tab.Head.Background = Brushes.Transparent; }
            tab = t; t.View.Visibility = Visibility.Visible; t.Head.Res(Border.BackgroundProperty, "TabOn"); if (t.Cur != null) ShowLocation(); t.View.FocusList();
        }
        static void Dispose(Tab t) { t.Gen++; t.Cancel?.Cancel(); t.Watcher?.Dispose(); t.Debounce.Stop(); t.View.Detach(); }
        void CloseTab(Tab t)
        {
            if (tabs.Count == 1) { Close(); return; } var i = tabs.IndexOf(t); if (i < 0) return; if (t == tab) Activate(tabs[i == tabs.Count - 1 ? i - 1 : i + 1]);
            Dispose(t); tabs.Remove(t); tabStrip.Children.Remove(t.Head); viewHost.Children.Remove(t.View); SizeTabs();
        }

        // ================= navegação =================
        static string Kind(string l, string q) => q != null ? "search" : l == Loc.Home ? "home" : Loc.Same(l, Loc.Bin) ? "bin" : Loc.Same(l, Loc.ThisPC) ? "pc" : l == Loc.Gallery ? "galeria" : "";

        async Task<bool> Navigate(string loc, byte[] pidl = null, Tab t = null, bool history = true, Entry restore = null, string select = null)
        {
            t = t ?? tab; if (string.IsNullOrEmpty(loc)) return false; if (Loc.IsPath(loc) && loc.Length > 3) loc = loc.TrimEnd('\\'); var gen = ++t.Gen; t.Cancel?.Cancel(); List<Item> items;
            var slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; slow.Tick += (s, e) => { slow.Stop(); Cursor = Cursors.AppStarting; }; slow.Start();
            try { items = await Sta.Run(() => loc == Loc.Home ? Shell.Pinned().Concat(Shell.Recent(20)).ToList() : Shell.List(loc, pidl)); }
            catch (Exception e)
            {
                slow.Stop(); Cursor = null; if (gen != t.Gen) return false; Log.Write("navegar " + loc, e); t.View.Loading = false; var den = e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception w && w.NativeErrorCode == 5;
                Dialogs.Error(den ? loc + " não está acessível.\n\nAcesso negado." : e.Message, den ? "Local não disponível" : "Explorador de Arquivos"); return false;
            }
            slow.Stop(); Cursor = null; if (gen != t.Gen) return false;
            if (t.Cur != null) { t.Cur.Scroll = t.View.ScrollPos; t.Cur.Sel = t.View.Selection.FirstOrDefault()?.Path; if (history && !Loc.Same(t.Cur.Loc, loc)) { t.Back.Add(t.Cur); t.Fwd.Clear(); } }
            var from = t.Loc; t.Cur = restore ?? new Entry { Loc = loc, Pidl = pidl }; t.Query = null; t.View.Loading = false; ConfigureView(t); t.View.SetItems(items, false); Watch(t);
            if (restore != null) { if (restore.Sel != null) t.View.SelectPaths(new[] { restore.Sel }); t.View.ScrollPos = restore.Scroll; } else if (select != null) t.View.SelectPaths(new[] { select });
            if (t == tab) { ShowLocation(); if (!nav.IsKeyboardFocusWithin) t.View.FocusList(); } else TabHead(t);
            return true;
        }
        void ConfigureView(Tab t)
        {
            var v = t.View; var k = Kind(t.Loc, t.Query); v.HomeView = k == "home"; v.Columns = FileView.DefaultColumns(k); v.SortKey = "nome"; v.SortDesc = v.GroupDesc = false; v.GroupKey = ""; v.Mode = ViewMode.Details; v.DropFolder = Loc.IsRealFolder(t.Loc) ? t.Loc : k == "bin" ? Loc.Bin : null; v.Empty = k == "bin" ? "A Lixeira está vazia." : k == "search" ? "Nenhum item corresponde à pesquisa." : "Esta pasta está vazia.";
            if (k == "home") v.GroupKey = "home"; else if (k == "pc") { v.Mode = ViewMode.Tiles; v.GroupKey = "pc"; v.SortKey = "nenhum"; } else if (k == "galeria") { v.Mode = ViewMode.Large; v.GroupKey = "mes"; v.SortKey = "data"; v.SortDesc = true; }
            else if (k == "" && Known.Downloads != null && Loc.Same(t.Loc, Known.Downloads)) { v.SortKey = "data"; v.SortDesc = true; v.GroupKey = "data"; } else if (k == "" && Known.Pictures != null && (t.Loc + "\\").StartsWith(Known.Pictures + "\\", StringComparison.OrdinalIgnoreCase)) v.Mode = ViewMode.Large;
            var s = k == "home" ? null : Settings.Get("vis|" + (k == "search" ? "pesquisa" : t.Loc)); if (s == null) return; var p = s.Split(';'); if (p.Length < 6) return;
            if (Enum.TryParse(p[0], out ViewMode m)) v.Mode = m; v.SortKey = p[1]; v.SortDesc = p[2] == "1"; v.GroupKey = p[3]; v.GroupDesc = p[4] == "1"; v.ColumnState = p[5];
        }
        void SaveView(Tab t) { var v = t.View; if (v.HomeView || FileOps.Quiet) return; Settings.Set("vis|" + (t.Query != null ? "pesquisa" : t.Loc), string.Join(";", v.Mode, v.SortKey, v.SortDesc ? "1" : "0", v.GroupKey, v.GroupDesc ? "1" : "0", v.ColumnState)); Settings.Save(); }
        void Watch(Tab t)
        {
            t.Watcher?.Dispose(); t.Watcher = null; if (!Loc.IsRealFolder(t.Loc)) return;
            try
            {   // em mídia removível não vigia: o identificador aberto impediria a remoção segura
                if (!t.Loc.StartsWith(@"\\") && new DriveInfo(t.Loc.Substring(0, 2)).DriveType == DriveType.Removable) return;
                var w = new FileSystemWatcher(t.Loc) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes, InternalBufferSize = 32768 }; Action k = () => Dispatcher.BeginInvoke(new Action(() => { if (t.Query == null) { t.Debounce.Stop(); t.Debounce.Start(); } }));
                w.Created += (s, e) => k(); w.Deleted += (s, e) => k(); w.Renamed += (s, e) => k(); w.Changed += (s, e) => k(); w.Error += (s, e) => k(); w.EnableRaisingEvents = true; t.Watcher = w;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { Log.Write("vigiar", e); }
        }
        async Task Reload(Tab t)
        {
            if (t.Cur == null || t.Query != null || t.View.Renaming) return; var gen = t.Gen; var c = t.Cur;
            try { var l = await Sta.Run(() => c.Loc == Loc.Home ? Shell.Pinned().Concat(Shell.Recent(20)).ToList() : Shell.List(c.Loc, c.Pidl)); if (gen != t.Gen || t.View.Renaming) return; t.View.SetItems(l, true); if (t == tab) UpdateStatus(); }
            catch (Exception e)
            {
                Log.Write("atualizar", e); if (gen != t.Gen || !Loc.IsPath(c.Loc)) return; var p = c.Loc; // a pasta foi excluída ou renomeada: sobe até a que existir
                while (p != null && Loc.IsPath(p) && !Directory.Exists(p)) p = Loc.Parent(p); if (p != null && !Loc.Same(p, c.Loc)) await Navigate(p, null, t, false);
            }
        }
        void RefreshAll() { IconCache.Clear(); if (tab.Query != null) StartSearch(); else _ = Reload(tab); _ = nav.Reload(); }
        async void GoBack() { if (tab.Query != null) { ClearSearch(); return; } await Hist(tab.Back, tab.Fwd); }
        async void GoForward() => await Hist(tab.Fwd, tab.Back);
        async Task Hist(List<Entry> from, List<Entry> to) { var t = tab; if (from.Count == 0) return; var e = from[from.Count - 1]; var c = t.Cur; if (await Navigate(e.Loc, e.Pidl, t, false, e)) { from.Remove(e); to.Add(c); if (t == tab) UpdateNavButtons(); } else from.Remove(e); }
        async void GoUp() { var p = Loc.Parent(tab.Loc); if (p != null) await Navigate(p, null, null, true, null, tab.Loc); }
        void HistoryMenu(Button b, List<Entry> l, Action step) { if (l.Count == 0) return; Ui.Menu(Enumerable.Reverse(l).Take(12).Select((h, i) => (object)Ui.Item(Loc.Title(h.Loc), "Folder", async () => { for (int k = 0; k <= i; k++) { if (l == tab.Back) await Hist(tab.Back, tab.Fwd); else await Hist(tab.Fwd, tab.Back); } })).ToArray()).Below(b); }

        void TabHead(Tab t)
        {
            t.Title.Text = t.Query != null ? "\"" + t.Query + "\" - Resultados" : Loc.Title(t.Loc); t.Head.ToolTip = Loc.IsPath(t.Loc) ? t.Loc : t.Title.Text; t.IconHost.Children.Clear(); t.IconHost.Children.Add(Icons.Make(t.Loc == Loc.Home ? "Home" : t.Loc == Loc.Gallery ? "Gallery" : Loc.Same(t.Loc, Loc.ThisPC) ? "Pc" : Loc.Same(t.Loc, Loc.Bin) ? "Bin" : Loc.Same(t.Loc, Loc.Network) ? "Network" : "Folder", 16));
            if (t.Loc.StartsWith("app:")) return; var im = new Image { Width = 16, Height = 16 }; var px = (int)(16 * VisualTreeHelper.GetDpi(this).PixelsPerDip); var loc = t.Loc; Action set = null; set = () => { var s = IconCache.GetPath(loc, px); if (s == null) return; im.Source = s; IconCache.Loaded -= set; if (t.IconHost.Children.Contains(im)) t.IconHost.Children[0].Visibility = Visibility.Hidden; }; t.IconHost.Children.Add(im); IconCache.Loaded += set; set();
        }
        void ShowLocation()
        {
            TabHead(tab); Title = tab.Title.Text + " - Explorador de Arquivos"; addr.Show(tab.Loc); nav.Select(tab.Loc); searchHint.Text = "Pesquisar em " + Loc.Title(tab.Loc); search.Text = tab.Query ?? ""; UpdateNavButtons(); UpdateCommands(); UpdateStatus(); UpdatePane();
        }
        void UpdateNavButtons() { bBack.IsEnabled = tab.Back.Count > 0 || tab.Query != null; bFwd.IsEnabled = tab.Fwd.Count > 0; bUp.IsEnabled = Loc.Parent(tab.Loc) != null; }

        async void AddressSubmit(string s)
        {
            var t = AddressBar.Expand(s); if (t == "") return; V.FocusList(); var l = t.ToLowerInvariant();
            var names = new Dictionary<string, string> { ["início"] = Loc.Home, ["inicio"] = Loc.Home, ["home"] = Loc.Home, ["galeria"] = Loc.Gallery, ["este computador"] = Loc.ThisPC, ["lixeira"] = Loc.Bin, ["rede"] = Loc.Network, ["downloads"] = Known.Downloads, ["documentos"] = Known.Documents, ["documents"] = Known.Documents, ["imagens"] = Known.Pictures, ["pictures"] = Known.Pictures, ["desktop"] = Known.Desktop, ["área de trabalho"] = Known.Desktop, ["músicas"] = Known.Music, ["vídeos"] = Known.Videos };
            if (names.TryGetValue(l, out var n) && n != null) { await Navigate(n); return; }
            if (Loc.IsPath(t)) { if (File.Exists(t) && !t.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ShellMenu.Open(hwnd, Shell.FromFile(t)); else await Navigate(t); return; }
            if (l.StartsWith("shell:") || t.StartsWith("::")) { var parse = await Sta.Run(() => { var i = Shell.FromPath(t); return i != null && i.GetDisplayName(Native.SIGDN_PARSING, out var p) == 0 ? p : null; }); await Navigate(parse ?? t); return; }
            if (Loc.IsPath(tab.Loc) && Directory.Exists(Path.Combine(tab.Loc, t.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? t : "."))) { if (t.IndexOfAny(Path.GetInvalidPathChars()) < 0) { await Navigate(Path.GetFullPath(Path.Combine(tab.Loc, t))); return; } }
            // como no Explorer, comandos ("cmd", "notepad arquivo.txt") e endereços da web também funcionam aqui
            var sp = t.IndexOf(' '); var dir = Loc.IsRealFolder(tab.Loc) ? tab.Loc : Known.Profile; var e = new SHELLEXECUTEINFO { hwnd = hwnd, file = sp > 0 ? t.Substring(0, sp) : t, args = sp > 0 ? t.Substring(sp + 1) : null, dir = dir, show = 1, mask = 0x400 }; e.cb = System.Runtime.InteropServices.Marshal.SizeOf(e);
            if (!Native.ShellExecuteEx(ref e)) Dialogs.Error("O Windows não consegue encontrar '" + t + "'. Verifique a ortografia e tente novamente.");
        }

        // ================= pesquisa =================
        void ClearSearch() { search.Text = ""; if (tab.Query != null) { tab.Cancel?.Cancel(); tab.Query = null; tab.Gen++; ConfigureView(tab); _ = Navigate(tab.Loc, tab.Cur.Pidl, tab, false, tab.Cur); } }
        public static Func<string, bool> Matcher(string q)
        {
            var ci = CultureInfo.CurrentCulture.CompareInfo; var opt = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            if (q.IndexOfAny(new[] { '*', '?' }) >= 0) { string N(string s) => string.Concat(s.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)); var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(N(q)).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase); return s => rx.IsMatch(N(s)); }
            var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); return s => words.All(w => ci.IndexOf(s, w, opt) >= 0);
        }
        async void StartSearch()
        {
            var q = search.Text.Trim(); var t = tab; if (q == "") { if (t.Query != null) ClearSearch(); return; } t.Cancel?.Cancel(); var cts = t.Cancel = new CancellationTokenSource(); var gen = ++t.Gen; if (t.Query == null) { t.Cur.Scroll = V.ScrollPos; } t.Query = q; ConfigureView(t); var v = t.View; v.Loading = true; v.SetItems(new List<Item>(), false); TabHead(t); UpdateNavButtons();
            var roots = Loc.IsPath(t.Loc) ? new List<string> { t.Loc } : t.Loc == Loc.Gallery ? new List<string> { Known.Pictures } : t.Loc == Loc.Home ? new List<string> { Known.Profile } : DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name).ToList(); var ok = Matcher(q); var found = new List<Item>(); var hits = 0; const int Max = 20000;
            var job = Task.Run(() =>
            {
                var queue = new Queue<string>(roots); while (queue.Count > 0 && hits < Max)
                {
                    var d = queue.Dequeue();
                    foreach (var f in Shell.Find(d, false)) { if (cts.IsCancellationRequested) return; var fd = f; if (!Shell.Visible(fd.attr)) continue; if ((fd.attr & 0x410) == 0x10) queue.Enqueue(Path.Combine(d, fd.name)); if (ok(fd.name)) { var it = Shell.Make(d, ref fd); hits++; lock (found) found.Add(it); } }
                }
            });
            while (true)
            {
                var done = await Task.WhenAny(job, Task.Delay(300)) == job; if (gen != t.Gen) return; List<Item> add; lock (found) { add = found.ToList(); found.Clear(); } if (done) v.Loading = false;
                if (add.Count > 0 || done) v.SetItems(v.Items.Concat(add).ToList(), true); if (t == tab) UpdateStatus(); if (done) break;
            }
            if (job.IsFaulted) Log.Write("pesquisa", job.Exception);
        }

        // ================= estado dos botões, status e painel =================
        void UpdateCommands()
        {
            if (tab?.Cur == null) return; var s = V.Selection; var any = s.Count > 0; var bin = Loc.Same(tab.Loc, Loc.Bin); var real = Loc.IsRealFolder(tab.Loc) && tab.Query == null; var fs = any && s.All(i => i.IsFs && !i.IsDrive); var home = tab.Loc == Loc.Home;
            bNew.IsEnabled = real; bCut.IsEnabled = fs && !home; bCopy.IsEnabled = any && !s.Any(i => i.IsDrive); bPaste.IsEnabled = real && FileOps.CanPaste; bRename.IsEnabled = any && s.All(i => i.IsFs) && !home; bShare.IsEnabled = fs && s.All(i => !i.IsFolder); bDelete.IsEnabled = (fs || bin && any) && !home; bSort.IsEnabled = bView.IsEnabled = !home; bvDet.Tag = V.Mode == ViewMode.Details ? "on" : null; bvIcon.Tag = V.Mode == ViewMode.Large ? "on" : null; bvDet.IsEnabled = bvIcon.IsEnabled = !home;
            var zip = real && tab.Loc.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || File.Exists(tab.Loc) && tab.Loc.EndsWith(".zip", StringComparison.OrdinalIgnoreCase); string x1 = null, x2 = null;
            if (bin) { x1 = "Esvaziar Lixeira"; x2 = any ? "Restaurar os itens selecionados" : "Restaurar todos os itens"; } else if (zip || s.Count == 1 && s[0].IsArchive) x1 = "Extrair tudo"; else if (s.Count == 1 && s[0].IsImage && s[0].IsFs) x1 = "Definir como tela de fundo"; else if (s.Count == 1 && s[0].IsDrive) x1 = "Ejetar";
            bExtra.Visibility = x1 != null ? Visibility.Visible : Visibility.Collapsed; bExtra2.Visibility = x2 != null ? Visibility.Visible : Visibility.Collapsed; bExtra.Click -= Extra1; bExtra2.Click -= Extra2; if (x1 != null) { SetText(bExtra, bin ? "Bin" : x1[0] == 'D' ? "Wallpaper" : x1 == "Ejetar" ? "Eject" : "Zip", x1); bExtra.Click += Extra1; } if (x2 != null) { SetText(bExtra2, "Restore", x2); bExtra2.Click += Extra2; }
            if (bin) { bExtra.IsEnabled = bExtra2.IsEnabled = V.Items.Count > 0; } else bExtra.IsEnabled = true; if (x1 == "Ejetar") bExtra.Visibility = s[0].Type.StartsWith("Disco") || s[0].Type.Contains("rede") ? Visibility.Collapsed : Visibility.Visible;
        }
        void Extra1(object o, RoutedEventArgs e)
        {
            var s = V.Selection; if (Loc.Same(tab.Loc, Loc.Bin)) EmptyBin(); else if (s.Count == 1 && s[0].IsImage) ShellMenu.InvokeVerb(hwnd, s, "setdesktopwallpaper"); else if (s.Count == 1 && s[0].IsDrive) ShellMenu.InvokeVerb(hwnd, s, "eject"); else ExtractAll(s.Count == 1 && s[0].IsArchive ? s[0].Path : tab.Loc);
        }
        async void Extra2(object o, RoutedEventArgs e) { var s = V.SelectedCount > 0 ? V.Selection : V.Items.ToList(); await Sta.Run(() => ShellMenu.InvokeVerb(IntPtr.Zero, s, "undelete")); await Reload(tab); }
        async void EmptyBin() { await Sta.Run(() => Native.SHEmptyRecycleBin(hwnd, null, 0)); await Reload(tab); }

        void UpdateStatus()
        {
            if (tab?.Cur == null) return; var n = V.Items.Count; status.Text = tab.Query != null && V.Loading ? "Pesquisando... " + n + " itens" : n == 1 ? "1 item" : n.ToString("N0") + " itens"; var s = V.Selection;
            statusSel.Text = s.Count == 0 ? "" : (s.Count == 1 ? "1 item selecionado" : s.Count.ToString("N0") + " itens selecionados") + (s.All(i => !i.IsFolder && i.Size >= 0) ? "   " + Shell.FmtSize(s.Sum(i => i.Size)) : "");
        }
        int paneGen;
        async void UpdatePane()
        {
            if (Settings.Pane == 0 || tab?.Cur == null) { pane.Child = null; return; } var gen = ++paneGen; await Task.Delay(90); if (gen != paneGen || Settings.Pane == 0) return; var s = V.Selection; var p = new StackPanel { Margin = new Thickness(18, 16, 18, 16) }; var sv = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            void Msg(string m) { var t = Ui.Label(m, 12.5, "Text2"); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 40, 0, 0); p.Children.Add(t); }
            if (Settings.Pane == 2) { await Preview(s, p, Msg, sv, gen); return; } var it = s.Count == 1 ? s[0] : null; var folder = it == null && s.Count == 0 && Loc.IsPath(tab.Loc) ? await Sta.Run(() => Shell.FromFile(tab.Loc)) : null; if (gen != paneGen) return;
            if (s.Count > 1) { p.Children.Add(Big(null, "SelectAll")); Head(s.Count + " itens selecionados"); if (s.All(i => i.Size >= 0)) Row("Tamanho", Shell.FmtSize(s.Sum(i => i.Size))); pane.Child = sv; return; }
            it = it ?? folder; if (it == null) { Head(Loc.Title(tab.Loc) + " (" + V.Items.Count + " itens)"); Msg("Selecione um único arquivo para obter mais informações."); pane.Child = sv; return; }
            p.Children.Add(Big(it, null)); Head(it.Name + (folder != null ? " (" + V.Items.Count + " itens)" : "")); void Head(string t) { var h = Ui.Label(t, 15); h.TextWrapping = TextWrapping.Wrap; h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, 14, 0, 14); p.Children.Add(h); }
            void Row(string a, string b) { if (string.IsNullOrEmpty(b)) return; var g = new Grid { Margin = new Thickness(0, 0, 0, 9) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) }); g.ColumnDefinitions.Add(new ColumnDefinition()); var l = Ui.Label(a, 12, "Text2"); l.VerticalAlignment = VerticalAlignment.Top; var r = Ui.Label(b, 12); r.TextWrapping = TextWrapping.Wrap; Grid.SetColumn(r, 1); g.Children.Add(l); g.Children.Add(r); p.Children.Add(g); }
            var d = Ui.Label("Detalhes", 13); d.FontWeight = FontWeights.SemiBold; d.Margin = new Thickness(0, 0, 0, 10); p.Children.Add(d); Row("Tipo", it.Type); if (it.IsDrive) { Row("Espaço livre", Shell.FmtSize(it.Free)); Row("Tamanho total", Shell.FmtSize(it.Total)); Row("Sistema", it.DriveFormat); } else { Row("Tamanho", Shell.FmtSize(it.Size)); Row("Local do arquivo", it.Where); Row("Modificado em", Shell.FmtDate(it.Modified)); Row("Criado em", Shell.FmtDate(it.Created)); Row("Excluído em", Shell.FmtDate(it.Deleted)); }
            pane.Child = sv; try { foreach (var x in it.IsFolder ? new List<KeyValuePair<string, string>>() : await Sta.Run(() => Shell.Extra(it))) { if (gen != paneGen) return; Row(x.Key, x.Value); } } catch (Exception e) { Log.Write("detalhes", e); }
            var pb = Ui.Button(Ui.Label("Propriedades"), null, () => Props(new List<Item> { it }), double.NaN); pb.HorizontalAlignment = HorizontalAlignment.Left; pb.Style = (Style)Application.Current.Resources["Bordered"]; pb.Margin = new Thickness(0, 10, 0, 0); if (gen == paneGen) p.Children.Add(pb);
        }
        FrameworkElement Big(Item it, string icon)
        {
            var g = new Grid { Height = 128 }; if (it == null) { g.Children.Add(Icons.Make(icon, 72, "Text2")); return g; } var im = new Image { MaxWidth = 240, MaxHeight = 128, StretchDirection = StretchDirection.DownOnly }; Action set = null; set = () => { im.Source = IconCache.Get(it, 256, true); if (!im.IsVisible && im.IsLoaded) IconCache.Loaded -= set; }; im.Unloaded += (s, e) => IconCache.Loaded -= set; IconCache.Loaded += set; set(); g.Children.Add(im); return g;
        }
        async Task Preview(List<Item> s, StackPanel p, Action<string> msg, ScrollViewer sv, int gen)
        {
            if (s.Count != 1) msg("Selecione um arquivo para visualizar.");
            else
            {
                var it = s[0]; if (it.IsImage && it.IsFs)
                {
                    BitmapSource b = null; try { b = await Task.Run(() => { using (var f = File.Open(it.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = f; i.DecodePixelWidth = 1200; i.EndInit(); i.Freeze(); return i; } }); } catch (Exception e) { Log.Write("visualizar", e); }
                    if (gen != paneGen) return; if (b != null) { pane.Child = new Image { Source = b, Margin = new Thickness(12), StretchDirection = StretchDirection.DownOnly }; return; } msg("Nenhuma visualização disponível.");
                }
                else if (Shell.TextExt.Contains(it.Ext) && it.IsFs)
                {
                    string t = null; try { t = await Task.Run(() => { using (var f = new StreamReader(File.Open(it.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), System.Text.Encoding.Default, true)) { var c = new char[100000]; return new string(c, 0, f.ReadBlock(c, 0, c.Length)); } }); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { msg("Não foi possível abrir o arquivo."); }
                    if (gen != paneGen) return; if (t != null) { pane.Child = new TextBox { Text = t, IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono"), FontSize = 12, Padding = new Thickness(12), VerticalContentAlignment = VerticalAlignment.Top, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true }; return; }
                }
                else msg("Nenhuma visualização disponível.");
            }
            if (gen == paneGen) pane.Child = sv;
        }
    }
}
