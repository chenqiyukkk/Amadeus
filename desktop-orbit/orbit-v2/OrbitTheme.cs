using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    // One instance per native host, STA UI thread. Only the native menu opts in.
    // No public open-by-id, web message, serialization or command execution API.
    internal sealed partial class OrbitTheme : IDisposable
    {
        readonly Func<bool> permitted;
        readonly Action<double,double> gaze;
        readonly Action<string> notice;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
        readonly Dictionary<int,OrbitWindow> tiles = new Dictionary<int,OrbitWindow>();
        readonly object gate = new object();
        ShellCatalog catalog, ready;
        WallpaperLease lease;
        OrbitMotion motion;
        OrbitWindow bar, plate;
        IntPtr pointer, wallpaper;
        Rectangle monitor, work, actor, chat;
        float scale;
        int sizeDip = 68, seconds = 120, part = -1, downPart = -1, looking = -1, epoch;
        long observed, loaded, started;
        bool powerSave, loading, completed, disposed, painting, stopping, paused;

        internal bool Enabled { get; private set; }
        internal bool Active { get { return lease != null; } }
        internal bool Healthy { get { return Active && lease.Healthy; } }
        internal bool ContainsWindow(IntPtr h) { return Active && lease.ContainsWindow(h); }
        internal IntPtr[] Handles
        {
            get
            {
                var result = new List<IntPtr>();
                foreach (var tile in tiles.Values) if (tile.Shown) result.Add(tile.Handle);
                if (bar != null && bar.Shown) result.Add(bar.Handle);
                if (plate != null && plate.Shown) result.Add(plate.Handle);
                return result.ToArray();
            }
        }

        internal OrbitTheme(Func<bool> allowed, Action<double,double> look, Action<string> message)
        {
            if (allowed == null || look == null || message == null) throw new ArgumentNullException();
            permitted = allowed;
            gaze = look;
            notice = message;
            animation.Interval = 32;
            animation.Tick += Tick;
        }

        internal void Configure(int iconDip, int secondsPerTurn)
        {
            if (iconDip < 64 || iconDip > 72 || secondsPerTurn < 90 || secondsPerTurn > 150)
                throw new ArgumentOutOfRangeException();
            if (sizeDip == iconDip && seconds == secondsPerTurn) return;
            sizeDip = iconDip;
            seconds = secondsPerTurn;
            Refresh();
        }

        internal void EnableFromMenu()
        {
            if (!disposed && !Enabled) Enabled = true;
        }

        internal void Disable()
        {
            Enabled = paused = false;
            Refresh();
        }

        internal void Refresh()
        {
            Suspend();
            lock (gate)
            {
                ++epoch;
                completed = false;
                if (ready != null) ready.Dispose();
                ready = null;
            }
            if (catalog != null) catalog.Dispose();
            catalog = null;
            motion = null;
        }

        internal void Suspend()
        {
            if (stopping) return;
            stopping = true;
            animation.Stop();
            try
            {
                if (motion != null) motion.ClearInput(clock.ElapsedMilliseconds);
                foreach (var tile in tiles.Values) tile.Dispose();
                tiles.Clear();
                if (plate != null) plate.Dispose();
                if (bar != null) bar.Dispose();
                plate = bar = null;
                OrbitWindow.ReleasePointer(pointer);
                pointer = IntPtr.Zero;
                part = downPart = -1;
            }
            finally
            {
                var previous = lease;
                lease = null;
                if (previous != null) previous.Dispose();
                stopping = false;
                Look(-1,Rectangle.Empty);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Disable();
            animation.Dispose();
        }

        void Fail(string text)
        {
            Disable();
            if (!disposed) notice(text);
        }

        // At most one worker can be inside a Shell provider. The UI polls its
        // result rather than posting a callback to a potentially retired window.
        bool Load(int pixels, long now)
        {
            if (catalog != null) return true;
            lock (gate)
            {
                if (completed)
                {
                    catalog = ready;
                    ready = null;
                    completed = false;
                    loaded = now;
                    if (catalog == null || catalog.Items.Count == 0)
                        throw new InvalidOperationException();
                    return true;
                }
                if (loading)
                {
                    if (now - started > 12000) throw new TimeoutException();
                    return false;
                }
                int token = epoch;
                var worker = new Thread(new ThreadStart(delegate {
                    ShellCatalog data = null;
                    try { data = ShellCatalog.Read(pixels,()=>{ lock(gate) return token==epoch; }); }
                    catch (Exception) { }
                    lock (gate)
                    {
                        loading = false;
                        if (token == epoch) { ready = data; completed = true; }
                        else if (data != null) data.Dispose();
                    }
                }));
                worker.IsBackground = true;
                worker.SetApartmentState(ApartmentState.STA);
                started = now;
                worker.Start();
                loading = true;
                return false;
            }
        }

        // Host exposure, power and app state come through the existing chrome
        // poll. Missing heartbeats revoke the layer even when rotation is paused.
        internal void Update(IntPtr surface, Rectangle screen, Rectangle interior, Rectangle portrait,
            Rectangle card, float dpiScale, bool exposed, bool savingPower)
        {
            if (disposed || !Enabled || stopping) return;
            try
            {
                if (!exposed || surface == IntPtr.Zero || !permitted() || !OrbitWindow.DesktopOrHost() ||
                    !screen.Contains(interior) ||
                    !interior.Contains(portrait) || portrait.Width<=0 || portrait.Height<=0 ||
                    !(dpiScale>=.5f && dpiScale<=8)) { Suspend(); return; }
                long now = clock.ElapsedMilliseconds;
                observed = now;
                if (wallpaper != surface || monitor != screen || dpiScale != scale)
                {
                    Refresh();
                    monitor = screen;
                    wallpaper = surface;
                    scale = dpiScale;
                }
                if (work!=interior || actor!=portrait || chat!=card)
                {
                    Suspend();
                    motion = null;
                    work=interior; actor=portrait; chat=card;
                }
                if (Active && !Healthy) { Fail("壁纸层发生变化，已退出环绕。"); return; }
                if (Active && !lease.SelectionClear()) { Fail("请先在原桌面处理已选项目，再开启环绕。"); return; }
                if (Active && !ControlsIntact()) { Suspend(); return; }
                if (!Active && catalog!=null && now-loaded>30000) Refresh();
                if (!Load(Math.Min(512,(int)Math.Ceiling(sizeDip*scale)),now)) return;
                if (motion==null)
                {
                    int count = catalog.Items.Count;
                    var layout=OrbitLayout.Create(work,actor,chat,scale,sizeDip,count);
                    if (layout==null) { Fail("空间不足，已保留 Windows 原桌面。"); return; }
                    motion=new OrbitMotion(layout,count,seconds,now);
                }
                powerSave=savingPower;
                motion.Paused=paused || powerSave;
                if (!Active)
                {
                    if (!permitted() || !OrbitWindow.DesktopOrHost()) return;
                    lease=WallpaperLease.TryAcquire(surface,screen);
                    if (lease==null) { Fail("请先取消桌面选择并确认内屏无遮挡。已保留 Windows 原桌面。"); return; }
                    CreateWindows();
                    Paint(now);
                    if (!ControlsIntact()) { Fail("图标控件位置异常，已退出环绕。"); return; }
                    animation.Start();
                }
                animation.Interval=powerSave ? 100 : 32;
            }
            catch (Exception) { Fail("本次桌面读取或布置未完成，已退出环绕。"); }
        }

        void CreateWindows()
        {
            pointer=OrbitWindow.CreatePointer(scale);
            bar=new OrbitWindow(OrbitMotion.Controls,pointer,Receive);
            plate=new OrbitWindow(OrbitMotion.None,IntPtr.Zero,null);
        }

        bool ControlsIntact()
        {
            if (bar==null || !bar.Intact()) return false;
            foreach (var tile in tiles.Values) if (!tile.Intact()) return false;
            return true;
        }

        void Tick(object sender,EventArgs e)
        {
            if (stopping || !Active || painting) return;
            try
            {
                long now = clock.ElapsedMilliseconds;
                if (now-observed>380) { Suspend(); return; }
                if (motion.Busy) return;
                OrbitWindow hot;
                if (motion.Hover!=OrbitMotion.None)
                {
                    hot = motion.Hover==OrbitMotion.Controls ? bar :
                        tiles.ContainsKey(motion.Hover) ? tiles[motion.Hover] : null;
                    if (hot==null || !hot.UnderPointer()) Leave(motion.Hover,now);
                }
                Paint(now);
            }
            catch (Exception) { Fail("图标层不可用，已退出环绕。"); }
        }

        void Look(int index, Rectangle box)
        {
            if (looking==index) return;
            looking=index;
            if (index<0) gaze(double.NaN,double.NaN);
            else gaze((box.Left+box.Width*.5-monitor.Left)/monitor.Width,
                      (box.Top+box.Height*.5-monitor.Top)/monitor.Height);
        }

        void Paint(long now)
        {
            if (painting || stopping) return;
            painting=true;
            try
            {
                motion.Advance(now,powerSave);
                OrbitSlot[] slots=motion.Slots();
                var stale=new List<int>(tiles.Keys);
                foreach (var slot in slots) stale.Remove(slot.Index);
                foreach (int index in stale)
                {
                    tiles[index].Dispose();
                    tiles.Remove(index);
                }
                int target=motion.Attention;
                Rectangle focus=Rectangle.Empty;
                foreach (var slot in slots)
                {
                    int i=slot.Index;
                    OrbitWindow tile;
                    if (!tiles.TryGetValue(i,out tile)) tiles.Add(i,tile=new OrbitWindow(i,pointer,Receive));
                    byte alpha=(byte)Math.Max(1,Math.Round(255*slot.Opacity));
                    bool down=motion.Pressed==i;
                    int glow=(int)Math.Round(motion.Heat(i)*16);
                    tile.Interactive=alpha>=190;
                    tile.Present(slot.Bounds,alpha+"-"+glow+"-"+down,
                        ()=>OrbitVisual.Tile(catalog.Items[i],slot.Bounds.Width,glow/16.0,down),alpha);
                    if (i==target) focus=slot.Bounds;
                }
                var pager=motion.Layout.Pager;
                bar.Interactive=true;
                bar.Present(pager,OrbitVisual.Counter(motion)+"-"+part+"-"+motion.Paused+"-"+(motion.Focus>=0),
                    ()=>OrbitVisual.Bar(motion,part),255);
                if (motion.ReadyToLook(now) && !focus.IsEmpty)
                {
                    string text=catalog.Items[target].Label;
                    var area=OrbitVisual.Caption(work,actor,chat,pager,slots,target,scale,text);
                    if (!area.IsEmpty)
                    {
                        byte fade=(byte)Math.Max(1,Math.Round(255*motion.Heat(target)));
                        plate.Present(area,target+"-"+fade,()=>OrbitVisual.Nameplate(area.Size,text),fade);
                    }
                    else plate.Hide();
                    Look(target,focus);
                }
                else { plate.Hide(); Look(-1,Rectangle.Empty); }
            }
            finally { painting=false; }
        }

        void Leave(int index,long now)
        {
            if (index==OrbitMotion.Controls) part=downPart=-1;
            motion.Leave(index,now);
        }

        void Receive(OrbitWindow tile,int message,Point p,bool hardware)
        {
            if (stopping || !Active || disposed || motion==null || motion.Busy) return;
            try
            {
                long now=clock.ElapsedMilliseconds;
                int index=tile.Index;
                if (message==0x2a3) { Leave(index,now); return; }
                if (now-observed>380 || !Current(tile)) { motion.CancelPress(); return; }
                motion.Enter(index,now);
                if (tile==bar) part=OrbitVisual.Part(tile.Box,p);
                if (message==0x200) return;
                bool trusted=hardware && ((tile==bar && part==4) || Authorized(tile));
                if (message==0x201)
                {
                    motion.Down(index,tile.Box,p,trusted,now);
                    downPart=part;
                }
                else if (message==0x202 && motion.Up(index,tile.Box,p,trusted,now,SystemInformation.DragSize))
                {
                    if (tile==bar)
                    {
                        if (part!=downPart) return;
                        if (part==4) { Disable(); return; }
                        if (part==0 || part==2) motion.Step(part==0 ? -1 : 1,now);
                        else if (part==1) Refresh();
                        else if (part==3)
                        {
                            paused=motion.Focus<0 && !paused;
                            motion.Select(-1,now);
                            motion.Paused=paused || powerSave;
                        }
                    }
                    else OpenFromClick(tile);
                }
            }
            catch (Exception) { Fail("无法核实本次操作，已退出环绕。"); }
        }

        bool Current(OrbitWindow tile)
        {
            OrbitWindow actual;
            return tile==bar || (tiles.TryGetValue(tile.Index,out actual) && actual==tile);
        }

        bool Authorized(OrbitWindow tile)
        {
            return Enabled && !disposed && Healthy && permitted() && Current(tile) &&
                clock.ElapsedMilliseconds-observed<=380 && tile.UnderPointer() &&
                OrbitWindow.DesktopOrHost();
        }

        void OpenFromClick(OrbitWindow tile)
        {
            // COM may pump messages. Never carry authorization to a replacement
            // view, a different tile, a moved pointer, or an expired host poll.
            var source=catalog;
            var state=motion;
            var grant=lease;
            long at=clock.ElapsedMilliseconds;
            state.Busy=true;
            try
            {
                string id=source.Items[tile.Index].Id;
                bool sent=source.Open(id,tile.Handle,()=>source==catalog && state==motion && grant==lease &&
                    clock.ElapsedMilliseconds-at<1800 && Authorized(tile));
                if (!sent && Enabled && source==catalog)
                    notice("无法核对或打开该项目。请刷新图标，或切回原桌面。");
            }
            finally { state.Busy=false; }
        }
    }
}
