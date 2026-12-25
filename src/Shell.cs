using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Explorador
{
    /// <summary>Um arquivo, pasta, unidade ou objeto virtual do shell.</summary>
    class Item
    {
        public string Name;          // nome exibido
        public string Path;          // caminho do sistema de arquivos ou nome de análise do shell
        public bool IsFolder, IsFs, IsDrive;
        public long Size = -1;
        public DateTime Modified, Created, Deleted;
        public string Type = "", Where = "";
        public FileAttributes Attr;
        public byte[] NsPidl;        // identidade dentro de um espaço virtual (ex.: Acesso rápido), para desafixar
        public byte[] Pidl;          // só para itens virtuais (Lixeira, ZIP, rede)
        public long Total, Free;
        public string DriveFormat;
        public bool Selected;
        public string FileName => IsFs && !IsDrive ? System.IO.Path.GetFileName(Path) : Name;
        public string Ext => IsFolder ? "" : (System.IO.Path.GetExtension(IsFs ? Path : Name) ?? "").ToLowerInvariant();
        public bool Hidden => (Attr & FileAttributes.Hidden) != 0;
        public bool IsArchive => !IsFolder && IsFs && Ext == ".zip";
        public bool IsImage => !IsFolder && Shell.ImageExt.Contains(Ext);
    }

    static class Sta
    {
        public static Task<T> Run<T>(Func<T> f)
        {
            var tcs = new TaskCompletionSource<T>();
            var t = new Thread(() => { try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); } });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
            return tcs.Task;
        }
    }

    static class Loc
    {
        public const string Home = "app:inicio", Gallery = "app:galeria";
        public const string ThisPC = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        public const string Bin = "::{645FF040-5081-101B-9F08-00AA002F954E}";
        public const string Network = "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";
        public static bool Same(string a, string b) => string.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        public static bool IsPath(string p) => p != null && ((p.Length >= 2 && p[1] == ':') || p.StartsWith(@"\\"));
        public static bool IsRealFolder(string p) => IsPath(p) && Directory.Exists(p);

        public static string Title(string p)
        {
            if (p == Home) return "Início";
            if (p == Gallery) return "Galeria";
            if (Same(p, ThisPC)) return "Este Computador";
            if (Same(p, Bin)) return "Lixeira";
            if (Same(p, Network)) return "Rede";
            return Shell.DisplayName(p);
        }

        public static string Parent(string p)
        {
            if (p == Home || p == Gallery || Same(p, Bin) || Same(p, Network)) return null;
            if (Same(p, ThisPC)) return null;
            if (IsPath(p))
            {
                var t = p.TrimEnd('\\');
                if (t.Length <= 2) return ThisPC;
                if (t.StartsWith(@"\\")) { var i = t.LastIndexOf('\\'); return i <= 1 ? Network : t.Substring(0, i); }
                var j = t.LastIndexOf('\\');
                return j <= 2 ? t.Substring(0, 2) + "\\" : t.Substring(0, j);
            }
            return ThisPC;
        }
    }

    static class Shell
    {
        public static readonly HashSet<string> ImageExt = new HashSet<string> { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".ico", ".jfif", ".avif" };
        public static readonly HashSet<string> TextExt = new HashSet<string> { ".txt", ".md", ".log", ".json", ".xml", ".csv", ".ini", ".cs", ".js", ".ts", ".py", ".html", ".htm", ".css", ".c", ".cpp", ".h", ".java", ".ps1", ".bat", ".cmd", ".sh", ".yml", ".yaml", ".sql", ".php", ".rb", ".go", ".rs", ".toml", ".cfg", ".conf", ".reg", ".srt" };
        static readonly HashSet<string> LinkExt = new HashSet<string> { ".lnk", ".url", ".pif" };

        // ----- nomes e tipos -----
        static readonly Dictionary<string, string> types = new Dictionary<string, string>();
        public static string TypeName(string ext, bool folder)
        {
            var key = folder ? "<dir>" : ext;
            lock (types) if (types.TryGetValue(key, out var s)) return s;
            var fi = new SHFILEINFO();
            Native.SHGetFileInfo(folder ? "pasta" : "x" + ext, folder ? 0x10u : 0x80u, ref fi, (uint)Marshal.SizeOf(fi), Native.SHGFI_TYPENAME | Native.SHGFI_USEFILEATTRIBUTES);
            var t = fi.type;
            if (string.IsNullOrEmpty(t)) t = folder ? "Pasta de arquivos" : ext.Length > 1 ? "Arquivo " + ext.Substring(1).ToUpperInvariant() : "Arquivo";
            lock (types) types[key] = t;
            return t;
        }

        public static string DisplayName(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            var fi = new SHFILEINFO();
            if (Loc.IsPath(p) && !p.StartsWith(@"\\"))
            {
                if (Native.SHGetFileInfo(p, 0, ref fi, (uint)Marshal.SizeOf(fi), Native.SHGFI_DISPLAYNAME) != IntPtr.Zero && !string.IsNullOrEmpty(fi.name)) return fi.name;
            }
            else if (!Loc.IsPath(p))
            {
                var it = FromPath(p);
                if (it != null && it.GetDisplayName(Native.SIGDN_NORMAL, out var n) == 0 && !string.IsNullOrEmpty(n)) return n;
            }
            var t = p.TrimEnd('\\'); var i = t.LastIndexOf('\\');
            return i >= 0 && i < t.Length - 1 ? t.Substring(i + 1) : t;
        }

        public static string FileTitle(string name, bool folder)
        {
            if (folder) return name;
            var ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext.Length > 0 && ext.Length < name.Length && (LinkExt.Contains(ext) || !Settings.ShowExt)) return name.Substring(0, name.Length - ext.Length);
            return name;
        }

        public static string FmtSize(long n)
        {
            if (n < 0) return "";
            var sb = new StringBuilder(64);
            Native.StrFormatByteSizeW(n, sb, 64);
            return sb.Length > 0 ? sb.ToString() : n + " bytes";
        }
        public static string FmtKB(long n) => n < 0 ? "" : ((n + 1023) / 1024).ToString("N0") + " KB";
        public static string FmtDate(DateTime d) => d.Year < 1602 ? "" : d.ToString("d") + " " + d.ToString("t");

        // ----- PIDL / IShellItem -----
        public static byte[] PidlOf(object shellItem)
        {
            if (Native.SHGetIDListFromObject(shellItem, out var p) != 0) return null;
            return Take(p);
        }
        static byte[] Take(IntPtr p) { var n = (int)Native.ILGetSize(p); var b = new byte[n]; Marshal.Copy(p, b, 0, n); Marshal.FreeCoTaskMem(p); return b; }
        public static IntPtr Alloc(byte[] b) { var p = Marshal.AllocCoTaskMem(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
        public static byte[] PidlOf(string path) => Native.SHParseDisplayName(path, IntPtr.Zero, out var p, 0, out _) == 0 ? Take(p) : null;
        public static IShellItem FromPath(string path) { try { return Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref Native.IID_IShellItem, out var o) == 0 ? (IShellItem)o : null; } catch (InvalidCastException) { return null; } }
        public static IShellItem FromPidl(byte[] b)
        {
            var p = Alloc(b);
            try { return Native.SHCreateItemFromIDList(p, ref Native.IID_IShellItem, out var o) == 0 ? (IShellItem)o : null; }
            finally { Marshal.FreeCoTaskMem(p); }
        }
        public static IShellItem ShellItemOf(Item it) => it.Pidl != null ? FromPidl(it.Pidl) : FromPath(it.Path);

        public static IShellItemArray ArrayOf(IEnumerable<Item> items)
        {
            var ps = items.Select(i => i.Pidl ?? PidlOf(i.Path)).Where(b => b != null).Select(Alloc).ToArray();
            try { return ps.Length > 0 && Native.SHCreateShellItemArrayFromIDLists((uint)ps.Length, ps, out var a) == 0 ? a : null; }
            finally { foreach (var p in ps) Marshal.FreeCoTaskMem(p); }
        }
        public static object DataObjectOf(IEnumerable<Item> items)
        {
            var a = ArrayOf(items); if (a == null) return null;
            return a.BindToHandler(IntPtr.Zero, ref Native.BHID_DataObject, ref Native.IID_IDataObject, out var o) == 0 ? o : null;
        }

        // ----- enumeração -----
        public static string Long(string p) => p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        static DateTime Ft(uint lo, uint hi) { try { return DateTime.FromFileTime(((long)hi << 32) | lo); } catch { return DateTime.MinValue; } }

        public static IEnumerable<WIN32_FIND_DATA> Find(string dir, bool throwOnError)
        {
            var h = Native.FindFirstFileExW(Long(dir).TrimEnd('\\') + @"\*", 1, out var fd, 0, IntPtr.Zero, 2);
            if (h == new IntPtr(-1))
            {
                var e = Marshal.GetLastWin32Error();
                if (throwOnError && e != 2 && e != 18) throw new System.ComponentModel.Win32Exception(e);
                yield break;
            }
            try { do { if (fd.name != "." && fd.name != "..") yield return fd; } while (Native.FindNextFileW(h, out fd)); }
            finally { Native.FindClose(h); }
        }
        public static bool Visible(uint attr)
        {
            var hid = (attr & 2) != 0; if (!hid) return true;
            return Settings.ShowHidden && ((attr & 4) == 0 || Settings.ShowSuper);
        }
        public static Item Make(string dir, ref WIN32_FIND_DATA fd)
        {
            var folder = (fd.attr & 0x10) != 0; var path = Path.Combine(dir, fd.name);
            var ext = folder ? "" : Path.GetExtension(fd.name).ToLowerInvariant();
            var it = new Item
            {
                Path = path, IsFs = true, IsFolder = folder, Attr = (FileAttributes)fd.attr,
                Size = folder ? -1 : ((long)fd.sizeHi << 32) | fd.sizeLo, Modified = Ft(fd.wLo, fd.wHi), Created = Ft(fd.cLo, fd.cHi),
                Type = TypeName(ext, folder), Name = FileTitle(fd.name, folder), Where = dir
            };
            // Pastas com desktop.ini (atributo somente leitura ou sistema) podem ter nome localizado, ex.: Documents -> Documentos
            if (folder && (fd.attr & 5) != 0) it.Name = DisplayName(path);
            return it;
        }
        public static Item FromFile(string path)
        {
            path = path.Length > 3 ? path.TrimEnd('\\') : path;
            if (path.Length <= 3) return DriveItem(path.Substring(0, 2) + "\\");
            var h = Native.FindFirstFileExW(Long(path), 1, out var fd, 0, IntPtr.Zero, 0);
            if (h == new IntPtr(-1)) return null;
            Native.FindClose(h);
            return Make(Path.GetDirectoryName(path), ref fd);
        }

        public static List<Item> List(string loc, byte[] pidl)
        {
            if (Loc.Same(loc, Loc.ThisPC)) return Drives();
            if (loc == Loc.Gallery) return GalleryItems();
            if (Loc.IsPath(loc) && !loc.Substring(2).Contains(":") && (Native.GetFileAttributesW(Long(loc)) is var a && a != 0xFFFFFFFF && (a & 0x10) != 0))
            {
                var r = new List<Item>();
                foreach (var f in Find(loc, true)) { var fd = f; if (Visible(fd.attr)) r.Add(Make(loc, ref fd)); }
                return r;
            }
            return ListShell(loc, pidl);
        }

        static string Str(IShellItem2 i, PROPERTYKEY k) => i != null && i.GetString(ref k, out var s) == 0 ? s : "";
        static DateTime Date(IShellItem2 i, PROPERTYKEY k) { try { return i != null && i.GetFileTime(ref k, out var f) == 0 ? DateTime.FromFileTime(f) : DateTime.MinValue; } catch { return DateTime.MinValue; } }

        /// <summary>Enumera qualquer pasta virtual do shell: Lixeira, Rede, dentro de ZIP, celulares etc.</summary>
        public static List<Item> ListShell(string loc, byte[] pidl)
        {
            var root = pidl != null ? FromPidl(pidl) : FromPath(loc);
            if (root == null) throw new DirectoryNotFoundException("O Windows não consegue encontrar '" + loc + "'. Verifique a ortografia e tente novamente.");
            var hr = root.BindToHandler(IntPtr.Zero, ref Native.BHID_EnumItems, ref Native.IID_IEnumShellItems, out var eo);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            var bin = Loc.Same(loc, Loc.Bin); var res = new List<Item>(); var en = (IEnumShellItems)eo;
            while (en.Next(1, out var si, out var got) == 0 && got == 1)
            {
                si.GetDisplayName(Native.SIGDN_NORMAL, out var name); si.GetDisplayName(Native.SIGDN_PARSING, out var parse);
                si.GetAttributes(Native.SFGAO_FOLDER | Native.SFGAO_FILESYSTEM | Native.SFGAO_STREAM | Native.SFGAO_HIDDEN, out var at);
                if ((at & Native.SFGAO_HIDDEN) != 0 && !Settings.ShowHidden && !bin) continue;
                var i2 = si as IShellItem2; var kSize = Native.PK_Size;
                var it = new Item
                {
                    Name = name ?? parse, Path = parse, Pidl = PidlOf(si),
                    IsFolder = (at & Native.SFGAO_FOLDER) != 0 && (at & Native.SFGAO_STREAM) == 0,
                    Type = Str(i2, Native.PK_Type), Modified = Date(i2, Native.PK_Modified)
                };
                if (i2 != null && !it.IsFolder && i2.GetUInt64(ref kSize, out var sz) == 0) it.Size = (long)sz;
                if (bin) { it.Where = Str(i2, Native.PK_DeletedFrom); it.Deleted = Date(i2, Native.PK_DateDeleted); }
                else if ((at & Native.SFGAO_FILESYSTEM) != 0 && Loc.IsPath(parse) && (it.IsFolder ? Directory.Exists(parse) : File.Exists(parse)))
                { var f = FromFile(parse); if (f != null) { f.Name = it.Name; f.NsPidl = it.Pidl; it = f; } }
                res.Add(it);
            }
            return res;
        }

        public static Item DriveItem(string root)
        {
            var it = new Item { Path = root, IsFolder = true, IsFs = true, IsDrive = true, Name = DisplayName(root), Type = "Unidade" };
            try
            {
                var d = new DriveInfo(root);
                it.Type = d.DriveType == DriveType.Fixed ? "Disco Local" : d.DriveType == DriveType.Removable ? "Unidade removível" : d.DriveType == DriveType.CDRom ? "Unidade de CD" : d.DriveType == DriveType.Network ? "Unidade de rede" : "Unidade";
                if (d.IsReady) { it.Total = d.TotalSize; it.Free = d.AvailableFreeSpace; it.DriveFormat = d.DriveFormat; it.Size = it.Total; }
                if (it.Name.TrimEnd('\\').Length <= 2 || it.Name.StartsWith(" (")) it.Name = (d.IsReady && d.VolumeLabel != "" ? d.VolumeLabel : it.Type) + " (" + root.TrimEnd('\\') + ")";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return it;
        }
        public static List<Item> Drives()
        {
            var r = DriveInfo.GetDrives().Select(d => DriveItem(d.Name)).ToList();
            try
            {   // celulares, câmeras e outros dispositivos expostos só pelo shell
                foreach (var i in ListShell(Loc.ThisPC, null)) if (!Loc.IsPath(i.Path) && i.IsFolder) r.Add(i);
            }
            catch (Exception e) { Log.Write("ThisPC", e); }
            return r;
        }

        static List<Item> GalleryItems()
        {
            var res = new List<Item>(); var stack = new Stack<string>(); stack.Push(Known.Pictures);
            while (stack.Count > 0 && res.Count < 5000)
            {
                var d = stack.Pop();
                foreach (var f in Find(d, false))
                {
                    var fd = f; if (!Visible(fd.attr)) continue;
                    if ((fd.attr & 0x10) != 0) { if ((fd.attr & 0x400) == 0) stack.Push(Path.Combine(d, fd.name)); }
                    else if (ImageExt.Contains(Path.GetExtension(fd.name).ToLowerInvariant())) res.Add(Make(d, ref fd));
                }
            }
            return res;
        }

        // ----- Início: fixados e recentes -----
        public static List<Item> Pinned()
        {
            var r = new List<Item>();
            try
            {
                foreach (var i in ListShell("shell:::{679F85CB-0220-4080-B29B-5540CC05AAB6}", null)) if (i.IsFolder && i.IsFs) r.Add(i);
            }
            catch (Exception e) { Log.Write("Acesso rápido", e); }
            if (r.Count == 0)
                foreach (var p in new[] { Known.Desktop, Known.Downloads, Known.Documents, Known.Pictures, Known.Music, Known.Videos })
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) { var i = FromFile(p); if (i != null) r.Add(i); }
            return r;
        }
        public static List<Item> Recent(int max)
        {
            var r = new List<Item>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            if (!Directory.Exists(dir)) return r;
            foreach (var l in new DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTime).Take(max * 4))
            {
                var t = LinkTarget(l.FullName);
                if (string.IsNullOrEmpty(t) || t.StartsWith(@"\\") || !seen.Add(t) || !File.Exists(t)) continue;
                var i = FromFile(t); if (i == null) continue;
                i.Modified = l.LastWriteTime; r.Add(i);
                if (r.Count >= max) break;
            }
            return r;
        }
        public static string LinkTarget(string lnk)
        {
            try
            {
                var o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Load(lnk, 0);
                var sb = new StringBuilder(1024);
                ((IShellLinkW)o).GetPath(sb, 1024, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch (Exception) { return null; }
        }

        // ----- propriedades extras (painel de detalhes) -----
        public static List<KeyValuePair<string, string>> Extra(Item it)
        {
            var r = new List<KeyValuePair<string, string>>();
            if (!(ShellItemOf(it) is IShellItem2 i)) return r;
            void Add(string n, string v) { if (!string.IsNullOrWhiteSpace(v)) r.Add(new KeyValuePair<string, string>(n, v)); }
            Add("Dimensões", Str(i, Native.PK_Dimensions).Trim('\u202a', '\u202c'));
            var kd = Native.PK_Duration;
            if (i.GetUInt64(ref kd, out var t) == 0 && t > 0) Add("Duração", TimeSpan.FromTicks((long)t).ToString(@"hh\:mm\:ss"));
            Add("Título", Str(i, Native.PK_Title)); Add("Artistas", Str(i, Native.PK_Artist)); Add("Autores", Str(i, Native.PK_Author));
            return r;
        }

        // ----- modelos do menu "Novo" -----
        public class NewKind { public string Ext, Name, Template; public byte[] Data; }
        public static List<NewKind> NewKinds()
        {
            var r = new List<NewKind>();
            try
            {
                var exts = new List<string> { ".txt" };
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew"))
                    if (k?.GetValue("Classes") is string[] cl) exts.AddRange(cl);
                foreach (var e in exts.Where(x => x.StartsWith(".") && x != ".lnk" && x != ".library-ms").Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    using (var k = Registry.ClassesRoot.OpenSubKey(e))
                    {
                        var prog = k?.GetValue(null) as string;
                        using (var s = k?.OpenSubKey("ShellNew") ?? (prog != null ? k.OpenSubKey(prog + @"\ShellNew") : null))
                        {
                            if (s == null && e != ".txt") continue;
                            var n = new NewKind { Ext = e, Name = TypeName(e, false), Data = s?.GetValue("Data") as byte[] };
                            if (s?.GetValue("FileName") is string f)
                                n.Template = new[] { f, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ShellNew", f), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Templates), f), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonTemplates), f) }.FirstOrDefault(File.Exists);
                            else if (s != null && s.GetValue("NullFile") == null && n.Data == null && e != ".zip") continue;
                            if (e == ".zip" && n.Data == null) n.Data = new byte[] { 0x50, 0x4b, 5, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
                            r.Add(n);
                        }
                    }
                }
            }
            catch (Exception e) { Log.Write("ShellNew", e); }
            return r;
        }
    }

    static class Known
    {
        static string G(string id) { var g = new Guid(id); return Native.SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out var p) == 0 ? p : null; }
        public static readonly string Desktop = G("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), Downloads = G("374DE290-123F-4565-9164-39C4925E467B"),
            Documents = G("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), Pictures = G("33E28130-4E1E-4676-835A-98395C3BC3BB") ?? "C:\\",
            Music = G("4BD8D571-6D19-48D3-BE97-422220080E43"), Videos = G("18989B1D-99B5-455B-841C-AB7C74E4DDFC"),
            Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string OneDrive { get { var p = Environment.GetEnvironmentVariable("OneDrive"); return !string.IsNullOrEmpty(p) && Directory.Exists(p) ? p : null; } }
    }

    static class Log
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Explorador");
        public static void Write(string where, Exception e)
        {
            try { lock (Dir) { Directory.CreateDirectory(Dir); File.AppendAllText(Path.Combine(Dir, "erros.log"), DateTime.Now + " [" + where + "] " + e + Environment.NewLine); } } catch { }
        }
    }

    /// <summary>Preferências do aplicativo. Os valores iniciais vêm das opções atuais do Explorer do Windows.</summary>
    static class Settings
    {
        public static bool ShowHidden, ShowSuper, ShowExt = true, Compact, Checks, NavPane = true, Status = true;
        public static int Pane; // 0 nada, 1 detalhes, 2 visualização
        public static double NavW = 230, PaneW = 300, W = 1180, H = 720;
        static readonly Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string FileName => Path.Combine(Log.Dir, "config.txt");
        public static void Load()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                    if (k != null)
                    {
                        int R(string n, int d) => k.GetValue(n) is int v ? v : d;
                        ShowHidden = R("Hidden", 2) == 1; ShowSuper = R("ShowSuperHidden", 0) == 1; ShowExt = R("HideFileExt", 1) == 0;
                        Compact = R("UseCompactMode", 0) == 1; Checks = R("AutoCheckSelect", 0) == 1;
                    }
                if (File.Exists(FileName)) foreach (var l in File.ReadAllLines(FileName)) { var i = l.LastIndexOf('='); if (i > 0) kv[l.Substring(0, i)] = l.Substring(i + 1); }
                bool B(string n, bool d) => kv.TryGetValue(n, out var s) ? s == "1" : d;
                double D(string n, double d) => kv.TryGetValue(n, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v < 10000 ? v : d;
                ShowHidden = B("oculto", ShowHidden); ShowExt = B("ext", ShowExt); Compact = B("compacto", Compact); Checks = B("caixas", Checks);
                NavPane = B("nav", true); Status = B("status", true); Pane = (int)D("painel", 0); NavW = D("navw", NavW); PaneW = D("painelw", PaneW); W = D("w", W); H = D("h", H);
            }
            catch (Exception e) { Log.Write("config", e); }
        }
        public static string Get(string k) => kv.TryGetValue(k, out var v) ? v : null;
        public static void Set(string k, string v) { kv[k] = v; }
        public static void Save()
        {
            void B(string n, bool v) => kv[n] = v ? "1" : "0"; void D(string n, double v) => kv[n] = v.ToString(CultureInfo.InvariantCulture);
            B("oculto", ShowHidden); B("ext", ShowExt); B("compacto", Compact); B("caixas", Checks); B("nav", NavPane); B("status", Status);
            D("painel", Pane); D("navw", NavW); D("painelw", PaneW); D("w", W); D("h", H);
            try { Directory.CreateDirectory(Log.Dir); File.WriteAllLines(FileName, kv.Select(p => p.Key + "=" + p.Value)); } catch (Exception e) { Log.Write("config", e); }
        }
    }
}
