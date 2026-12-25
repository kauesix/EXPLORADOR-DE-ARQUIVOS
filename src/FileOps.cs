using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace Explorador
{
    enum OpKind { Copy, Move, Rename, Delete, New }
    class UndoEntry
    {
        public OpKind Kind; public List<KeyValuePair<string, string>> Pairs = new List<KeyValuePair<string, string>>();
        public string Label => Kind == OpKind.Copy ? "Copiar" : Kind == OpKind.Move ? "Mover" : Kind == OpKind.Rename ? "Renomear" : Kind == OpKind.Delete ? "Excluir" : "Novo";
    }
    class OpResult { public bool Ok, Aborted; public int Hr; public List<string> Created = new List<string>(); }

    /// <summary>Copiar, mover, renomear e excluir pelo IFileOperation: mesmo motor, diálogos e pedido de administrador do Explorer.</summary>
    static class FileOps
    {
        public static readonly List<UndoEntry> UndoStack = new List<UndoEntry>(), RedoStack = new List<UndoEntry>();
        public static event Action Changed;
        const uint ALLOWUNDO = 0x40, NOCONFIRMMKDIR = 0x200, RENAMEONCOLLISION = 8, NUKEWARN = 0x4000, ELEVATE = 0x40000, RECYCLE = 0x80000;

        static void Push(UndoEntry u) { if (u.Pairs.Count == 0) return; UndoStack.Add(u); if (UndoStack.Count > 100) UndoStack.RemoveAt(0); RedoStack.Clear(); }

        class Sink : IFileOperationProgressSink
        {
            public readonly List<KeyValuePair<string, string>> Pairs = new List<KeyValuePair<string, string>>(); public int LastError;
            static string P(IShellItem i) { if (i == null) return null; return i.GetDisplayName(Native.SIGDN_FILESYS, out var s) == 0 ? s : null; }
            // Pre/Post são aninhados quando a operação entra em subpastas, por isso a pilha.
            readonly Stack<string> src = new Stack<string>(), target = new Stack<string>();
            int Pre(IShellItem i, IShellItem dest, IntPtr name)
            {
                var s = P(i); src.Push(s); string t = null;
                try
                {
                    var n = name != IntPtr.Zero ? Marshal.PtrToStringUni(name) : null; if (string.IsNullOrEmpty(n) && s != null) n = Path.GetFileName(s.TrimEnd('\\'));
                    var d = P(dest); if (d != null && !string.IsNullOrEmpty(n)) { t = Path.Combine(d, n); if (!File.Exists(t) && !Directory.Exists(t)) t = null; }
                }
                catch (ArgumentException) { }
                target.Push(t); return 0;
            }
            int Post(int hr, IShellItem c)
            {
                var s = src.Count > 0 ? src.Pop() : null; var t = target.Count > 0 ? target.Pop() : null;
                if (hr < 0) { LastError = hr; return 0; }
                var d = P(c);
                // Destino que já existia (mesclado ou substituído) não entra no desfazer, senão desfazer apagaria dados antigos.
                if (d != null && (t == null || !Loc.Same(t, d))) Pairs.Add(new KeyValuePair<string, string>(s ?? "", d));
                return 0;
            }
            public int StartOperations() => 0; public int FinishOperations(int hr) => 0;
            public int PreRenameItem(uint f, IShellItem i, IntPtr n) => Pre(i, null, n);
            public int PostRenameItem(uint f, IShellItem i, IntPtr n, int hr, IShellItem c) => Post(hr, c);
            public int PreMoveItem(uint f, IShellItem i, IShellItem d, IntPtr n) => Pre(i, d, n);
            public int PostMoveItem(uint f, IShellItem i, IShellItem d, IntPtr n, int hr, IShellItem c) => Post(hr, c);
            public int PreCopyItem(uint f, IShellItem i, IShellItem d, IntPtr n) => Pre(i, d, n);
            public int PostCopyItem(uint f, IShellItem i, IShellItem d, IntPtr n, int hr, IShellItem c) => Post(hr, c);
            public int PreDeleteItem(uint f, IShellItem i) => Pre(i, null, IntPtr.Zero);
            public int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem c)
            {
                var s = src.Count > 0 ? src.Pop() : null; if (target.Count > 0) target.Pop();
                if (hr < 0) LastError = hr; else if (c != null && s != null) Pairs.Add(new KeyValuePair<string, string>(s, P(c) ?? ""));
                return 0;
            }
            public int PreNewItem(uint f, IShellItem d, IntPtr n) => Pre(null, null, n);
            public int PostNewItem(uint f, IShellItem d, IntPtr n, IntPtr t, uint a, int hr, IShellItem c) => Post(hr, c);
            /// <summary>Só os itens de nível mais alto: os filhos acompanham a pasta.</summary>
            public List<KeyValuePair<string, string>> Top()
            {
                var r = new List<KeyValuePair<string, string>>(); string last = null;
                foreach (var p in Pairs.OrderBy(p => p.Key.TrimEnd('\\') + "\\", StringComparer.OrdinalIgnoreCase))
                {
                    if (last != null && p.Key != "" && p.Key.StartsWith(last, StringComparison.OrdinalIgnoreCase)) continue;
                    r.Add(p); if (p.Key != "") last = p.Key.TrimEnd('\\') + "\\";
                }
                return r;
            }
            public int UpdateProgress(uint t, uint d) => 0; public int ResetTimer() => 0; public int PauseTimer() => 0; public int ResumeTimer() => 0;
        }

        /// <summary>Só o autoteste liga: responde sozinho às confirmações.</summary>
        public static bool Quiet;
        static OpResult Perform(IntPtr hwnd, uint flags, OpKind kind, bool record, Func<IFileOperation, int> fill, Func<OpResult> fallback)
        {
            var res = new OpResult(); var sink = new Sink();
            try
            {
                var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
                op.SetOwnerWindow(hwnd); op.SetOperationFlags(flags | ELEVATE | NOCONFIRMMKDIR | (Quiet ? 0x10u : 0));
                op.Advise(sink, out var cookie);
                res.Hr = fill(op);
                if (res.Hr >= 0) res.Hr = op.PerformOperations();
                op.GetAnyOperationsAborted(out res.Aborted); op.Unadvise(cookie);
                Marshal.FinalReleaseComObject(op);
                if (res.Hr == unchecked((int)0x80004001) && fallback != null) return fallback();
            }
            catch (COMException e) { res.Hr = e.HResult; }
            catch (InvalidCastException) { if (fallback != null) return fallback(); throw; }
            res.Ok = res.Hr >= 0 && !res.Aborted; var top = sink.Top(); res.Created = top.Select(p => p.Value).Where(v => !string.IsNullOrEmpty(v)).ToList();
            if (record) Application.Current.Dispatcher.Invoke(() => Push(new UndoEntry { Kind = kind, Pairs = top }));
            return res;
        }

        // Caminho alternativo (SHFileOperation), usado só onde IFileOperation não está implementado.
        static OpResult Legacy(IntPtr hwnd, uint func, IList<string> from, IList<string> to, ushort flags, OpKind kind, bool record)
        {
            var before = to != null && to.Count == 1 && from.Count >= 1 && func != 4 && Directory.Exists(to[0]) ? new HashSet<string>(Directory.GetFileSystemEntries(to[0])) : null;
            var op = new SHFILEOPSTRUCT { hwnd = hwnd, func = func, from = string.Join("\0", from) + "\0\0", to = to == null ? null : string.Join("\0", to) + "\0\0", flags = (ushort)(flags | 0x200 | (Quiet ? 0x10 : 0)) };
            var hr = Native.SHFileOperation(ref op); var r = new OpResult { Ok = hr == 0 && !op.aborted, Aborted = op.aborted, Hr = hr };
            if (before != null) r.Created = Directory.GetFileSystemEntries(to[0]).Where(f => !before.Contains(f)).ToList(); else if (to != null) r.Created = to.ToList();
            if (record && r.Ok)
            {
                var u = new UndoEntry { Kind = kind };
                if (func == 3) u.Pairs.AddRange(from.Select(f => new KeyValuePair<string, string>(f, "")));
                else if (r.Created.Count == from.Count) for (int i = 0; i < from.Count; i++) { var c = r.Created.FirstOrDefault(x => Path.GetFileName(x).Equals(Path.GetFileName(from[i]), StringComparison.OrdinalIgnoreCase)) ?? r.Created[i]; u.Pairs.Add(new KeyValuePair<string, string>(from[i], c)); }
                Application.Current.Dispatcher.Invoke(() => Push(u));
            }
            return r;
        }

        static Task<OpResult> Go(Func<OpResult> f)
        {
            var t = Sta.Run(f);
            t.ContinueWith(x => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (x.IsFaulted) Log.Write("operação", x.Exception); Changed?.Invoke(); })));
            return t;
        }

        /// <param name="data">IDataObject do shell ou null para usar paths.</param>
        public static Task<OpResult> Transfer(IntPtr hwnd, object data, IList<string> paths, string dest, bool move, bool record = true)
        {
            var same = !move && paths != null && paths.Any(p => Loc.Same(Path.GetDirectoryName(p.TrimEnd('\\')), dest));
            if (move && paths != null) { paths = paths.Where(p => !Loc.Same(Path.GetDirectoryName(p.TrimEnd('\\')), dest)).ToList(); if (paths.Count == 0) return Task.FromResult(new OpResult { Ok = true }); }
            return Go(() => Perform(hwnd, ALLOWUNDO | (same ? RENAMEONCOLLISION : 0), move ? OpKind.Move : OpKind.Copy, record, op =>
            {
                var d = Shell.FromPath(dest); if (d == null) return unchecked((int)0x80070003);
                var src = paths != null ? (object)Shell.ArrayOf(paths.Select(p => new Item { Path = p })) : data;
                if (src == null) return unchecked((int)0x80070002);
                return move ? op.MoveItems(src, d) : op.CopyItems(src, d);
            }, paths == null ? (Func<OpResult>)null : () => same ? Legacy(hwnd, 2, paths, paths.Select(p => Unique(dest, Path.GetFileNameWithoutExtension(p) + " - Copia", Path.GetExtension(p))).ToList(), (ushort)(ALLOWUNDO | 1), OpKind.Copy, record)
                : Legacy(hwnd, move ? 1u : 2u, paths, new[] { dest }, (ushort)ALLOWUNDO, move ? OpKind.Move : OpKind.Copy, record)));
        }

        public static Task<OpResult> Delete(IntPtr hwnd, IList<Item> items, bool permanent, bool record = true)
        {
            var fs = items.All(i => i.Pidl == null);
            return Go(() => Perform(hwnd, permanent ? NUKEWARN : ALLOWUNDO | RECYCLE | NUKEWARN, OpKind.Delete, record && !permanent && fs,
                op => { var a = Shell.ArrayOf(items); return a == null ? unchecked((int)0x80070002) : op.DeleteItems(a); },
                () => Legacy(hwnd, 3, items.Select(i => i.Path).ToList(), null, (ushort)(permanent ? 0 : ALLOWUNDO | 0x10), OpKind.Delete, record && !permanent)));
        }

        public static Task<OpResult> Rename(IntPtr hwnd, string path, string newName, bool record = true, bool autoNumber = false) =>
            Go(() => Perform(hwnd, ALLOWUNDO | (autoNumber ? RENAMEONCOLLISION : 0), OpKind.Rename, record,
                op => { var i = Shell.FromPath(path); return i == null ? unchecked((int)0x80070002) : op.RenameItem(i, newName, IntPtr.Zero); },
                () => Legacy(hwnd, 4, new[] { path }, new[] { Path.Combine(Path.GetDirectoryName(path), newName) }, (ushort)(ALLOWUNDO | (autoNumber ? RENAMEONCOLLISION : 0)), OpKind.Rename, record)));

        public static string Unique(string dir, string stem, string ext)
        {
            var p = Path.Combine(dir, stem + ext);
            for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = Path.Combine(dir, stem + " (" + i + ")" + ext);
            return p;
        }

        public static async Task<string> NewItem(IntPtr hwnd, string dir, string stem, string ext, bool folder, string template = null, byte[] data = null)
        {
            var p = Unique(dir, stem, ext);
            try
            {
                if (folder) Directory.CreateDirectory(p);
                else if (template != null) File.Copy(template, p);
                else using (var f = new FileStream(p, FileMode.CreateNew)) if (data != null) f.Write(data, 0, data.Length);
                Push(new UndoEntry { Kind = OpKind.New, Pairs = { new KeyValuePair<string, string>("", p) } });
                Changed?.Invoke(); return p;
            }
            catch (UnauthorizedAccessException)
            {   // pasta protegida: o IFileOperation mostra o pedido de administrador
                var r = await Go(() => Perform(hwnd, ALLOWUNDO, OpKind.New, true, op => op.NewItem(Shell.FromPath(dir), folder ? 0x10u : 0x80u, Path.GetFileName(p), template, IntPtr.Zero), null));
                return r.Ok ? p : null;
            }
        }

        // ----- desfazer / refazer -----
        public static async Task Undo(IntPtr hwnd)
        {
            if (UndoStack.Count == 0) return;
            var u = UndoStack[UndoStack.Count - 1]; UndoStack.RemoveAt(UndoStack.Count - 1);
            var ok = true;
            switch (u.Kind)
            {
                case OpKind.Rename: foreach (var p in Enumerable.Reverse(u.Pairs)) ok &= (await Rename(hwnd, p.Value, Path.GetFileName(p.Key.TrimEnd('\\')), false)).Ok; break;
                case OpKind.Move:
                    foreach (var g in u.Pairs.GroupBy(p => Path.GetDirectoryName(p.Key)))
                    {
                        var r = await Transfer(hwnd, null, g.Select(p => p.Value).ToList(), g.Key, true, false); ok &= r.Ok;
                        foreach (var p in g) { var back = Path.Combine(g.Key, Path.GetFileName(p.Value)); if (r.Ok && !Loc.Same(back, p.Key) && (File.Exists(back) || Directory.Exists(back))) await Rename(hwnd, back, Path.GetFileName(p.Key), false); }
                    }
                    break;
                case OpKind.Copy: case OpKind.New: ok = (await Delete(hwnd, u.Pairs.Select(p => new Item { Path = p.Value, IsFs = true }).ToList(), false, false)).Ok; break;
                case OpKind.Delete: ok = await Restore(u.Pairs); break;
            }
            if (ok) RedoStack.Add(u); else Dialogs.Error(u.Kind == OpKind.Delete ? "Alguns itens não foram encontrados na Lixeira e não puderam ser restaurados." : "Não foi possível desfazer a operação por completo.");
            Changed?.Invoke();
        }
        public static async Task Redo(IntPtr hwnd)
        {
            if (RedoStack.Count == 0) return;
            var u = RedoStack[RedoStack.Count - 1]; RedoStack.RemoveAt(RedoStack.Count - 1); var keep = RedoStack.ToList();
            switch (u.Kind)
            {
                case OpKind.Rename: foreach (var p in u.Pairs) await Rename(hwnd, p.Key, Path.GetFileName(p.Value.TrimEnd('\\')), false); UndoStack.Add(u); break;
                case OpKind.Move: foreach (var g in u.Pairs.GroupBy(p => Path.GetDirectoryName(p.Value))) await Transfer(hwnd, null, g.Select(p => p.Key).ToList(), g.Key, true, false); UndoStack.Add(u); break;
                case OpKind.Copy: foreach (var g in u.Pairs.Where(p => p.Key != "").GroupBy(p => Path.GetDirectoryName(p.Value))) await Transfer(hwnd, null, g.Select(p => p.Key).ToList(), g.Key, false); break;
                case OpKind.Delete: await Delete(hwnd, u.Pairs.Select(p => new Item { Path = p.Key, IsFs = true }).ToList(), false); break;
                case OpKind.New: if (await Restore(u.Pairs.Select(p => new KeyValuePair<string, string>(p.Value, "")))) UndoStack.Add(u); break;
            }
            RedoStack.Clear(); RedoStack.AddRange(keep); Changed?.Invoke();
        }

        /// <summary>Restaura da Lixeira. Cada par é (caminho original, caminho dentro da Lixeira ou vazio).</summary>
        public static Task<bool> Restore(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var want = pairs.ToList();
            return Sta.Run(() =>
            {
                var bin = Shell.ListShell(Loc.Bin, null); var found = new List<Item>();
                foreach (var w in want)
                {
                    var dir = Path.GetDirectoryName(w.Key); var name = Path.GetFileName(w.Key);
                    // O nome físico ($Rxxxx) identifica o item sem ambiguidade; nome + pasta de origem é o plano B.
                    var phys = string.IsNullOrEmpty(w.Value) ? null : Path.GetFileName(w.Value);
                    var i = (phys != null ? bin.FirstOrDefault(b => string.Equals(Path.GetFileName(b.Path), phys, StringComparison.OrdinalIgnoreCase)) : null)
                        ?? bin.Where(b => Loc.Same(b.Where, dir) && (b.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || b.Name.Equals(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase))).OrderByDescending(b => b.Deleted).FirstOrDefault();
                    if (i != null) found.Add(i);
                    else Log.Write("lixeira", new Exception("procurado '" + w.Key + "' / '" + w.Value + "'; parecidos: " + string.Join(" | ", bin.Where(b => b.Name.StartsWith(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase)).Take(3).Select(b => b.Name + " <- " + b.Where + " @ " + b.Path + " " + b.Deleted))));
                }
                if (found.Count == 0) return false;
                ShellMenu.InvokeVerb(IntPtr.Zero, found, "undelete");
                return found.Count == want.Count;
            });
        }

        // ----- área de transferência -----
        public static readonly HashSet<string> CutPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static DataObject MakeData(IList<Item> items, bool cut)
        {
            var d = new DataObject(); var c = new StringCollection(); c.AddRange(items.Select(i => i.Path).ToArray());
            d.SetFileDropList(c); d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            return d;
        }
        public static void Copy(IList<Item> items, bool cut)
        {
            if (items.Count == 0) return;
            try
            {
                if (items.All(i => i.IsFs)) { Clipboard.SetDataObject(MakeData(items, cut), true); }
                else { var o = Shell.DataObjectOf(items); if (o != null) Native.OleSetClipboard(o); }
                CutPaths.Clear(); if (cut) foreach (var i in items) CutPaths.Add(i.Path);
            }
            catch (COMException e) { Log.Write("copiar", e); Dialogs.Error("Não foi possível acessar a área de transferência. Outro programa pode estar usando-a."); }
        }
        public static bool CanPaste { get { try { return Clipboard.ContainsFileDropList() || Clipboard.ContainsData("Shell IDList Array"); } catch (COMException) { return false; } } }
        public static async Task<OpResult> Paste(IntPtr hwnd, string dest)
        {
            var move = false; List<string> paths = null; object native = null;
            for (int i = 0; ; i++)
                try
                {
                    move = false; var d = Clipboard.GetDataObject(); if (d == null) return null;
                    if (d.GetData("Preferred DropEffect") is MemoryStream m && m.Length >= 4) move = (m.ReadByte() & 2) != 0;
                    if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] fs) paths = fs.ToList();
                    else { var hr = Native.OleGetClipboard(out native); if (hr != 0) Marshal.ThrowExceptionForHR(hr); }
                    break;
                }
                catch (COMException e)
                {   // outro programa (histórico, o próprio Explorer) pode estar com a área aberta por um instante
                    if (i < 12) { await Task.Delay(80); continue; }
                    Log.Write("colar", e); Dialogs.Error("Não foi possível acessar a área de transferência. Outro programa pode estar usando-a."); return null;
                }
            if (paths == null)
            {   // objeto do shell: copiado do objeto dentro da própria thread da interface, pois pertence a ela
                return CopyObject(hwnd, native, dest);
            }
            var r = await Transfer(hwnd, null, paths, dest, move);
            if (move && r.Ok) { try { Clipboard.Clear(); } catch (COMException) { } CutPaths.Clear(); }
            return r;
        }

        public static OpResult CopyObject(IntPtr hwnd, object data, string dest) { var r = Perform(hwnd, ALLOWUNDO, OpKind.Copy, true, op => op.CopyItems(data, Shell.FromPath(dest)), null); Changed?.Invoke(); return r; }

        public static async Task CreateLinks(IEnumerable<string> paths, string dest)
        {
            var made = await Sta.Run(() =>
            {
                var l = new List<string>();
                foreach (var p in paths)
                {
                    var o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                    var s = (IShellLinkW)o; s.SetPath(p); if (File.Exists(p)) s.SetWorkingDirectory(Path.GetDirectoryName(p));
                    var name = Path.GetFileName(p.TrimEnd('\\')); if (name == "" || name.EndsWith(":")) name = "Unidade " + p[0];
                    var f = Unique(dest, name + " - Atalho", ".lnk"); ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Save(f, true); l.Add(f);
                }
                return l;
            });
            Push(new UndoEntry { Kind = OpKind.New, Pairs = made.Select(m => new KeyValuePair<string, string>("", m)).ToList() }); Changed?.Invoke();
        }

        // ----- ZIP -----
        public static Task<string> Zip(IList<Item> items, string dir)
        {
            var name = items.Count == 1 && !items[0].IsFolder ? Path.GetFileNameWithoutExtension(items[0].Path) : Path.GetFileName(items[0].Path);
            var dest = Unique(dir, name, ".zip");
            return Task.Run(() =>
            {
                try
                {
                    using (var z = ZipFile.Open(dest, ZipArchiveMode.Create, new UTF8Encoding(false)))
                        foreach (var i in items) AddZip(z, i.Path, Path.GetFileName(i.Path), i.IsFolder);
                    return dest;
                }
                catch { try { File.Delete(dest); } catch (IOException) { } throw; }
            });
        }
        static void AddZip(ZipArchive z, string path, string entry, bool folder)
        {
            if (!folder) { z.CreateEntryFromFile(path, entry); return; }
            var any = false;
            foreach (var fd in Shell.Find(path, true))
            {
                any = true; if ((fd.attr & 0x410) == 0x410) continue; // não segue junções
                AddZip(z, Path.Combine(path, fd.name), entry + "/" + fd.name, (fd.attr & 0x10) != 0);
            }
            if (!any) z.CreateEntry(entry + "/");
        }
        public static Task Unzip(string zip, string dest) => Task.Run(() => { Directory.CreateDirectory(dest); ZipFile.ExtractToDirectory(zip, dest); });
    }

    /// <summary>Menu de contexto nativo do Windows ("Mostrar mais opções") e execução de verbos do shell.</summary>
    static class ShellMenu
    {
        static IContextMenu2 cm2; static IContextMenu3 cm3;
        public static bool HandleMessage(int msg, IntPtr w, IntPtr l, out IntPtr result)
        {
            result = IntPtr.Zero;
            if (msg != 0x117 && msg != 0x2B && msg != 0x2C && msg != 0x120) return false; // INITMENUPOPUP, DRAWITEM, MEASUREITEM, MENUCHAR
            if (cm3 != null) return cm3.HandleMenuMsg2((uint)msg, w, l, out result) == 0;
            if (cm2 != null) return cm2.HandleMenuMsg((uint)msg, w, l) == 0;
            return false;
        }
        static IContextMenu For(IList<Item> items)
        {
            var a = Shell.ArrayOf(items); if (a == null) return null;
            return a.BindToHandler(IntPtr.Zero, ref Native.BHID_SFUIObject, ref Native.IID_IContextMenu, out var o) == 0 ? o as IContextMenu : null;
        }
        static IContextMenu ForBackground(IntPtr hwnd, string loc, byte[] pidl)
        {
            var i = pidl != null ? Shell.FromPidl(pidl) : Shell.FromPath(loc); if (i == null) return null;
            if (i.BindToHandler(IntPtr.Zero, ref Native.BHID_SFObject, ref Native.IID_IShellFolder, out var f) != 0) return null;
            return ((IShellFolder)f).CreateViewObject(hwnd, ref Native.IID_IContextMenu, out var o) == 0 ? o as IContextMenu : null;
        }

        /// <summary>Mostra o menu clássico completo. Verbos que o aplicativo trata (renomear, colar...) são devolvidos em vez de executados.</summary>
        public static string Show(IntPtr hwnd, IList<Item> items, string loc, byte[] pidl, bool extended)
        {
            var cm = items.Count > 0 ? For(items) : ForBackground(hwnd, loc, pidl); if (cm == null) return null;
            var menu = Native.CreatePopupMenu();
            try
            {
                cm.QueryContextMenu(menu, 0, 1, 0x7FFF, (uint)(0x10 | (extended ? 0x100 : 0))); // CMF_CANRENAME | CMF_EXTENDEDVERBS
                cm3 = cm as IContextMenu3; cm2 = cm as IContextMenu2;
                Native.GetCursorPos(out var p); Native.SetForegroundWindow(hwnd);
                var id = Native.TrackPopupMenuEx(menu, 0x100 | 2, p.X, p.Y, hwnd, IntPtr.Zero);
                if (id <= 0) return null;
                var verb = Verb(cm, id - 1)?.ToLowerInvariant();
                switch (verb) { case "rename": case "paste": case "cut": case "copy": case "delete": case "refresh": case "undo": case "redo": return verb; }
                Invoke(cm, (IntPtr)(id - 1), IntPtr.Zero, hwnd, loc, p);
                return "";
            }
            finally { cm2 = null; cm3 = null; Native.DestroyMenu(menu); }
        }
        static string Verb(IContextMenu cm, int id)
        {
            var b = new byte[512];
            try { if (cm.GetCommandString((UIntPtr)(uint)id, 4, IntPtr.Zero, b, 256) != 0) return null; } catch (Exception e) when (!(e is OutOfMemoryException)) { return null; }
            var s = Encoding.Unicode.GetString(b); var z = s.IndexOf('\0'); return z >= 0 ? s.Substring(0, z) : s;
        }
        static int Invoke(IContextMenu cm, IntPtr verbA, IntPtr verbW, IntPtr hwnd, string dir, POINT p)
        {
            var d = Loc.IsPath(dir) ? Marshal.StringToHGlobalUni(dir) : IntPtr.Zero; var da = Loc.IsPath(dir) ? Marshal.StringToHGlobalAnsi(dir) : IntPtr.Zero;
            var ici = new CMINVOKECOMMANDINFOEX { mask = 0x4000 | 0x20000000, hwnd = hwnd, verb = verbA, verbW = verbW == IntPtr.Zero ? verbA : verbW, show = 1, dir = da, dirW = d, pt = p };
            ici.cb = Marshal.SizeOf(ici);
            try { return cm.InvokeCommand(ref ici); } finally { Marshal.FreeHGlobal(d); Marshal.FreeHGlobal(da); }
        }
        public static bool InvokeVerb(IntPtr hwnd, IList<Item> items, string verb)
        {
            var cm = For(items); if (cm == null) return false;
            var menu = Native.CreatePopupMenu(); IntPtr a = Marshal.StringToHGlobalAnsi(verb), w = Marshal.StringToHGlobalUni(verb);
            try
            {
                cm.QueryContextMenu(menu, 0, 1, 0x7FFF, 0); Native.GetCursorPos(out var p);
                var it = items[0]; return Invoke(cm, a, w, hwnd, it.IsFs && Loc.IsPath(it.Path) ? Path.GetDirectoryName(it.Path) : null, p) >= 0;
            }
            finally { Marshal.FreeHGlobal(a); Marshal.FreeHGlobal(w); Native.DestroyMenu(menu); }
        }

        public static void Open(IntPtr hwnd, Item it, string verb = null, string args = null, string dir = null)
        {
            var e = new SHELLEXECUTEINFO { mask = 0x100 /*NOASYNC*/, hwnd = hwnd, verb = verb, file = it.Path, args = args, dir = dir ?? (it.IsFs ? Path.GetDirectoryName(it.Path) : null), show = 1 };
            e.cb = Marshal.SizeOf(e); var pidl = IntPtr.Zero;
            if (it.Pidl != null) { pidl = Shell.Alloc(it.Pidl); e.mask |= 0xC; e.idlist = pidl; e.file = null; }
            try { Native.ShellExecuteEx(ref e); } finally { if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
        }

        public static List<KeyValuePair<string, Action>> OpenWith(Item it)
        {
            var r = new List<KeyValuePair<string, Action>>();
            try
            {
                if (it.Ext == "" || Native.SHAssocEnumHandlers(it.Ext, 1, out var en) != 0) return r;
                while (r.Count < 12 && en.Next(1, out var h, out var n) == 0 && n == 1)
                {
                    if (h.GetUIName(out var ui) != 0 || string.IsNullOrEmpty(ui)) continue; var hh = h;
                    r.Add(new KeyValuePair<string, Action>(ui, () => { var d = Shell.DataObjectOf(new[] { it }); if (d != null) hh.Invoke(d); }));
                }
            }
            catch (Exception e) when (e is COMException || e is EntryPointNotFoundException || e is NotImplementedException) { Log.Write("abrir com", e); }
            return r;
        }
    }
}
