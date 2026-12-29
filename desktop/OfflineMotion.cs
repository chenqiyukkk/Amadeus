using System;
using System.IO;
using System.Windows.Forms;
using Amadeus.Media;

namespace Amadeus
{
    // Use the ensemble for new sessions. Keep the reviewed 2D actor as a
    // deliberate fallback without patching a running wallpaper in place.
    internal static class OfflineMotion
    {
        static string Choice { get { return Path.Combine(Program.Data,"motion-v2.txt"); } }
        static bool Redirected(string path) { return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0; }
        // Opt in only on the hidden, isolated desktop experience fixture. Plain
        // verification must still exercise the original artwork if v2 is absent.
        internal static bool CheckFull {
            get {
                if(!Program.Native || !Program.Verify || !Program.NativeTest)return false;
                var args=Environment.GetCommandLineArgs();
                return Array.IndexOf(args,"--experience")>=0 && Array.IndexOf(args,"--ensemble-experience")>=0;
            }
        }
        internal static FrameVault Open()
        {
            if(!Program.Native||!FrameVault.Selected(Program.Data))return null;
            if((Program.Verify||Program.NativeTest) && !CheckFull)return null;
            return FrameVault.Open(Program.Root);
        }
        internal static void Save(bool value)
        {
            Directory.CreateDirectory(Program.Data);
            if(Redirected(Program.Data)||(File.Exists(Choice)&&Redirected(Choice)))throw new IOException();
            var temp=Choice+"."+Guid.NewGuid().ToString("N")+".tmp";
            bool created=false;
            try {
                using(var f=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;
                    var bytes=System.Text.Encoding.ASCII.GetBytes(value?"ensemble":"original");
                    f.Write(bytes,0,bytes.Length);
                    f.Flush(true);
                }
                if(File.Exists(Choice))File.Replace(temp,Choice,null);else File.Move(temp,Choice);
                created=false;
            } finally {if(created)File.Delete(temp);}
        }
        internal static void AddChoice(ContextMenuStrip menu)
        {
            if(!Program.Native||Program.Verify||Program.NativeTest)return;
            var sub=new ToolStripMenuItem("人物画面（下次启动生效）");
            var latest=new ToolStripMenuItem("三渲二 · 完整动作库");
            var original=new ToolStripMenuItem("原二维 · 兼容模式");
            sub.DropDownItems.Add(latest);sub.DropDownItems.Add(original);
            menu.Items.Add(sub);
            Action update=delegate{
                latest.Checked=FrameVault.Selected(Program.Data);original.Checked=!latest.Checked;
            };
            sub.DropDownOpening+=(s,e)=>update();
            Action<bool> choose=next=>{
                try {
                    if(next)using(var f=FrameVault.Open(Program.Root))if(f==null){
                        MessageBox.Show("动画包缺失或版本不符，保留当前选择。","Amadeus");return;
                    }
                    Save(next);update();
                } catch(IOException){MessageBox.Show("动画偏好保存失败，保留原设置。","Amadeus");}
                catch(UnauthorizedAccessException){MessageBox.Show("无法写入动画偏好。","Amadeus");}
            };
            latest.Click+=(s,e)=>choose(true);original.Click+=(s,e)=>choose(false);
        }
    }
}
