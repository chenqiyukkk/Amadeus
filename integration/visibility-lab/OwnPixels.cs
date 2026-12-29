// This file may be compiled into the isolated glass-test host. No UI activation,
// desktop switching, input, screen DC, global capture, clipboard or file I/O.
using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus
{
    internal static class GlassPixels
    {
        const string Prefix="AmadeusGlass_";
        [DllImport("user32.dll",SetLastError=true)]
        static extern IntPtr GetThreadDesktop(uint thread);
        [DllImport("user32.dll",SetLastError=true)]
        static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool GetUserObjectInformationW(IntPtr desktop,int index,StringBuilder name,int bytes,out int used);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint id);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll",SetLastError=true)]
        static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr source,int sx,int sy,uint rop);
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool PrintWindow(IntPtr window,IntPtr dest,uint flags);

        internal static string DesktopName(IntPtr handle)
        {
            int used;
            var name=new StringBuilder(256);
            if(handle==IntPtr.Zero || !GetUserObjectInformationW(handle,2,name,name.Capacity*2,out used))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return name.ToString();
        }

        // Compare only desktop identities; never inspect input desktop windows.
        internal static string InputName()
        {
            IntPtr input=OpenInputDesktop(0,false,1);
            if(input==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            try {return DesktopName(input);}
            finally {CloseDesktop(input);}
        }

        internal static void RequirePrivate()
        {
            string name=DesktopName(GetThreadDesktop(GetCurrentThreadId()));
            Guid id;
            if(!name.StartsWith(Prefix,StringComparison.Ordinal) ||
               !Guid.TryParseExact(name.Substring(Prefix.Length),"N",out id) ||
               name!=Prefix+id.ToString("N") || name.Equals(InputName(),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected an inactive private glass desktop.");
        }

        static IntPtr Own(Control control)
        {
            RequirePrivate();
            if(control==null || control.IsDisposed || !control.IsHandleCreated || control.InvokeRequired)
                throw new InvalidOperationException("Expected an existing local control.");
            IntPtr window=control.Handle;
            uint pid;
            if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out pid)!=GetCurrentThreadId() ||
               pid!=GetCurrentProcessId() || !IsWindowVisible(window))
                throw new InvalidOperationException("Expected a visible window on this thread.");
            return window;
        }

        internal static Bitmap ReadClient(Control control)
        {
            return Capture(control,false);
        }
        internal static Bitmap PrintClient(Control control)
        {
            return Capture(control,true);
        }
        static Bitmap Capture(Control control,bool print)
        {
            var window=Own(control);
            var size=control.ClientSize;
            if(size.Width<=0 || size.Height<=0 || (long)size.Width*size.Height>16777216)
                throw new InvalidOperationException("Unexpected client area.");
            var image=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
            try {
                using(var graphics=Graphics.FromImage(image)) {
                    graphics.Clear(Color.Fuchsia);
                    var dest=graphics.GetHdc();
                    try {
                        if(print) {
                            if(!PrintWindow(window,dest,1))throw new Win32Exception(Marshal.GetLastWin32Error());
                        } else {
                            // The only source DC is this exact, non-null, private client HWND.
                            IntPtr source=GetDC(window);
                            if(source==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
                            try {
                                if(!BitBlt(dest,0,0,size.Width,size.Height,source,0,0,0x00CC0020))
                                    throw new Win32Exception(Marshal.GetLastWin32Error());
                            } finally {ReleaseDC(window,source);}
                        }
                    } finally {graphics.ReleaseHdc(dest);}
                }
                if(Own(control)!=window)throw new InvalidOperationException("Control changed during capture.");
                return image;
            } catch {image.Dispose();throw;}
        }
    }
}
