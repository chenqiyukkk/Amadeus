using System;
using System.Windows.Forms;

namespace Amadeus.OrbitNext
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (CrashChecks.Child(args)) return Environment.ExitCode;
            if (args.Length!=1 || args[0]!="--verify") return 2;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                DisplayChecks.Run();
                Console.WriteLine("PASS  synthetic display paths, clone rejection, endpoint stability, scaling");
                ItemChecks.Run();
                Console.WriteLine("PASS  synthetic Shell IDs, bounds, MSAA agreement, stale inventory");
                GuardChecks.Run();
                Console.WriteLine("PASS  consent, two-screen partition, window notifications, stale clicks, expiry, rollback");
                CrashChecks.Run();
                Console.WriteLine("PASS  offscreen cross-process recovery, shared and split icon windows");
                Proof.Run();
                Console.WriteLine("PASS  nonselected diagram pixels identical, proof/two-displays.png");
                return 0;
            }
            catch(Exception ex)
            {
                Console.Error.WriteLine("FAIL  "+ex.GetType().Name+" "+ex.Message);
                return 1;
            }
        }
    }
}
