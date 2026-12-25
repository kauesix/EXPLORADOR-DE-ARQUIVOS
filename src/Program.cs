using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Explorador
{
    static class App
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("fatal", e.ExceptionObject as Exception);
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {   // um erro inesperado não derruba as janelas abertas
                Log.Write("interface", e.Exception); e.Handled = true;
                if (!app.Windows.OfType<MainWindow>().Any(w => w.IsVisible)) { MessageBox.Show(e.Exception.Message, "Explorador de Arquivos"); app.Shutdown(1); }
                else try { Dialogs.Error("Ocorreu um erro inesperado:\n\n" + e.Exception.Message + "\n\nOs detalhes foram gravados em " + Path.Combine(Log.Dir, "erros.log")); } catch (Exception x) { Log.Write("diálogo", x); MessageBox.Show(e.Exception.Message, "Explorador de Arquivos"); }
            };
            app.Startup += (s, e) =>
            {
                Settings.Load(); Theme.Load(); LoadTheme();
                if (args.Length > 0 && args[0] == "--autoteste") { SelfTest.Run(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "explorador-teste")); return; }
                new MainWindow(args.FirstOrDefault(a => !a.StartsWith("--")) ?? Loc.Home).Show();
            };
            app.Run();
        }
        public static void LoadTheme()
        {
            var t = Settings.Get("tema"); Theme.Force = t == "claro" ? false : t == "escuro" ? true : (bool?)null; Theme.Apply();
            if (Theme.Build >= 18362) try { Native.SetPreferredAppMode(Theme.Dark ? 2 : 3); Native.FlushMenuThemes(); } catch (EntryPointNotFoundException) { }
        }
    }
}
