#if AMADEUS_PORTABLE
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    // Only the optional, separately installed CPU worker can synthesize new
    // local lines. Never search PATH, a user profile or an existing Python.
    internal static class PortableSpeech
    {
        internal const string Size = "约 1.92 GiB";
        internal const string Installer = "Install-Voice.cmd";
        internal static readonly string Python=Path.Combine(Program.Root,@"voice\python\python.exe");
        internal static readonly string Worker=Path.Combine(Program.Root,@"voice\worker.py");
        internal static bool Installing;
        internal static string InstallLabel {
            get { return Installed ? "红莉栖（A）自由朗读已安装" : Installing ?
                "正在安装自由朗读…" : "安装自由朗读 · "+Size; }
        }
        internal static string MissingNotice {
            get { return Installing ? "语音包正在安装 · 新句暂时仅显示字幕" :
                "新句朗读失败 · 请在「人物与语音」安装自由朗读，或运行 "+Installer; }
        }
        internal static bool LocalFile(string path)
        {
            try {
                return File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return false;
        }
        internal static bool Installed {
            get {
                try {
                    return LocalFile(Worker) && LocalFile(Python) &&
                        (File.GetAttributes(Path.GetDirectoryName(Worker))&FileAttributes.ReparsePoint)==0 &&
                        (File.GetAttributes(Path.GetDirectoryName(Python))&FileAttributes.ReparsePoint)==0;
                } catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                return false;
            }
        }
        internal static void RequireInstalled()
        {
            if(!Installed)throw new FileNotFoundException(Installer);
        }
    }

    internal sealed partial class ControlWindow
    {
        // Only a deliberate settings/menu click reaches this handler. Neither
        // opening the app nor receiving an answer initiates a download.
        async void InstallPortableVoice()
        {
            if(closed || Program.Verify || Program.NativeTest || PortableSpeech.Installing)return;
            if(PortableSpeech.Installed){RefreshPortableVoice();return;}
            var panel=preferences;
            IWin32Window owner=panel!=null && !panel.IsDisposed && panel.Visible ? (IWin32Window)panel : this;
            if(MessageBox.Show(owner,"下载并安装红莉栖（A）自由朗读语音包吗？\r\n\r\n下载量"+
                PortableSpeech.Size+"。程序将运行安装目录中的 "+PortableSpeech.Installer+
                "。安装完成后，新回复可在本机朗读，无需重启。保留当前语言和静音设置。",
                "安装自由朗读",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)!=DialogResult.Yes || closed ||
                PortableSpeech.Installing || PortableSpeech.Installed)return;
            PortableSpeech.Installing=true;
            RefreshPortableVoice();
            try {
                if(Program.Root.StartsWith(@"\\",StringComparison.Ordinal) ||
                    !PortableSpeech.LocalFile(Path.Combine(Program.Root,PortableSpeech.Installer)) ||
                    !PortableSpeech.LocalFile(Path.Combine(Program.Root,"Install-Voice.ps1")))
                    throw new FileNotFoundException();
                // No user-supplied strings enter cmd. Use an explicit local
                // path and the installed application folder as the working dir.
                var info=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe"),
                    Arguments=@"/d /c .\"+PortableSpeech.Installer,
                    WorkingDirectory=Program.Root,UseShellExecute=false
                };
                using(var installer=Process.Start(info)) {
                    if(installer==null)throw new InvalidOperationException();
                    await Task.Run(()=>installer.WaitForExit());
                }
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
              catch(System.ComponentModel.Win32Exception){}catch(System.Security.SecurityException){}
            finally { PortableSpeech.Installing=false; }
            if(closed || IsDisposed)return;
            RefreshPortableVoice();
            if(PortableSpeech.Installed) {
                if(soundEnabled && useGsv && !useMiniVoice) {
                    lastVoiceStatus="自由朗读已安装 · 从下一条回复生效";
                    WarmLocalVoice();
                }
            } else {
                MessageBox.Show(this,"语音包尚未安装。可稍后在程序目录运行 "+PortableSpeech.Installer+
                    "。固定台词和字幕仍可使用。","自由朗读",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        }

        void RefreshPortableVoice()
        {
            if(preferences!=null && !preferences.IsDisposed && !preferences.Welcome &&
                preferences.Page==1 && !preferences.Saving)preferences.Build();
        }
    }
}
#endif
