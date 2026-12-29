using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Box = Amadeus.Actions.WindowActions.Box;
using Frame = Amadeus.Actions.WindowActions.Frame;

namespace Amadeus.Actions
{
    internal static class WindowTests
    {
        // No HWND calls, visible windows, process queries or foreground changes.
        sealed class Model : WindowActions.IDesktop
        {
            internal Frame First = Make(1), Second = Make(2);
            internal int Sends;
            internal bool Reject, Delay, Gone;

            static Frame Make(int n)
            {
                return new Frame
                {
                    Handle = new IntPtr(n), ProcessId = 7, ThreadId = 8, Created = 9,
                    Monitor = new IntPtr(4), Dpi = 144, App = "Synthetic.exe", ClassName = "Test",
                    State = "normal", Sizable = true, Maximizable = true, Minimizable = true,
                    Work = new Box { Left = -1921, Top = -60, Right = 0, Bottom = 980 },
                    Rect = new Box { Left = -1100 + n, Top = 30, Right = -100, Bottom = 750 }
                };
            }

            public IEnumerable<IntPtr> Enumerate()
            {
                yield return First.Handle;
                yield return Second.Handle;
                yield return Second.Handle; // duplicate handle
                yield return new IntPtr(3); // ineligible
            }

            public Frame Inspect(IntPtr h)
            {
                if (Gone || (h != First.Handle && h != Second.Handle)) return null;
                var x = h == First.Handle ? First : Second;
                return new Frame
                {
                    Handle = x.Handle, ProcessId = x.ProcessId, ThreadId = x.ThreadId, Created = x.Created,
                    Monitor = x.Monitor, Dpi = x.Dpi, App = x.App, ClassName = x.ClassName,
                    State = x.State, Sizable = x.Sizable, Maximizable = x.Maximizable, Minimizable = x.Minimizable,
                    Work = x.Work, Rect = x.Rect, Active = x.Active
                };
            }

            public bool Send(IntPtr h, string op, Box goal)
            {
                ++Sends;
                if (Reject) return false;
                if (Delay) return true;
                var x = h == First.Handle ? First : Second;
                switch (op)
                {
                    case "window.focus": x.Active = true; break;
                    case "window.minimize": x.State = "minimized"; break;
                    case "window.maximize": x.State = "maximized"; break;
                    case "window.restore": x.State = "normal"; break;
                    case "window.left": case "window.right": case "window.undo": x.Rect = goal; break;
                    default: throw new InvalidOperationException("Unexpected command");
                }
                return true;
            }
        }

        static string List(Engine e)
        {
            Reply reply = e.Submit("{\"action\":\"window.list\"}");
            if (reply.Status != "read") throw new InvalidOperationException(reply.Message);
            var list = (WindowActions.Inventory)reply.Data;
            if (list.windows.Count != 2 || list.limited) throw new InvalidOperationException("Inventory mismatch");
            var js = new JavaScriptSerializer();
            var ids = list.windows.ConvertAll(row => js.Deserialize<Dictionary<string, object>>(js.Serialize(row)));
            if (ids[0].ContainsKey("handle") || ids[0].ContainsKey("pid") || ids[0].ContainsKey("title") ||
                (string)ids[0]["id"] == (string)ids[1]["id"]) throw new InvalidOperationException("Unsafe inventory");
            return (string)ids[1]["id"];
        }

        static Reply Plan(Engine e, string op, string id)
        {
            return e.Submit("{\"action\":\"window." + op + "\",\"id\":\"" + id + "\"}");
        }

        internal static void Run(Action<bool, string> check)
        {
            var m = new Model();
            using (var e = new Engine(new WindowActions(m)))
            {
                string old = List(e), id = List(e);
                check(Plan(e, "focus", old).Status == "clarify" &&
                    Plan(e, "focus", "2").Status == "refused" && m.Sends == 0, "window opaque selections rotate");
                check(Plan(e, "close", id).Status == "preview" && m.Sends == 0, "window close is preview only");
                var p = Plan(e, "focus", id);
                check(p.Status == "confirm" && !m.Second.Active && m.Sends == 0, "window preview has no effects");
                check(e.Confirm(p).Status == "done" && m.Second.Active && !m.First.Active &&
                    Plan(e, "focus", id).Status == "noop", "window switch only the selected duplicate");
                check(e.Confirm(Plan(e, "minimize", id)).Status == "done" &&
                    Plan(e, "focus", id).Status == "clarify" && Plan(e, "minimize", id).Status == "noop",
                    "window minimized needs explicit restore");
                check(e.Confirm(Plan(e, "restore", id)).Status == "done" &&
                    e.Confirm(Plan(e, "maximize", id)).Status == "done" &&
                    Plan(e, "left", id).Status == "clarify" && e.Confirm(Plan(e, "restore", id)).Status == "done",
                    "window maximize and restore verified");

                var initial = m.Second.Rect;
                check(e.Confirm(Plan(e, "left", id)).Status == "done" && m.Second.Rect.Left == -1921 &&
                    m.Second.Rect.Right == -961 && m.Second.Rect.Top == -60 && m.Second.Rect.Bottom == 980 &&
                    Plan(e, "left", id).Status == "noop", "window left half on negative odd width work area");
                id = List(e);
                check(e.Confirm(Plan(e, "undo", id)).Status == "undone" && initial.Equals(m.Second.Rect) &&
                    Plan(e, "undo", id).Status == "noop", "window exact one step undo after relist");
                check(e.Confirm(Plan(e, "right", id)).Status == "done" && m.Second.Rect.Left == -961 &&
                    m.Second.Rect.Right == 0, "window right half fills remainder");
                p = Plan(e, "undo", id);
                var sends = m.Sends;
                m.Second.Rect.Left++;
                check(e.Confirm(p).Status == "failed" && m.Sends == sends &&
                    Plan(e, "undo", List(e)).Status == "noop", "window preserve manual layout changes");

                p = Plan(e, "focus", List(e)); // already in front
                check(p.Status == "noop" && m.Sends == sends, "window active needs no request");
                p = Plan(e, "maximize", List(e));
                ++m.Second.Created;
                check(e.Confirm(p).Status == "failed" && m.Sends == sends, "window reused identity blocked");
                p = Plan(e, "left", List(e));
                ++m.Second.Dpi;
                check(e.Confirm(p).Status == "failed" && m.Sends == sends, "window changed DPI blocked");
                p = Plan(e, "left", List(e));
                m.Gone = true;
                check(e.Confirm(p).Status == "failed" && m.Sends == sends, "window target gone or ineligible");
                m.Gone = false;
                m.Second.Sizable = false;
                id = List(e);
                check(Plan(e, "right", id).Status == "refused" && m.Sends == sends, "window fixed-size rejected");
                m.Reject = true;
                check(e.Confirm(Plan(e, "maximize", id)).Status == "failed" && m.Sends == sends + 1,
                    "window OS denial never retried");
                m.Reject = false;
                m.Delay = true;
                check(e.Confirm(Plan(e, "maximize", id)).Status == "pending" && m.Sends == sends + 2 &&
                    Plan(e, "maximize", id).Status == "clarify", "window queued result unverified, no retry");
            }
        }
    }
}
