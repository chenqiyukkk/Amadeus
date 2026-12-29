using System;
using System.Linq;

namespace Amadeus
{
    internal static class OrganizationChecks
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static string Reject(Action act)
        {
            try { act(); }
            catch (InvalidOperationException ex) { return ex.Message; }
            throw new InvalidOperationException("Unsafe organization operation accepted");
        }

        internal static void Run(Action<string> pass)
        {
            foreach (var path in new[] {
                null, "", "D:", @"D:\", @"D:relative", @"C:\test", @"\\server\share",
                @"\\?\D:\test", @"\\.\D:\test", @"D:\sub\..", @"D:\.\test", @"D:\a\\b",
                @"D:\sub:stream", @"D:\a. ", @"D:\a.", @"D:/test", @"D:\con.txt", @"D:\PRN",
                @"D:\a\LPT².zip", @"D:\AUX .txt", @"D:\COM1", @"D:\CONIN$", @"D:\PROGRA~1",
                @"D:\Windows\Temp", @"D:\$Recycle.Bin", @"D:\Users\test", @"D:\Program Files",
                @"D:\test\.ssh", @"D:\test\OneDrive", @"D:\test\密码", @"D:\桌面", "D:\\name\u202e"
            }) Reject(() => Organization.Validate(path));
            Require(Organization.Validate(@"D:\合成样本\资料\") == @"D:\合成样本\资料", "Valid syntax rejected");
            pass("Organization path boundaries, reserved devices and sensitive names");

            using (var engine = new Organization())
            {
                Reject(() => engine.Apply(true));
                var plan = engine.CreateSandbox();
                Require(plan.Sandbox && plan.Movable == 3 && plan.Conflicts == 0 &&
                    plan.Items[0].Target == @"文档\星图笔记.txt" && engine.CanApply && !engine.CanUndo,
                    "Incorrect synthetic plan");
                Reject(() => engine.Apply(false));
                Reject(() => engine.Undo(true));
                var before = engine.InspectSandbox();
                Require(before.Scanned == 6 && before.Movable == 3 && !before.Truncated,
                    "Sandbox scan must count three top-level files and three folders");
                pass("Metadata-only preview, three category targets and confirmation guard");
                engine.Apply(true);
                Require(engine.InspectSandbox().Scanned == 3 && !engine.CanApply && engine.CanUndo,
                    "Synthetic files did not leave the source");
                Reject(() => engine.Apply(true));
                Reject(() => engine.Undo(false));
                engine.Undo(true);
                var restored = engine.InspectSandbox();
                Require(restored.Movable == 3 && restored.Conflicts == 0 &&
                    restored.Items.Any(i => i.Name == "星图笔记.txt") && !engine.CanUndo, "Undo did not restore samples");
                Reject(() => engine.Undo(true));
                pass("Confirmed handle-based moves and undo, no recursion");
                var conflict = engine.CreateSandbox(true);
                Require(plan.Directory != conflict.Directory, "Sandbox reused a session directory");
                string failure = Reject(() => engine.Apply(true));
                var rollback = engine.InspectSandbox();
                Require(failure.Contains("回滚 1 项") && rollback.Scanned == 6 &&
                    rollback.Movable == 2 && rollback.Conflicts == 1 &&
                    rollback.Items.Any(i => i.Name == "观测样本.csv" && i.Conflict) &&
                    !engine.CanUndo && !engine.CanApply, "Collision did not roll back exactly one move");
                pass("Real target collision refused and first sample rolled back");
                engine.Dispose();
                Reject(() => engine.CreateSandbox());
                Reject(() => engine.Apply(true));
                Reject(() => engine.Undo(true));
            }
            pass("Disposed organization session cannot authorize further changes");
        }
    }
}
