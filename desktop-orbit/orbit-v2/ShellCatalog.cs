using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Amadeus.OrbitV2
{
    // These three values are for the native renderer only. The catalog owns the bitmaps.
    internal sealed class OrbitEntry
    {
        internal readonly string Id, Label;
        internal readonly Bitmap Icon;
        internal readonly Rectangle Ink;
        internal OrbitEntry(string id, string label, Bitmap icon)
        {
            Id = id; Label = label;
            var ink = VisibleBounds(icon);
            if (ink.IsEmpty)
            {
                icon.Dispose();
                icon = SystemIcons.Application.ToBitmap();
                ink = VisibleBounds(icon);
            }
            Icon = icon;
            Ink = ink;
        }

        // System icon providers may pad artwork differently or return an empty
        // bitmap with S_OK. Inspect only the local icon, once per snapshot.
        static Rectangle VisibleBounds(Bitmap image)
        {
            int x1 = image.Width, y1 = image.Height, x2 = -1, y2 = -1;
            var rect = new Rectangle(Point.Empty,image.Size);
            var data = image.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[image.Width*4];
                for (int y=0; y<image.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for (int x=0; x<image.Width; x++)
                    {
                        if (row[4*x+3]<32) continue;
                        x1=Math.Min(x,x1); x2=Math.Max(x,x2);
                        y1=Math.Min(y,y1); y2=Math.Max(y,y2);
                    }
                }
            }
            finally { image.UnlockBits(data); }
            return x2<x1 ? Rectangle.Empty : Rectangle.FromLTRB(x1,y1,x2+1,y2+1);
        }
    }

    // Read on a background STA. Only managed data crosses to the UI thread.
    // No filesystem or Shell input is accepted from the wallpaper or a model.
    internal sealed partial class ShellCatalog : IDisposable
    {
        sealed class Target
        {
            internal byte[] Pidl;
            internal string Stamp;
            internal int Index;
        }

        readonly List<OrbitEntry> entries = new List<OrbitEntry>();
        readonly Dictionary<string, Target> targets = new Dictionary<string, Target>(StringComparer.Ordinal);
        readonly IntPtr view;
        bool disposed, opening;

        ShellCatalog(IntPtr view)
        {
            this.view = view;
            Items = entries.AsReadOnly();
        }

        internal IList<OrbitEntry> Items { get; private set; }

        static bool NormalSta()
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return false;
            using (var identity = WindowsIdentity.GetCurrent())
                return !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        internal static ShellCatalog Read(int iconPixels)
        {
            return Read(iconPixels, () => true);
        }

        internal static ShellCatalog Read(int iconPixels, Func<bool> keepReading)
        {
            if (iconPixels < 16 || iconPixels > 512) throw new ArgumentOutOfRangeException("iconPixels");
            if (keepReading == null) throw new ArgumentNullException("keepReading");
            ShellCatalog result = null;
            try
            {
                if (!keepReading() || !NormalSta()) throw new InvalidOperationException();
                using (var desktop = new DesktopView())
                {
                    desktop.Connect();
                    result = new ShellCatalog(desktop.Handle);
                    int count = desktop.Count();
                    // Reduce cache resolution for very large desktops, never the DIP box or item count.
                    int side = Math.Min(Math.Min(iconPixels, 256),
                        (int)Math.Sqrt(32 * 1024 * 1024 / Math.Max(1, count)));
                    if (count > 32768) throw new InvalidOperationException();
                    for (int i = 0; i < count; ++i)
                    {
                        if (!keepReading()) throw new OperationCanceledException();
                        IntPtr pidl = desktop.Item(i);
                        try { result.Add(pidl, i, side); }
                        finally { Marshal.FreeCoTaskMem(pidl); }
                    }
                    if (!keepReading() || desktop.Count() != count || !desktop.Current())
                        throw new InvalidOperationException();
                    return result;
                }
            }
            catch (Exception)
            {
                if (result != null) result.Dispose();
                // Interop exceptions can contain parsing names. Do not propagate those.
                throw new InvalidOperationException("Orbit desktop unavailable.");
            }
        }

        void Add(IntPtr pidl, int index, int pixels)
        {
            string id, stamp;
            using (Identify(pidl, false, out id, out stamp))
            {
                string label = Name(pidl, 0); // SIGDN_NORMALDISPLAY
                if (String.IsNullOrWhiteSpace(label)) throw new InvalidOperationException();
                int size = checked((int)ILGetSize(pidl));
                if (size <= 2 || size > 65538) throw new InvalidOperationException();
                var bytes = new byte[size];
                Marshal.Copy(pidl, bytes, 0, size);
                targets.Add(id, new Target { Index = index, Pidl = bytes, Stamp = stamp });
                entries.Add(new OrbitEntry(id, Clean(label), IconFor(pidl, pixels)));
            }
        }

        static string Clean(string label)
        {
            var text = new StringBuilder(label.Length);
            foreach (char c in label)
                text.Append(Char.IsControl(c) || (c >= 0x202a && c <= 0x202e) ||
                    (c >= 0x2066 && c <= 0x2069) ? '\ufffd' : c);
            return text.ToString();
        }

        static string Name(IntPtr pidl, uint form)
        {
            IntPtr value = IntPtr.Zero;
            try
            {
                return SHGetNameFromIDList(pidl, form, out value) == 0 && value != IntPtr.Zero ?
                    Marshal.PtrToStringUni(value) : null;
            }
            finally { if (value != IntPtr.Zero) Marshal.FreeCoTaskMem(value); }
        }

        static string OpaqueId(string key)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.Unicode.GetBytes(key)), 0, 16)
                    .Replace("-", "").ToLowerInvariant();
        }

        // Display even an unavailable item. A null stamp denies opening until the host refreshes.
        // Identity uses metadata only. No link resolution, document data, or hydration requested.
        static SafeFileHandle Identify(IntPtr pidl, bool activating, out string id, out string stamp)
        {
            const uint Parsing = 0x80028000, FilePath = 0x80058000;
            string path = Name(pidl, FilePath);
            stamp = null;
            if (String.IsNullOrEmpty(path))
            {
                string name = Name(pidl, Parsing);
                if (String.IsNullOrEmpty(name)) throw new InvalidOperationException();
                id = OpaqueId("shell/" + name);
                if (name.StartsWith("::{", StringComparison.Ordinal)) stamp = id;
                return null;
            }
            id = OpaqueId("file/" + path);
            if (path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || GetDriveTypeW(path.Substring(0, 3)) != 3)
                return null;
            const uint OpenReparsePoint = 0x00200000, OpenNoRecall = 0x00100000, BackupSemantics = 0x02000000;
            bool link = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".url", StringComparison.OrdinalIgnoreCase);
            uint share = !activating ? 7u : link ? 1u : 3u;
            // A metadata-only access mask would not enforce the link's sharing guard.
            uint access = activating && link ? 0x81u : 0x80u;
            var handle = CreateFileW(@"\\?\" + path, access, share, IntPtr.Zero, 3,
                OpenReparsePoint | OpenNoRecall | BackupSemantics, IntPtr.Zero);
            try
            {
                FileInfo info;
                if (!handle.IsInvalid && GetFileInformationByHandle(handle, out info) &&
                    (info.FileHigh | info.FileLow) != 0)
                {
                    string key = String.Join("-", info.Volume, info.FileHigh, info.FileLow,
                        info.CreatedHigh, info.CreatedLow, info.Attributes & (0x400 | 0x10));
                    id = OpaqueId("file/" + path + "\0" + key);
                    stamp = (info.Attributes & 0x10) != 0 ? id :
                        String.Join("-", id, info.WrittenHigh, info.WrittenLow, info.SizeHigh, info.SizeLow);
                }
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }

        // Only called directly from the native UI gesture. Open the original Shell item with
        // the ordinary Windows "open" verb. No alternate path/command or elevation fallback.
        internal bool Open(string id, IntPtr owner, Func<bool> stillAuthorized)
        {
            Target target;
            if (disposed || opening || stillAuthorized == null || id == null || id.Length != 32 ||
                !targets.TryGetValue(id, out target) || target.Stamp == null) return false;
            opening = true;
            try
            {
                if (!NormalSta() || !Owned(owner) || !stillAuthorized() || disposed) return false;
                using (var desktop = new DesktopView())
                {
                    desktop.Connect();
                    if (desktop.Handle != view) return false;
                    int count = desktop.Count();
                    // Fast path for an unchanged view. Search by PIDL if Explorer reordered the rows.
                    for (int n = 0; n < count; ++n)
                    {
                        if ((n & 15) == 15 && (!stillAuthorized() || disposed)) return false;
                        int index = (target.Index + n) % count;
                        IntPtr current = desktop.Item(index);
                        try
                        {
                            if (!ILIsEqual(target.Pidl, current)) continue;
                            return VerifyAndSubmit(id, target, current,
                                () => desktop.Current() && stillAuthorized() && Owned(owner), () => {
                                var request = new ExecuteInfo {
                                    Size = Marshal.SizeOf(typeof(ExecuteInfo)), Owner = owner, Show = 1,
                                    Mask = 0x4 | 0x100, Verb = "open", List = current
                                };
                                return ShellExecuteExW(ref request);
                            });
                        }
                        finally { Marshal.FreeCoTaskMem(current); }
                    }
                }
            }
            catch (Exception) { return false; }
            finally { opening = false; }
            return false;
        }

        bool VerifyAndSubmit(string id, Target target, IntPtr current, Func<bool> authorized, Func<bool> submit)
        {
            if (disposed || target.Stamp == null) return false;
            string key, stamp;
            using (Identify(current, true, out key, out stamp))
                return key == id && stamp == target.Stamp && authorized() && !disposed && submit();
        }

        static bool Owned(IntPtr owner)
        {
            uint pid;
            return owner != IntPtr.Zero && GetWindowThreadProcessId(owner, out pid) != 0 &&
                pid == GetCurrentProcessId();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            targets.Clear();
            foreach (var entry in entries) entry.Icon.Dispose();
            entries.Clear();
        }

        // Always ask for the icon, never a document thumbnail. Cache-only requests often fail
        // on the first call within a process, especially for a shortcut. Do not let a cold cache
        // cause Windows to retrieve a potentially remote custom icon on our behalf.
        static Bitmap IconFor(IntPtr pidl, int size)
        {
            try
            {
                string path = Name(pidl, 0x80058000);
                bool system = String.IsNullOrEmpty(path) &&
                    (Name(pidl, 0x80028000) ?? "").StartsWith("::{", StringComparison.Ordinal);
                Bitmap image = ShellImage(pidl, size, system);
                if (image != null) return image;
                if (!String.IsNullOrEmpty(path))
                {
                    uint attributes;
                    if (Local(path, out attributes))
                    {
                        if ((attributes & 16) != 0) return TypeIcon("", true);
                        string ext = Path.GetExtension(path);
                        if (String.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
                            image = LinkIcon(path, size);
                        else if (String.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                            String.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase))
                            image = ResourceIcon(path, 0, size);
                        if (image != null) return image;
                    }
                    return TypeIcon(Path.GetExtension(path), false);
                }
            }
            catch (Exception) { /* An icon failure must not remove an item. */ }
            return SystemIcons.Application.ToBitmap();
        }

        static Bitmap ShellImage(IntPtr pidl, int size, bool system)
        {
            IImageFactory factory = null;
            try
            {
                Guid iid = typeof(IImageFactory).GUID;
                if (SHCreateItemFromIDList(pidl, ref iid, out factory) == 0 && factory != null)
                {
                    const uint IconOnly = 4, CacheOnly = 16, BiggerOk = 1;
                    IntPtr handle = IntPtr.Zero;
                    try
                    {
                        uint flags = IconOnly | BiggerOk | (system ? 0 : CacheOnly);
                        if (factory.GetImage(new Size(size, size), flags, out handle) == 0 && handle != IntPtr.Zero)
                            return CopyIcon(handle, size);
                    }
                    finally { if (handle != IntPtr.Zero) DeleteObject(handle); }
                }
            }
            finally { Release(factory); }
            return null;
        }

        // Link metadata is used for art only. Never call Resolve, and never pass the target
        // or icon location to ShellExecute. Refuse UNC, redirection, recall and device paths.
        static bool Local(string path, out uint attributes)
        {
            attributes = 0;
            if (String.IsNullOrEmpty(path) || path.Length < 4 || path.Length >= 260 ||
                !Char.IsLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || path != Path.GetFullPath(path) ||
                GetDriveTypeW(path.Substring(0, 3)) != 3) return false;
            string prefix = path.Substring(0, 3);
            foreach (string part in path.Substring(3).Split('\\'))
            {
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ")) return false;
                prefix = Path.Combine(prefix, part);
                attributes = GetFileAttributesW(@"\\?\" + prefix);
                if ((attributes & (0x400 | 0x1000 | 0x40000 | 0x400000)) != 0) return false;
            }
            return true;
        }

        static Bitmap LinkIcon(string link, int size)
        {
            var obj = Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("00021401-0000-0000-C000-000000000046"), true));
            try
            {
                ((IPersistFile)obj).Load(link, 0);
                var shellLink = (ILink)obj;
                var text = new StringBuilder(1024);
                int index;
                if (shellLink.GetIconLocation(text, text.Capacity, out index) == 0 && text.Length > 0)
                {
                    Bitmap icon = ResourceIcon(Environment.ExpandEnvironmentVariables(text.ToString()), index, size);
                    if (icon != null) return icon;
                }
                text.Length = 0;
                if (shellLink.GetPath(text, text.Capacity, IntPtr.Zero, 4 /* SLGP_RAWPATH */) != 0)
                    return null;
                string target = Environment.ExpandEnvironmentVariables(text.ToString());
                uint attributes;
                if (!Local(target, out attributes)) return null;
                if ((attributes & 16) != 0) return TypeIcon("", true);
                return ResourceIcon(target, 0, size) ?? TypeIcon(Path.GetExtension(target), false);
            }
            finally { Release(obj); }
        }

        static Bitmap ResourceIcon(string path, int index, int size)
        {
            uint attributes;
            if (!Local(path, out attributes) || (attributes & 16) != 0) return null;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".exe": case ".dll": case ".ico": case ".icl": case ".cpl": break;
                default: return null;
            }
            IntPtr handle = IntPtr.Zero;
            try
            {
                if (PrivateExtractIconsW(path, index, size, size, out handle, IntPtr.Zero, 1, 0) != 1 ||
                    handle == IntPtr.Zero) return null;
                using (var icon = Icon.FromHandle(handle)) return icon.ToBitmap();
            }
            finally { if (handle != IntPtr.Zero) DestroyIcon(handle); }
        }

        static Bitmap TypeIcon(string extension, bool folder)
        {
            var info = new ShellInfo();
            try
            {
                // SHGFI_USEFILEATTRIBUTES | SHGFI_ICON. Only send a synthetic name.
                if (SHGetFileInfoW("item" + extension, folder ? 16u : 128u, ref info,
                    Marshal.SizeOf(typeof(ShellInfo)), 0x110) == UIntPtr.Zero || info.Icon == IntPtr.Zero)
                    return SystemIcons.Application.ToBitmap();
                using (var icon = Icon.FromHandle(info.Icon)) return icon.ToBitmap();
            }
            finally { if (info.Icon != IntPtr.Zero) DestroyIcon(info.Icon); }
        }

        // Bitmap.FromHbitmap drops the alpha channel. Copy the native BGRA pixels instead.
        static Bitmap CopyIcon(IntPtr handle, int size)
        {
            NativeBitmap bits;
            if (GetObjectW(handle, Marshal.SizeOf(typeof(NativeBitmap)), out bits) == 0 ||
                bits.Width <= 0 || bits.Height <= 0 || bits.Width > 1024 || bits.Height > 1024) return null;
            var header = new BitmapHeader { Size = 40, Width = bits.Width, Height = -bits.Height,
                Planes = 1, Depth = 32 };
            using (var raw = new Bitmap(bits.Width, bits.Height, PixelFormat.Format32bppPArgb))
            {
                var data = raw.LockBits(new Rectangle(Point.Empty, raw.Size), ImageLockMode.WriteOnly, raw.PixelFormat);
                IntPtr dc = IntPtr.Zero;
                try
                {
                    dc = CreateCompatibleDC(IntPtr.Zero);
                    if (dc == IntPtr.Zero || data.Stride != bits.Width * 4 ||
                        GetDIBits(dc, handle, 0, bits.Height, data.Scan0, ref header, 0) != bits.Height)
                        return null;
                }
                finally { if (dc != IntPtr.Zero) DeleteDC(dc); raw.UnlockBits(data); }
                int side = Math.Min(size, Math.Max(raw.Width, raw.Height));
                var image = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
                try
                {
                    using (var g = Graphics.FromImage(image))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(raw, new Rectangle(0, 0, side, side));
                    }
                    return image;
                }
                catch { image.Dispose(); throw; }
            }
        }

        // Find the real merged desktop via SWC_DESKTOP. Child PIDLs of the Shell root are
        // already absolute. This never visits DesktopDirectory or changes the Explorer view.
        sealed class DesktopView : IDisposable
        {
            object windows, desktop;
            IBrowser browser;
            IView view;
            internal IntPtr Handle;

            internal void Connect()
            {
                windows = Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true));
                object location = 0, empty = null;
                int unused;
                Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(IBrowser).GUID;
                if (((IWindows)windows).FindWindowSW(ref location, ref empty, 8, out unused, 1, out desktop) != 0 ||
                    ((IProvider)desktop).QueryService(ref service, ref iid, out browser) != 0 ||
                    browser.QueryActiveShellView(out view) != 0 || view.GetWindow(out Handle) != 0 || !Current())
                    throw new InvalidOperationException();
            }

            internal bool Current()
            {
                uint shellPid, viewPid;
                var name = new StringBuilder(64);
                return Handle != IntPtr.Zero && GetWindowThreadProcessId(GetShellWindow(), out shellPid) != 0 &&
                    GetWindowThreadProcessId(Handle, out viewPid) != 0 && shellPid == viewPid &&
                    GetClassNameW(Handle, name, name.Capacity) > 0 && name.ToString() == "SHELLDLL_DefView";
            }

            internal int Count()
            {
                const uint AllView = 0x2; // SVGIO_ALLVIEW from ShObjIdl_core.h
                int count;
                if (((IFolderView)view).ItemCount(AllView, out count) != 0 || count < 0)
                    throw new InvalidOperationException();
                return count;
            }

            internal IntPtr Item(int index)
            {
                IntPtr pidl;
                if (((IFolderView)view).Item(index, out pidl) != 0 || pidl == IntPtr.Zero)
                    throw new InvalidOperationException();
                return pidl;
            }

            public void Dispose()
            {
                Release(view); Release(browser); Release(desktop); Release(windows);
            }
        }

        static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }

        // COM slots from ExDisp.h and ShObjIdl_core.h. Unused slots are never called.
        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IWindows
        {
            void Count(); void Item(); void NewEnum(); void Register(); void RegisterPending();
            void Revoke(); void OnNavigate(); void OnActivated();
            [PreserveSig] int FindWindowSW([In, MarshalAs(UnmanagedType.Struct)] ref object location,
                [In, MarshalAs(UnmanagedType.Struct)] ref object root, int windowClass, out int hwnd,
                int options, [MarshalAs(UnmanagedType.IDispatch)] out object dispatch);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, out IBrowser browser); }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBrowser
        {
            void GetWindow(); void ContextSensitiveHelp(); void InsertMenus(); void SetMenu(); void RemoveMenus();
            void SetStatusText(); void EnableModeless(); void TranslateAccelerator(); void BrowseObject();
            void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
            [PreserveSig] int QueryActiveShellView(out IView view);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IView { [PreserveSig] int GetWindow(out IntPtr hwnd); }

        [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolderView
        {
            void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder();
            [PreserveSig] int Item(int index, out IntPtr pidl);
            [PreserveSig] int ItemCount(uint flags, out int count);
        }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory { [PreserveSig] int GetImage(Size size, uint flags, out IntPtr bitmap); }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILink
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size,
                IntPtr data, uint flags);
            void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory(); void SetWorkingDirectory(); void GetArguments(); void SetArguments();
            void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd();
            [PreserveSig] int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,
                int size, out int index);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShellInfo
        {
            internal IntPtr Icon;
            internal int Index;
            internal uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string Type;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileInfo
        {
            internal uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh, WrittenLow, WrittenHigh;
            internal uint Volume, SizeHigh, SizeLow, Links, FileHigh, FileLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeBitmap
        {
            internal int Type, Width, Height, Stride;
            internal ushort Planes, Bits;
            internal IntPtr Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapHeader
        {
            internal int Size, Width, Height;
            internal ushort Planes, Depth;
            internal int Compression, ImageSize, X, Y, Used, Important;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ExecuteInfo
        {
            internal int Size, Mask;
            internal IntPtr Owner;
            internal string Verb, File, Parameters, Directory;
            internal int Show;
            internal IntPtr Instance, List, ClassName, ClassKey;
            internal uint HotKey;
            internal IntPtr Icon, Process;
        }

        [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr pidl, uint form, out IntPtr name);
        [DllImport("shell32.dll")] static extern uint ILGetSize(IntPtr pidl);
        [DllImport("shell32.dll")] static extern bool ILIsEqual(
            [In, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U1)] byte[] saved, IntPtr current);
        [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid iid, out IImageFactory item);
        [DllImport("shell32.dll", ExactSpelling = true)] static extern bool ShellExecuteExW(ref ExecuteInfo request);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetClassNameW(IntPtr hwnd, StringBuilder value, int length);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint GetFileAttributesW(string path);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint PrivateExtractIconsW(string path, int index, int width, int height,
            out IntPtr handle, IntPtr ids, uint count, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern UIntPtr SHGetFileInfoW(string name, uint attributes, ref ShellInfo info, int size, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint GetDriveTypeW(string root);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr attributes,
            uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo info);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr reference);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll", ExactSpelling = true)] static extern int GetObjectW(IntPtr obj, int size, out NativeBitmap bitmap);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int first, int lines,
            IntPtr destination, ref BitmapHeader header, uint usage);
    }
}
