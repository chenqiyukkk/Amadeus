using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus
{
    internal static class Program
    {
        static string HomeFolder()
        {
            var bin=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            var home=bin.Parent;
            // The root GUI can verify its cold-build output without ever
            // replacing the installed binaries. No caller-supplied base path.
            const string prefix=".amadeus-";
            Guid id;
            if(bin.Name=="new" && home.Name.StartsWith(prefix,StringComparison.Ordinal) &&
                Guid.TryParseExact(home.Name.Substring(prefix.Length),"N",out id) &&
                home.Parent!=null && home.Parent.Name=="desktop")return home.Parent.FullName;
            return home.FullName;
        }
        internal static readonly string Home = HomeFolder();
        internal static readonly string Root = Path.GetFullPath(Path.Combine(Home, ".."));
        internal static string Output { get { return Local ? Path.Combine(Root, @"integration\test-output") : Path.Combine(Home, "test-output"); } }
        internal static string Data { get; private set; }
        internal static bool Local, Seed, Record;
        internal static bool Verify, ActionCheck, WallCheck, MotionCheck, Preview, PauseCheck, Baseline;
        internal static bool ForceDemo;
        internal static bool Native, NativeTest, NativePassed, Experience, SimulatedOnline;
        internal static string[] Args;
        internal static IntPtr EntryForeground;

        [STAThread]
        static int Main(string[] args)
        {
            if(args.Contains("--verify-system-dock") || args.Contains("--amadeus-taskbar-guard"))return 4;
            if (args.Length == 1 && args[0] == "--verify-dock")
                return DockValidation.Run();
            Args = args;
            Verify = args.Contains("--verify");
            ForceDemo = args.Contains("--placeholder");
            Experience = Verify && args.Contains("--experience") && args.Contains("--desktop");
            Native = Experience || (!Verify && (args.Contains("--desktop") || Login.IsDesktopRequest(args)));
            NativeTest = Experience || (Native && args.Contains("--verify-native"));
            if(Native)EntryForeground=Shell.Foreground();
            Local = Native || args.Contains("--local") || args.Contains("--login");
            Seed = Verify && args.Contains("--seed");
            Record = Verify && args.Contains("--record");
            ActionCheck = Verify && Local && args.Contains("--actions");
            WallCheck = Verify && Local && args.Contains("--wallpaper-test");
            MotionCheck = WallCheck && args.Contains("--motion-test");
            PauseCheck = WallCheck && args.Contains("--pause-test");
            Baseline = PauseCheck && args.Contains("--baseline");
            Preview = !Native && Local && (WallCheck || (!Verify && args.Contains("--scene")));
            if (Verify && Local && !Experience)
            {
                Guid run;
                string id = args.FirstOrDefault(a => a.StartsWith("--run="));
                if (id == null || !Guid.TryParseExact(id.Substring(6), "N", out run)) return 4;
                Data = Path.Combine(Home, @".cache\acceptance", run.ToString("N"));
            }
            else Data = NativeTest ? Path.Combine(Home, @".cache\acceptance", Guid.NewGuid().ToString("N")) :
                Path.Combine(Home, ".local");
            bool first;
            using (var gate = new Mutex(true, @"Local\Amadeus.Desktop." + (Verify ? "Check" : "Preview"), out first))
            {
                if (!first) {
                    if (Native && !NativeTest)
                        MessageBox.Show("已存在 Amadeus 实例。请使用托盘菜单，或先退出预览。", "Amadeus");
                    return 3;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                try
                {

                    if (Verify && !Experience) Check.Begin();
                    using (var form = new ControlWindow()) {
                        if (!Native) Application.Run(form);
                        else using (var context = new ApplicationContext()) {
                            // Application.Run(form) would show a normal top-level window.
                            form.FormClosed += (s,e) => context.ExitThread();
                            IntPtr manager = form.Handle;
                            form.BeginInvoke((Action)form.StartNative);
                            Application.Run(context);
                        }
                    }
                    if (NativeTest) return NativePassed ? 0 : 1;
                    return Verify && !Check.Passed ? 1 : 0;
                }
                catch (Exception ex)
                {
                    if (NativeTest) NativeReport.Write("FAIL fatal " + ex);
                    else if (Verify) Check.Error(ex);
                    else MessageBox.Show("窗口无法继续运行，请重新打开。错误类型 " + ex.GetType().Name, "Amadeus");
                    return 1;
                }
                finally { Stage.ReleaseSession(); }
            }
        }
    }
}
