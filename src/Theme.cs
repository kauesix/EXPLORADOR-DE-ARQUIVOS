using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Explorador
{
    static class Theme
    {
        public static bool Dark; public static bool? Force; public static double Radius = 4;
        public static Brush Text, Text2, Bg, Hover, Selected, SelHover, Line, Accent, Marquee, MarqueeLine, BarBg, Link;
        const string DefaultFont = "Segoe UI Variable Text, Segoe UI, Open Sans";
        public static FontFamily Font = new FontFamily(DefaultFont); public static Typeface Face, Bold;
        public static event Action Changed;
        public static int Build { get { try { return int.Parse((string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "0")); } catch { return 0; } } }

        static Brush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
        /// <summary>Contraste entre duas cores pela fórmula da WCAG (1 a 21).</summary>
        static double Contrast(Color a, Color b)
        {
            double F(byte x) { var v = x / 255.0; return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); } double L(Color x) => .2126 * F(x.R) + .7152 * F(x.G) + .0722 * F(x.B);
            double m = L(a), n = L(b); return (Math.Max(m, n) + .05) / (Math.Min(m, n) + .05);
        }
        public static void Load()
        {
            using (var s = typeof(Theme).Assembly.GetManifestResourceStream("Styles.xaml")) Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            Apply();
        }
        public static void Apply()
        {
            var look = Look.Current; Dark = Force ?? look.dark ?? (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0);
            var ac = Color.FromRgb(0, 0x67, 0xC0);
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int a) ac = Color.FromRgb((byte)a, (byte)(a >> 8), (byte)(a >> 16));
            Color Mix(Color x, Color y, double t) => Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
            string Hex(Color x) => string.Format("#{0:X2}{1:X2}{2:X2}", x.R, x.G, x.B);
            // cor escolhida pela pessoa: exata. Só a do Windows é ajustada ao tema, como o próprio Windows faz.
            var own = Look.Color("destaque"); if (own != null) ac = own.Value; else if (Dark) ac = Mix(ac, Colors.White, 0.45); else if ((ac.R * .299 + ac.G * .587 + ac.B * .114) / 255 > .7) ac = Mix(ac, Colors.Black, 0.35);
            var r = Application.Current.Resources; void Set(string k, string l, string d) => r[k] = B(Dark ? d : l);
            var c = Force == null ? look.c : null; // cores próprias do tema escolhido
            // linhas finas, ícones e seleção: mesma cor, afastada do fundo só o necessário para continuar visível
            var under = (Color)ColorConverter.ConvertFromString(c?[3] ?? (Dark ? "#2C2C2C" : "#F9F9F9")); var line = ac; for (double t = .05; own != null && t < 1 && Contrast(line, under) < 3; t += .05) line = Mix(ac, Dark ? Colors.White : Colors.Black, t);
            r["AccentLine"] = B(Hex(line)); var h = Hex(line).Substring(1);
            Set("Text", "#1A1A1A", "#FFFFFF"); Set("Text2", "#5F5F5F", "#C5C5C5"); Set("FieldLine", c?[5] ?? "#EDEDED", c?[5] ?? "#404040"); Set("Line", c?[5] ?? "#E5E5E5", c?[5] ?? "#3A3A3A"); Set("Field", c?[4] ?? "#FFFFFF", c?[4] ?? "#363636");
            Set("Bg", c?[2] ?? "#FFFFFF", c?[2] ?? "#191919"); Set("Menu", c?[3] ?? "#F9F9F9", c?[3] ?? "#2C2C2C"); Set("MenuLine", c?[5] ?? "#D6D6D6", c?[5] ?? "#454545"); Set("MenuHover", "#0E000000", "#12FFFFFF");
            Set("Hover", "#12000000", "#14FFFFFF"); Set("Pressed", "#0B000000", "#0DFFFFFF"); Set("Scroll", "#8A8A8A", "#9A9A9A"); Set("NavSel", "#1C000000", "#1FFFFFFF"); Set("Warn", "#C42B1C", "#FF99A4"); r["OnAccent"] = B(Contrast(ac, Colors.White) >= 3.5 ? "#FFFFFF" : "#000000");
            // superfícies que podem ficar translúcidas
            void Area(string k, string l, string d, string area) { var x = (Color)ColorConverter.ConvertFromString(Dark ? d : l); x.A = Look.Alpha(area); var br = new SolidColorBrush(x); br.Freeze(); r[k] = br; }
            Area("Strip", c?[0] ?? "#E8E8E8", c?[0] ?? "#1C1C1C", "barras"); Area("Bar", c?[1] ?? "#F7F7F7", c?[1] ?? "#2B2B2B", "barras"); Area("BgSide", c?[2] ?? "#FFFFFF", c?[2] ?? "#191919", "paineis"); Area("BgList", c?[2] ?? "#FFFFFF", c?[2] ?? "#191919", "lista");
            r["TabOn"] = Look.Effect && Look.Alpha("barras") < 200 ? B(Dark ? "#30FFFFFF" : "#B0FFFFFF") : r["Bar"]; // guia ativa continua visível com as barras translúcidas
            Radius = Look.Round ? 4 : 0; r["Rad"] = new CornerRadius(Radius); r["RadL"] = new CornerRadius(Look.Round ? 8 : 0);
            var fn = Look.Get("fonte"); Font = new FontFamily(fn == "" ? DefaultFont : fn + ", " + DefaultFont); r["Font"] = Font;
            Face = new Typeface(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal); Bold = new Typeface(Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            r["Accent"] = B(Hex(ac));
            Text = (Brush)r["Text"]; Text2 = (Brush)r["Text2"]; Bg = (Brush)r["Bg"]; Line = (Brush)r["Line"]; Accent = (Brush)r["Accent"];
            if (c == null && own == null) { Hover = B(Dark ? "#2D2D2D" : "#E5F3FF"); Selected = B(Dark ? "#4A4A4A" : "#CCE8FF"); SelHover = B(Dark ? "#555555" : "#BDE0FD"); }
            else { Hover = B("#1C" + h); Selected = B("#48" + h); SelHover = B("#5C" + h); }
            Marquee = B("#40" + h); MarqueeLine = B("#" + h); BarBg = B(Dark ? "#40FFFFFF" : "#1A000000"); Link = B(Dark ? "#99CCFF" : "#003E92");
            Changed?.Invoke();
        }
    }

    static partial class Icons
    {
        static readonly Dictionary<string, string> src = Init(); static readonly Dictionary<string, Geometry> geo = new Dictionary<string, Geometry>();
        static Dictionary<string, string> Init() { var d = new Dictionary<string, string>(); Fill(d); return d; }
        public static Geometry Geo(string n)
        {
            if (geo.TryGetValue(n, out var g)) return g;
            var p = src[n].Split(new[] { '|' }, 2); var u = double.Parse(p[0], CultureInfo.InvariantCulture);
            var o = Geometry.Parse(p[1]).Clone(); // todos os ícones são normalizados para uma grade de 20
            o.Transform = new ScaleTransform(20 / u, 20 / u); o.Freeze(); return geo[n] = o;
        }
        /// <summary>Ícone vetorial que acompanha a cor do texto do elemento pai.</summary>
        public static FrameworkElement Make(string n, double size = 18, string brush = null)
        {
            var p = new Path { Data = Geo(n), Width = 20, Height = 20 };
            if (brush != null) p.SetResourceReference(Shape.FillProperty, brush);
            else p.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding { Path = new PropertyPath(TextBlock.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self });
            return new Viewbox { Width = size, Height = size, Child = p, IsHitTestVisible = false };
        }
    }

    /// <summary>Atalhos para montar a interface em código.</summary>
    static class Ui
    {
        public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }
        public static TextBlock Label(string s, double size = 12.5, string brush = null) { var t = new TextBlock { Text = s, FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; if (brush != null) t.Res(TextBlock.ForegroundProperty, brush); return t; }
        public static Button Button(object content, string tip, Action click, double w = double.NaN, double h = 32)
        {
            var b = new Button { Style = (Style)Application.Current.Resources["Flat"], Content = content, Width = w, Height = h };
            if (!double.IsNaN(w)) b.Padding = new Thickness(0);
            if (tip != null) { b.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(b, tip); }
            if (click != null) b.Click += (s, e) => click();
            return b;
        }
        public static MenuItem Item(string text, string icon = null, Action act = null, string gesture = null, bool enabled = true, bool on = false)
        {
            var m = new MenuItem { Header = new TextBlock { Text = text }, IsEnabled = enabled, IsChecked = on };
            if (gesture != null) m.InputGestureText = gesture; if (icon != null) m.Icon = Icons.Make(icon, 16);
            System.Windows.Automation.AutomationProperties.SetName(m, text);
            if (act != null) m.Click += (s, e) => { if (e.Source == m) act(); };
            return m;
        }
        public static MenuItem With(this MenuItem m, params object[] children) { foreach (var c in children) if (c != null) m.Items.Add(c); return m; }
        public static ContextMenu Menu(params object[] items) { var m = new ContextMenu(); foreach (var i in items) if (i != null) m.Items.Add(i); return m; }
        public static void Below(this ContextMenu m, UIElement anchor) { m.PlacementTarget = anchor; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.HorizontalOffset = -8; m.VerticalOffset = -4; m.IsOpen = true; }
    }
}
