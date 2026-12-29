// All handles below are descendants of our never-shown STATIC window.
// Production calls are restricted to pure policy and a style read on our child.
using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus {
    // No host entry point, service, real target lookup or Explorer mounting.
    static class Program { internal static bool Verify=true, Native=true, NativeTest=true, Experience=false; }
    class Surface : Form { public Surface(Rectangle r) { throw new NotSupportedException(); } }
    static class PanelIdentity {
        internal static bool IsInternal(Screen screen) { throw new InvalidOperationException(); }
    }
    static class Check {
        internal static void Require(bool value,string message) {
            if (!value) throw new InvalidOperationException("production policy");
        }
    }
    static class WindowProbe {
        const uint Child=0x40000000, Visible=0x10000000, Tool=0x80, Passive=0x080900A0;
        [StructLayout(LayoutKind.Sequential)] struct Cc { internal uint Size, Flags; }
        [StructLayout(LayoutKind.Sequential)] struct Rect { internal int L,T,R,B; }
        [StructLayout(LayoutKind.Sequential)] struct Hit { internal int X,Y,Flags,Item,Sub,Group; }
        [DllImport("comctl32.dll")] static extern bool InitCommonControlsEx(ref Cc cc);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateWindowEx(
            uint ex,string name,string title,uint style,int x,int y,int w,int h,IntPtr parent,
            IntPtr menu,IntPtr module,IntPtr data);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr child,IntPtr sibling,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint relation);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h,Point p,uint flags);
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr Count(IntPtr h,uint msg,int n,IntPtr zero);
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr Bounds(IntPtr h,uint msg,int n,ref Rect rect);
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr Test(IntPtr h,uint msg,int zero,ref Hit hit);
        static void Assert(bool ok,string condition) { if (!ok) throw new InvalidOperationException(condition); }
        static IntPtr Make(string cls,IntPtr parent,uint style,uint ex) {
            IntPtr h=CreateWindowEx(ex,cls,"",style,0,0,512,360,parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            Assert(h!=IntPtr.Zero,"create "+cls+" ex="+ex+" win32="+Marshal.GetLastWin32Error());
            Assert(GetParent(h)==parent && !IsWindowVisible(h),"hidden parent "+cls);
            return h;
        }
        static bool Styles(IntPtr h) {
            var method = typeof(Shell).GetMethod("HasSurfaceStyles",BindingFlags.NonPublic|BindingFlags.Static);
            return (bool)method.Invoke(null,new object[]{h});
        }
        static void First(IntPtr h,IntPtr root) {
            // SWP_NOACTIVATE | SWP_NOSIZE | SWP_NOMOVE | SWP_NOOWNERZORDER.
            Assert(GetParent(h)==root && !IsWindowVisible(root) &&
                SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x213) && GetWindow(root,5)==h,"synthetic sibling order");
        }
        static void DesktopTree() {
            var init=new Cc { Size=8,Flags=1 };
            Assert(InitCommonControlsEx(ref init),"common controls");
            IntPtr root=Make("STATIC",IntPtr.Zero,0x80000000,Tool|0x08000000);
            IntPtr layer=IntPtr.Zero,list=IntPtr.Zero;
            try {
                IntPtr view=Make("STATIC",root,Child|Visible,0);
                // Virtual list backed by four anonymous items, never by the shell.
                list=Make("SysListView32",view,Child|Visible|0x1003,0);
                Count(list,0x102F,4,IntPtr.Zero);
                Assert(Count(list,0x1004,0,IntPtr.Zero).ToInt32()==4,"synthetic count");
                var rect=new Rect();
                Assert(Bounds(list,0x100E,0,ref rect)!=IntPtr.Zero,"item rectangle");
                var hit=new Hit { X=rect.L+2,Y=(rect.T+rect.B)/2 };
                Point p=new Point(hit.X,hit.Y);
                Assert(Test(list,0x1012,0,ref hit).ToInt32()==0,"first native item");
                var miss=new Hit {X=500,Y=320};
                Assert(Test(list,0x1012,0,ref miss).ToInt32()<0,"empty list point");
                Assert(ChildWindowFromPointEx(view,p,0)==list,"list child");
                layer=Make("STATIC",root,Child|Visible,Passive);
                First(layer,root);
                Assert(Styles(layer)&&!Styles(root)&&!Styles(view),"surface style gate");
                Assert(ChildWindowFromPointEx(root,p,4)==view,"skip transparent layer");
                // A hidden layered window has no painted region. Use plain
                // siblings for differential hit testing of WS_EX_TRANSPARENT.
                IntPtr glass=Make("STATIC",root,Child|Visible,0x20);
                First(glass,root);
                Assert(ChildWindowFromPointEx(root,p,0)==glass && ChildWindowFromPointEx(root,p,4)==view,"transparent sibling");
                IntPtr bad=Make("STATIC",root,Child|Visible,0);
                First(bad,root);
                Assert(!Styles(bad)&&ChildWindowFromPointEx(root,p,4)==bad,"opaque obstruction");
                Assert(DestroyWindow(bad)&&ChildWindowFromPointEx(root,p,4)==view,"clear obstruction");
                Assert(DestroyWindow(layer),"release owned layer");
                layer=Make("STATIC",root,Child,Passive);
                Assert(Styles(layer)&&!IsWindowVisible(layer),"style alone cannot prove visibility");
                Assert(ChildWindowFromPointEx(root,p,4)==view && GetParent(list)==view,"list survives remount");
            } finally { DestroyWindow(root); }
            Assert(!IsWindow(root)&&!IsWindow(layer)&&!IsWindow(list),"owned handles released");
            Console.WriteLine("PASS hidden HWND: synthetic list item and blank, transparent vs opaque, style gate, remount, release");
        }

        static void Policy() {
            ScreenCoverage.SelfTest();
            Assert(DesktopVisibility.VerifyPolicy().StartsWith("PASS"),"visibility suite");
            var obstruction=typeof(DesktopVisibility).GetMethod("Obstruction",BindingFlags.NonPublic|BindingFlags.Static);
            var ty=typeof(DesktopVisibility).GetNestedType("Desktop",BindingFlags.NonPublic);
            var reserve=typeof(DesktopVisibility).GetMethod("ReserveArea",BindingFlags.NonPublic|BindingFlags.Static);
            var members=BindingFlags.NonPublic|BindingFlags.Instance;
            foreach (int dpi in new[]{96,120,144,168,192,216,240,288}) {
                int w=1600*dpi/96,h=1000*dpi/96;
                var screen=new Rectangle(-w,-180,w,h);
                var work=new Rectangle(-w,-180,w,h-48*dpi/96);
                var edge=new Rectangle(-1,0,20,20);
                Assert(!ScreenCoverage.Evaluate(screen,work,Rectangle.Empty,new ScreenCoverage.Sample(edge)),"tiny overlap");
                Assert(ScreenCoverage.Evaluate(screen,work,Rectangle.Empty,new ScreenCoverage.Sample(work,true)),"maximized");
                Assert((string)obstruction.Invoke(null,new object[]{screen,edge,false,false})=="covered","one-pixel control gate");
                object synthetic=Activator.CreateInstance(ty,true);
                ty.GetField("Monitor",members).SetValue(synthetic,screen);
                ty.GetField("Work",members).SetValue(synthetic,work);
                ty.GetField("Margin",members).SetValue(synthetic,6);
                var adjacent=new Rectangle(0,-180,w,h);
                var region=(Rectangle)reserve.Invoke(null,new object[]{synthetic,adjacent,edge,edge,0L});
                Assert(!region.IsEmpty && screen.Contains(region) && region.Contains(-1,0),"adjacent reservation");
                var distant=new Rectangle(30,-180,w,h);
                Assert(((Rectangle)reserve.Invoke(null,new object[]{synthetic,distant,edge,edge,0L})).IsEmpty,"no assumed neighboring display");
                Assert(((Rectangle)reserve.Invoke(null,new object[]{synthetic,adjacent,edge,edge,(long)work.Width*work.Height/4})).IsEmpty,"reservation budget");
            }
            var gate=new LayerRecovery();
            foreach(int h in new[]{0,11,22,0,22})
                Assert(gate.Observe(true,false,(IntPtr)h,false)==LayerRecovery.Decision.Wait,"unstable worker");
            Assert(gate.Observe(true,false,(IntPtr)22,false)==LayerRecovery.Decision.Recreate,"stable pair");
            Assert(gate.Observe(true,false,(IntPtr)22,false)==LayerRecovery.Decision.Stop,"no duplicate");
            Assert(new LayerRecovery().Observe(false,false,(IntPtr)22,false)==LayerRecovery.Decision.Stop,"display change");
            Assert(new LayerRecovery().Observe(true,true,(IntPtr)22,false)==LayerRecovery.Decision.Stop,"conflict");
            Console.WriteLine("PASS production coverage, visibility and recovery policies, 8 scales");
            Console.WriteLine("PASS one-pixel overlap -> initial obstruction, adjacent reservation geometry and budget. Actual foreground not probed.");
        }
        public static int Main() {
            try { Policy(); DesktopTree(); return 0; }
            catch(Exception e) { Console.WriteLine("FAIL "+e.GetType().Name+" "+e.Message); return 1; }
        }
    }
}
