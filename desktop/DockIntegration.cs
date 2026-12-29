using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // Preferences belong to Amadeus. Explorer alone manages the desktop,
        // application bar, notification area, shortcuts and work area.
        bool explicitPreferences, plainBackdrop;
        void PreferenceNotice(string text) {
            if(!closed && access!=null)access.Notice(text);
        }
        async void ChangeBackdrop() {
            plainBackdrop=!plainBackdrop;
            try {
                Directory.CreateDirectory(Program.Data);
                string path=Path.Combine(Program.Data,"plain-backdrop");
                if(plainBackdrop) {
                    if(!File.Exists(path))using(File.Open(path,FileMode.CreateNew,FileAccess.Write)){}
                } else if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)File.Delete(path);
                if(Player==null || !Player.Ready || !started || selected==null || switching)return;
                if(Player.Paused){PreferenceNotice("回到桌面后将切换背景。");pendingBackdrop=true;return;}
                await ApplyLayout(selected.Bounds,selected.WorkingArea);
            }catch(Exception){PreferenceNotice("本次无法切换背景。");}
        }
        bool pendingBackdrop;
        void OpenCompanionPreferences() {
            if(closed || Program.NativeTest)return;
            if(preferences!=null) {
                explicitPreferences=true;
                if(preferences.WindowState==FormWindowState.Minimized)preferences.WindowState=FormWindowState.Normal;
                preferences.Activate();return;
            }
            if(!started || switching || selected==null) {
                PreferenceNotice("请先在 Amadeus 菜单选择壁纸屏幕或重试。");return;
            }
            var screen=Screen.FromPoint(Cursor.Position);
            float ratio=Math.Max(1,chromeScale);
            var wa=screen.WorkingArea;
            float s=Math.Min(ratio,Math.Min((wa.Width-20)/(float)DesktopSettings.WidthUnits,(wa.Height-16)/(float)DesktopSettings.HeightUnits));
            if(s<.75f){PreferenceNotice("此屏工作区过小，请在更大屏幕上打开设置。");return;}
            int w=(int)Math.Round(DesktopSettings.WidthUnits*s),h=(int)Math.Round(DesktopSettings.HeightUnits*s);
            var box=new Rectangle(wa.Left+(wa.Width-w)/2,wa.Top+(wa.Height-h)/2,w,h);
            SuspendTheme();
            if(nativeChat!=null)nativeChat.Park();
            var p=preferences=new DesktopSettings(box,PreferenceCommand);
            p.ShowInTaskbar=true;
            explicitPreferences=true;p.Tag=presentation;
            PresentConfig(p);p.Show();p.Activate();
            RunConfig(p,"status");
        }
    }
}
