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
        public static bool Dark; public static bool? Force;
        public static Brush Text, Text2, Bg, Hover, Selected, SelHover, Line, Accent, Marquee, MarqueeLine, BarBg, Link;
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Open Sans");
        public static readonly Typeface Face = new Typeface(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Bold = new Typeface(Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        public static event Action Changed;
        public static int Build { get { try { return int.Parse((string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "0")); } catch { return 0; } } }

        static Brush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
        public static void Load()
        {
            using (var s = typeof(Theme).Assembly.GetManifestResourceStream("Styles.xaml")) Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            Apply();
        }
        public static void Apply()
        {
            Dark = Force ?? (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0);
            var ac = Color.FromRgb(0, 0x67, 0xC0);
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int a) ac = Color.FromRgb((byte)a, (byte)(a >> 8), (byte)(a >> 16));
            Color Mix(Color x, Color y, double t) => Color.FromRgb((byte)(x.R + (y.R - x.R) * t), (byte)(x.G + (y.G - x.G) * t), (byte)(x.B + (y.B - x.B) * t));
            if (Dark) ac = Mix(ac, Colors.White, 0.45);
            var hex = string.Format("#{0:X2}{1:X2}{2:X2}", ac.R, ac.G, ac.B); var h = hex.Substring(1);
            var r = Application.Current.Resources; void Set(string k, string l, string d) => r[k] = B(Dark ? d : l);
            Set("Text", "#1A1A1A", "#FFFFFF"); Set("Text2", "#5F5F5F", "#C5C5C5"); Set("Strip", "#E8E8E8", "#1C1C1C"); Set("Bar", "#F7F7F7", "#2B2B2B");
            Set("Bg", "#FFFFFF", "#191919"); Set("Field", "#FFFFFF", "#363636"); Set("Line", "#E5E5E5", "#3A3A3A"); Set("FieldLine", "#EDEDED", "#404040");
            Set("Hover", "#12000000", "#14FFFFFF"); Set("Pressed", "#0B000000", "#0DFFFFFF"); Set("Menu", "#F9F9F9", "#2C2C2C"); Set("MenuLine", "#D6D6D6", "#454545"); Set("MenuHover", "#0E000000", "#12FFFFFF");
            Set("Scroll", "#8A8A8A", "#9A9A9A"); Set("OnAccent", "#FFFFFF", "#000000"); Set("NavSel", "#E3E3E3", "#383838"); Set("Warn", "#C42B1C", "#FF99A4");
            r["Accent"] = B(hex);
            Text = (Brush)r["Text"]; Text2 = (Brush)r["Text2"]; Bg = (Brush)r["Bg"]; Line = (Brush)r["Line"]; Accent = (Brush)r["Accent"];
            Hover = B(Dark ? "#2D2D2D" : "#E5F3FF"); Selected = B(Dark ? "#4A4A4A" : "#CCE8FF"); SelHover = B(Dark ? "#555555" : "#BDE0FD");
            Marquee = B("#40" + h); MarqueeLine = B("#" + h); BarBg = B(Dark ? "#404040" : "#E6E6E6"); Link = B(Dark ? "#99CCFF" : "#003E92");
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
