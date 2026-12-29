using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;

namespace Amadeus.OrbitV2
{
    internal static class CatalogChecks
    {
        internal static void Run()
        {
            var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (root != null && !root.Name.Equals("orbit-v2", StringComparison.OrdinalIgnoreCase))
                root = root.Parent;
            if (root == null || !File.Exists(Path.Combine(root.FullName, "ShellCatalog.cs")))
                throw new InvalidOperationException("Run the test binary inside orbit-v2.");
            string folder = root.FullName;
            foreach (string node in new[] { "out", "catalog", Guid.NewGuid().ToString("N") })
            {
                folder = Path.Combine(folder, node);
                if ((Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Unexpected test folder redirection.");
            }
            string file = Path.Combine(folder, "Fixture.txt");
            string link = Path.Combine(folder, "Fixture.lnk");
            try
            {
                File.WriteAllText(file, "orbit synthetic text");
                var shortcut = Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("00021401-0000-0000-C000-000000000046"), true));
                try
                {
                    ((IShortcut)shortcut).SetPath(file);
                    ((IShortcut)shortcut).SetIconLocation(Path.Combine(Environment.SystemDirectory, "shell32.dll"), 13);
                    ((IPersistFile)shortcut).Save(link, true);
                }
                finally { Marshal.ReleaseComObject(shortcut); }
                ShellCatalog.RunFixtureChecks(folder, file, link);
            }
            finally
            {
                File.Delete(link);
                File.Delete(file);
                Directory.Delete(folder);
            }
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShortcut
        {
            void GetPath(); void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory(); void SetWorkingDirectory(); void GetArguments(); void SetArguments();
            void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd(); void GetIconLocation();
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath(); void Resolve();
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }

    // This partial is compiled ONLY into tests. No desktop enumeration, actual opening, input
    // injection, network, telemetry or user document access. All positive requests hit a counter.
    internal sealed partial class ShellCatalog
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr ILCreateFromPathW(string file);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderIDList(ref Guid id, int flags,
            IntPtr user, out IntPtr pidl);

        static void Expect(bool result, string message)
        {
            if (!result) throw new InvalidOperationException("Orbit catalog fixture: " + message);
        }

        static bool SamePixels(Bitmap a, Bitmap b)
        {
            if (a.Size != b.Size) return false;
            for (int y = 0; y < a.Height; ++y)
                for (int x = 0; x < a.Width; ++x)
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) return false;
            return true;
        }

        internal static void RunFixtureChecks(string folder, string file, string link)
        {
            bool cancelled = false;
            try { using (Read(68, () => false)) { } }
            catch (InvalidOperationException ex) { cancelled = ex.Message == "Orbit desktop unavailable."; }
            Expect(cancelled, "revoked before initial shell connection");
            Expect(Marshal.SizeOf(typeof(FileInfo)) == 52 &&
                Marshal.OffsetOf(typeof(FileInfo), "Volume").ToInt32() == 28 &&
                Marshal.OffsetOf(typeof(FileInfo), "FileHigh").ToInt32() == 44,
                "BY_HANDLE_FILE_INFORMATION identity layout");
            var computer = new Guid("0AC0837C-BBF8-452A-850D-79D08E667CA7");
            var pidls = new IntPtr[4];
            try
            {
                pidls[0] = ILCreateFromPathW(folder);
                pidls[1] = ILCreateFromPathW(file);
                pidls[2] = ILCreateFromPathW(link);
                Expect(SHGetKnownFolderIDList(ref computer, 0, IntPtr.Zero, out pidls[3]) == 0,
                    "ComputerFolder PIDL");
                using (var first = new ShellCatalog(IntPtr.Zero))
                using (var second = new ShellCatalog(IntPtr.Zero))
                {
                    int requests = 0;
                    Func<bool> accept = () => { requests++; return true; };
                    for (int i = 0; i < pidls.Length; i++)
                    {
                        var pidl = pidls[i];
                        Expect(pidl != IntPtr.Zero, "synthetic PIDL");
                        first.Add(pidl, i, 96);
                        second.Add(pidl, i, 64);
                        var entry = first.Items[i];
                        Target target = first.targets[entry.Id];
                        Expect(Regex.IsMatch(entry.Id, "^[a-f0-9]{32}$") &&
                            entry.Id == second.Items[i].Id, "opaque stable ID");
                        Expect(!String.IsNullOrEmpty(entry.Label) && !entry.Label.Contains("\\"),
                            "local display name only");
                        Expect(ILIsEqual(target.Pidl, pidl), "PIDL retained");
                        Expect(!first.VerifyAndSubmit(entry.Id, target, pidl, () => false, accept),
                            "revocation");
                        Expect(first.VerifyAndSubmit(entry.Id, target, pidl, () => true, accept),
                            "synthetic match " + i);
                        Expect(!first.Open(entry.Id, IntPtr.Zero, () => true), "missing native owner");
                        Bitmap icon = entry.Icon;
                        bool transparent = false, foreground = false;
                        for (int y = 0; y < icon.Height; y++)
                            for (int x = 0; x < icon.Width; x++)
                            {
                                int alpha = icon.GetPixel(x, y).A;
                                transparent |= alpha < 8;
                                foreground |= alpha > 220;
                            }
                        Expect(transparent && foreground && icon.Width <= 96, "icon alpha " + i);
                        using (var fallback = SystemIcons.Application.ToBitmap())
                            Expect(!SamePixels(fallback, icon), "Shell image instead of application fallback " + i);
                        for (int j = 0; j < i; j++)
                            Expect(!SamePixels(icon, first.Items[j].Icon), "distinct folder, file, link and system art");
                    }
                    using (var custom = LinkIcon(link, 96))
                        Expect(custom != null && custom.Width == 96 && custom.Height == 96,
                            "local shortcut icon resource");
                    uint unused;
                    Expect(!Local(@"\\remote.invalid\share\icon.dll", out unused) &&
                        !Local(@"\\?\C:\file.exe", out unused) && !Local("folder.exe:stream", out unused) &&
                        !Local(@"C:\folder\..\file.exe", out unused), "remote, device and indirect icons rejected");
                    Expect(first.Items.Count == 4 && first.Items.IsReadOnly, "read-only inventory");
                    Expect(!first.Open(file, IntPtr.Zero, () => true) &&
                        !first.Open(new string('0', 32), IntPtr.Zero, () => true), "unknown ID");
                    string linkId = first.Items[2].Id;
                    var savedLink = first.targets[linkId];
                    using (File.Open(link, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                        Expect(!first.VerifyAndSubmit(linkId, savedLink, pidls[2], () => true, accept),
                            "busy shortcut denied");
                    File.SetLastWriteTimeUtc(link, File.GetLastWriteTimeUtc(link).AddMinutes(-2));
                    Expect(!first.VerifyAndSubmit(linkId, savedLink, pidls[2], () => true, accept),
                        "same-size modified shortcut denied");
                    string key = first.Items[1].Id;
                    Target original = first.targets[key];
                    Expect(!ILIsEqual(original.Pidl, pidls[2]) &&
                        !first.VerifyAndSubmit(key, original, pidls[2], () => true, accept), "different item");
                    File.AppendAllText(file, " changed");
                    Expect(!first.VerifyAndSubmit(key, original, pidls[1], () => true, accept), "stale metadata");
                    File.Delete(file);
                    Expect(!first.VerifyAndSubmit(key, original, pidls[1], () => true, accept), "missing file");
                    File.WriteAllText(file, "replacement");
                    Expect(!first.VerifyAndSubmit(key, original, pidls[1], () => true, accept), "replaced file");
                    Expect(Clean("x\u202ey\r\nz") == "x\ufffdy\ufffd\ufffdz", "label controls");
                    var system = first.Items[3];
                    Expect(!first.VerifyAndSubmit(system.Id, first.targets[system.Id],
                        pidls[3], () => { first.Dispose(); return true; }, accept), "teardown in callback");
                    Expect(first.Items.Count == 0 && !first.Open(system.Id, IntPtr.Zero, () => true),
                        "disposed catalog");
                    Expect(requests == 4, "only matching items reach test sink");
                }
            }
            finally { foreach (IntPtr p in pidls) if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
        }
    }
}
