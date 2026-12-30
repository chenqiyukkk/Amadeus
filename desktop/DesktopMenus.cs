using System;
using System.Drawing;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        void ToggleChrome() {
            if(!Program.NativeTest)return;
            chromeEnabled=!chromeEnabled;
            presentation.Hidden(chromeEnabled);
            repairAfter=requestedLayoutRetry=0;
            if(!chromeEnabled) {
                ClosePreferences();
                if(shortcuts!=null)shortcuts.Clear();
                if(menuBar!=null)menuBar.Hide();
                if(dockBar!=null)dockBar.Hide();
                if(foldedEntry!=null)foldedEntry.Place(Rectangle.Empty,"");
                if(invite!=null)invite.Hide();
                settingsUntil=0;
            }
            if(started && Player!=null)StartChrome();
            if(!Program.NativeTest)PollChrome();
        }

        DesktopMenuStyle.Page ChromePage(string key, bool back)
        {
            if(key=="clock")return DesktopMenuStyle.Calendar(DateTime.Today);
            if(key=="dashboard")key="settings";
            bool ready=!manual&&!switching;
            bool editable=ready&&!busy;
            bool cards=chromeWork.Height/Math.Max(1,chromeScale)<480;
            string side=actorPosition=="left"?"靠左":actorPosition=="right"?"靠右":"居中";
            string audio=!soundEnabled ? "静音" : (useGsv?"A · ":"Windows · ")+(voiceLocale=="ja-JP"?"日语":"普通话");
            string memory=!optedIn?"关闭":LocalAlive&&backend.Memory&&!inhibitMemory?"开启":"记录已停";
            DesktopMenuStyle.Page page;
            if(key=="settings") {
                page=DesktopMenuStyle.Dashboard(cards,manual,chromeEnabled,allowInvite,
                    LiveMode,actorPercent+"% · "+side,audio,memory,
                    (selected==null?chromeWork.Width:selected.Bounds.Width)+" × "+
                    (selected==null?chromeWork.Height:selected.Bounds.Height),back);
                page.Bind("history",()=>BeginInvoke((Action)(()=>ShowNativeChat())),ready);
                page.Bind("status",()=>BeginInvoke((Action)(()=>ShowNativeChat(true))),ready);
                page.Bind("hover",ToggleActorInput);
                page.Bind("pause",ToggleScenePause);
                page.Bind("chrome",()=>BeginInvoke((Action)ToggleChrome));
                page.Bind("quit",()=>BeginInvoke((Action)Close));
                page.Link("layout",editable);
                page.Link("voice",ready);
                page.Link("icons",editable&&shortcuts!=null);
                page.Link("screens",!busy&&!switching);
                page.Link("memory",!busy&&!switching);
            } else if(key=="voice") {
                page=DesktopMenuStyle.Voices(back,soundEnabled,useGsv,voiceLocale,lastVoiceStatus);
                page.Bind("ja",()=>SelectVoice("ja-JP",true),ready);
                page.Bind("zh",()=>SelectVoice("zh-CN",true),ready);
                page.Bind("silent",()=>SelectVoice("",false),ready);
#if AMADEUS_PORTABLE
                page.Bind("voice-install",InstallPortableVoice,ready && !PortableSpeech.Installed && !PortableSpeech.Installing);
#else
                page.Bind("testJa",()=>SelectVoice("ja-JP",false),ready);
                page.Bind("testZh",()=>SelectVoice("zh-CN",false),ready);
#endif
            } else if(key=="layout") {
                page=DesktopMenuStyle.Composition(back,actorPercent,actorPosition);
                foreach(int n in new[]{58,72,80}) {
                    int amount=n;
                    page.Bind(n.ToString(),()=>SetComposition(amount,actorPosition),editable);
                }
                foreach(string name in new[]{"left","center","right"}) {
                    string value=name;
                    page.Bind(name,()=>SetComposition(actorPercent,value),editable);
                }
            } else if(key=="icons") {
                page=new DesktopMenuStyle.Page("桌面图标",224,back);
                page.Card("ring","全部环绕","缓潮 · 悬停即停",0,0);
                page.Card("original","Windows 原桌面","原生图标与框选",1,0);
                page.Card("icons","只选快捷方式","从本机桌面选取",0,1);
                page.Card("clear","清空选择","保留原文件",1,1);
                page.Note(186,OrbitEnabled?(RingRaised?"图标正在环绕。":"环绕已启用，返回桌面后恢复。"):"原有图标的位置与文件保持不变。");
                page.Bind("ring",()=>BeginInvoke((Action)RequestRing),editable&&!OrbitEnabled);
                page.Bind("original",ReturnToExplorer,OrbitEnabled);
                page.Bind("icons",()=>BeginInvoke((Action)(()=>{
                    if(Program.NativeTest||closed||shortcuts==null||switching||busy||manual)return;
                    shortcuts.Choose(dockBar!=null&&dockBar.Visible?(IWin32Window)dockBar:menuBar);
                })),editable&&shortcuts!=null&&!OrbitEnabled);
                page.Bind("clear",()=>{if(shortcuts!=null)shortcuts.Clear();},editable&&shortcuts!=null&&!OrbitEnabled);
            } else if(key=="consent") {
                page=new DesktopMenuStyle.Page("允许本次使用桌面图标？",230,false);
                page.Note(60,"读取桌面项目的名称和图标。点击图标会打开原件。");
                page.Note(89,"仅单内屏。环绕暂时遮住原图标，位置保持不变。");
                page.Note(118,"点「原桌面」恢复右键和框选。退出时自动恢复。");
                page.Add("cancel","保留原桌面",14,160,164,44);
                page.Add("accept","本次允许环绕",188,160,164,44);
                page.Bind("cancel",ReturnToExplorer);
                page.Bind("accept",()=>BeginInvoke((Action)AcceptRing),editable&&!OrbitEnabled);
            } else if(key=="memory") {
                page=new DesktopMenuStyle.Page("本地记忆",164,back);
                page.Card("memory",optedIn?"关闭记录":"开启记录","记录与召回",0,0);
                page.Card("history","管理记录","检查、更正与删除",1,0);
                page.Note(126,"当前状态  ·  "+memory);
                // Reuse the existing consent prompt and review flow unchanged.
                var source=new ToolStripMenuItem();
                page.Owner=source;
                AddMemoryItems(source.DropDownItems);
                page.Bind("memory",source.DropDownItems[0].PerformClick,!busy&&!switching);
                page.Bind("history",source.DropDownItems[1].PerformClick,!busy&&!switching);
            } else if(key=="screens") {
                if(Program.NativeTest) {
                    page=DesktopMenuStyle.Displays(back,1);
                    page.Display(0,"屏幕 1","1920 × 1080",true,()=>{},true);
                } else {
                    var available=Screen.AllScreens;
                    page=DesktopMenuStyle.Displays(back,available.Length);
                    for(int i=0;i<available.Length;++i) {
                        var target=available[i];
                        string id=Login.Target(target);
                        string label="屏幕 "+target.DeviceName.Replace(@"\\.\DISPLAY","")+(target.Primary?" · 主屏":"");
                        page.Display(i,label,target.Bounds.Width+" × "+target.Bounds.Height,id!=null&&id==fingerprint,
                            ()=>BeginInvoke((Action)(async ()=>await MountNative(target,id))),id!=null&&!busy&&!switching);
                    }
                }
            } else throw new ArgumentOutOfRangeException("key");
            return page;
        }

        static bool OverBar(DesktopBar bar,Point point)
        {
            if(bar==null || bar.IsDisposed || !bar.Visible || !bar.Bounds.Contains(point))return false;
            return bar.Region==null || bar.Region.IsVisible(point.X-bar.Left,point.Y-bar.Top);
        }

        void DesktopCommand(string key)
        {
            if(closed || !Program.Native || !started || switching || !Scene || covered || Player==null ||
                (key!="settings"&&!chromeVisible))return;
            if(key=="pause"){ToggleScenePause();return;}
            if(key=="orbit-mode"){RequestRing();return;}
            if(key=="chat"||key=="history"||key=="status"){
                if(!manual)ShowNativeChat(key=="status");
                return;
            }
            if(key=="settings"&&(!Program.NativeTest||Program.Experience)){ShowPreferences();return;}
            OpenQuickPanel(key);
        }

        internal void OpenQuickPanel(string section)
        {
            if(closed||switching||!Program.Native||!started||!Scene||Player==null)return;
            if(!Program.NativeTest && section!="layout" && section!="screens" && section!="memory" && section!="voice")return;
            if(!Program.NativeTest)NativeReport.Write("quick panel="+section+" covered="+covered);
            string key=section;
            if(key!="clock"&&key!="dashboard"&&key!="voice"&&key!="layout"&&key!="icons"&&key!="screens"&&key!="settings"&&key!="memory"&&key!="consent")return;
            SuspendTheme();
            if(Program.NativeTest) {
                using(var sample=ChromePage(key,true))
                    NativeAssert(sample.Valid(),"desktop "+key+" panel populated");
                return;
            }

            // Recheck the selected display. A stale cursor position on a different
            // monitor must never move a wallpaper command there.
            Rectangle area=Rectangle.Empty;
            foreach(var screen in Screen.AllScreens)
                if(screen.DeviceName==selected.DeviceName && screen.Bounds==selected.Bounds)area=screen.WorkingArea;
            if(area.Width<180||area.Height<180)return;
            float dpi=Math.Max(1f,GetDpiForWindow(Player.View.Handle)/96f);
            Point point=Cursor.Position;
            bool below=OverBar(menuBar,point),above=OverBar(dockBar,point);
            if(above)point.Y=dockBar.Top;
            else if(below)point.Y=menuBar.Bottom;
            else if(!area.Contains(point))point=new Point(area.Right-(int)(26*dpi),area.Top+(int)(30*dpi));
            else above=point.Y>area.Top+area.Height/2;
            if(desktopMenu!=null){desktopMenu.Close();desktopMenu.Dispose();desktopMenu=null;}
            var strip=new DesktopMenuStyle(area,dpi,point,above,ChromePage,
                ()=>BeginInvoke((Action)(()=>{if(!closed&&!switching)ShowPreferences();})));
            desktopMenu=strip;
            strip.Closed+=(s,e)=>{
                if(!closed && IsHandleCreated)BeginInvoke((Action)(()=>{
                    if(desktopMenu==strip){desktopMenu=null;strip.Dispose();}
                }));
            };
            strip.OpenPage(key);
            NativeReport.Write("quick visible="+strip.Visible+" page="+key);
        }

        internal static string VerifyMenuStyle()
        {
            return DesktopMenuStyle.Verify(Program.NativeTest ? Program.Output : null);
        }
    }
}
