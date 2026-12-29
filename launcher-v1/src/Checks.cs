using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Amadeus.Entry
{
    // Resolve once from the executable. Never use the caller's current directory
    // to find code, build tools, artwork, or an alternative copy of the host.
    internal sealed partial class Project
    {
        internal const string Bin = @"desktop\bin", Host = "Amadeus.Desktop.exe";
        const string Actions = "Amadeus.Actions.dll", Receipt = "Amadeus.build";
        const string Cache = @"desktop\.cache", Pending = Cache + @"\native-rebuild";
        const string Report = Cache + @"\native-desktop.txt";
        const string Loader = "WebView2Loader.dll", Core = "Microsoft.Web.WebView2.Core.dll";
        const string Forms = "Microsoft.Web.WebView2.WinForms.dll";
        const string VersionSdk = "1.0.3537.50";
        const string Sdk = Cache + @"\WebView2." + VersionSdk + ".nupkg";
        const string SdkHash = "5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA";
        static readonly string[] Components = { Host, Actions, Core, Forms, Loader };
        static readonly string[] Resources = {
            @"avatar\index.html", @"avatar\kurisu2d\index.html", @"avatar\kurisu2d\style.css",
            @"avatar\kurisu2d\bundle.js", @"desktop\bridge.js", @"desktop\NativeLayout.js",
            @"desktop\wallpaper\mac\shell.css", @"desktop\wallpaper\mac\shell.js",
            @"desktop\wallpaper\native-shelf\menu.css", @"desktop\wallpaper\native-shelf\index.html",
            @"desktop\wallpaper\native-shelf\shelf.js", @"desktop-orbit\layout.js",
            @"desktop-orbit\orbit.js", @"desktop-orbit\orbit.css", @"desktop-orbit\pointers.js"
        };
        static readonly string[] Service = {
            @"integration\service.py", @"conversation\server.py", @"conversation\brain.py", @"conversation\gestures.py",
            @"conversation\budget.py", @"conversation\chat_history.py", @"conversation\clips.py", @"conversation\fixed_lines.py",
            @"conversation\memory_bridge.py", @"conversation\proposals.py", @"conversation\streaming.py",
            @"memory\amadeus_memory.py", @"conversation\private_ai.py", @"conversation\model_providers.py", @"conversation\private_credential.py",
            @"conversation\reply_speech.py", @"conversation\minimax_speech.py"
        };
        readonly string root;
        readonly string[] release;
        internal string BuildId = "尚未构建", Runtime = "待检查", Python = "", Warning = "";
        internal bool UpdateNeeded;

        internal Project()
        {
            if (Environment.OSVersion.Version.Major < 10 ||
                Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",0)) < 528040)
                throw new Problem(4, "需要 64 位 Windows 10 或更新系统，以及 .NET Framework 4.8。");
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if (folder.FullName.StartsWith(@"\\") || !new[] { DriveType.Fixed, DriveType.Removable, DriveType.Ram }
                .Contains(new DriveInfo(folder.Root.FullName).DriveType)) throw UnsafePath();
            for (var p = folder; p != null; p = p.Parent)
                if ((p.Attributes & FileAttributes.ReparsePoint) != 0) throw UnsafePath();
            // The one source-tree location as well as the installed root are supported.
            if (folder.Name.Equals("launcher-v1", StringComparison.OrdinalIgnoreCase) &&
                !Directory.Exists(Path.Combine(folder.FullName, "desktop")) &&
                folder.Parent != null && File.Exists(Path.Combine(folder.FullName, "Build.ps1")))
                folder = folder.Parent;
            root = folder.FullName;
            if (!Exists("desktop", true)) throw new Problem(4, "缺少 desktop 文件夹。请先完整解压 Amadeus，再双击文件夹内的程序。");
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Release.txt")))
                release = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static Problem UnsafePath()
        {
            return new Problem(5, "无法确认文件位置。请将整套程序放在本机普通文件夹中，避免使用链接或重定向目录。");
        }

        internal string At(string name)
        {
            if (Path.IsPathRooted(name) || name.IndexOfAny(new[] { '/', ':' }) >= 0 ||
                name.Split('\\').Any(n => n == "." || n == ".." || n.Length == 0 ||
                    n.EndsWith(".") || n.EndsWith(" "))) throw UnsafePath();
            return Path.Combine(root, name);
        }

        bool Exists(string name, bool directory = false)
        {
            string full = At(name);
            string path = root;
            try {
                foreach (string part in name.Split('\\')) {
                    path = Path.Combine(path, part);
                    var attrs = File.GetAttributes(path);
                    if ((attrs & FileAttributes.ReparsePoint) != 0 ||
                        ((attrs & FileAttributes.Directory) != 0) != (directory || path != full)) throw UnsafePath();
                }
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        bool Present(string path)
        {
            return Exists(path) && new FileInfo(At(path)).Length > 0;
        }

        void Require(string path)
        {
            if (!Present(path)) throw new Problem(4, "缺少或无法读取 " + path + "。\n请重新完整解压应用，保留子文件夹。");
        }

        static string Digest(string path)
        {
            using (var file = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "");
        }

        // Pin the three code-bearing SDK files before calling any native function.
        static readonly string[] SdkDigests = {
            "E6C517412C245C0F0D65FC494D4F7BF883EBA3CFD7023C3F66CC1FE774EC0A22",
            "362EDE7ADC427FF631CD313418D6D331C01EB1F7874A5CA54911130739792145",
            "2F965E10AED3B356A408978A0E6D74EB86E3E722DD008FA9AD39F68884479E85"
        };

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr library, string entry);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr library);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetRuntime(IntPtr folder, out IntPtr version);
        static string WebRuntime(string file)
        {
            // LOAD_LIBRARY_SEARCH_SYSTEM32. Never look in the caller's directory.
            var library = LoadLibraryExW(file, IntPtr.Zero, 0x800);
            IntPtr value = IntPtr.Zero;
            try {
                if (library != IntPtr.Zero) {
                    var fn = GetProcAddress(library, "GetAvailableCoreWebView2BrowserVersionString");
                    if (fn != IntPtr.Zero && ((GetRuntime)Marshal.GetDelegateForFunctionPointer(fn, typeof(GetRuntime)))
                        (IntPtr.Zero, out value) == 0 && value != IntPtr.Zero) return Marshal.PtrToStringUni(value);
                }
                throw new Problem(4, "没有找到可用的 Microsoft Edge WebView2 运行时。请在具备该运行时的 Windows 电脑上打开。");
            }
            finally {
                if (value != IntPtr.Zero) Marshal.FreeCoTaskMem(value);
                if (library != IntPtr.Zero) FreeLibrary(library);
            }
        }

        static Problem Mismatch()
        {
            return new Problem(5, "桌面组件与当前版本不匹配。为避免混用不同版本，已停止启动。请重新解压同一版本的完整文件。");
        }

        // Checked also on the isolated build *before* swapping directories.
        string VerifyBin(string dir, bool freshlyCompiled)
        {
            foreach (string file in Components) Require(dir + "\\" + file);
            foreach (var file in Directory.GetFileSystemEntries(At(dir))) {
                string name = Path.GetFileName(file);
                if (!Files.Contains(name) || !Exists(dir + "\\" + name)) throw Mismatch();
            }
            for (int i = 0; i < SdkDigests.Length; ++i)
                if (Digest(At(dir + "\\" + Components[i + 2])) != SdkDigests[i]) throw Mismatch();
            string exe = At(dir + "\\" + Host), actions = At(dir + "\\" + Actions);
            foreach (string file in new[] { exe, actions }) {
                if (AssemblyName.GetAssemblyName(file).Name != Path.GetFileNameWithoutExtension(file)) throw Mismatch();
            }
            using (var pe = new BinaryReader(File.OpenRead(exe))) {
                if (pe.ReadUInt16() != 0x5a4d) throw Mismatch();
                pe.BaseStream.Position = 0x3c;
                long header = pe.ReadUInt32();
                pe.BaseStream.Position = header;
                if (pe.ReadUInt32() != 0x4550 || pe.ReadUInt16() != 0x8664) throw Mismatch();
                pe.BaseStream.Position = header + 24 + 68;
                if (pe.ReadUInt16() != 2) throw Mismatch();
            }
            string hash = Digest(exe), pair = hash + "\n" + Digest(actions);
            string record = dir + "\\" + Receipt;
            if (freshlyCompiled) {
                using (var writer = new StreamWriter(File.Open(At(record), FileMode.CreateNew))) writer.Write(pair);
            } else if (pair != release[0] + "\n" + release[1]) {
                // The source project is trusted for local rebuilds. Portable packages
                // have no project sources and accept only the two embedded hashes.
                if (release.Length == 2 || !Exists(@"desktop\Program.cs") || !Exists(@"desktop\build.ps1") || !Exists(record) ||
                    new FileInfo(At(record)).Length > 160 || File.ReadAllText(At(record)) != pair) throw Mismatch();
            }
            string loader = At(dir + "\\" + Loader);
            using (File.OpenRead(loader)) {
                if (Digest(loader) != SdkDigests[2]) throw Mismatch();
                Runtime = WebRuntime(loader);
            }
            BuildId = File.GetLastWriteTime(exe).ToString("yyyy-MM-dd HH:mm") + "   ·   " + hash.Substring(0, 12);
            return hash;
        }

        // Inspect interpreter metadata only. No PATH executable or Python module
        // is run as a probe. The real service remains entirely desktop-owned.
        string FindPython()
        {
            const string venv = @".venv\Scripts\python.exe";
            if (Exists(venv)) return At(venv);
#if !AMADEUS_PORTABLE
            if (Exists("python.exe") || Exists(Bin + @"\python.exe")) throw UnsafePath();
            foreach (string baseDir in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            }) {
                for (int minor = 15; minor >= 11; --minor) {
                    string candidate = Path.Combine(baseDir, "Python3" + minor, "python.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) {
                string dir = entry.Trim(' ', '"');
                if (dir.Length < 4 || dir[1] != ':' || dir[2] != '\\' || dir.Contains("..") ||
                    dir.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dir.IndexOf("python", StringComparison.OrdinalIgnoreCase) < 0 ||
                    dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                string path = Path.Combine(dir, "python.exe");
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return path;
            }
#endif
            return null;
        }

        void ServiceCheck()
        {
            string missing = Service.Where(f => !Present(f)).ToArray().FirstOrDefault();
            var path = FindPython();
            if (missing != null) { Warning = "缺少 " + missing + "。"; return; }
            if (path == null) { Warning = "未找到 Python 3.11 或更高版本。"; return; }
            var info = FileVersionInfo.GetVersionInfo(path);
            Python = info.ProductMajorPart + "." + info.ProductMinorPart;
            if (info.ProductMajorPart != 3 || info.ProductMinorPart < 11) {
                Warning = "无法确认 Python 3.11 或更高版本。"; return;
            }
            string home = Path.GetDirectoryName(path);
            if (home.EndsWith(@"\Scripts", StringComparison.OrdinalIgnoreCase)) home = Path.GetDirectoryName(home);
            string packages = Path.Combine(home, @"Lib\site-packages");
            if (Directory.Exists(packages)) {
                foreach (string dir in Directory.GetDirectories(packages, "aiohttp-*.dist-info")) {
                    Version v;
                    string name = Path.GetFileName(dir);
                    if (Version.TryParse(name.Substring(8, name.Length - 8 - ".dist-info".Length), out v) &&
                        v.Major == 3 && v >= new Version(3,13,3)) {
                        Python += "   ·   aiohttp " + v;
                        return;
                    }
                }
            }
            Warning = "未在解释器的常规目录中确认 aiohttp 3.13.3 或更高的 3.x 版本。";
        }

        internal void Inspect()
        {
            if (Unfinished() != null) throw new Problem(6, "上次升级尚未确认。请从托盘正常退出后，直接双击图标恢复。");
            Exists(Report);
            Exists(@"desktop\.local", true);
            Exists(Cache + @"\profile", true);
            foreach (var resource in Resources) Require(resource);
            UpdateNeeded = Exists(Pending) || Components.Any(n => !Present(Bin + "\\" + n));
            if (UpdateNeeded) {
                if (release.Length == 2 || !Exists(@"desktop\build.ps1")) throw new Problem(4, "应用需要更新或修复。请将新版便携包完整解压到新目录，再双击 Amadeus。");
                CheckInputs();
            } else VerifyBin(Bin, false);
            ServiceCheck();
#if AMADEUS_PORTABLE
            if (!String.IsNullOrEmpty(Warning)) throw new Problem(4, "内置对话组件不完整，请重新解压便携包。" + Warning);
#endif
        }
    }
}
