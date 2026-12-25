using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Explorador
{
    /// <summary>Ícones e miniaturas do próprio Windows, carregados em segundo plano (último pedido primeiro).</summary>
    static class IconCache
    {
        class Req { public string Key, Path; public byte[] Pidl; public int Px; public bool Thumb, Folder, Image; public Color? Tint; public string Ext; }
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        static readonly Queue<string> order = new Queue<string>();
        static long bytes;
        static readonly HashSet<string> pending = new HashSet<string>();
        static readonly LinkedList<Req> stack = new LinkedList<Req>();
        static readonly HashSet<string> Own = new HashSet<string> { ".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".scr", ".msi", ".appref-ms", ".cpl", ".website", ".library-ms", "" };
        public static event Action Loaded;
        static bool notify, started;

        static void Start()
        {
            if (started) return; started = true;
            for (int i = 0; i < 3; i++) { var t = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        }

        public static ImageSource Get(Item it, int px, bool thumb)
        {
            Start(); px = Math.Max(16, Math.Min(256, px));
            var ext = it.Ext; string id;
            var tint = Look.Color("pastas"); thumb &= px >= 40 && (!it.IsFolder || it.IsFs && tint == null) && !it.IsDrive;
            if (thumb) id = "T" + it.Path + "|" + it.Modified.Ticks;
            else if (it.IsDrive || it.Pidl != null && it.IsFolder) id = "P" + it.Path;
            else if (it.IsFolder) id = (it.Attr & (FileAttributes.ReadOnly | FileAttributes.System)) != 0 ? "P" + it.Path : "<dir>" + Look.Get("pastas");
            else id = Own.Contains(ext) && it.IsFs ? "P" + it.Path + it.Modified.Ticks : "E" + ext;
            var key = px + id;
            lock (cache)
            {
                if (cache.TryGetValue(key, out var img)) return img;
                if (pending.Add(key))
                {
                    stack.AddFirst(new Req { Key = key, Path = it.Path, Pidl = it.Pidl, Px = px, Thumb = thumb, Tint = id.StartsWith("<dir>") ? tint : null, Folder = it.IsFolder, Ext = ext, Image = it.IsImage && it.IsFs });
                    // rolagem rápida: descarta pedidos antigos que já saíram da tela
                    while (stack.Count > 600) { pending.Remove(stack.Last.Value.Key); stack.RemoveLast(); }
                    Monitor.Pulse(cache);
                }
                // enquanto a miniatura não chega, mostra o ícone genérico se já existir
                if (thumb && cache.TryGetValue(px + (it.IsFolder ? "<dir>" + Look.Get("pastas") : "E" + ext), out img)) return img;
            }
            return null;
        }
        public static ImageSource GetPath(string shellPath, int px) => Get(new Item { Path = shellPath, IsFolder = true, IsDrive = true }, px, false);

        static void Work()
        {
            while (true)
            {
                Req r;
                lock (cache) { while (stack.Count == 0) Monitor.Wait(cache); r = stack.First.Value; stack.RemoveFirst(); }
                ImageSource img = null;
                try { img = Load(r); if (r.Tint != null && img is BitmapSource bs) img = Colorize(bs, r.Tint.Value); } catch (Exception e) { Log.Write("ícone " + r.Path, e); }
                lock (cache)
                {
                    pending.Remove(r.Key); cache[r.Key] = img; order.Enqueue(r.Key); bytes += Cost(img);
                    while (bytes > 200_000_000 && order.Count > 0) { var k = order.Dequeue(); if (cache.TryGetValue(k, out var o)) { bytes -= Cost(o); cache.Remove(k); } }
                    if (notify) continue; notify = true;
                }
                Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { lock (cache) notify = false; Loaded?.Invoke(); }));
            }
        }
        static long Cost(ImageSource i) => i is BitmapSource b ? b.PixelWidth * b.PixelHeight * 4L : 0;

        static ImageSource Load(Req r)
        {
            object o = null;
            if (r.Pidl != null) o = Shell.FromPidl(r.Pidl); else o = Shell.FromPath(r.Path);
            if (o is IShellItemImageFactory f)
            {
                var hr = f.GetImage(new SIZE { W = r.Px, H = r.Px }, r.Thumb ? 0 : 4, out var hb);
                if (hr == 0 && hb != IntPtr.Zero) try { var b = FromHBitmap(hb); if (b != null) return b; } finally { Native.DeleteObject(hb); }
            }
            if (r.Thumb && r.Image)
                try
                {
                    var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    using (var s = File.Open(r.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { bi.StreamSource = s; bi.DecodePixelWidth = r.Px; bi.EndInit(); }
                    bi.Freeze(); return bi;
                }
                catch (Exception e) when (e is IOException || e is NotSupportedException || e is UnauthorizedAccessException || e is FileFormatException || e is COMException) { }
            return FromImageList(r);
        }

        static ImageSource FromImageList(Req r)
        {
            var fi = new SHFILEINFO(); var cb = (uint)Marshal.SizeOf(fi); IntPtr ok;
            if (r.Pidl != null || r.Path.StartsWith("::"))
            {
                var b = r.Pidl ?? Shell.PidlOf(r.Path); if (b == null) return null; var p = Shell.Alloc(b);
                ok = Native.SHGetFileInfoPidl(p, 0, ref fi, cb, Native.SHGFI_SYSICONINDEX | Native.SHGFI_PIDL); Marshal.FreeCoTaskMem(p);
            }
            else ok = Native.SHGetFileInfo(r.Path, r.Folder ? 0x10u : 0x80u, ref fi, cb, Native.SHGFI_SYSICONINDEX | (Own.Contains(r.Ext) ? 0 : Native.SHGFI_USEFILEATTRIBUTES));
            if (ok == IntPtr.Zero) return null;
            var size = r.Px <= 16 ? 1 : r.Px <= 32 ? 0 : r.Px <= 48 ? 2 : 4;
            if (Native.SHGetImageList(size, ref Native.IID_IImageList, out var il) != 0) return null;
            var h = Native.ImageList_GetIcon(il, fi.iIcon, 1); if (h == IntPtr.Zero) return null;
            try { var s = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; }
            finally { Native.DestroyIcon(h); }
        }

        /// <summary>Troca a cor da pasta mantendo claros, sombras e transparência do ícone original.</summary>
        static BitmapSource Colorize(BitmapSource src, Color c)
        {
            var f = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); double max = 1;
            for (int i = 0; i < p.Length; i += 4) if (p[i + 3] > 128) max = Math.Max(max, p[i + 2] * .4 + p[i + 1] * .5 + p[i] * .1);
            for (int i = 0; i < p.Length; i += 4)
            {
                var l = (p[i + 2] * .4 + p[i + 1] * .5 + p[i] * .1) / max; byte M(byte x) => (byte)Math.Min(255, l < .8 ? x * l / .8 : x + (255 - x) * (l - .8) / .2 * .45);
                p[i] = M(c.B); p[i + 1] = M(c.G); p[i + 2] = M(c.R);
            }
            var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4); o.Freeze(); return o;
        }

        static BitmapSource FromHBitmap(IntPtr hb)
        {
            if (Native.GetObject(hb, Marshal.SizeOf(typeof(BITMAP)), out var bm) == 0) return null;
            int w = bm.width, h = Math.Abs(bm.height); var bits = new byte[w * h * 4];
            var bi = new BITMAPINFOHEADER { size = 40, width = w, height = -h, planes = 1, bpp = 32 };
            var dc = Native.CreateCompatibleDC(IntPtr.Zero);
            var n = Native.GetDIBits(dc, hb, 0, (uint)h, bits, ref bi, 0); Native.DeleteDC(dc);
            if (n == 0) return null;
            var alpha = false; for (int i = 3; i < bits.Length; i += 4) if (bits[i] != 0) { alpha = true; break; }
            if (!alpha && Array.TrueForAll(bits, x => x == 0)) return null; // bitmap vazio
            var s = BitmapSource.Create(w, h, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bits, w * 4);
            s.Freeze(); return s;
        }
        /// <summary>Descarta miniaturas (usado no F5).</summary>
        public static void Clear() { lock (cache) { cache.Clear(); order.Clear(); bytes = 0; } }
    }
}
