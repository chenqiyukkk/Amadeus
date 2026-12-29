using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    // Small per-pixel windows only. No topmost band, no capture, no focus request.
    internal sealed class OrbitWindow : NativeWindow, IDisposable
    {
        const int Move=0x200, Leave=0x2a3, Down=0x201, Up=0x202;
        const uint NoFocus=0x10, NoZ=4, NoSize=1;
        internal readonly int Index;
        readonly Action<OrbitWindow,int,Point,bool> input;
        readonly IntPtr pointer;
        internal Rectangle Box { get; private set; }
        internal bool Shown { get; private set; }
        internal string PaintKey;
        internal bool Interactive;
        bool tracking;

        internal OrbitWindow(int index, IntPtr pointer, Action<OrbitWindow,int,Point,bool> input)
        {
            Index = index;
            this.input = input;
            this.pointer = pointer;
            CreateHandle(new CreateParams {
                Caption = "", Style = unchecked((int)0x80000000),
                ExStyle = 0x08000000 | 0x80000 | 0x80 | (input == null ? 0x20 : 0),
                Width = 1, Height = 1
            });
        }

        internal void Present(Rectangle rect, string key, Func<Bitmap> draw, byte alpha)
        {
            if (rect.Size != Box.Size || PaintKey != key)
            {
                using (var pixels = draw()) Upload(rect,pixels,alpha);
                PaintKey = key;
            }
            else if (rect != Box && !SetWindowPos(Handle,IntPtr.Zero,rect.Left,rect.Top,0,0,NoFocus|NoZ|NoSize))
                throw new InvalidOperationException();
            Box = rect;
            if (!Shown)
            {
                ShowWindow(Handle,8); // SW_SHOWNA
                Shown = IsWindowVisible(Handle);
                if (!Shown || GetForegroundWindow()==Handle) throw new InvalidOperationException();
            }
        }

        internal void Hide()
        {
            if (Shown) ShowWindow(Handle,0);
            Shown = tracking = Interactive = false;
        }

        void Upload(Rectangle rect, Bitmap image, byte alpha)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new InvalidOperationException();
            IntPtr hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = image.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(dc,hb);
                Point dst = rect.Location, src = Point.Empty;
                Size size = rect.Size;
                var blend = new Blend { Constant = alpha, Format = 1 };
                if (old == IntPtr.Zero || image.Size != size ||
                    !UpdateLayeredWindow(Handle,IntPtr.Zero,ref dst,ref size,dc,ref src,0,ref blend,2))
                    throw new InvalidOperationException();
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(dc,old);
                if (hb != IntPtr.Zero) DeleteObject(hb);
                DeleteDC(dc);
            }
        }

        internal bool Intact()
        {
            Rect actual;
            return Shown && Handle!=IntPtr.Zero && IsWindowVisible(Handle) && !IsIconic(Handle) &&
                GetWindowRect(Handle,out actual) &&
                Rectangle.FromLTRB(actual.L,actual.T,actual.R,actual.B)==Box;
        }

        internal bool Hit(Point p)
        {
            return Interactive && Box.Contains(p) && Intact() && WindowFromPoint(p)==Handle;
        }

        internal bool UnderPointer()
        {
            Point p;
            return GetCursorPos(out p) && Hit(p);
        }

        // A nonactivating control cannot bring Progman back to the foreground.
        // The host may be composing a message in its own native chat window.
        internal static bool DesktopOrHost()
        {
            IntPtr fg=GetForegroundWindow();
            uint owner;
            return fg!=IntPtr.Zero && (fg==GetShellWindow() ||
                (GetWindowThreadProcessId(fg,out owner)!=0 && owner==GetCurrentProcessId()));
        }

        // Reject posted synthetic input, modified clicks and stale messages. This
        // check complements, and does not replace, the caller's host state checks.
        bool Direct(ref Message m, Point p)
        {
            Source s;
            int age=unchecked(Environment.TickCount-GetMessageTime());
            return age >= 0 && age < 400 && m.WParam.ToInt64()==(m.Msg==Down ? 1 : 0) &&
                GetCurrentInputMessageSource(out s) && s.Device==2 && s.Origin==1 &&
                Control.ModifierKeys==Keys.None && Hit(p);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x21) { m.Result=(IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg==0x20 && pointer!=IntPtr.Zero && Interactive)
            {
                SetCursor(pointer);
                m.Result=(IntPtr)1;
                return;
            }
            if (input!=null)
            {
                if (m.Msg==Leave || m.Msg==0x1f || m.Msg==0x215 || m.Msg==8)
                {
                    tracking=false;
                    input(this,Leave,Point.Empty,false);
                }
                if (m.Msg==Move || m.Msg==Down || m.Msg==Up)
                {
                    Point p;
                    if (!GetCursorPos(out p) || !Hit(p)) { input(this,Leave,Point.Empty,false); return; }
                    if (m.Msg!=Move)
                    {
                        long xy=m.LParam.ToInt64();
                        var eventPoint=new Point(Box.Left+unchecked((short)xy),Box.Top+unchecked((short)(xy>>16)));
                        if (!Box.Contains(eventPoint) || (Index==OrbitMotion.Controls &&
                            OrbitVisual.Part(Box,p)!=OrbitVisual.Part(Box,eventPoint)))
                        { input(this,Leave,Point.Empty,false); return; }
                        p=eventPoint;
                    }
                    if (!tracking)
                    {
                        var watch = new Watch { Size=Marshal.SizeOf(typeof(Watch)), Flags=2, Window=Handle };
                        tracking=TrackMouseEvent(ref watch);
                    }
                    input(this,m.Msg,p,m.Msg!=Move && Direct(ref m,p));
                    return;
                }
                if (m.Msg>=0x203 && m.Msg<=0x20e) { input(this,Leave,Point.Empty,false); return; }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Hide();
            if (Handle!=IntPtr.Zero) DestroyHandle();
        }

        internal static IntPtr CreatePointer(float scale)
        {
            using (var b = OrbitVisual.Pointer(scale))
            {
                IntPtr icon=b.GetHicon();
                var info=new IconInfo();
                try
                {
                    if (!GetIconInfo(icon,out info)) return IntPtr.Zero;
                    info.Icon=0;
                    info.X=info.Y=(int)Math.Round(scale*3);
                    return CreateIconIndirect(ref info);
                }
                finally
                {
                    if (info.Color!=IntPtr.Zero) DeleteObject(info.Color);
                    if (info.Mask!=IntPtr.Zero) DeleteObject(info.Mask);
                    DestroyIcon(icon);
                }
            }
        }

        internal static void ReleasePointer(IntPtr cursor)
        {
            if (cursor==IntPtr.Zero) return;
            // Do not leave a destroyed cursor selected on this thread.
            if (GetCursor()==cursor) SetCursor(Cursors.Default.Handle);
            DestroyCursor(cursor);
        }

        [StructLayout(LayoutKind.Sequential)] struct Watch { internal int Size,Flags; internal IntPtr Window; internal int Time; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { internal int Icon,X,Y; internal IntPtr Mask,Color; }
        [StructLayout(LayoutKind.Sequential)] struct Rect { internal int L,T,R,B; }
        [StructLayout(LayoutKind.Sequential)] struct Source { internal int Device,Origin; }
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend { internal byte Op,Flags,Constant,Format; }
        [DllImport("user32.dll")] static extern bool GetCurrentInputMessageSource(out Source source);
        [DllImport("user32.dll")] static extern int GetMessageTime();
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Watch w);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr GetCursor();
        [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h,out IconInfo info);
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int mode);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr screen,ref Point dst,ref Size size,
            IntPtr source,ref Point src,uint colorKey,ref Blend blend,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    }
}
