using System;
using System.Runtime.InteropServices;

namespace Amadeus
{
    // Pure validation and direct managed calls against a fake item. No shell
    // activation, filesystem queries, desktop access or file operations.
    internal static class ShellChecks
    {
        const string Root = @"Q:\Synthetic\Desk";
        const string Link = Root + @"\Sample.lnk";
        const uint RecycleFlag = 0x80;

        sealed class FakeItem : ILinkItem
        {
            internal string Path = Link;
            internal int Reads;
            public void BindToHandler() { throw new InvalidOperationException("Unexpected binding"); }
            public void GetParent() { throw new InvalidOperationException("Unexpected parent lookup"); }
            public int GetDisplayName(uint kind, out IntPtr path)
            {
                Reads++;
                Require(kind == 0x80058000, "Expected the filesystem path of the link");
                path = Marshal.StringToCoTaskMemUni(Path);
                return 0;
            }
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static RecycleGuard Guard()
        {
            return new RecycleGuard(Link, () => true);
        }

        internal static void Run(Action<string> pass)
        {
            foreach (string name in new[] { "A.lnk", "Two Names.Lnk", "中文.lnk", "Arrow.v4.lnk" })
            {
                Require(ShellItems.ValidName(name), "Ordinary link rejected");
                Require(ShellItems.IsDirectLink(Root, Root + "\\" + name), "Direct child rejected");
            }
            foreach (string name in new[] { null, "", ".lnk", @"..\evil.lnk", @"C:\other.lnk",
                "public/other.lnk", "file:alt.lnk", "*.lnk", "X.url", "PRN.lnk", "nul.txt.lnk",
                "a\u202eb.lnk", "x?.lnk", "x.lnk ", "LPT².lnk", "COM1.lnk", "A.lnk.exe",
                "A.lnk\0B.lnk", "A\nB.lnk", new string('a', 252) + ".lnk" })
                Require(!ShellItems.ValidName(name), "Unsafe shortcut name accepted");
            pass("Synthetic .lnk names, reserved devices, streams, controls and misleading extensions");
            byte[] header = { 76, 0, 0, 0, 1, 20, 2, 0, 0, 0, 0, 0, 192, 0, 0, 0, 0, 0, 0, 70 };
            Require(ShellItems.IsLinkHeader(header) && !ShellItems.IsLinkHeader(new byte[19]), "Shell header length");
            for (int i = 0; i < header.Length; i++)
            {
                header[i] ^= 1;
                Require(!ShellItems.IsLinkHeader(header), "Invalid Shell Link signature accepted");
                header[i] ^= 1;
            }
            pass("Synthetic Shell Link signature accepted, truncated or altered header refused");

            foreach (string path in new[] { null, Root, Link + ".exe", Root + @"2\Sample.lnk",
                Root + @"\Child\Sample.lnk", Root + @"\..\Sample.lnk", Root + @"\.\Sample.lnk",
                @"Q:\Synthetic\Public\Sample.lnk", @"\\server\share\Sample.lnk",
                @"\\?\" + Link, Root + "\\" + new string('a', 245) + ".lnk" })
                Require(!ShellItems.IsDirectLink(Root, path), "Non-child path accepted");
            pass("Synthetic desktop root restricted to top-level links, excluding aliases and sibling paths");

            var item = new FakeItem();
            var guard = Guard();
            Require(guard.PreDeleteItem(0, item) < 0 && item.Reads == 0, "Permanent operation permitted");
            Require(guard.PreDeleteItem(RecycleFlag, item) < 0, "Retry accepted after refusal");
            Require(Guard().PreDeleteItem(RecycleFlag, null) < 0, "Missing item accepted");
            Require(Guard().PreDeleteItem(RecycleFlag, new FakeItem { Path = Link + ".lnk" }) < 0,
                "Different shell path accepted");
            Require(new RecycleGuard(Link, () => false).PreDeleteItem(RecycleFlag, item) < 0,
                "Stale identity accepted");
            Require(new RecycleGuard(Link, () => { throw new InvalidOperationException(); })
                .PreDeleteItem(RecycleFlag, item) < 0, "Failed identity check accepted");
            guard = Guard();
            Require(guard.PreDeleteItem(RecycleFlag, item) == 0, "Verified fake item rejected");
            Require(guard.PreDeleteItem(RecycleFlag, item) < 0, "Second operation permitted");
            pass("Managed guard rejects missing recycle flag, mismatched identity and duplicate operations");

            IntPtr fakeReceipt = new IntPtr(1); // A sentinel only, never dereferenced.
            Require(Guard().PostDeleteItem(RecycleFlag, item, 0, fakeReceipt) < 0, "Unsolicited receipt accepted");
            guard = Guard();
            Require(guard.PreDeleteItem(RecycleFlag, item) == 0 &&
                guard.PostDeleteItem(RecycleFlag, item, 0, IntPtr.Zero) < 0 && !guard.Recycled,
                "Missing recycle receipt accepted");
            guard = Guard();
            Require(guard.PreDeleteItem(RecycleFlag, item) == 0 &&
                guard.PostDeleteItem(RecycleFlag, item, -1, fakeReceipt) < 0 && !guard.Recycled,
                "Failed operation reported as successful");
            guard = Guard();
            Require(guard.PreDeleteItem(RecycleFlag, item) == 0 &&
                guard.PostDeleteItem(RecycleFlag, item, 1, fakeReceipt) < 0 && !guard.Recycled,
                "Non-final or skipped operation accepted");
            guard = Guard();
            Require(guard.PreDeleteItem(RecycleFlag, item) == 0 &&
                guard.PostDeleteItem(RecycleFlag, item, 0, fakeReceipt) == 0 && guard.Recycled,
                "Valid synthetic receipt rejected");
            pass("Managed guard requires a successful result and a non-null synthetic recycle receipt");
        }
    }
}
