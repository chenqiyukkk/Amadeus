using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace Amadeus.Orbit
{
    // A session is bound to exactly one known top-level URL and one native
    // catalog. The page cannot request a list, grant permissions, or confirm.
    public sealed class OrbitHost : IDisposable
    {
        readonly string url;
        readonly OrbitCatalog catalog;
        readonly HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
        string prefix;
        OrbitPlan pending;
        bool disposed;

        public OrbitHost(string stageUrl) : this(stageUrl, new OrbitCatalog()) { }
        internal OrbitHost(string stageUrl, OrbitCatalog source)
        {
            const string host = "https://amadeus.invalid/wallpaper.html";
            if (stageUrl == null || !(stageUrl == host || stageUrl.StartsWith(host+"?",StringComparison.Ordinal))
                || stageUrl.Contains("#")) throw new ArgumentException("Expected the trusted wallpaper URL.");
            url = stageUrl;
            catalog = source;
        }
        public string Warning { get { return catalog.Warning; } }
        public bool Enabled { get { return !disposed && prefix != null; } }

        // Call only after an explicit native request to choose shortcuts.
        public OrbitItem[] Choose(bool includePersonal = false)
        {
            Clear();
            return disposed ? new OrbitItem[0] : catalog.Enumerate(includePersonal);
        }
        static bool Sane(Rectangle r) { return r.Width > 0 && r.Height > 0 && r.Width <= 32768 && r.Height <= 32768; }
        public string Present(string[] checkedIds, Rectangle client, Rectangle work, Rectangle? actor,
                              double pixelsPerCssPixel, bool ring = false, double scale = 1)
        {
            Clear();
            if (disposed || checkedIds == null || checkedIds.Length == 0 || checkedIds.Length > 64)
                return Off;
            if (!Sane(client) || !Sane(work) || !(pixelsPerCssPixel >= .5 && pixelsPerCssPixel <= 8) ||
                !(scale >= .65 && scale <= 3)) throw new ArgumentException("Invalid viewport.");
            var safe = Rectangle.Intersect(client, work);
            if (!Sane(safe)) return Off;
            var ratio = pixelsPerCssPixel;
            var insets = new {
                left=(safe.Left-client.Left)/ratio, right=(client.Right-safe.Right)/ratio,
                top=(safe.Top-client.Top)/ratio, bottom=(client.Bottom-safe.Bottom)/ratio
            };
            var block = actor ?? new Rectangle(client.Left+(int)(client.Width*.34),
                client.Top, (int)Math.Ceiling(client.Width*.32),client.Height);
            if (!Sane(block) || !client.IntersectsWith(block)) return Off;
            var avoid = new { x=(block.Left-client.Left)/ratio, y=(block.Top-client.Top)/ratio,
                              w=block.Width/ratio, h=block.Height/ratio };
            var items = catalog.Load(checkedIds);
            if (items.Length == 0) return Off;
            var session = Guid.NewGuid().ToString("N");
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Serialize(
                new { type="orbit", enabled=true, session, items, insets, avoid, scale, mode=ring?"ring":"arcs" });
            foreach (var entry in items) selected.Add(entry.id);
            prefix = "orbit." + session + ".";
            return json;
        }

        // Use TryGetWebMessageAsString. Always compare both e.Source and the
        // current document. Neither a URL nor a token proves a physical click.
        public OrbitPlan Review(string sender, string currentPage, string message, bool interactive)
        {
            if (!Enabled || !interactive || url != sender || url != currentPage || message == null ||
                !message.StartsWith(prefix, StringComparison.Ordinal))
                return new OrbitPlan("refused", "图标会话或来源无效。");
            if (message == prefix + "exit" || message == prefix + "error")
            {
                bool error = message == prefix + "error";
                Clear();
                return error ? new OrbitPlan("failed", "图标层加载失败，已关闭。") :
                               new OrbitPlan("cancelled", "已退出环绕模式。");
            }
            if (message.Length != prefix.Length + 32 || pending != null)
                return new OrbitPlan("refused", "请求无效或尚有一个预览待处理。");
            var id = message.Substring(prefix.Length);
            if (!selected.Contains(id)) return new OrbitPlan("refused", "请先在本机选择图标。");
            var preview = catalog.Prepare(id);
            if (preview.Status == "confirm") pending = preview;
            return preview;
        }

        // Native confirmation button only, never bind to a WebView event.
        public OrbitResult Decide(OrbitPlan plan, bool clickedYes, string currentPage, bool interactive)
        {
            if (!Enabled || plan == null || plan != pending)
                return new OrbitResult("refused", "预览已失效。");
            pending = null;
            return clickedYes && interactive && currentPage == url ? catalog.Confirm(plan) : catalog.Cancel(plan);
        }

        const string Off = "{\"type\":\"orbit\",\"enabled\":false}";
        void Clear()
        {
            prefix = null; selected.Clear();
            if (pending != null) catalog.Cancel(pending);
            pending = null;
        }
        public string Hide()
        {
            Clear();
            if (!disposed) catalog.Load(new string[0]);
            return Off;
        }
        public void Dispose()
        {
            if (disposed) return;
            Clear();
            catalog.Dispose(); disposed = true;
        }
    }
}
