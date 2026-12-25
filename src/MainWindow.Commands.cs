using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Explorador
{
    partial class MainWindow
    {
        // usados pelo autoteste
        internal int Count => V.Items.Count; internal void Mode(ViewMode m) { V.SetMode(m); } internal void Pick(string n) => V.SelectPaths(new[] { Path.Combine(tab.Loc, n) });
        internal void Discard() { discard = true; Close(); }
        bool discard;

        // ================= comandos =================
        async void Do(string cmd)
        {
            var s = V.Selection; var real = Loc.IsRealFolder(tab.Loc) && tab.Query == null; var bin = Loc.Same(tab.Loc, Loc.Bin); var home = tab.Loc == Loc.Home;
            try
            {
                switch (cmd)
                {
                    case "cut": if (s.Count > 0 && s.All(i => i.IsFs && !i.IsDrive) && !home) { FileOps.Copy(s, true); V.Repaint(); } break;
                    case "copy": if (s.Count > 0 && !s.Any(i => i.IsDrive)) { FileOps.Copy(s, false); V.Repaint(); } break;
                    case "paste": if (real) { var t = tab; var r = await FileOps.Paste(hwnd, tab.Loc); Report(r); if (r != null && r.Created.Count > 0) { await Reload(t); t.View.SelectPaths(r.Created); } } break;
                    case "rename": if (!home) V.BeginRename(); break;
                    case "delete": case "delete!":
                        if (s.Count == 0 || home || !(bin || s.All(i => i.IsFs && !i.IsDrive))) break; var f = V.Focus1; Report(await FileOps.Delete(hwnd, s, cmd == "delete!" || bin)); break;
                    case "share": if (s.Count > 0 && !ShellMenu.InvokeVerb(hwnd, s, "Windows.ModernShare")) Dialogs.Error("O compartilhamento do Windows não está disponível para este item."); break;
                    case "undo": await FileOps.Undo(hwnd); break; case "redo": await FileOps.Redo(hwnd); break; case "refresh": RefreshAll(); break;
                    case "path": var ps = s.Count > 0 ? s.Select(i => i.Path) : new[] { tab.Loc }; Clipboard.SetDataObject(string.Join(Environment.NewLine, ps.Select(p => "\"" + p + "\"")), true); break;
                    case "newfolder": if (real) await Created(FileOps.NewItem(hwnd, tab.Loc, "Nova pasta", "", true)); break;
                    case "zip": if (s.Count > 0 && s.All(i => i.IsFs)) { Cursor = Cursors.Wait; try { var z = await FileOps.Zip(s, real ? tab.Loc : Path.GetDirectoryName(s[0].Path)); await Reload(tab); V.SelectPaths(new[] { z }, true); } finally { Cursor = null; } } break;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.COMException) { Log.Write(cmd, e); Dialogs.Error(e.Message); }
        }
        /// <summary>Falhas que o próprio Windows não mostrou em diálogo. Cancelamento do usuário não é erro.</summary>
        static void Report(OpResult r) { if (r == null || r.Hr >= 0 || r.Aborted) return; var c = (uint)r.Hr; if (c == 0x80270000 || c == 0x800704C7) return; Dialogs.Error("Não foi possível concluir a operação.\n\n" + new System.ComponentModel.Win32Exception((c & 0xFFFF0000) == 0x80070000 ? (int)(c & 0xFFFF) : r.Hr).Message); }

        async Task Created(Task<string> make)
        {
            var t = tab; string p; try { p = await make; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Dialogs.Error(e.Message); return; }
            if (p == null) return; await Reload(t); if (t == tab) t.View.SelectPaths(new[] { p }, true);
        }

        async void Rename(Item it, string name)
        {
            var t = tab; if (it.IsDrive) { try { new DriveInfo(it.Path).VolumeLabel = name; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Dialogs.Error("Não foi possível renomear a unidade. Pode ser necessário executar como administrador.\n\n" + e.Message); } _ = nav.Reload(); await Reload(t); return; }
            var others = t.View.Selection.Where(x => x != it).ToList(); if (!it.IsFolder && Settings.ShowExt && !string.Equals(Path.GetExtension(name), Path.GetExtension(it.Path), StringComparison.OrdinalIgnoreCase) && Path.GetExtension(it.Path) != "" && !Dialogs.Confirm("Renomear", "Se você alterar a extensão do nome do arquivo, talvez não seja mais possível usá-lo.\n\nDeseja mesmo alterá-la?")) return;
            var dir = Path.GetDirectoryName(it.Path); var r = await FileOps.Rename(hwnd, it.Path, name); Report(r); var made = new List<string>(); if (r.Ok) made.Add(Path.Combine(dir, name));
            // vários selecionados: numera em sequência, como o Explorer
            if (r.Ok) { var stem = it.IsFolder ? name : Path.GetFileNameWithoutExtension(name); var n = 1; foreach (var o in others) { string to; do to = stem + " (" + n++ + ")" + (o.IsFolder ? "" : Path.GetExtension(o.Path)); while (File.Exists(Path.Combine(dir, to)) || Directory.Exists(Path.Combine(dir, to))); if ((await FileOps.Rename(hwnd, o.Path, to)).Ok) made.Add(Path.Combine(dir, to)); } }
            if (t.Query != null) { if (r.Ok) { it.Path = made[0]; it.Name = Shell.FileTitle(name, it.IsFolder); t.View.Repaint(); } return; }
            await Reload(t); if (made.Count > 0 && !t.View.Renaming) t.View.SelectPaths(made);
        }

        async void OnDrop_(IDataObject d, string dest, DragDropEffects f)
        {
            var fs = FileView.Files(d); if (fs == null) { if (d is System.Runtime.InteropServices.ComTypes.IDataObject o) Report(FileOps.CopyObject(hwnd, o, dest)); return; }
            if (Loc.Same(dest, Loc.Bin)) { Report(await FileOps.Delete(hwnd, fs.Select(p => new Item { Path = p, IsFs = true }).ToList(), false)); return; }
            var t = tab; if (f == DragDropEffects.Link) await FileOps.CreateLinks(fs, dest); else { var r = await FileOps.Transfer(hwnd, null, fs, dest, f == DragDropEffects.Move); Report(r); if (Loc.Same(t.Loc, dest) && r.Created.Count > 0) { await Reload(t); t.View.SelectPaths(r.Created); } }
        }

        async void Open(List<Item> s, bool newTab = false)
        {
            if (s.Count == 0) return; if (Loc.Same(tab.Loc, Loc.Bin)) { Props(s); return; } if (s.Count > 15 && !Dialogs.Confirm("Abrir", "Deseja abrir " + s.Count + " itens de uma vez?")) return; var first = !newTab; var bad = new List<string>();
            foreach (var it in s)
            {
                string folder = null; byte[] pidl = it.Pidl;
                if (it.IsFolder) folder = it.Path;
                else if (it.IsArchive && await Sta.Run(() => { var i = Shell.FromPath(it.Path); return i != null && i.GetAttributes(Native.SFGAO_FOLDER, out var a) >= 0 && (a & Native.SFGAO_FOLDER) != 0; })) folder = it.Path; // só se o Windows (e não WinRAR/7-Zip) cuidar de ZIP
                else if (it.IsFs && it.Ext == ".lnk") { var g = await Sta.Run(() => Shell.LinkTarget(it.Path)); if (Loc.IsRealFolder(g)) { folder = g; pidl = null; } }
                if (folder != null) { if (first) { first = false; await Navigate(folder, pidl); } else await AddTab(folder, pidl, false); }
                else ShellMenu.Open(hwnd, it);
            }
        }
        void Props(List<Item> s) { if (s.Count == 0) { var f = Loc.IsPath(tab.Loc) ? Shell.FromFile(tab.Loc) : new Item { Path = tab.Loc, IsFolder = true, Pidl = Shell.PidlOf(tab.Loc) }; if (f == null || tab.Loc.StartsWith("app:")) return; s = new List<Item> { f }; } if (!ShellMenu.InvokeVerb(hwnd, s, "properties")) Dialogs.Error("As propriedades deste item não estão disponíveis."); }
        void Terminal() { var d = tab.Loc.Length == 3 ? tab.Loc : tab.Loc.TrimEnd('\\'); foreach (var c in new[] { "wt.exe", "powershell.exe" }) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(c) { WorkingDirectory = d, UseShellExecute = true, Arguments = c == "wt.exe" ? "-d ." : "" }); return; } catch (System.ComponentModel.Win32Exception) { } }
        async void ExtractAll(string zip)
        {
            var dest = Dialogs.Extract(FileOps.Unique(Path.GetDirectoryName(zip), Path.GetFileNameWithoutExtension(zip), "")); if (dest == null) return; Cursor = Cursors.Wait;
            try { await FileOps.Unzip(zip, dest); await AddTab(dest); } catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { Log.Write("extrair", e); Dialogs.Error("Não foi possível extrair:\n\n" + e.Message); } finally { Cursor = null; }
        }
        async void Pin(Item it, bool pin)
        {
            var ok = await Sta.Run(() => { if (pin) return ShellMenu.InvokeVerb(IntPtr.Zero, new[] { it }, "pintohome"); var i = Shell.Pinned().FirstOrDefault(p => Loc.Same(p.Path, it.Path)); return i?.NsPidl != null && ShellMenu.InvokeVerb(IntPtr.Zero, new[] { new Item { Path = i.Path, Pidl = i.NsPidl, IsFolder = true } }, "unpinfromhome"); });
            if (!ok) Dialogs.Error("O Windows não aceitou alterar o Acesso rápido para este item."); await Task.Delay(500); await nav.Reload(); foreach (var t in tabs) if (t.Loc == Loc.Home) await Reload(t);
        }

        // ================= menus =================
        ContextMenu NewMenu() { var m = Ui.Menu(); foreach (var o in NewItems()) m.Items.Add(o); return m; }
        List<object> NewItems()
        {
            var r = new List<object> { Ui.Item("Pasta", "FolderAdd", () => Do("newfolder"), "Ctrl+Shift+N"), Ui.Item("Atalho", "Link", () => { var p = FileOps.Unique(tab.Loc, "Novo atalho", ".lnk"); File.WriteAllBytes(p, new byte[0]); System.Diagnostics.Process.Start("rundll32.exe", "appwiz.cpl,NewLinkHere " + p); }), new Separator() };
            foreach (var k in Shell.NewKinds()) r.Add(Ui.Item(k.Name, k.Ext == ".zip" ? "Zip" : k.Ext == ".txt" ? "DocText" : "Doc", () => _ = Created(FileOps.NewItem(hwnd, tab.Loc, k.Name.StartsWith("Novo") ? k.Name : "Novo(a) " + k.Name, k.Ext, false, k.Template, k.Data)))); return r;
        }
        ContextMenu SortMenu(bool group) { var m = Ui.Menu(); foreach (var o in SortItems()) m.Items.Add(o); m.Items.Add(new Separator()); m.Items.Add(GroupMenu()); return m; }
        IEnumerable<object> SortItems()
        {
            var keys = V.Columns.Select(c => c.Key).Union(new[] { "nome", "data", "tipo", "tamanho", "criacao" }).ToList(); foreach (var k in keys) yield return Ui.Item(FileView.AllColumns.First(c => c.Key == k).Title, null, () => V.SetSort(k, V.SortDesc), null, true, V.SortKey == k);
            yield return new Separator(); yield return Ui.Item("Crescente", null, () => V.SetSort(V.SortKey, false), null, true, !V.SortDesc); yield return Ui.Item("Decrescente", null, () => V.SetSort(V.SortKey, true), null, true, V.SortDesc);
        }
        MenuItem GroupMenu()
        {
            var g = Ui.Item("Agrupar por", "Group"); foreach (var k in new[] { "nome", "data", "tipo", "tamanho", "criacao" }) g.Items.Add(Ui.Item(FileView.AllColumns.First(c => c.Key == k).Title, null, () => V.SetGroup(k, k == "tamanho" ? false : V.GroupDesc), null, true, V.GroupKey == k)); g.Items.Add(Ui.Item("(Nenhum)", null, () => V.SetGroup("", false), null, true, V.GroupKey == ""));
            g.Items.Add(new Separator()); g.Items.Add(Ui.Item("Crescente", null, () => V.SetGroup(V.GroupKey, false), null, V.GroupKey != "", !V.GroupDesc)); g.Items.Add(Ui.Item("Decrescente", null, () => V.SetGroup(V.GroupKey, true), null, V.GroupKey != "", V.GroupDesc)); return g;
        }
        static readonly (ViewMode m, string t, string i)[] Modes = { (ViewMode.XLarge, "Ícones extra grandes", "IcXL"), (ViewMode.Large, "Ícones grandes", "IcL"), (ViewMode.Medium, "Ícones médios", "IcM"), (ViewMode.Small, "Ícones pequenos", "IcS"), (ViewMode.List, "Lista", "List"), (ViewMode.Details, "Detalhes", "Table"), (ViewMode.Tiles, "Blocos", "Tiles"), (ViewMode.Content, "Conteúdo", "Content") };
        ContextMenu ViewMenu()
        {
            var m = Ui.Menu(); foreach (var o in ViewItems()) m.Items.Add(o); m.Items.Add(new Separator()); m.Items.Add(Ui.Item("Painel de detalhes", "Details", () => SetPane(Settings.Pane == 1 ? 0 : 1), "Alt+Shift+P", true, Settings.Pane == 1)); m.Items.Add(Ui.Item("Painel de visualização", "Eye", () => SetPane(Settings.Pane == 2 ? 0 : 2), "Alt+P", true, Settings.Pane == 2)); m.Items.Add(new Separator());
            m.Items.Add(Ui.Item("Exibição compacta", "Compact", () => { Settings.Compact = !Settings.Compact; Refresh_(); }, null, true, Settings.Compact));
            m.Items.Add(Ui.Item("Mostrar", "Eye").With(Ui.Item("Painel de navegação", "PanelLeft", () => { if (Settings.NavPane) Settings.NavW = colNav.ActualWidth; Settings.NavPane = !Settings.NavPane; ApplyPanes(); Settings.Save(); }, null, true, Settings.NavPane), new Separator(), Ui.Item("Caixas de seleção de item", "Check", () => { Settings.Checks = !Settings.Checks; Refresh_(); }, null, true, Settings.Checks), Ui.Item("Extensões de nomes de arquivos", "Doc", () => { Settings.ShowExt = !Settings.ShowExt; Refresh_(); }, null, true, Settings.ShowExt), Ui.Item("Itens ocultos", "Hidden", () => { Settings.ShowHidden = !Settings.ShowHidden; Refresh_(); }, null, true, Settings.ShowHidden))); return m;
        }
        IEnumerable<object> ViewItems() { for (int i = 0; i < Modes.Length; i++) { var x = Modes[i]; yield return Ui.Item(x.t, x.i, () => V.SetMode(x.m), "Ctrl+Shift+" + (i + 1), true, V.Mode == x.m); } }
        void Refresh_() { Settings.Save(); statusBar.Visibility = Settings.Status ? Visibility.Visible : Visibility.Collapsed; foreach (MainWindow w in Application.Current.Windows.OfType<MainWindow>()) { w.statusBar.Visibility = statusBar.Visibility; foreach (var t in w.tabs) { t.View.Relayout(); if (t.Query == null) _ = w.Reload(t); } _ = w.nav.Reload(); } }
        string UndoText => FileOps.UndoStack.Count > 0 ? "Desfazer " + FileOps.UndoStack[FileOps.UndoStack.Count - 1].Label : "Desfazer";
        ContextMenu MoreMenu()
        {
            var s = V.Selection; var one = s.Count == 1 && s[0].IsFolder && s[0].IsFs ? s[0] : null; return Ui.Menu(Ui.Item(UndoText, "Undo", () => Do("undo"), "Ctrl+Z", FileOps.UndoStack.Count > 0), Ui.Item("Refazer", "Redo", () => Do("redo"), "Ctrl+Y", FileOps.RedoStack.Count > 0), new Separator(), one != null ? Ui.Item("Fixar no Acesso rápido", "Pin", () => Pin(one, true)) : null, s.Count > 0 && s.All(i => i.IsFs && !i.IsDrive) ? Ui.Item("Compactar para arquivo ZIP", "Zip", () => Do("zip")) : null, Ui.Item("Copiar caminho", "CopyPath", () => Do("path"), "Ctrl+Shift+C"), new Separator(), Ui.Item("Selecionar tudo", "SelectAll", V.SelectAll, "Ctrl+A"), Ui.Item("Limpar seleção", "SelectNone", V.SelectNone), Ui.Item("Inverter seleção", "Invert", V.Invert), new Separator(), Ui.Item("Propriedades", "Props", () => Props(V.Selection), "Alt+Enter"), Ui.Item("Configurações", "Settings", OpenSettings));
        }

        void OpenSettings() { if (SettingsDialog.Show()) Refresh_(); }
        void ShowMenu(bool native, bool keyboard)
        {
            if (native) { Native_(); return; } var s = V.Selection; var m = s.Count > 0 ? ItemMenu(s) : BackMenu(); if (keyboard) { m.PlacementTarget = V; m.Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint; var p = V.MenuPoint(); m.HorizontalOffset = p.X; m.VerticalOffset = p.Y; } m.IsOpen = true;
        }
        void Native_() { var v = ShellMenu.Show(hwnd, V.Selection, tab.Loc, tab.Cur.Pidl, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); if (!string.IsNullOrEmpty(v)) Do(v); else if (v != null && tab.Watcher == null) _ = Reload(tab); }
        MenuItem MoreNative() => Ui.Item("Mostrar mais opções", "Open", () => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(Native_)), "Shift+F10");
        MenuItem IconRow(ContextMenu m, params (string i, string t, string c, bool on)[] bs)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var b in bs) { var x = Ui.Button(Icons.Make(b.i, 17), b.t, () => { m.IsOpen = false; Do(b.c); }, 40, 34); x.IsEnabled = b.on; p.Children.Add(x); } return new MenuItem { Style = (Style)Application.Current.Resources["IconRow"], Header = p };
        }
        ContextMenu ItemMenu(List<Item> s)
        {
            var m = Ui.Menu(); void A(object o) { if (o != null) m.Items.Add(o); } var it = s[0]; var one = s.Count == 1; var fs = s.All(i => i.IsFs && !i.IsDrive); var home = tab.Loc == Loc.Home;
            if (Loc.Same(tab.Loc, Loc.Bin)) { A(Ui.Item("Restaurar", "Restore", () => Extra2(null, null))); A(Ui.Item("Recortar", "Cut", () => Do("cut"), "Ctrl+X", false)); A(Ui.Item("Excluir", "Delete", () => Do("delete"), "Delete")); A(new Separator()); A(Ui.Item("Propriedades", "Props", () => Props(s), "Alt+Enter")); A(MoreNative()); return m; }
            A(IconRow(m, ("Cut", "Recortar (Ctrl+X)", "cut", fs && !home), ("Copy", "Copiar (Ctrl+C)", "copy", !it.IsDrive), ("Rename", "Renomear (F2)", "rename", it.IsFs && !home), ("Share", "Compartilhar", "share", fs && s.All(i => !i.IsFolder)), ("Delete", "Excluir (Delete)", "delete", fs && !home))); A(new Separator());
            var o1 = Ui.Item("Abrir", it.IsFolder ? "Open" : "Doc", () => Open(s), "Enter"); ((TextBlock)o1.Header).FontWeight = FontWeights.SemiBold; A(o1);
            if (one && !it.IsFolder && it.IsFs)
            {
                var ow = Ui.Item("Abrir com", "OpenWith"); foreach (var h in ShellMenu.OpenWith(it)) ow.Items.Add(Ui.Item(h.Key, "Doc", h.Value)); if (ow.Items.Count > 0) ow.Items.Add(new Separator()); ow.Items.Add(Ui.Item("Escolher outro aplicativo", null, () => { var i = new OPENASINFO { file = it.Path, flags = 7 }; Native.SHOpenWithDialog(hwnd, ref i); })); A(ow);
                if (it.Ext == ".exe" || it.Ext == ".bat" || it.Ext == ".cmd" || it.Ext == ".msi") A(Ui.Item("Executar como administrador", "Admin", () => ShellMenu.Open(hwnd, it, "runas"))); if (it.IsImage) A(Ui.Item("Definir como plano de fundo da área de trabalho", "Wallpaper", () => ShellMenu.InvokeVerb(hwnd, s, "setdesktopwallpaper"))); if (it.IsArchive) A(Ui.Item("Extrair Tudo...", "Zip", () => ExtractAll(it.Path)));
            }
            if (s.All(i => i.IsFolder)) { A(Ui.Item("Abrir em nova guia", "NewTab", () => Open(s, true))); if (one) { A(Ui.Item("Abrir em nova janela", "NewWindow", () => new MainWindow(it.Path).Show())); if (it.IsFs) { var pinned = home; A(Ui.Item(pinned ? "Desafixar do Acesso rápido" : "Fixar no Acesso rápido", pinned ? "Unpin" : "Pin", () => Pin(it, !pinned))); } } }
            if (one && (home || tab.Query != null) && it.IsFs) A(Ui.Item("Abrir local do arquivo", "Folder", () => _ = Navigate(Path.GetDirectoryName(it.Path), null, null, true, null, it.Path)));
            if (fs) { A(Ui.Item("Compactar para arquivo ZIP", "Zip", () => Do("zip"))); A(Ui.Item("Copiar como caminho", "CopyPath", () => Do("path"), "Ctrl+Shift+C")); A(Ui.Item("Criar atalho", "Link", () => _ = FileOps.CreateLinks(s.Select(i => i.Path).ToList(), Loc.IsRealFolder(tab.Loc) ? tab.Loc : Known.Desktop))); }
            if (one && it.IsFolder && it.IsFs && !home && FileOps.CanPaste) A(Ui.Item("Colar nesta pasta", "Paste", async () => Report(await FileOps.Paste(hwnd, it.Path)))); A(Ui.Item("Propriedades", "Props", () => Props(s), "Alt+Enter")); A(new Separator()); A(MoreNative()); return m;
        }
        ContextMenu BackMenu()
        {
            var m = Ui.Menu(); void A(object o) { if (o != null) m.Items.Add(o); } var real = Loc.IsRealFolder(tab.Loc) && tab.Query == null; var home = tab.Loc == Loc.Home;
            if (Loc.Same(tab.Loc, Loc.Bin)) { A(Ui.Item("Esvaziar Lixeira", "Bin", EmptyBin, null, V.Items.Count > 0)); A(new Separator()); } if (real) { A(IconRow(m, ("Paste", "Colar (Ctrl+V)", "paste", FileOps.CanPaste), ("Undo", UndoText + " (Ctrl+Z)", "undo", FileOps.UndoStack.Count > 0), ("Refresh", "Atualizar (F5)", "refresh", true))); A(new Separator()); }
            if (!home) { var v = Ui.Item("Exibir", "View"); foreach (var o in ViewItems()) v.Items.Add(o); A(v); var s = Ui.Item("Classificar por", "Sort"); foreach (var o in SortItems()) s.Items.Add(o); A(s); A(GroupMenu()); } if (!real) A(Ui.Item("Atualizar", "Refresh", RefreshAll, "F5"));
            if (real) { A(new Separator()); var n = Ui.Item("Novo", "New"); foreach (var o in NewItems()) n.Items.Add(o); A(n); A(new Separator()); A(Ui.Item("Abrir no Terminal", "Terminal", Terminal)); } if (!home && tab.Loc != Loc.Gallery) { A(Ui.Item("Propriedades", "Props", () => Props(new List<Item>()), "Alt+Enter")); A(new Separator()); A(MoreNative()); } return m;
        }
        void NavMenu(Item it, bool pinned)
        {
            var bin = Loc.Same(it.Path, Loc.Bin); Ui.Menu(Ui.Item("Abrir", "Open", () => _ = Navigate(it.Path, it.Pidl)), Ui.Item("Abrir em nova guia", "NewTab", () => _ = AddTab(it.Path, it.Pidl, false)), Ui.Item("Abrir em nova janela", "NewWindow", () => new MainWindow(it.Path).Show()), it.IsFs ? new Separator() : null, it.IsFs ? Ui.Item(pinned ? "Desafixar do Acesso rápido" : "Fixar no Acesso rápido", pinned ? "Unpin" : "Pin", () => Pin(it, !pinned)) : null, it.IsFs && !it.IsDrive ? Ui.Item("Copiar como caminho", "CopyPath", () => Clipboard.SetDataObject("\"" + it.Path + "\"", true)) : null, it.IsDrive && !it.Type.StartsWith("Disco") ? Ui.Item("Ejetar", "Eject", () => ShellMenu.InvokeVerb(hwnd, new[] { it }, "eject")) : null, bin ? Ui.Item("Esvaziar Lixeira", "Bin", EmptyBin) : null, it.IsFs ? Ui.Item("Propriedades", "Props", () => Props(new List<Item> { it })) : null).IsOpen = true;
        }

        // ================= atalhos de teclado =================
        void Keys_(object o, KeyEventArgs e)
        {
            if (tab?.Cur == null) return; var k = e.Key == Key.System ? e.SystemKey : e.Key; var m = Keyboard.Modifiers; var text = Keyboard.FocusedElement is TextBox; bool C = m == ModifierKeys.Control, CS = m == (ModifierKeys.Control | ModifierKeys.Shift), Al = m == ModifierKeys.Alt, None = m == ModifierKeys.None; e.Handled = true;
            if (C && k == Key.T) _ = AddTab(Loc.Home); else if (C && (k == Key.W || k == Key.F4)) CloseTab(tab); else if (k == Key.Tab && (C || CS)) Activate(tabs[(tabs.IndexOf(tab) + (CS ? tabs.Count - 1 : 1)) % tabs.Count]); else if (C && k >= Key.D1 && k <= Key.D9 && !text) { var n = k == Key.D9 ? tabs.Count - 1 : k - Key.D1; if (n < tabs.Count) Activate(tabs[n]); }
            else if (C && k == Key.N) new MainWindow(tab.Loc).Show(); else if (CS && k == Key.N) Do("newfolder"); else if (Al && k == Key.Left) GoBack(); else if (Al && k == Key.Right) GoForward(); else if (Al && k == Key.Up) GoUp(); else if (None && k == Key.F5 || C && k == Key.R) RefreshAll(); else if (None && k == Key.F11) ToggleFull();
            else if (C && k == Key.L || Al && k == Key.D || None && k == Key.F4) addr.Edit(); else if (C && (k == Key.F || k == Key.E) || None && k == Key.F3) { search.Focus(); search.SelectAll(); } else if (Al && k == Key.P) SetPane(Settings.Pane == 2 ? 0 : 2); else if (m == (ModifierKeys.Alt | ModifierKeys.Shift) && k == Key.P) SetPane(Settings.Pane == 1 ? 0 : 1); else if (CS && k >= Key.D1 && k <= Key.D8 && !text) { if (tab.Loc != Loc.Home) V.SetMode(Modes[k - Key.D1].m); }
            else if (text) e.Handled = false;
            else if (None && k == Key.Back) GoBack(); else if (None && k == Key.F2) Do("rename"); else if (None && k == Key.Delete || C && k == Key.D) Do("delete"); else if (m == ModifierKeys.Shift && k == Key.Delete) Do("delete!"); else if (C && k == Key.C) Do("copy"); else if (C && k == Key.X) Do("cut"); else if (C && k == Key.V) Do("paste"); else if (C && k == Key.A) V.SelectAll(); else if (C && k == Key.Z) Do("undo"); else if (C && k == Key.Y) Do("redo"); else if (CS && k == Key.C) Do("path");
            else if (Al && k == Key.Enter) Props(V.Selection); else if (V.ListFocused && k == Key.Enter && (None || C)) Open(V.Selection, C); else if (m == ModifierKeys.Shift && k == Key.F10) Native_(); else if (None && k == Key.Escape) { if (FileOps.CutPaths.Count > 0) { FileOps.CutPaths.Clear(); try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.COMException) { } V.Repaint(); } else if (full) ToggleFull(); else if (tab.Query != null) ClearSearch(); } else e.Handled = false;
        }
    }
}
