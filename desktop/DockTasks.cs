using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Amadeus
{
    // A task is a window, not merely a running process. Keep the last active
    // window first inside each group, while the group itself stays in place.
    internal sealed class DockTask
    {
        internal IntPtr Handle;
        internal uint Pid;
        internal string Title, Image, Id;
        internal bool IsCurrent { get {return Handle!=IntPtr.Zero && DockWindows.Live(Handle,Pid);} }
    }
    internal sealed class DockItem
    {
        internal string Id, Name, Launch;
        internal Bitmap Icon;
        internal readonly List<DockTask> Windows=new List<DockTask>();
        internal bool Running {get{return Windows.Count>0;}}
        internal bool Current {get{return Windows.Any(t=>t.Handle==DockWindows.Foreground);}}
    }
    internal static class DockWindows
    {
        delegate bool Visitor(IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor v,IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,int relation);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr w,int index);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder text,int count);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder text,int count);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int show);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr w,int message,IntPtr param,IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr w);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Rect r);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr w);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point at);
        [DllImport("user32.dll")] internal static extern bool SetWindowTextW(IntPtr w,[MarshalAs(UnmanagedType.LPWStr)] string s);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr w,int msg,IntPtr param,IntPtr l,uint flags,uint wait,out IntPtr answer);
        [DllImport("user32.dll")] static extern IntPtr GetClassLongPtrW(IntPtr w,int index);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder s,ref int length);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int key,out int v,int size);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int GetFrame(IntPtr w,int key,out Rect v,int size);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attributes,out FileInfo info,uint size,uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfo {internal IntPtr Icon; int index; uint attr;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type;}
        [StructLayout(LayoutKind.Sequential)] struct Rect { internal int left,top,right,bottom; }
        internal static IntPtr Foreground {get{return GetForegroundWindow();}}
        internal static bool Live(IntPtr h,uint expected) {
            uint id;
            return expected!=0 && GetWindowThreadProcessId(h,out id)!=0 && id==expected && IsWindowVisible(h);
        }
        static string Class(IntPtr w) {
            var b=new StringBuilder(130);GetClassName(w,b,b.Capacity);return b.ToString();
        }
        internal static bool FullScreen(Rectangle bounds) {
            var h=Foreground;
            uint id;
            if(h==IntPtr.Zero || IsIconic(h) || GetWindowThreadProcessId(h,out id)==0 ||
               id==GetCurrentProcessId())return false;
            string cls=Class(h);
            if(cls=="Progman" || cls=="WorkerW" || cls=="Shell_TrayWnd" ||
               cls=="Shell_SecondaryTrayWnd" || cls=="Windows.UI.Core.CoreWindow")return false;
            Rect r;
            if(GetFrame(h,9,out r,16)!=0 && !GetWindowRect(h,out r))return false;
            return r.left<=bounds.Left && r.top<=bounds.Top && r.right>=bounds.Right && r.bottom>=bounds.Bottom;
        }
        static string Image(uint id) {
            IntPtr p=OpenProcess(0x1000,false,id);
            if(p==IntPtr.Zero)return null;
            try {
                int n=2048;
                var b=new StringBuilder(n);
                return QueryFullProcessImageName(p,0,b,ref n)?b.ToString():null;
            }finally{CloseHandle(p);}
        }
        internal static bool Candidate(int ex,bool owned,bool cloaked) {
            return !cloaked && (ex&0x08000000)==0 &&
                ((ex&0x40000)!=0 || (!owned && (ex&0x80)==0));
        }
        internal static List<DockTask> Collect() {
            var list=new List<DockTask>();
            var known=new Dictionary<uint,string>();
            uint self=GetCurrentProcessId();
            EnumWindows(delegate(IntPtr h,IntPtr ignored) {
                try {
                    uint pid;
                    if(!IsWindowVisible(h) || GetWindowThreadProcessId(h,out pid)==0 || pid==self)return true;
                    int flags=GetWindowLongW(h,-20),cloak=0;
                    if(!Candidate(flags,GetWindow(h,4)!=IntPtr.Zero,
                        DwmGetWindowAttribute(h,14,out cloak,4)==0 && cloak!=0))return true;
                    string cls=Class(h);
                    if(cls=="Progman" || cls=="WorkerW" || cls=="Shell_TrayWnd" || cls=="Shell_SecondaryTrayWnd" ||
                        cls=="Microsoft.UI.Content.DesktopChildSiteBridge" || cls=="DV2ControlHost")return true;
                    var title=new StringBuilder(512);
                    if(GetWindowText(h,title,title.Capacity)==0 || !Live(h,pid))return true;
                    string path;
                    if(!known.TryGetValue(pid,out path))known[pid]=path=Image(pid);
                    string id=path;
                    if(String.IsNullOrEmpty(path) || cls=="ApplicationFrameWindow") {
                        id=pid+"#"+h.ToInt64();path=null;
                    }
                    list.Add(new DockTask{Handle=h,Pid=pid,Title=title.ToString().Trim(),Image=path,Id=id});
                } catch(ExternalException){}catch(ArgumentException){}
                return list.Count<1024;
            },IntPtr.Zero);
            return list;
        }
        internal static void Activate(DockTask task,bool toggle) {
            if(task==null || !task.IsCurrent)return;
            IntPtr h=task.Handle;
            if(toggle && Foreground==h && !IsIconic(h)){ ShowWindowAsync(h,6);return; }
            if(IsIconic(h))ShowWindowAsync(h,9);
            IntPtr popup=GetLastActivePopup(h);
            if(popup!=h && Live(popup,task.Pid))h=popup;
            SetForegroundWindow(h);
        }
        internal static void ShowMinimized(DockTask task) {
            if(task.IsCurrent)ShowWindowAsync(task.Handle,6);
        }
        internal static void RequestClose(DockTask task) {
            if(task.IsCurrent)PostMessageW(task.Handle,0x0112,(IntPtr)0xf060,IntPtr.Zero);
        }
        internal static Bitmap LoadIcon(string path,DockTask task) {
            try {
                var art=DockShellItems.Artwork(path);
                if(art!=null)return art;
                if(task!=null && task.IsCurrent) {
                    IntPtr icon;
                    SendMessageTimeoutW(task.Handle,127,(IntPtr)1,IntPtr.Zero,2,35,out icon);
                    if(icon==IntPtr.Zero)icon=GetClassLongPtrW(task.Handle,-14);
                    if(icon!=IntPtr.Zero)return Icon.FromHandle(icon).ToBitmap();
                }
                if(!String.IsNullOrEmpty(path) && !path.StartsWith(@"\\",StringComparison.Ordinal)) {
                    FileInfo info;
                    if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(FileInfo)),0x100)!=IntPtr.Zero &&
                        info.Icon!=IntPtr.Zero) {
                        try {return Icon.FromHandle(info.Icon).ToBitmap();} finally{DestroyIcon(info.Icon);}
                    }
                }
            } catch(ExternalException){}catch(ArgumentException){}catch(InvalidOperationException){}
            return null;
        }
        internal static void Desktop() {
            object shell=null;
            try {
                var type=Type.GetTypeFromProgID("Shell.Application");
                shell=Activator.CreateInstance(type);
                type.InvokeMember("ToggleDesktop",System.Reflection.BindingFlags.InvokeMethod,null,shell,null);
            } finally {if(shell!=null)Marshal.ReleaseComObject(shell);}
        }
    }
}
