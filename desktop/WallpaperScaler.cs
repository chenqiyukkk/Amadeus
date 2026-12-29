using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    // Read-only inspection of an already loaded, per-monitor-aware WebView.
    internal static class WallpaperScaler
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        // Return only numeric geometry, never text, URLs, pixels or host messages.
        const string Probe = @"(() => {
            const field = document.getElementById('field'), actor = document.getElementById('actor');
            if (window.__amadeusStageFault || document.body?.dataset.ready === 'false') return [];
            if (document.body?.dataset.ready !== 'true' || !field || !actor) return null;
            const box = field.getBoundingClientRect();
            return [innerWidth, innerHeight, devicePixelRatio, field.width, field.height,
                    actor.width, actor.height, box.width, box.height, box.left, box.top];
        })()";

        static IntPtr ExistingWindow(Stage stage)
        {
            var view = stage.View;
            if (view.IsDisposed || !view.IsHandleCreated || view.InvokeRequired || !stage.Ready ||
                (stage.Paused && !(Program.NativeTest && stage.FrameHeld && view.Visible)) ||
                stage.Placeholder || stage.Core == null || stage.Core.Source != stage.Url)
                throw new InvalidOperationException("Expected an active avatar on its WebView UI thread.");
            return view.Handle;
        }

        // WebView2 provides no cancellation token for preview capture. A late operation
        // retains ownership of its stream and cannot write a file after a timeout.
        static async Task<T> Within<T>(Task<T> operation, Task deadline)
        {
            if (await Task.WhenAny(operation, deadline) == operation) return await operation;
            GC.KeepAlive(operation.ContinueWith(t => GC.KeepAlive(t.Exception),
                TaskContinuationOptions.OnlyOnFaulted));
            throw new TimeoutException("WebView measurement timed out.");
        }

        static async Task<byte[]> Capture(CoreWebView2 core, Size physical)
        {
            using (var png = new MemoryStream())
            {
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png);
                png.Position = 0;
                using (var image = Image.FromStream(png, false, true))
                    if (image.RawFormat.Guid != ImageFormat.Png.Guid || image.Size != physical)
                        throw new InvalidDataException("Native WebView PNG size mismatch: " +
                            image.Width + "x" + image.Height + ", expected " + physical.Width + "x" + physical.Height);
                return png.ToArray();
            }
        }

        // For a saved, opaque, idle full-body preview. No rendering or re-encoding.
        internal static string CheckComposition(string path, Color? background = null, bool bust = false)
        {
            using (var image = new Bitmap(path))
            {
                if (image.RawFormat.Guid != ImageFormat.Png.Guid)
                    throw new InvalidDataException("Composition check requires a PNG.");
                return MeasureComposition(image, background ?? image.GetPixel(0, 0), bust);
            }
        }

        static string MeasureComposition(Bitmap image, Color bg, bool bust)
        {
            int w = image.Width, h = image.Height;
            int left = w, right = -1, top = h, bottom = -1;
            var first = new int[h];
            var last = new int[h];
            var faintLeft = new int[h];
            var faintRight = new int[h];
            var row = new byte[checked(4 * w)];
            var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; ++y)
                {
                    first[y] = faintLeft[y] = w;
                    last[y] = faintRight[y] = -1;
                    Marshal.Copy(IntPtr.Add(data.Scan0, checked(y * data.Stride)), row, 0, row.Length);
                    for (int x = 0, i = 0; x < w; ++x, i += 4)
                    {
                        if (row[i + 3] != 255) throw new InvalidDataException("Preview has transparent pixels.");
                        int delta = Math.Max(Math.Abs(row[i] - bg.B), Math.Max(Math.Abs(row[i + 1] - bg.G),
                            Math.Abs(row[i + 2] - bg.R)));
                        if (delta <= 3) continue;
                        if (x < faintLeft[y]) faintLeft[y] = x;
                        faintRight[y] = x;
                        if (delta < 24) continue; // exclude antialias fringes and soft shadows
                        if (x < first[y]) first[y] = x;
                        last[y] = x;
                    }
                    if (last[y] < 0) continue;
                    left = Math.Min(left, first[y]);
                    right = Math.Max(right, last[y]);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            }
            finally { image.UnlockBits(data); }

            int width = right - left + 1, height = bottom - top + 1;
            if (height < Math.Max(24, h * .70) || width < height * .06)
                throw new InvalidDataException("No full-height idle silhouette detected.");
            if (!bust)
            {
                // Bounding boxes still pass if a whole middle layer vanished.
                // Probe the opaque center and both sides of the white coat.
                for(int y=top+height*40/100;y<top+height*70/100;y+=Math.Max(1,height/50))
                {
                    int opaque=0;
                    for(int x=w/2-height/20;x<=w/2+height/20;x+=Math.Max(1,height/100)) {
                        var pixel=image.GetPixel(x,y);
                        if (pixel.R>=145 && pixel.G>=145 && pixel.B>=145) opaque++;
                    }
                    if(opaque<4) throw new InvalidDataException("Missing full-body coat pixels near y="+y);
                }
            }

            // The median of upper-head scanline midpoints ignores isolated hair
            // strands and asymmetric clothing. A silhouette estimate, not face detection.
            int start = top + height * 4 / 100, end = top + height * 14 / 100;
            var centers = new double[end - start];
            int count = 0;
            for (int y = start; y < end; ++y)
                if (last[y] - first[y] + 1 >= height * .035)
                    centers[count++] = (first[y] + last[y] + 1) * .5;
            if (count == 0 || count * 2 < centers.Length)
                throw new InvalidDataException("Insufficient head silhouette in the upper body.");
            Array.Sort(centers, 0, count);
            double head = (centers[(count - 1) / 2] + centers[count / 2]) * .5;
            double offset = head - w * .5;
            int gapRight = w - right - 1, gapBottom = h - bottom - 1;
            string line = String.Format(CultureInfo.InvariantCulture,
                "png={0}x{1} bg=#{2:X2}{3:X2}{4:X2} subject=({5},{6}) {7}x{8} height={9:F1}% " +
                "margins(L,T,R,B)={5},{6},{10},{11} headX={12:F1} centerX={13:F1} offset={14:F1}px",
                w, h, bg.R, bg.G, bg.B, left, top, width, height, height * 100.0 / h,
                gapRight, gapBottom, head, w * .5, offset);
            if (Math.Min(Math.Min(left, top), Math.Min(gapRight, bust ? top : gapBottom)) < Math.Max(1, Math.Min(w, h) / 200))
                throw new InvalidDataException("Insufficient margin or clipped silhouette: " + line);

            // Require a solid surround. Allow a wider soft shadow at the feet.
            int pad = Math.Max(3, height / 40);
            for (int y = 0; y < h; ++y)
            {
                if (faintRight[y] < 0) continue;
                bool feet = y > bottom - height / 10;
                int expand = feet ? Math.Max(pad, width / 2) : pad;
                if (y < top - pad || y > bottom + Math.Max(pad, height / 16) ||
                    faintLeft[y] < left - expand || faintRight[y] > right + expand)
                    throw new InvalidDataException("Background is not solid around the subject: " + line);
            }
            if (Math.Abs(offset) > Math.Max(2, Math.Min(w * .025, height * .035)))
                throw new InvalidDataException("Idle head is horizontally off-center: " + line);
            return line;
        }

        internal static async Task<string> Verify(Stage stage, Size physical, string savePath = null)
        {
            if (stage == null) throw new ArgumentNullException("stage");
            if (physical.Width <= 0 || physical.Height <= 0) throw new ArgumentOutOfRangeException("physical");
            if (savePath != null && String.IsNullOrWhiteSpace(savePath)) throw new ArgumentException("Empty PNG path.");
            IntPtr hwnd = ExistingWindow(stage);
            var core = stage.Core;
            var json = new JavaScriptSerializer { MaxJsonLength = 1024, RecursionLimit = 3 };
            var deadline = Task.Delay(8000);
            string previous = null, summary = null;
            while (!deadline.IsCompleted)
            {
                var result = await Within(core.ExecuteScriptAsync(Probe), deadline);
                var m = json.Deserialize<double[]>(result);
                if (m != null)
                {
                    if (m.Length != 11) throw new InvalidDataException("Avatar first frame failed.");
                    Rect bounds;
                    if (ExistingWindow(stage) != hwnd || !GetClientRect(hwnd, out bounds))
                        throw new InvalidOperationException("WebView window changed during measurement.");
                    var client = new Size(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
                    var managed = stage.View.ClientSize;
                    uint dpi = GetDpiForWindow(hwnd);
                    double zoom = stage.View.ZoomFactor;
                    summary = String.Format(CultureInfo.InvariantCulture,
                        "expected={0}x{1} hwnd={2}x{3} client={4}x{5} dpi={6} zoom={7:0.####} " +
                        "css={8}x{9} dpr={10:0.####} field={11}x{12} actor={13}x{14} fieldCss={15:0.##}x{16:0.##}",
                        physical.Width, physical.Height, client.Width, client.Height, managed.Width, managed.Height,
                        dpi, zoom, m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8]);
                    // CSS viewport dimensions are rounded. The backing store, client and
                    // native capture must match exactly. The actor is a separate local layer.
                    bool matches = client == physical && managed == physical && dpi > 0 && zoom > 0 &&
                        m[2] > 0 && Math.Abs(m[2] - dpi * zoom / 96.0) <= .01 &&
                        m[0] > 0 && m[1] > 0 && Math.Abs(m[0] - physical.Width / m[2]) <= 1 &&
                        Math.Abs(m[1] - physical.Height / m[2]) <= 1 &&
                        m[3] == physical.Width && m[4] == physical.Height && m[5] > 0 && m[6] > 0 &&
                        Math.Abs(m[7] - m[0]) <= 1 && Math.Abs(m[8] - m[1]) <= 1 &&
                        Math.Abs(m[9]) <= 1 && Math.Abs(m[10]) <= 1;
                    if (matches && previous == summary)
                    {
                        if (savePath == null) return summary + " png=not-requested";
                        var bytes = await Within(Capture(core, physical), Task.Delay(10000));
                        if (ExistingWindow(stage) != hwnd || stage.View.ClientSize != physical ||
                            GetDpiForWindow(hwnd) != dpi || stage.View.ZoomFactor != zoom)
                            throw new InvalidOperationException("WebView changed during PNG capture.");
                        File.WriteAllBytes(savePath, bytes);
                        return summary + " png=" + physical.Width + "x" + physical.Height;
                    }
                    previous = matches ? summary : null;
                }
                else previous = null;
                await Task.Delay(80);
            }
            if (summary == null) throw new TimeoutException("No ready avatar frame within eight seconds.");
            throw new InvalidDataException("Unstable or incorrect wallpaper geometry: " + summary);
        }
    }
}
