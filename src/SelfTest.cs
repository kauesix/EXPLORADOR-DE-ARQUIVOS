using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace Explorador
{
    /// <summary>"Explorador.exe --autoteste [pasta]": exercita as operações reais numa pasta temporária própria e grava resultado.txt.</summary>
    static class SelfTest
    {
        public static async void Run(string outDir)
        {
            FileOps.Quiet = true; var log = new StringBuilder(); int fail = 0; var dir = Path.Combine(outDir, "dados-" + DateTime.Now.Ticks); Directory.CreateDirectory(dir); var other = Path.Combine(dir, "Destino"); Directory.CreateDirectory(other);
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            async Task T(string n, Func<Task<bool>> f) { bool ok = false; string x = ""; try { ok = await f(); } catch (Exception e) { x = " " + e; } if (!ok) fail++; log.AppendLine((ok ? "OK    " : "FALHA ") + n + x); File.WriteAllText(Path.Combine(outDir, "resultado.txt"), "EM ANDAMENTO" + Environment.NewLine + log); }
            string P(string n) => Path.Combine(dir, n); var h = IntPtr.Zero; Item I(string p) => Shell.FromFile(p);
            File.WriteAllText(P("a.txt"), "olá"); File.WriteAllText(P("b10.txt"), "b"); File.WriteAllText(P("b9.txt"), "b"); Directory.CreateDirectory(P("Pasta")); File.WriteAllText(Path.Combine(P("Pasta"), "dentro.txt"), "x");
            await T("listar pasta", async () => (await Sta.Run(() => Shell.List(dir, null))).Count == 5);
            await T("ordem natural (b9 antes de b10)", () => { var v = new FileView(); v.SetItems(Shell.List(dir, null), false); var n = v.Items.Select(i => i.FileName).ToList(); v.Detach(); log.AppendLine("      " + string.Join(", ", n)); return Task.FromResult(n.IndexOf("b9.txt") < n.IndexOf("b10.txt") && n[0] == "Destino"); });
            await T("copiar", async () => (await FileOps.Transfer(h, null, new[] { P("a.txt"), P("Pasta") }, other, false)).Ok && File.Exists(Path.Combine(other, "Pasta", "dentro.txt")) && File.Exists(P("a.txt")));
            await T("desfazer copiar", async () => { await FileOps.Undo(h); return !File.Exists(Path.Combine(other, "a.txt")) && !Directory.Exists(Path.Combine(other, "Pasta")) && File.Exists(P("a.txt")); });
            await T("copiar na mesma pasta cria outro nome", async () => { var r = await FileOps.Transfer(h, null, new[] { P("a.txt") }, dir, false); log.AppendLine("      " + string.Join(", ", r.Created)); return r.Ok && Directory.GetFiles(dir).Length == 4; });
            await T("mover", async () => (await FileOps.Transfer(h, null, new[] { P("b9.txt") }, other, true)).Ok && File.Exists(Path.Combine(other, "b9.txt")) && !File.Exists(P("b9.txt")));
            await T("desfazer mover", async () => { await FileOps.Undo(h); return File.Exists(P("b9.txt")); });
            await T("renomear", async () => (await FileOps.Rename(h, P("b10.txt"), "ção.txt")).Ok && File.Exists(P("ção.txt")));
            await T("desfazer renomear", async () => { await FileOps.Undo(h); return File.Exists(P("b10.txt")); });
            await T("refazer renomear", async () => { await FileOps.Redo(h); return File.Exists(P("ção.txt")); });
            await T("nova pasta", async () => { var a = await FileOps.NewItem(h, dir, "Nova pasta", "", true); var b = await FileOps.NewItem(h, dir, "Nova pasta", "", true); return Directory.Exists(a) && b.EndsWith("Nova pasta (2)"); });
            await T("excluir para a Lixeira", async () => (await FileOps.Delete(h, new[] { I(P("ção.txt")) }, false)).Ok && !File.Exists(P("ção.txt")));
            await T("restaurar da Lixeira (desfazer)", async () => { await FileOps.Undo(h); for (int i = 0; i < 20 && !File.Exists(P("ção.txt")); i++) await Task.Delay(100); return File.Exists(P("ção.txt")); });
            await T("ZIP: compactar e extrair", async () => { var z = await FileOps.Zip(new[] { I(P("Pasta")), I(P("a.txt")) }, dir); var d = P("extraido"); await FileOps.Unzip(z, d); return File.ReadAllText(Path.Combine(d, "a.txt")) == "olá" && File.Exists(Path.Combine(d, "Pasta", "dentro.txt")); });
            await T("ZIP: navegar por dentro", async () => { var l = await Sta.Run(() => Shell.List(Directory.GetFiles(dir, "*.zip")[0], null)); return l.Count == 2; });
            await T("área de transferência", async () => { FileOps.Copy(new[] { I(P("a.txt")) }, false); var r = await FileOps.Paste(h, other); return r != null && r.Ok && File.Exists(Path.Combine(other, "a.txt")); });
            await T("recortar e colar", async () => { File.WriteAllText(P("mover.txt"), ""); FileOps.Copy(new[] { I(P("mover.txt")) }, true); var r = await FileOps.Paste(h, other); return r.Ok && File.Exists(Path.Combine(other, "mover.txt")) && !File.Exists(P("mover.txt")); });
            await T("mesclar pasta não entra no desfazer", async () => { Directory.CreateDirectory(Path.Combine(other, "Pasta")); File.WriteAllText(Path.Combine(other, "Pasta", "antigo.txt"), "manter"); await FileOps.Transfer(h, null, new[] { P("Pasta") }, other, false); await FileOps.Undo(h); return File.Exists(Path.Combine(other, "Pasta", "antigo.txt")); });
            await T("Lixeira, unidades e Início", async () => { var b = await Sta.Run(() => Shell.List(Loc.Bin, null)); var d = await Sta.Run(Shell.Drives); var p = await Sta.Run(Shell.Pinned); log.AppendLine("      lixeira " + b.Count + ", unidades " + d.Count + ", fixados " + p.Count); return d.Count > 0 && p.Count > 0; });
            await T("pesquisa sem acento e curinga", () => Task.FromResult(MainWindow.Matcher("acao")("Ação.docx") && MainWindow.Matcher("*.pdf")("x.PDF") && !MainWindow.Matcher("*.pdf")("x.pdfx")));
            await T("10 mil arquivos em menos de 1 s", async () => { var big = P("grande"); Directory.CreateDirectory(big); for (int i = 0; i < 10000; i++) File.Create(Path.Combine(big, "f" + i + ".txt")).Dispose(); var sw = System.Diagnostics.Stopwatch.StartNew(); var l = await Sta.Run(() => Shell.List(big, null)); var v = new FileView(); v.SetItems(l, false); v.Detach(); log.AppendLine("      " + sw.ElapsedMilliseconds + " ms"); return l.Count == 10000 && sw.ElapsedMilliseconds < 1000; });
            await T("janela: fotos dos modos e temas", async () =>
            {   // as fotos ficam só no computador, na pasta de saída
                var demo = P("Demonstração"); Directory.CreateDirectory(Path.Combine(demo, "Projetos")); Directory.CreateDirectory(Path.Combine(demo, "Fotos")); foreach (var n in new[] { "relatório.docx", "planilha.xlsx", "leia-me.txt", "pacote.zip", "vídeo.mp4", "um nome de arquivo bem comprido para conferir o corte do texto na coluna.pdf" }) File.WriteAllText(Path.Combine(demo, n), n);
                var g = new System.Windows.Media.DrawingVisual(); using (var c = g.RenderOpen()) c.DrawRectangle(new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Colors.Orange, System.Windows.Media.Colors.SteelBlue, 60), null, new Rect(0, 0, 480, 320)); Save(g, 480, 320, 96, Path.Combine(demo, "imagem.png"));
                Theme.Force = false; Theme.Apply(); Settings.NavPane = true; Settings.Pane = 1; var w = new MainWindow(demo) { Width = 1180, Height = 680 }; w.Show(); await Task.Delay(2500); await Shot(w, "1-detalhes.png"); w.Mode(ViewMode.Large); w.Pick("imagem.png"); await Task.Delay(2500); await Shot(w, "2-icones.png");
                Theme.Force = true; Theme.Apply(); w.Mode(ViewMode.Tiles); await Task.Delay(1500); await Shot(w, "3-escuro.png"); var ok = w.Count == 9; w.Discard(); return ok;
                Task Shot(Window x, string n) { var d = System.Windows.Media.VisualTreeHelper.GetDpi(x).PixelsPerInchX; Save(x, x.ActualWidth, x.ActualHeight, d, Path.Combine(outDir, n)); return Task.CompletedTask; }
                void Save(System.Windows.Media.Visual x, double ww, double hh, double d, string f) { var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(ww * d / 96), (int)(hh * d / 96), d, d, System.Windows.Media.PixelFormats.Pbgra32); b.Render(x); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using (var o = File.Create(f)) e.Save(o); }
            });
            var err = Path.Combine(Log.Dir, "erros.log"); if (File.Exists(err)) log.AppendLine("--- erros.log (final) ---").AppendLine(string.Join(Environment.NewLine, File.ReadAllLines(err).Reverse().Take(30).Reverse()));
            try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            log.Insert(0, (fail == 0 ? "TUDO OK" : fail + " FALHA(S)") + " - Windows " + Theme.Build + Environment.NewLine); File.WriteAllText(Path.Combine(outDir, "resultado.txt"), log.ToString()); Application.Current.Shutdown(fail);
        }
    }
}
