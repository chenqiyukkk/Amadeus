using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class SystemDock : IDisposable
    {
        readonly ShellTaskbar guard=new ShellTaskbar();
        readonly List<DockWindow> bars=new List<DockWindow>();
        readonly Timer pulse=new Timer{Interval=160};
        int scanAt;
        readonly Action<string> dispatch,notice;
        readonly DockCatalog catalog;
        internal Func<bool> Covered {get;set;}
        DockLauncher launcher;
        bool disposed,ended;
        IntPtr foreground;
        int checks;
        internal SystemDock(Control owner,Action<string> command,Action<string> notify) {
            dispatch=command;notice=notify;
            catalog=new DockCatalog(owner,Changed,Program.Data);
            pulse.Tick+=Tick;
        }
        internal bool Active {get{return !ended && guard.Active;}}
        internal string DeclineReason { get { return guard.Reason ?? ""; } }
        internal bool Usable {get{return Active && bars.Count!=0 && bars.All(b=>b.Hit());}}
        internal IntPtr[] Handles {get{return bars.Where(b=>b.IsHandleCreated).Select(b=>b.Handle).ToArray();}}
        internal IntPtr[] LocalHandles {get{
            var list=new List<IntPtr>(Handles);
            foreach(var bar in bars)bar.AddOwned(list);
            if(launcher!=null&&!launcher.IsDisposed&&launcher.IsHandleCreated)list.Add(launcher.Handle);
            return list.ToArray();
        }}
        internal float ScaleFor(Screen s) {
            var bar=bars.FirstOrDefault(b=>b.Monitor.DeviceName==s.DeviceName);
            return bar==null?1:bar.Ratio;
        }
        internal bool Begin() {
            try {
                catalog.Start();
                foreach(var screen in Screen.AllScreens.OrderByDescending(s=>s.Primary)) {
                    var bar=new DockWindow(screen,catalog,dispatch,notice,Launch);
                    bars.Add(bar);bar.OpenDock();
                }
                if(bars.Count==0 || bars.Any(b=>!b.Hit())) {
                    NativeReport.Write("dock declined=preflight");return false;
                }
                if(!guard.TryTakeOver(Handles,bars.Select(b=>b.Pixels).ToArray())) {
                    NativeReport.Write("dock declined="+guard.Reason);return false;
                }
                UpdateVisibility(DockWindows.Foreground);
                pulse.Start();
                return true;
            }catch(Exception ex){NativeReport.Write("dock initialization="+ex.GetType().Name);return false;}
        }
        internal void OpenLauncher() {
            var screen=Screen.FromPoint(Cursor.Position);
            var b=bars.FirstOrDefault(it=>it.Monitor.DeviceName==screen.DeviceName);
            if(b!=null)Launch(b);
        }
        void Launch(DockWindow bar) {
            if(disposed || ended)return;
            if(launcher!=null && !launcher.IsDisposed){launcher.Activate();return;}
            launcher=new DockLauncher(bar.Monitor,bar.Ratio,catalog,bar.LaunchItem);
            launcher.ShowInTaskbar=true;
            launcher.KeyDown+=(s,e)=>{
                if(e.KeyData==(Keys.Control|Keys.Oemcomma)){
                    e.Handled=e.SuppressKeyPress=true;
                    launcher.Close();dispatch("settings");
                }
            };
            launcher.Show();launcher.Activate();
            NativeReport.Write("launchpad opened dpi="+Math.Round(bar.Ratio*96));
        }
        void Changed() {
            if(ended || disposed)return;
            try {
                foreach(var b in bars)b.Changed();
                if(launcher!=null&&!launcher.IsDisposed)launcher.Changed();
            } catch(Exception ex){Fail(ex.GetType().Name);}
        }
        void UpdateVisibility(IntPtr fg) {
                var own=LocalHandles;
                for(int i=0;i<bars.Count;i++){
                    var b=bars[i];
                    bool expose=Program.NativeTest ||
                        ((bars.Count!=1 || Covered==null || !Covered()) &&
                        DesktopVisibility.DockExposed(b.Monitor.Bounds,own));
                    if(!expose && b.Visible)guard.SetDesktopOnly(i,true);
                    bool switched=b.Housekeeping(fg!=foreground,expose);
                    if(expose && switched)guard.SetDesktopOnly(i,false);
                    if(switched)NativeReport.Write("dock desktop visible="+b.Visible+" status="+b.StatusVisible);
                }
        }
        void Tick(object sender,EventArgs e) {
            if(ended || disposed)return;
            try {
                if(!guard.Pulse()){Fail(guard.Reason);return;}
                var screens=Screen.AllScreens;
                if(screens.Length!=bars.Count || bars.Any(b=>!screens.Any(s=>
                    s.Bounds==b.Monitor.Bounds && s.DeviceName==b.Monitor.DeviceName && s.Primary==b.Monitor.Primary) ||
                    Math.Abs(DockWindows.GetDpiForWindow(b.Handle)/96f-b.Ratio)>.02f)) {
                    Fail("displays-changed");return;
                }
                IntPtr fg=DockWindows.Foreground;
                UpdateVisibility(fg);
                bool rescan=fg!=foreground || unchecked(Environment.TickCount-scanAt)>=460;
                foreground=fg;
                if(rescan){catalog.Scan();scanAt=Environment.TickCount;}
                if(checks<64 && (++checks==8 || checks==64)) {
                    NativeReport.Write("dock ready bars="+bars.Count+" apps="+catalog.Items.Count+
                        " visible="+bars.All(b=>b.Visible)+" windowsBar="+ShellTaskbar.WindowsBarVisible()+" guard="+guard.Active+" metrics="+
                        String.Join(",",bars.Select(b=>b.Monitor.Bounds.Width+"x"+b.Monitor.Bounds.Height+
                        "@"+(int)(b.Ratio*100)+" gap="+(b.Monitor.Bounds.Bottom-
                        Screen.FromHandle(b.Handle).WorkingArea.Bottom))));
                }
            }catch(Exception ex){Fail(ex.GetType().Name);}
        }
        void Fail(string reason) {
            if(disposed || ended)return;
            ended=true;pulse.Stop();guard.Release();
            NativeReport.Write("dock fallback="+reason);
            dispatch(reason=="emergency"?"emergency":"failed");
        }
        public void Dispose() {
            if(disposed)return;
            disposed=true;
            pulse.Stop();pulse.Dispose();
            guard.Dispose();
            if(launcher!=null)launcher.Dispose();
            foreach(var bar in bars)bar.Dispose();
            bars.Clear();catalog.Dispose();
            NativeReport.Write("dock released");
        }
    }

    internal sealed partial class DockWindow : Form
    {
        readonly DockCatalog tasks;
        readonly Action<string> command,notify;
        readonly Action<DockWindow> launcher;
        readonly Timer animation=new Timer{Interval=16},hoverTimer=new Timer{Interval=450};
        readonly Screen monitor;
        internal Screen Monitor {get{return monitor;}}
        internal float Ratio {get;private set;}
        internal int Pixels {get{return (int)Math.Ceiling(DockArt.Strip*Ratio);}}
        DockArt.Layout plan;
        Bitmap buffer;
        int hot=-1,down=-1,drag=-1;
        float position=-1,lift;
        Point initial;
        DockItem saved;
        IntPtr initialActive;
        bool deposed,menuVisible,waitLayout;
        List<DockItem> displayed=new List<DockItem>();
        internal DockWindow(Screen screen,DockCatalog items,Action<string> dispatch,Action<string> notice,Action<DockWindow> showApps) {
            monitor=screen;tasks=items;command=dispatch;notify=notice;launcher=showApps;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;
            Text="Amadeus Dock"+(screen.Primary?"":" · "+screen.DeviceName);
            AccessibleName=Text;AccessibleRole=AccessibleRole.ToolBar;
            Cursor=Cursors.Hand;
            animation.Tick+=Step;
            hoverTimer.Tick+=(s,e)=>{hoverTimer.Stop();if(!menuVisible && hot>0 && Item(hot)!=null && Item(hot).Running)Peek(hot);
                else if(!menuVisible && hot>=0)Label(hot);};
            FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;command("restore");}};
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle=(p.ExStyle&~0x40000)|0x08080088;return p;
        }}
        internal void OpenDock() {
            var b=Monitor.Bounds;
            Bounds=new Rectangle(b.Left+b.Width/2-64,b.Bottom-64,128,60);
            Ratio=Math.Max(1,DockWindows.GetDpiForWindow(Handle)/96f);
            Changed();
            Show();
            Raise(true);
            PaintNow();
        }
        internal void AddOwned(List<IntPtr> list) {
            foreach(Control c in new Control[]{peek,currentMenu,systemArea})
                if(c!=null && !c.IsDisposed && c.IsHandleCreated)list.Add(c.Handle);
        }
        internal bool Hit() {
            if(IsDisposed||!Visible||!IsHandleCreated||plan==null)return false;
            foreach(int i in new[]{0,plan.Centers.Length-1}) {
                var box=plan.Centers[i];
                Point p=new Point(plan.Box.Left+(int)(box.X+box.Width/2),plan.Box.Top+(int)(box.Y+box.Height/2));
                if(DockWindows.WindowFromPoint(p)!=Handle) {
                    NativeReport.Write("dock not clickable slot="+i+" geom="+Bounds+" planned="+plan.Box+" point="+p);
                    return false;
                }
            }
            return true;
        }
        void Raise(bool on) {
            if(!DockWindows.SetWindowPos(Handle,on?(IntPtr)(-1):(IntPtr)(1),0,0,0,0,0x13))
                throw new InvalidOperationException("Cannot position Dock");
            deposed=!on;
        }
        internal bool StatusVisible {get{return systemArea!=null&&systemArea.Visible;}}
        internal bool Housekeeping(bool focusChanged,bool expose) {
            bool changed=expose!=Visible || (expose && WindowState==FormWindowState.Minimized);
            if(changed) {
                if(!expose) {
                    if(currentMenu!=null && currentMenu.Visible)currentMenu.Close();
                    menuVisible=false;
                    if(Capture)Capture=false;
                    animation.Stop();Dismiss();hot=down=drag=-1;saved=null;lift=0;position=-1;
                    deposed=true;
                    Hide();
                } else {
                    if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
                    Show();Raise(true);PaintNow();
                }
            }
            if(focusChanged && expose)PaintNow();
            PositionStatus();
            return changed;
        }
        internal void Changed() {
            if(menuVisible||Capture){waitLayout=true;return;}
            waitLayout=false;
            var next=DockArt.Arrange(monitor.Bounds,Ratio,tasks.Items.Count);
            var changed=plan==null || next.Box!=plan.Box || next.Centers.Length!=plan.Centers.Length ||
                !displayed.SequenceEqual(tasks.Items);
            if(changed) {
                Dismiss();hot=down=drag=-1;lift=0;
                plan=next;displayed=tasks.Items.ToList();
                if(buffer!=null)buffer.Dispose();
                buffer=new Bitmap(plan.Box.Width,plan.Box.Height,PixelFormat.Format32bppPArgb);
                Bounds=plan.Box;
            }
            PaintNow();
        }
        bool Overflow {get{return plan.Capacity<displayed.Count;}}
        DockItem Item(int index) {
            return index>0 && index<=plan.Capacity && !(Overflow && index==plan.Capacity)?displayed[index-1]:null;
        }
        void PaintNow() {
            if(IsDisposed || buffer==null || Disposing)return;
            using(var g=Graphics.FromImage(buffer))DockArt.Draw(g,plan,displayed,position,lift,down,Overflow,drag);
            if(!DockArt.Present(Handle,plan.Box.Location,buffer))
                throw new InvalidOperationException("Dock presentation failed");
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;}
            if(m.Msg==0x84 && plan!=null) {
                Point p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
                if(plan.At(p)<0){m.Result=(IntPtr)(-1);return;}
            }
            base.WndProc(ref m);
        }
        void Step(object sender,EventArgs e) {
            float target=hot<0?0:1;
            if(hot>=0)position+=(hot-position)*.32f;
            lift+=(target-lift)*.29f;
            if(Math.Abs(target-lift)<.015f && (hot<0 || Math.Abs(hot-position)<.018f)) {
                lift=target;position=hot;animation.Stop();
            }
            PaintNow();
        }
        void Hover(int index) {
            if(hot==index)return;
            Dismiss();hot=index;
            if(position<0)position=hot;
            if(SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast)animation.Start();
            else {position=index;lift=0;PaintNow();}
            if(hot>=0 && down<0)hoverTimer.Start();
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if(plan==null || menuVisible)return;
            int index=plan.At(e.Location);
            if(down>=0 && saved!=null && DockCatalog.CanPin(saved) && (drag>=0 ||
                Math.Abs(e.X-initial.X)+Math.Abs(e.Y-initial.Y)>Ratio*7)) {
                drag=Math.Max(1,Math.Min(tasks.PinnedCount+1,index<0?down:index));
                PaintNow();return;
            }
            Hover(index);
        }
        protected override void OnMouseLeave(EventArgs e) {
            if(down>=0 || menuVisible)return;
            if(peek!=null && !peek.IsDisposed){linger.Start();return;}
            Hover(-1);
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if(plan==null)return;
            Dismiss();
            down=plan.At(e.Location);
            if(down<0)return;
            saved=Item(down);initial=e.Location;initialActive=DockWindows.Foreground;
            Capture=true;PaintNow();
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            if(down<0)return;
            int index=down,slot=drag;
            DockItem item=saved;
            bool valid=plan.At(e.Location)==index;
            saved=null;down=drag=-1;Capture=false;
            if(waitLayout)Changed();else PaintNow();
            if(slot>=0 && item!=null && e.Button==MouseButtons.Left) {
                if(plan.Glass.Contains(e.Location))tasks.Pin(item,slot-1);
            }else if(valid && (item==null || Item(index)==item)) {
                if(e.Button==MouseButtons.Right)ShowCommands(index);
                else if(e.Button==MouseButtons.Middle && item!=null && item.Running)DockWindows.RequestClose(item.Windows[0]);
                else if(e.Button==MouseButtons.Left)Choose(index);
            }
        }
        protected override void OnMouseCaptureChanged(EventArgs e) {
            if(!Capture && down>=0 && Control.MouseButtons==MouseButtons.None){down=drag=-1;saved=null;PaintNow();}
        }
        void Choose(int i) {
            int n=plan.Centers.Length;
            if(i==0){launcher(this);return;}
            if(i==n-2){command("chat");return;}
            if(i==n-1 || (Overflow && i==plan.Capacity)){ShowCommands(i);return;}
            var a=Item(i);
            if(a==null)return;
            if(!a.Running)LaunchItem(a);
            else if(a.Windows.Count>1)ShowCommands(i);
            else DockWindows.Activate(a.Windows[0],a.Windows[0].Handle==initialActive);
        }
        internal void LaunchItem(DockItem a) {tasks.Launch(a,notify);}
        void Start(string path) {
            try {using(var p=Process.Start(new ProcessStartInfo(path){UseShellExecute=true})){}}
            catch(Exception){notify("未能打开所选应用。");}
        }
        protected override void Dispose(bool disposing) {
            if(disposing) {
                Dismiss();
                linger.Dispose();animation.Dispose();hoverTimer.Dispose();
                if(currentMenu!=null){currentMenu.Dispose();currentMenu=null;}
                if(systemArea!=null){systemArea.Dispose();systemArea=null;}
                if(buffer!=null){buffer.Dispose();buffer=null;}
            }
            base.Dispose(disposing);
        }
    }
}
