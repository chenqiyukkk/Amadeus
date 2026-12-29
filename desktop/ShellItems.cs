using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    internal sealed class ShellItem : IDisposable
    {
        internal string Name, FullPath, Token;
        internal Icon Icon;
        internal Point? Position;

        public void Dispose()
        {
            if (Icon != null) Icon.Dispose();
            Icon = null;
        }
    }

    // Invoked on demand by the local confirmation UI. Never resolve a shortcut,
    // enumerate Explorer's merged desktop, or read an application's icon file.
    internal static class ShellItems
    {
        const uint DirectoryAttribute = 0x10;
        // Reparse points, offline files, recall-on-open and recall-on-data-access.
        const uint Excluded = 0x400 | 0x1000 | 0x40000 | 0x400000;
        const uint OpenReparsePoint = 0x00200000, OpenNoRecall = 0x00100000, BackupSemantics = 0x02000000;
        const uint ReadAttributes = 0x80, ShareReadWrite = 3, OpenExisting = 3;
        const int Limit = 100;

        internal static bool ValidName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length <= 4 || name.Length > 255 ||
                !name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name != name.Trim() || name[0] == '.') return false;
            foreach (char c in name)
                if (Char.IsControl(c) || Char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)
                    return false;
            string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            return stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL" &&
                stem != "CONIN$" && stem != "CONOUT$" &&
                !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                  "0123456789¹²³".IndexOf(stem[3]) >= 0);
        }

        // Keep the directory chain open without FILE_SHARE_DELETE for the
        // duration of each request. Reject junctions before visiting children.
        sealed class Folder : IDisposable
        {
            readonly List<SafeFileHandle> parents = new List<SafeFileHandle>();
            internal string Root { get; private set; }

            internal bool Open()
            {
                const Environment.SpecialFolderOption opt = Environment.SpecialFolderOption.DoNotVerify;
                string path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, opt);
                if (path.Length < 4 || path.Length > 253 || path[1] != ':' || path[2] != '\\' ||
                    path.IndexOf(':', 2) >= 0 || path.IndexOf('/') >= 0 || path != Path.GetFullPath(path))
                    return false;
                string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory, opt);
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, opt);
                if (String.IsNullOrEmpty(common) || String.IsNullOrEmpty(profile) ||
                    Under(path, common) || Under(common, path) || Under(profile, path)) return false;
                string profilesRoot = Path.GetDirectoryName(profile);
                if (profilesRoot != null && profilesRoot.Length > 3 && Under(path, profilesRoot)
                    && !Under(path, profile)) return false;
                string prefix = path.Substring(0, 3);
                if (GetDriveTypeW(prefix) != 3) return false; // DRIVE_FIXED
                foreach (string part in path.Substring(3).Split('\\'))
                {
                    if (part.Length == 0 || part == ".." || part == ".") return false;
                    prefix = Path.Combine(prefix, part);
                    SafeFileHandle handle = OpenMetadata(prefix, true);
                    parents.Add(handle);
                    Info info;
                    if (!Inspect(handle, prefix, out info) || (info.Attributes & DirectoryAttribute) == 0)
                        return false;
                }
                Root = path;
                return true;
            }

            static bool Under(string path, string parent)
            {
                return (path + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            }

            public void Dispose()
            {
                foreach (var h in parents) h.Dispose();
            }
        }

        static SafeFileHandle OpenMetadata(string path, bool directory)
        {
            return CreateFileW(path, ReadAttributes, directory ? ShareReadWrite : ShareReadWrite | 4,
                IntPtr.Zero, OpenExisting, OpenReparsePoint | OpenNoRecall |
                (directory ? BackupSemantics : 0), IntPtr.Zero);
        }

        static bool Inspect(SafeFileHandle handle, string path, out Info info)
        {
            info = new Info();
            if (handle.IsInvalid || !GetFileInformationByHandle(handle, out info) ||
                (info.Attributes & Excluded) != 0) return false;
            var final = new StringBuilder(512);
            uint length = GetFinalPathNameByHandleW(handle, final, final.Capacity, 0);
            return length > 0 && length < final.Capacity &&
                String.Equals(final.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsDirectLink(string root, string path)
        {
            return !String.IsNullOrEmpty(root) && !String.IsNullOrEmpty(path) && path.Length < 260 &&
                path.StartsWith(root + "\\", StringComparison.Ordinal) &&
                ValidName(path.Substring(root.Length + 1));
        }

        // Identity is verified from an open handle, never from a display name.
        // The marker includes the file ID, timestamps, length and attributes.
        static string Identity(string root, string path, string expected = null)
        {
            if (!IsDirectLink(root, path)) return null;
            using (var handle = expected == null ? OpenMetadata(path, false) :
                CreateFileW(path, 0x80000000u, 5, IntPtr.Zero, OpenExisting, OpenReparsePoint | OpenNoRecall, IntPtr.Zero))
            {
                Info info;
                if (!Inspect(handle, path, out info) || (info.Attributes & (DirectoryAttribute | 2 | 4)) != 0 ||
                    info.Links != 1 || (info.FileHigh | info.FileLow) == 0 ||
                    (expected != null && ((info.Attributes & 1) != 0 || info.SizeHigh != 0 || info.SizeLow < 76 || info.SizeLow > 1048576)))
                    return null;
                string token = String.Join("-", info.Volume, info.FileHigh, info.FileLow, info.CreatedHigh,
                    info.CreatedLow, info.WrittenHigh, info.WrittenLow, info.SizeHigh, info.SizeLow, info.Attributes);
                if (expected != null)
                {
                    // Only after explicit confirmation. Verify the signature from this same handle.
                    byte[] header = new byte[20];
                    int count;
                    if (token != expected || !ReadFile(handle, header, header.Length, out count, IntPtr.Zero) ||
                        count != header.Length || !IsLinkHeader(header)) return null;
                }
                return token;
            }
        }

        internal static bool IsLinkHeader(byte[] header)
        {
            if (header == null || header.Length != 20 || BitConverter.ToUInt32(header, 0) != 76) return false;
            var clsid = new Guid("00021401-0000-0000-c000-000000000046").ToByteArray();
            for (int i = 0; i < clsid.Length; i++) if (header[i+4] != clsid[i]) return false;
            return true;
        }

        internal static List<ShellItem> Enumerate(string requestedName, out string warning)
        {
            var result = new List<ShellItem>();
            warning = "请输入单个快捷方式名称。";
            if (requestedName == null) return result;
            string name = requestedName;
            if (name.Length != 0)
            {
                if (!name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name += ".lnk";
                if (!ValidName(name)) return result;
            }
            warning = "无法安全访问当前用户的本地桌面。";
            try
            {
                using (var folder = new Folder())
                {
                    if (!folder.Open()) return result;
                    bool truncated = false, skipped = false, unknown = false;
                    foreach (var path in Directory.EnumerateFiles(folder.Root,
                        name.Length == 0 ? "*.lnk" : name, SearchOption.TopDirectoryOnly))
                    {
                        var leaf = Path.GetFileName(path);
                        if (!leaf.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                            (name.Length != 0 && !String.Equals(name, leaf, StringComparison.OrdinalIgnoreCase))) continue;
                        string token = Identity(folder.Root, path);
                        if (token == null) { skipped = true; continue; }
                        if (result.Count == Limit) { truncated = true; break; }
                        result.Add(new ShellItem { Name = leaf, FullPath = path, Token = token });
                    }
                    if (result.Count > 0)
                    {
                        using (Icon generic = LinkIcon())
                        using (var view = new DesktopView())
                        {
                            bool connected = view.Open();
                            foreach (ShellItem item in result)
                            {
                                item.Icon = (Icon)generic.Clone();
                                if (connected) item.Position = view.Position(item.FullPath);
                                unknown |= !item.Position.HasValue;
                            }
                        }
                    }
                    warning = (result.Count > 0 ? "使用通用快捷方式图标，未打开目标。" : "") +
                        (unknown ? "未能核实的位置留空。" : "") +
                        (skipped ? "已跳过无法安全确认的项目。" : "") +
                        (truncated ? "最多显示 100 项。" : "");
                }
            }
            catch (Exception)
            {
                foreach (var item in result) item.Dispose();
                result.Clear();
                warning = "读取桌面失败，未执行任何操作。";
            }
            return result;
        }

        static Icon LinkIcon()
        {
            ShellInfo info = new ShellInfo();
            try
            {
                // SHGFI_ICON | SHGFI_USEFILEATTRIBUTES. No real pathname.
                if (SHGetFileInfoW(".lnk", 0x80, ref info, Marshal.SizeOf(typeof(ShellInfo)), 0x110) != UIntPtr.Zero &&
                    info.Image != IntPtr.Zero) return (Icon)Icon.FromHandle(info.Image).Clone();
            }
            finally { if (info.Image != IntPtr.Zero) DestroyIcon(info.Image); }
            return (Icon)SystemIcons.Application.Clone();
        }

        sealed class DesktopView : IDisposable
        {
            object windows, desktop;
            IBrowser browser;
            IView view;
            IntPtr list;

            internal bool Open()
            {
                if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return false;
                try
                {
                    windows = Activate("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
                    object location = 0, empty = null;
                    int unused;
                    Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
                    Guid iid = typeof(IBrowser).GUID;
                    IntPtr hwnd;
                    if (((IWindows)windows).FindWindowSW(ref location, ref empty, 8, out unused, 1, out desktop) != 0 ||
                        ((IProvider)desktop).QueryService(ref service, ref iid, out browser) != 0 ||
                        browser.QueryActiveShellView(out view) != 0 || view.GetWindow(out hwnd) != 0) return false;
                    list = FindWindowExW(hwnd, IntPtr.Zero, "SysListView32", null);
                    return list != IntPtr.Zero && IsWindowVisible(list);
                }
                catch (Exception) { return false; }
            }

            internal Point? Position(string path)
            {
                IntPtr pidl = IntPtr.Zero;
                try
                {
                    pidl = ILCreateFromPathW(path);
                    if (pidl == IntPtr.Zero) return null;
                    IntPtr child = ILFindLastID(pidl);
                    var check = new StringBuilder(260);
                    Point point;
                    // Only use an item whose child PIDL, interpreted relative
                    // to the desktop, round-trips to the requested file.
                    if (child == IntPtr.Zero || !SHGetPathFromIDListW(child, check) ||
                        !String.Equals(path, check.ToString(), StringComparison.OrdinalIgnoreCase) ||
                        ((IFolderView)view).GetItemPosition(child, out point) != 0 ||
                        !IsWindowVisible(list) || !ClientToScreen(list, ref point) ||
                        MonitorFromPoint(point, 0) == IntPtr.Zero) return null;
                    return point;
                }
                catch (Exception) { return null; }
                finally { if (pidl != IntPtr.Zero) ILFree(pidl); }
            }

            public void Dispose()
            {
                Release(view); Release(browser); Release(desktop); Release(windows);
            }
        }

        static object Activate(string clsid)
        {
            return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid), true));
        }

        static void Release(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }

        internal static bool Recycle(string fullPath, string token, Func<bool> stillAuthorized, out string error)
        {
            error = "仅允许普通权限下将已确认的本地快捷方式移入回收站。";
            if (Program.Verify || stillAuthorized == null || !stillAuthorized() || String.IsNullOrEmpty(token) ||
                Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
                Environment.OSVersion.Version.Major < 10) return false;
            try
            {
                using (var user = WindowsIdentity.GetCurrent())
                    if (new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) return false;
                using (var folder = new Folder())
                {
                    error = "快捷方式已变化、格式不符或无法核对身份，已取消。";
                    if (!folder.Open() || Identity(folder.Root, fullPath, token) != token) return false;
                    error = "当前磁盘无法查询回收站，已取消。";
                    var bin = new BinStats { Size = Marshal.SizeOf(typeof(BinStats)) };
                    // This is an availability check only, never evidence of a successful recycle.
                    if (SHQueryRecycleBinW(Path.GetPathRoot(folder.Root), ref bin) != 0) return false;
                    var guard = new RecycleGuard(fullPath, () => stillAuthorized() &&
                        Identity(folder.Root, fullPath, token) == token && stillAuthorized());
                    error = "无法确认已移入回收站，请检查原位置和回收站。";
                    if (!stillAuthorized() || !RecycleOne(fullPath, guard)) return false;
                }
                error = null;
                return true;
            }
            catch (Exception) { return false; }
        }

        static bool RecycleOne(string path, RecycleGuard guard)
        {
            IOperations operations = null;
            ILinkItem item = null;
            IntPtr pidl = ILCreateFromPathW(path);
            if (pidl == IntPtr.Zero) return false;
            try
            {
                Guid iid = typeof(ILinkItem).GUID;
                if (SHCreateItemFromIDList(pidl, ref iid, out item) != 0 || !guard.SamePath(item)) return false;
                operations = (IOperations)Activate("3AD05575-8857-4850-9277-11B85BDB8E09");
                // RECYCLEONDELETE + EARLYFAILURE + ADDUNDORECORD. Never request
                // elevation, recurse, include associated files or auto-answer a
                // permanent-deletion prompt. There is no second deletion path.
                const uint flags = 0x80000 | 0x100000 | 0x20000000 | 0x400 | 0x1000 | 0x2000 |
                    0x4000 /* WANTNUKEWARNING */ | 0x40 /* ALLOWUNDO */ | 4;
                bool aborted;
                return operations.SetOperationFlags(flags) == 0 &&
                    operations.DeleteItem(item, guard) == 0 &&
                    operations.PerformOperations() == 0 &&
                    operations.GetAnyOperationsAborted(out aborted) == 0 && !aborted && guard.Recycled;
            }
            finally { Release(operations); Release(item); ILFree(pidl); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BinStats { internal int Size; internal long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHQueryRecycleBinW(string root, ref BinStats info);

        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            internal uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh, WrittenLow, WrittenHigh;
            internal uint Volume, SizeHigh, SizeLow, Links, FileHigh, FileLow;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShellInfo
        {
            internal IntPtr Image;
            internal int Index;
            internal uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Display;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string Type;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetDriveTypeW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder text, int size, uint flags);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
        [DllImport("kernel32.dll")] static extern bool ReadFile(SafeFileHandle h, [Out] byte[] data, int length, out int count, IntPtr overlapped);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern UIntPtr SHGetFileInfoW(string path, uint attributes, ref ShellInfo info, int size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string type, string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point, uint fallback);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr ILCreateFromPathW(string path);
        [DllImport("shell32.dll")] static extern IntPtr ILFindLastID(IntPtr pidl);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr pidl);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder path);
        [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid iid, out ILinkItem item);

        // Native COM slots follow the Windows SDK ExDisp and ShObjIdl_core IDL.
        // Unused preserving slots are private and never invoked.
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
            void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item(); void ItemCount();
            void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
            [PreserveSig] int GetItemPosition(IntPtr child, out Point point);
        }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperations
        {
            void Advise(); void Unadvise();
            [PreserveSig] int SetOperationFlags(uint flags);
            void SetProgressMessage(); void SetProgressDialog(); void SetProperties(); void SetOwnerWindow();
            void ApplyPropertiesToItem(); void ApplyPropertiesToItems(); void RenameItem(); void RenameItems();
            void MoveItem(); void MoveItems(); void CopyItem(); void CopyItems();
            [PreserveSig] int DeleteItem(ILinkItem item, IRecycleSink sink);
            void DeleteItems(); void NewItem();
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ILinkItem
    {
        void BindToHandler(); void GetParent();
        [PreserveSig] int GetDisplayName(uint kind, out IntPtr path);
    }

    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int status);
        [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name);
        [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int status, IntPtr result);
        [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int status, IntPtr result);
        [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int status, IntPtr result);
        [PreserveSig] int PreDeleteItem(uint flags, ILinkItem item);
        [PreserveSig] int PostDeleteItem(uint flags, ILinkItem item, int status, IntPtr recycled);
        [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name);
        [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attrs, int status, IntPtr result);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class RecycleGuard : IRecycleSink
    {
        const int Abort = unchecked((int)0x80004004);
        readonly string path;
        readonly Func<bool> sameIdentity;
        bool attempted, prepared;
        internal bool Recycled { get; private set; }

        internal RecycleGuard(string path, Func<bool> sameIdentity)
        {
            this.path = path;
            this.sameIdentity = sameIdentity;
        }

        internal bool SamePath(ILinkItem item)
        {
            IntPtr name = IntPtr.Zero;
            try
            {
                return item != null && item.GetDisplayName(0x80058000, out name) == 0 &&
                    String.Equals(path, Marshal.PtrToStringUni(name), StringComparison.OrdinalIgnoreCase);
            }
            finally { if (name != IntPtr.Zero) Marshal.FreeCoTaskMem(name); }
        }

        public int PreDeleteItem(uint flags, ILinkItem item)
        {
            bool retry = attempted;
            attempted = true;
            prepared = Recycled = false;
            try
            {
                // TSF_DELETE_RECYCLE_IF_POSSIBLE is mandatory. Deny any retry,
                // fallback or additional item not explicitly confirmed.
                if (retry || (flags & 0x80) == 0 || !SamePath(item) || !sameIdentity()) return Abort;
                prepared = true;
                return 0;
            }
            catch (Exception) { return Abort; }
        }

        public int PostDeleteItem(uint flags, ILinkItem item, int status, IntPtr recycled)
        {
            Recycled = prepared && status == 0 && recycled != IntPtr.Zero;
            prepared = false;
            return Recycled ? 0 : Abort;
        }

        public int StartOperations() { return 0; }
        public int FinishOperations(int status) { return 0; }
        public int UpdateProgress(uint total, uint done) { return 0; }
        public int ResetTimer() { return 0; }
        public int PauseTimer() { return 0; }
        public int ResumeTimer() { return 0; }
        public int PreRenameItem(uint f, IntPtr i, IntPtr n) { return Abort; }
        public int PostRenameItem(uint f, IntPtr i, IntPtr n, int s, IntPtr r) { return Abort; }
        public int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return Abort; }
        public int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int s, IntPtr r) { return Abort; }
        public int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return Abort; }
        public int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int s, IntPtr r) { return Abort; }
        public int PreNewItem(uint f, IntPtr d, IntPtr n) { return Abort; }
        public int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int s, IntPtr r) { return Abort; }
    }
}
