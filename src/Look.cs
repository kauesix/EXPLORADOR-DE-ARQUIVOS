using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace Explorador
{
    /// <summary>Preferências de aparência (aba Personalização). Tudo fica no config.txt com o prefixo "ap.".</summary>
    static class Look
    {
        static readonly Dictionary<string, string> Def = new Dictionary<string, string>
        {
            ["tema"] = "sistema", ["destaque"] = "", ["pastas"] = "", ["efeito"] = "mica", ["t.barras"] = "50", ["t.paineis"] = "0", ["t.lista"] = "0",
            ["imagem"] = "", ["imagem.op"] = "25", ["texto"] = "100", ["fonte"] = "", ["cantos"] = "1"
        };
        static string Key(string k) => k == "tema" ? k : "ap." + k;
        public static string Get(string k) => Settings.Get(Key(k)) ?? Def[k];
        public static void Set(string k, string v) => Settings.Set(Key(k), v);
        public static int Int(string k, int min, int max) => int.TryParse(Get(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? Math.Max(min, Math.Min(max, v)) : int.Parse(Def[k]);
        public static Dictionary<string, string> Snapshot() => Def.Keys.ToDictionary(k => k, Get);
        public static void Load(Dictionary<string, string> s) { foreach (var p in s) Set(p.Key, p.Value); }
        public static void Reset() => Load(Def);

        /// <summary>Mica e acrílico dependem de uma API que só existe a partir do Windows 11 22H2.</summary>
        public static bool CanEffect => Theme.Build >= 22621;
        /// <summary>Opção "Efeitos de transparência" do Windows: desligada, ele pinta cor lisa no lugar do efeito.</summary>
        public static bool SystemOn => !(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) is int v && v == 0);
        public static bool Effect => CanEffect && SystemOn && Get("efeito") != "nenhum";
        public static double Scale => Int("texto", 90, 130) / 100.0;
        public static bool Round => Get("cantos") != "0";
        /// <summary>Opacidade (0 a 255) de uma área. Nunca chega a zero, para o texto continuar legível.</summary>
        public static byte Alpha(string area) => !Effect ? (byte)255 : (byte)Math.Round(255 * (1 - Int("t." + area, 0, 100) / 100.0 * .92));
        public static Color? Color(string k) { var s = Get(k); if (s == "") return null; try { return (Color)ColorConverter.ConvertFromString(s); } catch (FormatException) { return null; } }
        public static ImageSource Image()
        {
            var p = Get("imagem"); if (p == "" || !File.Exists(p)) return null;
            try
            {
                var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.DecodePixelWidth = 1920;
                using (var f = File.Open(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b.StreamSource = f; b.EndInit(); }
                b.Freeze(); return b;
            }
            catch (Exception e) when (e is IOException || e is NotSupportedException || e is UnauthorizedAccessException || e is ArgumentException || e is System.Runtime.InteropServices.COMException) { Log.Write("imagem de fundo", e); return null; }
        }

        public static readonly (string id, string name, bool? dark, string[] c)[] Themes =
        {   // faixa de guias, barra, fundo, menu, campo, linha
            ("sistema", "Sistema", null, null), ("claro", "Claro", false, null), ("escuro", "Escuro", true, null),
            ("preto", "Preto", true, new[] { "#000000", "#0C0C0C", "#000000", "#161616", "#1C1C1C", "#2A2A2A" }),
            ("meia-noite", "Meia-noite", true, new[] { "#0A1120", "#18233C", "#0F172A", "#1E293B", "#25334E", "#2C3A54" }),
            ("violeta", "Violeta", true, new[] { "#150E20", "#2A1E3D", "#1C142A", "#2D2142", "#392B52", "#42335C" }),
            ("floresta", "Floresta", true, new[] { "#0B1611", "#1A2C23", "#111E18", "#1F332A", "#274035", "#2E483C" }),
            ("areia", "Areia", false, new[] { "#E3D8C4", "#F3EBDD", "#FBF6EC", "#FAF4E8", "#FFFBF3", "#E0D5C1" }),
        };
        public static (string id, string name, bool? dark, string[] c) Current { get { var t = Get("tema"); var i = Array.FindIndex(Themes, x => x.id == t); return Themes[Math.Max(0, i)]; } }
    }
}
