using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Explorador
{
    /// <summary>Seletor de cores flutuante: anel de matizes com o tom ajustado no centro. Move pela barra e minimiza para uma tarja.</summary>
    class ColorPicker : Window
    {
        const double Size = 220, Inner = .705, Side = 104, Ring = Size / 2 * (1 + Inner) / 2;
        // graus no sentido horário a partir do topo -> matiz (o topo é amarelo, a direita é azul e a esquerda é vermelha)
        static readonly double[] Deg = { 0, 52, 80, 105, 150, 200, 235, 265, 300, 360 }, Hue = { 60, 120, 180, 240, 258, 272, 300, 360, 385, 420 };
        static Point? lastPos; static ImageSource wheel;

        readonly Action<string, bool> changed; readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        readonly StackPanel body = new StackPanel { Margin = new Thickness(16, 6, 16, 16) }; readonly TextBlock title = Ui.Label("", 12.5); readonly Button min;
        readonly Ellipse dot = new Ellipse { Width = 16, Height = 16, StrokeThickness = 1 }; readonly Border sample = new Border { Width = 32, Height = 32, BorderThickness = new Thickness(1) };
        readonly Canvas ring = new Surface { Width = Size, Height = Size, Focusable = true, Cursor = Cursors.Hand }, square = new Surface { Width = Side, Height = Side, Focusable = true, Cursor = Cursors.Cross, ClipToBounds = false };
        readonly Rectangle tone = new Rectangle { Width = Side, Height = Side }; readonly Grid ringKnob = Knob(20), toneKnob = Knob(14); readonly TextBox hex; readonly Button[] targets;
        double h, s = 1, v = 1; bool syncing;
        public string Key { get; private set; }

        /// <param name="changed">chave alterada; o segundo valor indica que o ajuste terminou.</param>
        public ColorPicker(Window owner, Action<string, bool> changed)
        {
            this.changed = changed; Owner = owner; Title = "Seletor de cores"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual; FontSize = 13; UseLayoutRounding = true;
            this.Res(BackgroundProperty, "Menu").Res(ForegroundProperty, "Text").Res(FontFamilyProperty, "Font");
            var root = new StackPanel(); var edge = new Border { Child = root, BorderThickness = new Thickness(Theme.Build >= 22000 ? 0 : 1) }; edge.Res(Border.BorderBrushProperty, "MenuLine"); Content = edge;

            // barra: arrasta, minimiza e fecha
            var bar = new DockPanel { Height = 40, Background = Brushes.Transparent, MinWidth = 252 }; dot.Margin = new Thickness(14, 0, 10, 0); dot.Res(Shape.StrokeProperty, "Line");
            var x = Ui.Button(Icons.Make("Close", 14), "Fechar seletor", Close, 32, 32); x.Margin = new Thickness(0, 0, 4, 0); min = Ui.Button(null, null, () => Minimize(body.IsVisible), 32, 32); DockPanel.SetDock(x, Dock.Right); DockPanel.SetDock(min, Dock.Right);
            bar.Children.Add(x); bar.Children.Add(min); bar.Children.Add(dot); bar.Children.Add(title); root.Children.Add(bar); root.Children.Add(body);
            bar.MouseLeftButtonDown += (o, e) => { DragMove(); Fit(); };

            var pick = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
            targets = new[] { ("destaque", "Destaque"), ("pastas", "Pastas") }.Select(t => { var b = new Button { Content = t.Item2, Tag = t.Item1, Height = 32, MinWidth = 96, Margin = new Thickness(4, 0, 4, 0) }; b.Click += (o, e) => Target(t.Item1); pick.Children.Add(b); return b; }).ToArray(); body.Children.Add(pick);

            // anel e tom
            var area = new Grid { Width = Size, Height = Size }; ring.Background = null; ring.Children.Add(new Image { Source = Wheel, Width = Size, Height = Size }); ring.Children.Add(ringKnob); area.Children.Add(ring);
            Rectangle Fade(Color a, Color b, double angle) => new Rectangle { Width = Side, Height = Side, IsHitTestVisible = false, Fill = new LinearGradientBrush(a, b, angle) };
            square.HorizontalAlignment = HorizontalAlignment.Center; square.VerticalAlignment = VerticalAlignment.Center; square.Children.Add(tone); square.Children.Add(Fade(Colors.White, Color.FromArgb(0, 255, 255, 255), 0)); square.Children.Add(Fade(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)); square.Children.Add(toneKnob); area.Children.Add(square); body.Children.Add(area);
            ring.FocusVisualStyle = square.FocusVisualStyle = (Style)Application.Current.Resources["Focus"]; System.Windows.Automation.AutomationProperties.SetName(ring, "Anel de cores"); System.Windows.Automation.AutomationProperties.SetName(square, "Tom da cor");
            Drag(ring, p => { var a = Math.Atan2(p.X - Size / 2, Size / 2 - p.Y) * 180 / Math.PI; h = ToHue(a < 0 ? a + 360 : a); if (s < .05) s = 1; if (v < .05) v = 1; });
            Drag(square, p => { s = Clamp(p.X / Side); v = 1 - Clamp(p.Y / Side); });
            ring.KeyDown += (o, e) => { var d = e.Key == Key_.Left || e.Key == Key_.Down ? -3 : e.Key == Key_.Right || e.Key == Key_.Up ? 3 : 0; if (d == 0) return; e.Handled = true; h = (h + d + 360) % 360; Moved(true); };
            square.KeyDown += (o, e) => { double dx = e.Key == Key_.Left ? -.02 : e.Key == Key_.Right ? .02 : 0, dy = e.Key == Key_.Down ? -.02 : e.Key == Key_.Up ? .02 : 0; if (dx == 0 && dy == 0) return; e.Handled = true; s = Clamp(s + dx); v = Clamp(v + dy); Moved(true); };

            // amostra e código
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) }; sample.Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Rad"); row.Children.Add(sample);
            hex = new TextBox { Width = 96, Height = 32, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1), Margin = new Thickness(10, 0, 0, 0), MaxLength = 7, ToolTip = "Código da cor, no formato #RRGGBB" }; hex.Res(BackgroundProperty, "Field").Res(BorderBrushProperty, "Line"); System.Windows.Automation.AutomationProperties.SetName(hex, "Código da cor"); row.Children.Add(hex); body.Children.Add(row);
            hex.TextChanged += (o, e) => { if (syncing) return; var t = hex.Text.Trim().TrimStart('#'); if (!System.Text.RegularExpressions.Regex.IsMatch(t, "^[0-9a-fA-F]{6}$")) return; From((Color)ColorConverter.ConvertFromString("#" + t)); Moved(true, false); };

            wait.Tick += (o, e) => { wait.Stop(); changed(Key, false); }; PreviewKeyDown += (o, e) => { if (e.Key == Key_.Escape) { e.Handled = true; Close(); } };
            SourceInitialized += (o, e) => { var hw = new WindowInteropHelper(this).Handle; var r = Look.Round ? 2 : 1; Native.DwmSetWindowAttribute(hw, 33, ref r, 4); };
            Loaded += (o, e) => { var p = lastPos ?? new Point(owner.Left + owner.ActualWidth + 12, owner.Top + 60); Left = p.X; Top = p.Y; Fit(); }; Closing += (o, e) => { wait.Stop(); lastPos = new Point(Left, Top); };
            Minimize(false);
        }

        /// <summary>Escolhe qual cor está sendo editada e mostra o valor atual dela.</summary>
        public void Target(string key)
        {
            if (wait.IsEnabled) { wait.Stop(); changed(Key, true); }
            Key = key; title.Text = key == "pastas" ? "Cor das pastas" : "Cor de destaque";
            foreach (var b in targets) { var on = (string)b.Tag == key; b.Style = (Style)Application.Current.Resources[on ? "AccentBtn" : "Bordered"]; System.Windows.Automation.AutomationProperties.SetName(b, b.Content + (on ? ", selecionado" : "")); }
            Sync();
        }
        /// <summary>Acompanha uma mudança feita fora daqui (amostras prontas, restaurar padrão).</summary>
        public void Sync()
        {
            if (Look.Get(Key).Equals(Code, StringComparison.OrdinalIgnoreCase)) { Paint(true); return; }
            From(Look.Color(Key) ?? (Key == "pastas" ? Color.FromRgb(0xFF, 0xC8, 0x3D) : ((SolidColorBrush)Theme.Accent).Color)); Paint(true);
        }
        public void Minimize(bool on)
        {
            body.Visibility = on ? Visibility.Collapsed : Visibility.Visible; var t = on ? "Restaurar seletor" : "Minimizar seletor"; min.ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(min, t);
            min.Content = on ? Icons.Make("ChevU", 14) : (object)new Border { Width = 11, Height = 1, SnapsToDevicePixels = true }.Res(Border.BackgroundProperty, "Text"); if (IsLoaded) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Fit));
        }

        void Drag(Canvas c, Action<Point> at)
        {
            c.MouseLeftButtonDown += (o, e) => { c.Focus(); c.CaptureMouse(); at(e.GetPosition(c)); Moved(false); e.Handled = true; };
            c.MouseMove += (o, e) => { if (c.IsMouseCaptured) { at(e.GetPosition(c)); Moved(false); } };
            c.MouseLeftButtonUp += (o, e) => { if (c.IsMouseCaptured) { c.ReleaseMouseCapture(); Moved(true); } };
        }
        void Moved(bool done, bool text = true)
        {
            Look.Set(Key, Code); Paint(text); wait.Stop();
            // recolorir os ícones é mais caro: durante o arrasto espera o ponteiro parar
            if (done) changed(Key, true); else if (Key == "pastas") wait.Start(); else changed(Key, false);
        }
        void Paint(bool text)
        {
            var c = Rgb(h, s, v); Brush b = new SolidColorBrush(c); sample.Background = b; dot.Fill = b; tone.Fill = new SolidColorBrush(Rgb(h, 1, 1)); var a = ToDeg(h) * Math.PI / 180;
            Canvas.SetLeft(ringKnob, Size / 2 + Math.Sin(a) * Ring - ringKnob.Width / 2); Canvas.SetTop(ringKnob, Size / 2 - Math.Cos(a) * Ring - ringKnob.Height / 2); Canvas.SetLeft(toneKnob, s * Side - toneKnob.Width / 2); Canvas.SetTop(toneKnob, (1 - v) * Side - toneKnob.Height / 2);
            if (text) { syncing = true; hex.Text = Code; syncing = false; }
        }
        /// <summary>Não deixa a janela sair da tela.</summary>
        void Fit()
        {
            double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop, r = l + SystemParameters.VirtualScreenWidth, b = t + SystemParameters.VirtualScreenHeight; var wa = SystemParameters.WorkArea;
            if (Left < wa.Right && Left >= wa.Left && Top >= wa.Top && Top < wa.Bottom) b = wa.Bottom;
            Left = Math.Max(l, Math.Min(Left, r - ActualWidth)); Top = Math.Max(t, Math.Min(Top, b - ActualHeight));
        }

        /// <summary>Canvas visível para leitores de tela.</summary>
        class Surface : Canvas { protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }
        static class Key_ { public const System.Windows.Input.Key Left = System.Windows.Input.Key.Left, Right = System.Windows.Input.Key.Right, Up = System.Windows.Input.Key.Up, Down = System.Windows.Input.Key.Down, Escape = System.Windows.Input.Key.Escape; }
        static Grid Knob(double d) { var g = new Grid { Width = d, Height = d, IsHitTestVisible = false }; g.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), StrokeThickness = 4 }); g.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 2, Margin = new Thickness(1) }); return g; }
        static double Clamp(double x) => Math.Max(0, Math.Min(1, x));
        static double Map(double x, double[] a, double[] b) { int i = 1; while (i < a.Length - 1 && x > a[i]) i++; return b[i - 1] + (x - a[i - 1]) / (a[i] - a[i - 1]) * (b[i] - b[i - 1]); }
        static double ToHue(double deg) => Map(deg, Deg, Hue) % 360;
        static double ToDeg(double hue) => Map(hue < 60 ? hue + 360 : hue, Hue, Deg);
        string Code { get { var c = Rgb(h, s, v); return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); } }
        void From(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), d = mx - Math.Min(r, Math.Min(g, b)); v = mx; s = mx == 0 ? 0 : d / mx;
            if (d > 0) h = ((mx == r ? (g - b) / d : mx == g ? (b - r) / d + 2 : (r - g) / d + 4) * 60 + 360) % 360; // cinza mantém o matiz anterior
        }
        static Color Rgb(double h, double s, double v) { byte F(double n) { var k = (n + h / 60) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); } return Color.FromRgb(F(5), F(3), F(1)); }

        /// <summary>O anel, desenhado uma única vez no dobro do tamanho e com bordas suaves.</summary>
        public static ImageSource Wheel
        {
            get
            {
                if (wheel != null) return wheel; const int n = 440; var p = new byte[n * n * 4]; const double o = n / 2.0, inn = o * Inner;
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                    {
                        double dx = x + .5 - o, dy = y + .5 - o, r = Math.Sqrt(dx * dx + dy * dy), a = Clamp(o - r) * Clamp(r - inn); if (a <= 0) continue;
                        var g = Math.Atan2(dx, -dy) * 180 / Math.PI; var c = Rgb(ToHue(g < 0 ? g + 360 : g), 1, 1); var i = (y * n + x) * 4; p[i] = c.B; p[i + 1] = c.G; p[i + 2] = c.R; p[i + 3] = (byte)(a * 255);
                    }
                var b = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, p, n * 4); b.Freeze(); return wheel = b;
            }
        }
    }
}
