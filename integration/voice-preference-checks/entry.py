"""Test the desktop entry flags, real data path and voice restore in separate processes.
No shell, desktop, registry, user profile, network, audio, startup task or model is opened.
"""
from pathlib import Path
import os
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
DESKTOP = ROOT / "desktop"


def read(file):
    return file.read_text(encoding="utf-8-sig")


def cut(text, begin, end):
    a = text.index(begin)
    return text[a:text.index(end, a)]


def verify():
    launcher = read(ROOT / "launcher-v1/src/Launcher.cs")
    standard = read(ROOT / "Start-Amadeus.cmd")
    assert 'Process.Start(Child(path, "--local --desktop"))' in launcher
    assert 'Amadeus.Desktop.exe" --local --desktop' in standard
    native = read(DESKTOP / "NativeDesktop.cs")
    first = native.index("internal async void StartNative()")
    assert first < native.index("RestoreVoiceChoice();", first) < native.index("EnableSceneAccess();", first)
    assert "StartInteraction();\n                WarmLocalVoice();" in native
    # The legacy startup-report token belongs to the launcher handshake.
    # Read actual playback state only after RestoreVoiceChoice.
    if 'chat=NativeChat voice=muted$' in launcher:
        assert 'chat=NativeChat voice=muted"' in native
    program = read(DESKTOP / "Program.cs")
    login = read(DESKTOP / "Login.cs")
    timeline = read(DESKTOP / "JapaneseTimeline.cs")
    startup = program[:program.index("            bool first;")]
    flags = cut(login, "        const string Prefix", "        [StructLayout")
    route = cut(login, "        internal static bool IsDesktopRequest", "        internal static string Command")
    options = cut(timeline, "        const string VoiceOptionsFile", "        ToolStripMenuItem VoiceMenu")
    source = startup + """
            return ControlWindow.Exercise();
        }
    }
    static class Shell { internal static IntPtr Foreground(){return IntPtr.Zero;} }
    static class DockValidation { internal static int Run(){throw new Exception();} }
    static class Login {
""" + flags + route + """
    }
    static class LocalJapaneseAudio { internal static int Volume=100; }
    sealed partial class ControlWindow {
""" + options + """
        sealed class Sim {
            internal bool SpeechApproved=true,CloudApproved=true;
            internal string ApprovedProvider="minimax",mode="offline",activity="active";
            internal int warms;
            internal void Reset(){}
            internal void Warm(bool load){if(!load)throw new Exception();warms++;}
        }
        readonly Sim gsv=new Sim(),conversation=new Sim(),configuration=new Sim();
        object configOwner=null,backend=null;
        bool closed=false,manual=false,switching=true,service=false,LocalAlive=false;
        bool soundEnabled,useGsv,useMiniVoice,silentVoiceTest;
        string voiceLocale="ja-JP",lastVoiceStatus;
        void CancelForModeChange(){}
        void StopPassiveCue(){}
        void PreferenceNotice(string text){throw new Exception(text);}
        internal static int Exercise(){
            if(!File.Exists(Path.Combine(Program.Root,"entry-fixture")))return 21;
            var host=new ControlWindow();
            host.RestoreVoiceChoice();
            host.conversation.SpeechApproved=!Program.NativeTest;
            host.ApplyVoiceStatus(false,true);
            if(host.gsv.warms!=0)return 22;
            host.switching=false;
            host.LocalAlive=host.service=true;
            host.WarmLocalVoice();
            string choice=!host.soundEnabled?"silent":host.useMiniVoice?"authorized":
                host.useGsv?host.voiceLocale:"debug";
            Console.WriteLine(String.Join("|",choice,LocalJapaneseAudio.Volume.ToString(),
                host.ambientVoiceEnabled?"on":"off",host.gsv.warms.ToString(),
                Program.Native?"native":"preview",Path.GetFileName(Program.Data)));
            switch(Environment.GetEnvironmentVariable("FIXTURE_NEXT")){
                case "ja-JP":host.SelectVoice("ja-JP",true);host.ChangeVoiceOptions(75,false);break;
                case "zh-CN":host.SelectVoice("zh-CN",true);host.ChangeVoiceOptions(50,true);break;
                case "silent":host.SelectVoice("");break;
            }
            return 0;
        }
    }
}
"""
    with tempfile.TemporaryDirectory(dir=HERE) as work:
        temp = Path(work)
        (temp / "entry-fixture").touch()
        generated = temp / "Entry.cs"
        generated.write_text(source, encoding="utf-8")
        root = temp / "desktop/bin"
        root.mkdir(parents=True)
        exe = root / "Probe.exe"
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        env = dict(os.environ, TEMP=work, TMP=work)
        subprocess.run([compiler, "/nologo", "/langversion:5", "/codepage:65001", "/platform:x64",
                        "/r:System.Windows.Forms.dll", "/warn:0", "/out:" + str(exe),
                        generated, DESKTOP / "VoiceStartup.cs"], cwd=work, env=env, timeout=45, check=True)

        def boot(expected, update="", login=False, fixture=False):
            args = ["--login-desktop=" + "A" * 64] if login else ["--local", "--desktop"]
            if fixture:
                args.append("--verify-native")
            result = subprocess.run([exe, *args], cwd=temp / "desktop" if login else temp,
                                    env=dict(env, FIXTURE_NEXT=update), timeout=20, check=True,
                                    creationflags=subprocess.CREATE_NO_WINDOW, capture_output=True)
            observed = result.stdout.decode("ascii").strip().split("|")
            assert observed[:5] == expected.split("|") + ["native"], observed
            assert (observed[5] == ".local") != fixture, observed

        # Explicit mute takes precedence over a simulated retained grant.
        folder = temp / "desktop/.local"
        folder.mkdir()
        (folder / "voice-v1.txt").write_text("silent", encoding="ascii")
        boot("silent|100|on|0", "ja-JP")
        boot("ja-JP|75|off|1")
        boot("ja-JP|75|off|1", "zh-CN", login=True)
        boot("zh-CN|50|on|1", "silent")
        boot("silent|50|on|0", login=True)
        boot("silent|50|on|0", "ja-JP")
        boot("silent|100|on|0", "silent", fixture=True)
        boot("ja-JP|75|off|1")
        assert (folder / "voice-v1.txt").read_text(encoding="ascii") == "ja-JP"
        print("PASS 8 separate startups, default and login flags, real .local path, voice, options, mute and test isolation")


if __name__ == "__main__":
    verify()
