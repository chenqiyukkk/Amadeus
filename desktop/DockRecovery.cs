using System;

namespace Amadeus
{
    internal sealed partial class ShellTaskbar
    {
        internal static bool WindowsBarVisible() {
            var h=FindWindowExW(IntPtr.Zero,IntPtr.Zero,PrimaryBar,null);
            return IsTray(h,Pid(GetShellWindow())) && IsWindowVisible(h);
        }

        // Exercise the same child process, IPC and recovery transitions without
        // invoking NativeLease. The artificial heartbeat avoids a real UI hang.
        internal static void CheckRecovery() {
            int exit;
            if(!TryRunGuard(new[]{GuardArg,"bad"},out exit)||exit==0)
                throw new InvalidOperationException("Bad guard argument accepted");
            foreach(bool stall in new[]{false,true})using(var g=new ShellTaskbar()) {
                if(!g.Begin(new[]{(IntPtr)1},new[]{74},true) || !g.Pulse() || g.map.ReadInt32(Probe)!=1)
                    throw new InvalidOperationException("Guard startup: "+g.Reason);
                if(stall)g.map.Write(Beat,unchecked(Environment.TickCount-MaxSilence-32));
                else g.map.Write(Stop,1);
                if(!g.worker.WaitForExit(3000)||g.worker.ExitCode!=0||
                    g.map.ReadInt32(State)!=Done || g.map.ReadInt32(Probe)!=2 ||
                    g.map.ReadInt32(Result)!=(stall?TimedOut:Normal) || g.Pulse() || g.Active ||
                    (stall && g.Reason!="heartbeat-expired"))
                    throw new InvalidOperationException("Guard failed to restore on "+(stall?"timeout":"release"));
                g.Release();g.Release();
            }
        }
    }
}
