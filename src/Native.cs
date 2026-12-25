using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Explorador
{
    /// <summary>Declarações das APIs públicas e documentadas do Windows Shell.</summary>
    static class Native
    {
        // ---------- shell32 ----------
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32")] public static extern int SHCreateItemFromIDList(IntPtr pidl, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string path, IntPtr bc, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [DllImport("shell32")] public static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object o, out IntPtr pidl);
        [DllImport("shell32")] public static extern uint ILGetSize(IntPtr pidl);
        [DllImport("shell32")] public static extern int SHCreateShellItemArrayFromIDLists(uint n, [In] IntPtr[] pidls, [MarshalAs(UnmanagedType.Interface)] out IShellItemArray arr);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint cb, uint flags);
        [DllImport("shell32", EntryPoint = "SHGetFileInfoW")] public static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint attr, ref SHFILEINFO fi, uint cb, uint flags);
        [DllImport("shell32", EntryPoint = "#727")] public static extern int SHGetImageList(int size, [In] ref Guid riid, out IntPtr ppv);
        [DllImport("shell32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHOpenWithDialog(IntPtr hwnd, ref OPENASINFO info);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHAssocEnumHandlers(string ext, int filter, out IEnumAssocHandlers e);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        [DllImport("shell32")] public static extern int SHGetKnownFolderPath([In] ref Guid id, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern void SHAddToRecentDocs(uint flags, string path);
        [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        // ---------- shlwapi / ole / comctl ----------
        [DllImport("shlwapi", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);
        [DllImport("shlwapi", CharSet = CharSet.Unicode)] public static extern IntPtr StrFormatByteSizeW(long n, StringBuilder sb, uint cch);
        [DllImport("ole32")] public static extern int OleGetClipboard([MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("ole32")] public static extern int OleSetClipboard([MarshalAs(UnmanagedType.IUnknown)] object o);
        [DllImport("ole32")] public static extern int OleFlushClipboard();
        [DllImport("ole32")] public static extern int PropVariantClear(ref PROPVARIANT pv);
        [DllImport("comctl32")] public static extern IntPtr ImageList_GetIcon(IntPtr il, int i, uint flags);
        // ---------- user32 ----------
        [DllImport("user32")] public static extern int GetDoubleClickTime();
        [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32")] public static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32")] public static extern int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] public static extern IntPtr GetSystemMenu(IntPtr h, bool revert);
        [DllImport("user32")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint b, string c, uint d);
        // ---------- kernel32 / gdi32 / dwm / uxtheme ----------
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstFileExW(string name, int level, out WIN32_FIND_DATA fd, int op, IntPtr filter, int flags);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA fd);
        [DllImport("kernel32")] public static extern bool FindClose(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetFileAttributesW(string p);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32")] public static extern int GetObject(IntPtr h, int cb, out BITMAP bm);
        [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int cb);
        [DllImport("uxtheme", EntryPoint = "#135")] public static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme", EntryPoint = "#136")] public static extern void FlushMenuThemes();

        public const int S_OK = 0;
        public const uint SHGFI_DISPLAYNAME = 0x200, SHGFI_TYPENAME = 0x400, SHGFI_SYSICONINDEX = 0x4000, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_PIDL = 8, SHGFI_ICON = 0x100;
        public const uint SIGDN_NORMAL = 0, SIGDN_PARSING = 0x80028000, SIGDN_FILESYS = 0x80058000, SIGDN_EDIT = 0x8004c000;
        public const uint SFGAO_FOLDER = 0x20000000, SFGAO_FILESYSTEM = 0x40000000, SFGAO_STREAM = 0x00400000, SFGAO_CANRENAME = 0x10, SFGAO_HIDDEN = 0x80000;

        public static Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        public static Guid IID_IShellItem2 = new Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93");
        public static Guid IID_ImageFactory = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
        public static Guid IID_IContextMenu = new Guid("000214e4-0000-0000-c000-000000000046");
        public static Guid IID_IShellFolder = new Guid("000214e6-0000-0000-c000-000000000046");
        public static Guid IID_IEnumShellItems = new Guid("70629033-e363-4a28-a567-0db78006e6d7");
        public static Guid IID_IDataObject = new Guid("0000010e-0000-0000-c000-000000000046");
        public static Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        public static Guid BHID_EnumItems = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
        public static Guid BHID_SFUIObject = new Guid("3981e225-f559-11d3-8e3a-00c04f6837d5");
        public static Guid BHID_SFObject = new Guid("3981e224-f559-11d3-8e3a-00c04f6837d5");
        public static Guid BHID_DataObject = new Guid("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4");

        public static PROPERTYKEY PK(string g, uint id) => new PROPERTYKEY { fmtid = new Guid(g), pid = id };
        const string Storage = "b725f130-47ef-101a-a5f1-02608c9eebac";
        public static PROPERTYKEY PK_Type = PK(Storage, 4), PK_Size = PK(Storage, 12), PK_Modified = PK(Storage, 14), PK_Created = PK(Storage, 15);
        public static PROPERTYKEY PK_DeletedFrom = PK("9b174b33-40ff-11d2-a27e-00c04fc30871", 2), PK_DateDeleted = PK("9b174b33-40ff-11d2-a27e-00c04fc30871", 3);
        public static PROPERTYKEY PK_Dimensions = PK("6444048f-4c8b-11d1-8b70-080036b11a03", 13), PK_Duration = PK("64440490-4c8b-11d1-8b70-080036b11a03", 3);
        public static PROPERTYKEY PK_Author = PK("f29f85e0-4ff9-1068-ab91-08002b27b3d9", 4), PK_Title = PK("f29f85e0-4ff9-1068-ab91-08002b27b3d9", 2), PK_Artist = PK("56a3372e-ce9c-11d2-9f0e-006097c686f6", 2);
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, width, height, widthBytes; public ushort planes, bpp; public IntPtr bits; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public uint size; public int width, height; public ushort planes, bpp; public uint compression, sizeImage; public int xppm, yppm; public uint used, important; public uint m0, m1, m2, m3; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WIN32_FIND_DATA
    {
        public uint attr; public uint cLo, cHi, aLo, aHi, wLo, wHi; public uint sizeHi, sizeLo, r0, r1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string alt;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO
    {
        public int cb; public uint mask; public IntPtr hwnd;
        public string verb, file, args, dir; public int show; public IntPtr inst, idlist;
        public string cls; public IntPtr hkey; public uint hotkey; public IntPtr icon, process;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint func; public string from, to; public ushort flags;
        [MarshalAs(UnmanagedType.Bool)] public bool aborted; public IntPtr map; public string title;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OPENASINFO { public string file, cls; public int flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct CMINVOKECOMMANDINFOEX
    {
        public int cb; public uint mask; public IntPtr hwnd, verb, args, dir; public int show; public uint hotkey; public IntPtr icon, title, verbW, argsW, dirW, titleW; public POINT pt;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr bc, [In] ref Guid bhid, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        [PreserveSig] int GetParent(out IShellItem p);
        [PreserveSig] int GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetAttributes(uint mask, out uint attr);
        [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
    }
    [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem2
    {
        [PreserveSig] int BindToHandler(IntPtr bc, [In] ref Guid bhid, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        [PreserveSig] int GetParent(out IShellItem p);
        [PreserveSig] int GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetAttributes(uint mask, out uint attr);
        [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
        [PreserveSig] int GetPropertyStore(int flags, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, IntPtr unk, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreForKeys(IntPtr keys, uint n, int flags, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyDescriptionList([In] ref PROPERTYKEY k, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int Update(IntPtr bc);
        [PreserveSig] int GetProperty([In] ref PROPERTYKEY k, out PROPVARIANT pv);
        [PreserveSig] int GetCLSID([In] ref PROPERTYKEY k, out Guid g);
        [PreserveSig] int GetFileTime([In] ref PROPERTYKEY k, out long ft);
        [PreserveSig] int GetInt32([In] ref PROPERTYKEY k, out int v);
        [PreserveSig] int GetString([In] ref PROPERTYKEY k, [MarshalAs(UnmanagedType.LPWStr)] out string s);
        [PreserveSig] int GetUInt32([In] ref PROPERTYKEY k, out uint v);
        [PreserveSig] int GetUInt64([In] ref PROPERTYKEY k, out ulong v);
        [PreserveSig] int GetBool([In] ref PROPERTYKEY k, out int v);
    }
    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray
    {
        [PreserveSig] int BindToHandler(IntPtr bc, [In] ref Guid bhid, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }
    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems
    {
        [PreserveSig] int Next(uint n, out IShellItem item, out uint fetched);
        [PreserveSig] int Skip(uint n);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumShellItems e);
    }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbmp); }

    [ComImport, Guid("000214e6-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr h, IntPtr bc, [MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr eaten, out IntPtr pidl, IntPtr attr);
        [PreserveSig] int EnumObjects(IntPtr h, int flags, out IntPtr e);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr bc, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr bc, [In] ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr l, IntPtr a, IntPtr b);
        [PreserveSig] int CreateViewObject(IntPtr hwnd, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }
    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX ici);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr r, [Out] byte[] name, uint cch);
    }
    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX ici);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr r, [Out] byte[] name, uint cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
    }
    [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX ici);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr r, [Out] byte[] name, uint cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr w, IntPtr l, out IntPtr result);
    }

    [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumAssocHandlers { [PreserveSig] int Next(uint n, out IAssocHandler h, out uint fetched); }
    [ComImport, Guid("f04061ac-1659-4a3f-a954-775aa57fc083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAssocHandler
    {
        [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string s);
        [PreserveSig] int GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string s);
        [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string s, out int i);
        [PreserveSig] int IsRecommended();
        [PreserveSig] int MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string s);
        [PreserveSig] int Invoke([MarshalAs(UnmanagedType.IUnknown)] object dataObject);
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        [PreserveSig] int Advise(IFileOperationProgressSink s, out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int SetOperationFlags(uint f);
        [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
        [PreserveSig] int SetProgressDialog(IntPtr d);
        [PreserveSig] int SetProperties(IntPtr p);
        [PreserveSig] int SetOwnerWindow(IntPtr h);
        [PreserveSig] int ApplyPropertiesToItem(IShellItem i);
        [PreserveSig] int ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object i);
        [PreserveSig] int RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        [PreserveSig] int RenameItems([MarshalAs(UnmanagedType.IUnknown)] object i, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int MoveItem(IShellItem i, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        [PreserveSig] int MoveItems([MarshalAs(UnmanagedType.IUnknown)] object i, IShellItem dest);
        [PreserveSig] int CopyItem(IShellItem i, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        [PreserveSig] int CopyItems([MarshalAs(UnmanagedType.IUnknown)] object i, IShellItem dest);
        [PreserveSig] int DeleteItem(IShellItem i, IntPtr sink);
        [PreserveSig] int DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object i);
        [PreserveSig] int NewItem(IShellItem dest, uint attr, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint f, IShellItem i, IntPtr name);
        [PreserveSig] int PostRenameItem(uint f, IShellItem i, IntPtr name, int hr, IShellItem created);
        [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem dest, IntPtr name);
        [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem dest, IntPtr name, int hr, IShellItem created);
        [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem dest, IntPtr name);
        [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem dest, IntPtr name, int hr, IShellItem created);
        [PreserveSig] int PreDeleteItem(uint f, IShellItem i);
        [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem created);
        [PreserveSig] int PreNewItem(uint f, IShellItem dest, IntPtr name);
        [PreserveSig] int PostNewItem(uint f, IShellItem dest, IntPtr name, IntPtr template, uint attr, int hr, IShellItem created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
    [ComImport, Guid("000214f9-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, IntPtr fd, uint flags);
        [PreserveSig] int GetIDList(out IntPtr pidl);
        [PreserveSig] int SetIDList(IntPtr pidl);
        [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        [PreserveSig] int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        [PreserveSig] int GetHotkey(out short k);
        [PreserveSig] int SetHotkey(short k);
        [PreserveSig] int GetShowCmd(out int c);
        [PreserveSig] int SetShowCmd(int c);
        [PreserveSig] int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int i);
        [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r);
        [PreserveSig] int Resolve(IntPtr h, uint flags);
        [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }
}
