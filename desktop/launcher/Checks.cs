using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace Amadeus.Launcher
{
    // --self-test does not call Dispatch, enumerate processes, open the real gates,
    // start a child, create a window, or write a file.
    internal static class Checks
    {
        internal static int Run(Launcher current)
        {
            if (Launcher.Parse(new string[0]) != Mode.Product ||
                Launcher.Parse(new[] { "--verify-native" }) != Mode.Native ||
                Launcher.Parse(new[] { "--verify-experience" }) != Mode.Experience ||
                Launcher.Parse(new[] { "--self-test" }) != Mode.SelfTest ||
                Launcher.Parse(new[] { "--verify-native", "& calc" }) != Mode.Invalid ||
                Launcher.Parse(new[] { "--product" }) != Mode.Invalid ||
                Launcher.Parse(new[] { "" }) != Mode.Invalid) return 11;

            var fake = new Launcher(@"C:\Apps\测试 100% [gui] & (safe)");
            var daily = fake.Host(Mode.Product);
            var native = fake.Host(Mode.Native);
            var build = fake.Build(false);
            var check = fake.Build(true);
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            if (daily.FileName != @"C:\Apps\测试 100% [gui] & (safe)\desktop\bin\Amadeus.Desktop.exe" ||
                daily.Arguments != "--local --desktop --product" || native.FileName != daily.FileName ||
                native.Arguments != "--local --desktop --verify-native" || build.FileName != ps ||
                check.FileName != ps || !build.Arguments.EndsWith(@" -File .\desktop\build.ps1 -OnLaunch", StringComparison.Ordinal) ||
                !check.Arguments.EndsWith(@" -File .\desktop\build.ps1 -CheckExperience", StringComparison.Ordinal)) return 12;
            foreach (ProcessStartInfo info in new[] { daily, native, build, check })
                if (info.UseShellExecute || !info.CreateNoWindow || info.WindowStyle != ProcessWindowStyle.Hidden ||
                    info.Arguments.Contains("&") || info.WorkingDirectory != @"C:\Apps\测试 100% [gui] & (safe)") return 13;

            string probe = @"Local\Amadeus.Launcher.Test." + Guid.NewGuid().ToString("N");
            if (Launcher.InUse(probe)) return 14;
            using (var gate = new Mutex(false, probe)) {
                if (!Launcher.InUse(probe)) return 14;
            }
            if (Launcher.InUse(probe)) return 14;
            Func<string,bool> none = name => false;
            if (Launcher.BusyHost(none, none) ||
                !Launcher.BusyHost(name => name == @"Local\Amadeus.Desktop.Preview", none) ||
                !Launcher.BusyHost(name => name == @"Local\Amadeus.Desktop.Check", none) ||
                !Launcher.BusyHost(none, name => name == "Amadeus.Desktop")) return 15;

            Func<string,bool,bool> full = (path, dir) => path != @"desktop\.cache\native-rebuild";
            if (Launcher.NeedsBuild(full) || !Launcher.NeedsBuild((path, dir) => true) ||
                !Launcher.NeedsBuild((p, d) => full(p, d) && p != @"desktop\bin\Amadeus.Desktop.exe") ||
                !Launcher.NeedsBuild((p, d) => full(p, d) && p != @"desktop\bin\WebView2Loader.dll")) return 16;
            foreach (var mode in new[] {Mode.Product, Mode.Native})
                if (Launcher.Plan(mode, true, true) != Step.Busy || Launcher.Plan(mode, true, false) != Step.Busy ||
                    Launcher.Plan(mode, false, true) != Step.Update || Launcher.Plan(mode, false, false) != Step.Run) return 17;
            if (Launcher.Plan(Mode.Experience, true, true) != Step.Experience) return 17;
            if (Launcher.ProjectHome(@"C:\Apps\Amadeus\desktop\launcher\") != @"C:\Apps\Amadeus" ||
                Launcher.ProjectHome(@"C:\Apps\Amadeus") != @"C:\Apps\Amadeus" ||
                !current.Exists("desktop", true) || !current.Exists(@"desktop\build.ps1", false) ||
                !File.Exists(ps) || current.Host(Mode.Product).FileName !=
                Path.Combine(Launcher.ProjectHome(AppDomain.CurrentDomain.BaseDirectory), @"desktop\bin\Amadeus.Desktop.exe")) return 18;
            return IncludesArtwork(current.At(@"desktop\launcher\Amadeus.ico")) ? 0 : 19;
        }

        // Compare every embedded Win32 icon frame against the original ICO without
        // launching Explorer, requesting an icon-cache refresh or showing any forms.
        delegate bool EnumName(IntPtr module, IntPtr type, IntPtr name, IntPtr ignored);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumName callback, IntPtr param);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module, IntPtr info);
        [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
        [DllImport("kernel32.dll")] static extern int SizeofResource(IntPtr module, IntPtr info);

        static byte[] Resource(IntPtr module, IntPtr name, int type)
        {
            var info = FindResource(module, name, new IntPtr(type));
            if (info == IntPtr.Zero) throw new InvalidDataException();
            byte[] bytes = new byte[SizeofResource(module, info)];
            Marshal.Copy(LockResource(LoadResource(module, info)), bytes, 0, bytes.Length);
            return bytes;
        }

        static bool IncludesArtwork(string path)
        {
            IntPtr module = Marshal.GetHINSTANCE(Assembly.GetExecutingAssembly().ManifestModule);
            IntPtr group = IntPtr.Zero;
            EnumResourceNames(module, new IntPtr(14), delegate(IntPtr h, IntPtr type, IntPtr name, IntPtr p) {
                if ((ulong)name.ToInt64() <= 65535) group = name;
                return true;
            }, IntPtr.Zero);
            if (group == IntPtr.Zero) return false;
            var index = Resource(module, group, 14);
            var ico = File.ReadAllBytes(path);
            int count = BitConverter.ToUInt16(ico, 4);
            if (count != 10 || BitConverter.ToUInt16(index, 4) != count) return false;
            for (int i = 0; i < count; i++) {
                int entry = 6 + i * 14, source = 6 + i * 16;
                int id = BitConverter.ToUInt16(index, entry + 12);
                var frame = Resource(module, new IntPtr(id), 3);
                int offset = BitConverter.ToInt32(ico, source + 12);
                if (frame.Length != BitConverter.ToInt32(ico, source + 8) ||
                    index[entry] != ico[source] || index[entry + 1] != ico[source + 1]) return false;
                for (int j = 0; j < frame.Length; j++) if (frame[j] != ico[offset + j]) return false;
            }
            return true;
        }
    }
}
