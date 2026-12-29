using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    internal static class NativeReport
    {
        internal static string Digest(Stream stream)
        {
            long offset=stream.Position;
            try {
                using(var hash=System.Security.Cryptography.SHA256.Create())
                    return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
            }
            finally { stream.Position=offset; }
        }
        internal static string Digest(string script)
        {
            using(var bytes=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(script),false))
                return Digest(bytes);
        }
        internal static void Build()
        {
            var exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
            using(var input=File.OpenRead(exe))
                Write("host=desktop-local build="+File.GetLastWriteTimeUtc(exe).ToString("o")+
                    " sha256="+Digest(input)+" chat=NativeChat voice=muted");
            string actions=Path.Combine(Path.GetDirectoryName(exe),"Amadeus.Actions.dll");
            if(File.Exists(actions))using(var input=File.OpenRead(actions))
                Write("actions-file sha256="+Digest(input)+" ui=companion");
        }
        internal static void Write(string message, bool reset = false)
        {
#if VISIBILITY_LAB
            // Never append to the user's currently running wallpaper log.
            GlassPixels.RequirePrivate();
#else
            try {
                string dir = Program.NativeTest ? Program.Output : Path.Combine(Program.Home, ".cache");
                Directory.CreateDirectory(dir);
                using (var file = new StreamWriter(Path.Combine(dir, Program.Experience ? "native-experience.txt" : "native-desktop.txt"), !reset))
                    file.WriteLine(DateTimeOffset.Now.ToString("o") + " " + message);
            }
            catch (IOException) { if (Program.NativeTest) throw; }
            catch (UnauthorizedAccessException) { if (Program.NativeTest) throw; }
#endif
        }
    }

    internal sealed partial class ControlWindow
    {
        string nativeNote = "正在检查桌面";
        bool raised, requireInternal;

        void NativeMenu(ContextMenuStrip menu)
        {
            var note = new ToolStripMenuItem(nativeNote) { Enabled = false };
            var screens = new ToolStripMenuItem("选择壁纸屏幕 / 重试");
            menu.Items.Add(note);
            InteractionMenu(menu);
            AddActionLibrary(menu);
            var studyPath=Path.GetFullPath(Path.Combine(Program.Home, @"..\avatar\offline-stage\index.html"));
            if(File.Exists(studyPath)) {
                menu.Items.Add("离线动画预览…",null,(sender,args)=>{
                    try {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                            FileName=studyPath,UseShellExecute=true,Verb="open"
                        });
                    }
                    catch(System.ComponentModel.Win32Exception) { MessageBox.Show("请用浏览器打开 "+studyPath,"Amadeus"); }
                    catch(InvalidOperationException) { MessageBox.Show("无法打开离线动画预览。","Amadeus"); }
                });
            }
            OfflineMotion.AddChoice(menu);
            menu.Items.Add(screens);
            menu.Opening += (s,e) => {
                note.Text = switching ? "正在连接桌面…" :
                    surface == null ? nativeNote : Description(selected) +
                    (manual ? "  ·  已暂停" : covered ? "  ·  遮挡暂停" : "  ·  桌面层") +
                    (service ? "" : "  ·  本机服务中断");
                screens.Enabled = !switching && !busy;
                foreach (ToolStripItem item in menu.Items) {
                    if (item == note) break;
                    if (!(item is ToolStripSeparator)) item.Enabled = surface != null && !switching;
                }
                var old = screens.DropDownItems.Cast<ToolStripItem>().ToArray();
                screens.DropDownItems.Clear();
                foreach (var entry in old) entry.Dispose();
                foreach (var screen in Screen.AllScreens) {
                    var choice = screen;
                    var id = Login.Target(choice);
                    var item = new ToolStripMenuItem(Description(choice), null,
                        (a,b) => BeginInvoke((Action)(async () => await MountNative(choice,id))));
                    item.Enabled = id != null;
                    item.Checked = surface != null && fingerprint == id;
                    screens.DropDownItems.Add(item);
                }
            };
        }

        // A native tray selection goes straight to the same visual player as
        // a request. It never opens the editor or enters the text parser.
        static ToolStripMenuItem LibraryBranch(string title) {
            var item=new ToolStripMenuItem(title);
            var branch=item.DropDown as ToolStripDropDownMenu;
            if(branch!=null) {
                branch.ShowImageMargin=false;
                branch.ShowCheckMargin=false;
                branch.ShowItemToolTips=true;
                branch.RenderMode=ToolStripRenderMode.System;
            }
            return item;
        }
        void QueueLibrary(string[] plan) {
            if(closed || IsDisposed || Disposing)return;
            BeginInvoke((Action)(async ()=>{
                if(closed || IsDisposed || Disposing || surface==null || switching)return;
                try {
                    // Re-evaluate after the flyout has closed. Window focus can
                    // change while a long menu is open on a second monitor.
                    CheckCoverage();
                    if(covered || manual) {
                        NoticeLibrary("请先显示桌面并恢复播放。");
                        return;
                    }
                    await PlayLibrary(plan);
                } catch(InvalidOperationException){NoticeLibrary("桌面画面正在切换，请稍后再试。");}
                  catch(System.Runtime.InteropServices.COMException){NoticeLibrary("桌面画面正在切换，请稍后再试。");}
            }));
        }
        void FillActionLibrary(ToolStripMenuItem library) {
            while(library.DropDownItems.Count>0) {
                var old=library.DropDownItems[0];
                library.DropDownItems.RemoveAt(0);old.Dispose();
            }
            var all=CompanionGesture.ListActions(null,BasicActor);
            if(!BasicActor)AddGestureBook(library);
            foreach(var section in all.GroupBy(CompanionGesture.Group)) {
                var group=LibraryBranch(section.Key);
                var items=section.ToArray();
                foreach(string key in items) {
                    string id=key;
                    var action=new ToolStripMenuItem(CompanionGesture.Label(id),null,(s,e)=>QueueLibrary(new[]{id}));
                    action.ToolTipText="日语口令　"+CompanionGesture.JapaneseCommand(id);
                    action.AccessibleDescription=action.ToolTipText;
                    group.DropDownItems.Add(action);
                }
                if(items.Length>1) {
                    group.DropDownItems.Add(new ToolStripSeparator());
                    group.DropDownItems.Add("演示整组",null,(s,e)=>QueueLibrary(items));
                }
                library.DropDownItems.Add(group);
            }
            library.DropDownItems.Add(new ToolStripSeparator());
            library.DropDownItems.Add("随机演示三个",null,(s,e)=>QueueLibrary(CompanionRoutine.Sample(3,BasicActor)));
            library.DropDownItems.Add("演示全部 "+all.Length+" 个动作",null,(s,e)=>QueueLibrary(all));
            var again=library.DropDownItems.Add("再来一次",null,(s,e)=>QueueLibrary(lastMenuPlan));
            again.Enabled=libraryStage==Player && lastMenuPlan!=null;
            var stop=library.DropDownItems.Add("停下",null,(s,e)=>QueueLibrary(null));
            stop.Enabled=routineOwner!=null || State.IsGesture(current.action) ||
                (Player!=null && (Player.InStride || Player.RestOffset!=0));
        }
        partial void AddGestureBook(ToolStripMenuItem library);
        void AddActionLibrary(ContextMenuStrip menu) {
            var library=LibraryBranch("动作库");
            library.DropDownItems.Add("…");
            library.DropDownOpening+=(s,e)=>FillActionLibrary(library);
            menu.Items.Add(library);
            menu.Opening+=(s,e)=>{
                if(closed)return;
                if(surface!=null && !switching)CheckCoverage();
                library.Text=manual || covered?"动作库 · 画面暂停":BasicActor?"动作库 · 基础画面":"动作库";
                library.Enabled=surface!=null && LibraryAvailable;
            };
        }

        internal async void StartNative()
        {
            try {
                NativeReport.Write("mode=native verify=" + Program.NativeTest +
                    " displays=" + Screen.AllScreens.Length + " process=" + System.Diagnostics.Process.GetCurrentProcess().Id +
                    " manager=" + Handle, true);
                NativeReport.Build();
                CheckStartupFocus("manager");
                RestoreVoiceChoice();
                EnableSceneAccess();
                CheckStartupFocus("access");
                if (Program.Experience) {
                    var trial=VerifyExperience();
                    // The offscreen acceptance run also plays two real-time
                    // routes, a gesture pair and its interrupted replay.
                    if(await Task.WhenAny(trial,Task.Delay(Program.Record?265000:220000))!=trial)
                        throw new TimeoutException("Isolated desktop verification timed out.");
                    await trial;return;
                }
                if (!Program.NativeTest)
                    NativeReport.Write("tray=created hotkey=" + access.HotKeyAvailable + " managerVisible=" + Visible);
                if (!Program.NativeTest) {
                    plainBackdrop=System.IO.File.Exists(System.IO.Path.Combine(Program.Data,"plain-backdrop"));
                    RestoreCompanion();
                    NativeReport.Write("shell=windows taskbarVisible="+ShellTaskbar.WindowsBarVisible()+
                        " work="+Screen.PrimaryScreen.WorkingArea+" icons=untouched appbar=none");
                }
                poll.Tick += OnTick;
                if (!Program.NativeTest) poll.Start();
                else {
                    poll.Interval = 45000;
                    poll.Tick -= OnTick;
                    poll.Tick += (s,e) => { NativeReport.Write("FAIL time limit"); Close(); };
                    poll.Start();
                }
                // An in-place update can carry the current panel across one
                // normal launcher invocation. Honour explicit login arguments
                // first. Never change auto-start or fall back to a different
                // monitor when the requested display has been disconnected.
                var startupArgs=Program.Args;
                if(!Program.NativeTest && !Login.IsDesktopRequest(startupArgs)) {
                    const string key="AMADEUS_RESTORE_PANEL_ONCE";
                    string mount=Environment.GetEnvironmentVariable(key);
                    if(mount!=null)Environment.SetEnvironmentVariable(key,null);
                    if(mount!=null && System.Text.RegularExpressions.Regex.IsMatch(mount,@"\A--login-desktop=[0-9A-F]{64}\z"))
                        startupArgs=new[]{mount};
                }
                bool requested=Login.IsDesktopRequest(startupArgs);
                var target = requested ? Login.RequestedScreen(startupArgs) :
                    Screen.AllScreens.FirstOrDefault(PanelIdentity.IsInternal);
                if (target == null) {
                    NativeDetach("未确认独立内屏或指定屏幕。请右键托盘图标选择壁纸屏幕。");
                    return;
                }
                await MountNative(target, Login.Target(target), !requested);
            }
            catch (Exception ex) {
                NativeReport.Write("FAIL startup " + (Program.NativeTest ? ex.ToString() : ex.GetType().Name));
                if (!Program.NativeTest && access == null)
                    MessageBox.Show("无法创建壁纸托盘入口，已停止。请检查 desktop\\.cache\\native-desktop.txt。","Amadeus");
                if (!closed) Close();
            }
            finally { if (Program.NativeTest && !IsDisposed) Close(); }
        }

        static bool SameScreen(Screen target, string id)
        {
            return id != null && Screen.AllScreens.Any(s => s.DeviceName == target.DeviceName &&
                s.Bounds == target.Bounds && Login.Target(s) == id);
        }

        void CheckStartupFocus(string stage) {
            IntPtr currentForeground=Shell.Foreground();
            bool ours=Shell.OwnLayer(currentForeground);
            bool same=currentForeground==Program.EntryForeground;
            NativeReport.Write("focus stage="+stage+" sameAsEntry="+same+" owned="+ours+
                " manager="+(currentForeground==Handle)+" managerActivations="+managerActivations);
            if(Program.NativeTest && (managerActivations!=0 || ours || (!Program.Experience && (!same || currentForeground==IntPtr.Zero))))
                throw new InvalidOperationException("Foreground safety check failed at "+stage);
        }

        long nextRecovery;

        // Preserve a parked draft through repeated failures and a manual retry,
        // never reveal it automatically on a different physical display.
        static bool SameCardTarget(string current,string next) {
            return !String.IsNullOrEmpty(current) && current==next;
        }

        // Explorer can replace WorkerW during a normal wallpaper transition.
        // Recreate only our child, after two clean probes on the original display.
        async Task RecoverNative(string cause)
        {
            if (!Program.Native || switching || closed) return;
            Screen target = selected;
            string id = fingerprint, reason = "桌面背景层暂不可用。请从托盘重试。";
            bool internalOnly = requireInternal;
            if (clock.ElapsedMilliseconds < nextRecovery) {
                NativeDetach("桌面反复变化，已停止重连。请在托盘重试。");
                return;
            }
            nextRecovery = clock.ElapsedMilliseconds + 15000;
            switching = true;
            try {
                NativeReport.Write("recover source=" + cause + " oldLayer=" + surfaceId);
                CancelForModeChange();
                StopVoice(true);
                ReleaseNativeLayer(true);
                var gate = new LayerRecovery();
                for (int i = 0; i < LayerRecovery.Samples; ++i) {
                    await Task.Delay(450);
                    if (closed) return;
                    bool original = SameScreen(target,id) && (!internalOnly || PanelIdentity.IsInternal(target)) &&
                        (!Program.NativeTest || Shell.TestSafe());
                    bool style, conflict = false;
                    IntPtr worker = IntPtr.Zero;
                    if (original) Shell.Ready(target.Bounds,out style,out reason,out worker,out conflict);
                    else reason = "原屏幕已改变，未自动切屏。请在托盘重试。";
                    var decision = gate.Observe(original,conflict,worker,busy);
                    if (decision == LayerRecovery.Decision.Stop) break;
                    if (decision == LayerRecovery.Decision.Recreate) {
                        switching = false;
                        await MountNative(target,id,internalOnly,true);
                        return;
                    }
                }
                NativeDetach(reason ?? "桌面背景层不稳定，请在托盘重试。");
            }
            catch (Exception ex) {
                if (!closed) NativeDetach("重连失败，请在托盘重试。" + ex.GetType().Name);
            }
            finally { switching = false; }
        }

        // Explorer can replace the wallpaper worker while the WebView loads.
        // Keep the original layer transparent until its exact order is verified.
        async Task<string> CheckLayerBeforeReveal(Screen target, string id)
        {
            for (;;) {
                string reason;
                if (closed || failed) return "壁纸加载已中止。";
                if (!SameScreen(target,id) || (requireInternal && !PanelIdentity.IsInternal(target)))
                    return "原屏幕已改变，未显示壁纸。";
                if (Program.NativeTest && !Shell.TestSafe()) return "验收前台状态已改变。";
                if (!Shell.MayAttach(out reason)) return reason;
                bool healthy = Shell.Healthy(surfaceId,target.Bounds);
                if (!healthy && raised && Shell.BackgroundInserted(surfaceId))
                    healthy = Shell.RestoreBackground(surfaceId,target.Bounds);
                bool waiting = !healthy && raised && Shell.CanWaitForBackground(surfaceId,target.Bounds);
                var decision = continuity.Observe(surfaceId,clock.ElapsedMilliseconds,healthy,waiting);
                if (decision == LayerContinuity.Decision.Ready) return null;
                if (decision == LayerContinuity.Decision.Recover)
                    return waiting ? "桌面背景层持续变化，未显示壁纸。" : "桌面挂载已失效，未显示壁纸。";
                await Task.Delay(150);
            }
        }

        async Task MountNative(Screen target, string id, bool internalOnly = false, bool recovering = false)
        {
            if (closed || switching || busy || !Program.Native) return;
            string reason = "屏幕已变更，或无法确认其身份。请重新选择。";
            if (!SameScreen(target,id)) {
                if (recovering || surface == null) NativeDetach(reason);
                else { NativeReport.Write("SKIP " + reason); access.Notice(reason); }
                return;
            }
            switching = true;
            string phase = "检查桌面";
            string before = null;
            IntPtr foreground = OrbitForeground();
            try {
                if(Program.NativeTest && !recovering)CheckStartupFocus("mount");
                CancelForModeChange();
                StopVoice(true);
                BeginCardTransfer(fingerprint);
                ReleaseNativeLayer();
                selected = target;
                fingerprint = id;
                requireInternal = internalOnly;
                if (Program.NativeTest && (!PanelIdentity.IsInternal(target) || !Shell.TestSafe())) {
                    NativeDetach("验收仅限单独使用内屏、桌面未处于前台的本机会话。");
                    return;
                }
                if (!Shell.Ready(target.Bounds, out raised, out reason)) { NativeDetach(reason); return; }
                if (!recovering) nextRecovery = 0;
                if (Program.NativeTest && !recovering) {
                    before = NativeWitness.Snapshot(IntPtr.Zero);
                    NativeReport.Write("BEFORE\n" + before + "\n" +
                        NativeWitness.Inspect(Handle,IntPtr.Zero,IntPtr.Zero,target.Bounds,raised,false));
                }
                phase = "启动 WebView2";
                if (Browser == null) Browser = await CoreWebView2Environment.CreateAsync(null,
                    Path.Combine(Program.Home,".cache",Program.NativeTest ? "native-check-profile" : "profile"));
                if (closed) return;
                phase = "挂载背景层";
                if(Program.NativeTest)CheckStartupFocus(recovering?"reattach":"attach");
                if (!SameScreen(target,id) || (requireInternal && !PanelIdentity.IsInternal(target)) ||
                    (Program.NativeTest && !Shell.TestSafe())) {
                    NativeDetach("当前屏幕或前台状态已变更，未挂载。"); return;
                }
                surface = new Surface(target.Bounds);
                if (!Shell.Attach(surface,target.Bounds,out reason)) { NativeDetach(reason); return; }
                surfaceId = surface.Handle;
                NativeReport.Write("attached raised=" + raised + " managedVisible=" + surface.Visible +
                    " target=" + target.Bounds + " alpha=0");
                phase = "载入壁纸";
                demo = false;
                await LoadPlayer();
                if (closed) return;
                if (!Player.Wallpaper || Player.Placeholder || !Player.Ready || failed)
                    throw new InvalidDataException("Wallpaper failed to initialize.");
                phase = "校验物理尺寸";
                if(Player.Animated2D)await ApplyLayout(target.Bounds,target.WorkingArea);
                NativeReport.Write(await WallpaperScaler.Verify(Player,target.Bounds.Size));
                if (closed) return;
                phase = "启动本机对话";
                if (!LocalAlive) await StartLocal(Program.NativeTest ? 0 : 18765);
                if (closed) return;
                phase = "显示背景层";
                if(Program.NativeTest)CheckStartupFocus(recovering?"reveal-again":"reveal");
                reason = await CheckLayerBeforeReveal(target,id);
                if (closed) return;
                if (reason != null) { NativeDetach(reason); return; }
                if (Player.Animated2D) access.SelectPortrait("full");
                started = true;
                switching = false;
                screensChanged = false;
                CheckCoverage();
                RefreshState();
                if (failed || !Shell.Reveal(surfaceId,target.Bounds))
                    throw new InvalidOperationException("Layer changed at reveal.");
                StartInteraction();
                WarmLocalVoice();
                if(!Program.NativeTest)NativeReport.Write("companion taskbarVisible="+ShellTaskbar.WindowsBarVisible()+
                    " work="+target.WorkingArea+" dock="+(dockBar!=null)+" menu="+(menuBar!=null)+" shortcuts="+(shortcuts!=null));
                CommitCardTransfer(id);
                NativeReport.Write("revealed alpha=255 covered=" + covered + " service=" + service +
                    " animated2D=" + Player.Animated2D + " preview=" + previewWall + " layer=" + surfaceId +
                    " servicePid=" + ServiceId + " foregroundUnchanged=" + (foreground == OrbitForeground()));
                if (recovering) NativeReport.Write("recovered same display");
                if (Program.NativeTest && !recovering) {
                    phase = "验证桌面";
                    await VerifyNative(before,foreground);
                }
            }
            catch (Exception ex) {
                NativeReport.Write("FAIL " + phase + " " + (Program.NativeTest ? ex.ToString() : ex.GetType().Name));
                if (!closed) NativeDetach(phase + "失败，已撤下壁纸。" + ex.GetType().Name);
            }
            finally { switching = false; }
        }

        void ReleaseNativeLayer(bool retainCard=false)
        {
            CloseInteraction(retainCard);
            if (surfaceId != IntPtr.Zero) Shell.ShowLayer(surfaceId,false);
            if (prompt != null) { prompt.Dispose(); prompt = null; }
            if (Player != null) { Player.Dispose(); Player = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            rejectedOrbitLayer=null;
            surfaceId = IntPtr.Zero;
            started = failed = covered = wasPaused = false;
            current = new State("idle");
            idleAt = 0;
        }

        void NativeDetach(string note)
        {
            switching = true;
            CancelForModeChange();
            StopVoice(true);
            ReleaseNativeLayer(!closed && !String.IsNullOrEmpty(fingerprint));
            StopService();
            service = false;
            switching = false;
            nativeNote = note;
            NativeReport.Write("detached " + note);
            if (access != null && !Program.NativeTest) access.Notice(note);
        }
    }
}
