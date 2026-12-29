using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
using System.Diagnostics;

namespace Amadeus {
    static class Program {
        internal static string Root=Directory.GetCurrentDirectory(), Data=Path.Combine(Root,"prefs");
        internal static bool Native=true, Local=true, Verify=false, NativeTest=false, WallCheck=false;
    }
    sealed partial class ControlWindow {
        sealed class Session {
            internal bool SpeechApproved=true,CloudApproved=true;
            internal string ApprovedProvider="minimax",mode="offline",activity="active";
        }
        readonly GsvPipe gsv=new GsvPipe();
        readonly Session conversation=new Session(), configuration=new Session();
        object configOwner=null,backend=null;
        bool closed=false,manual=false,switching=false,service=false,LocalAlive=false;
        bool soundEnabled,useGsv,useMiniVoice,silentVoiceTest;
        string voiceLocale="ja-JP",lastVoiceStatus="未播放";
        int asideStops;
        void CancelForModeChange(){}
        void PreferenceNotice(string text){throw new Exception(text);}
        void StopPassiveCue(){asideStops++;}
        static void Require(bool ok,string why){if(!ok)throw new Exception(why);}
        sealed class Tray:ContextMenuStrip {
            internal void OpeningTest(){OnOpening(new System.ComponentModel.CancelEventArgs());}
        }
        static void Wait(Func<bool> test, string why){
            var watch=Stopwatch.StartNew();
            while(true){
                long start=watch.ElapsedMilliseconds;
                bool reached=test();
                long after=watch.ElapsedMilliseconds;
                if(after-start>150) Step("probe " + why + " took " + (after-start) + " ms");
                Require(after-start<1500,"tray callback blocked the UI");
                if(reached)return;
                if(after>6000)throw new Exception(why);
                Application.DoEvents();
                long done=watch.ElapsedMilliseconds;
                if(done-after>150) Step("UI pump " + why + " took " + (done-after) + " ms");
                Require(done-after<1500,"menu event blocked the UI");
                Thread.Sleep(23);
            }
        }
        static void Open(ToolStripMenuItem root) {
            var method=typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow",BindingFlags.Instance|BindingFlags.NonPublic);
            method.Invoke(root,new object[]{EventArgs.Empty});
        }
        static ToolStripMenuItem Get(ToolStripMenuItem root,string name){
            var entries=root.DropDownItems.Find(name,true);
            Require(entries.Length==1,"missing menu control "+name);
            return (ToolStripMenuItem)entries[0];
        }
        static void CheckGain(short expected){
            byte[] data=new byte[]{0,64,0,192,0,0};
            using(var output=new LocalJapaneseAudio(data,48000)){
                var p=typeof(LocalJapaneseAudio).GetField("samples",BindingFlags.Instance|BindingFlags.NonPublic);
                byte[] samples=(byte[])p.GetValue(output);
                Require(BitConverter.ToInt16(samples,0)==expected && BitConverter.ToInt16(samples,2)==-expected &&
                    BitConverter.ToInt16(samples,4)==0 && samples.Length==data.Length,"unexpected app volume");
                Require(data[1]==64 && data[3]==192,"input speech buffer mutated");
            }
        }
        [STAThread]static int Main(){
            try{Run();return 0;}catch(Exception e){File.WriteAllText("failure.log",e.ToString());Console.Error.WriteLine(e);return 1;}
        }
        static readonly Stopwatch TestClock=Stopwatch.StartNew();
        static void Step(string label){
            Console.WriteLine("{0,6} ms  {1}",TestClock.ElapsedMilliseconds,label);
        }
        static void Run(){
            Step("read new profile");
            var first=new ControlWindow();
            first.RestoreVoiceChoice();
            Require(!first.soundEnabled,"new profile");
            first.SelectVoice("ja-JP",true);
            var choice=Path.Combine(Program.Data,"voice-v1.txt");
            Require(File.ReadAllText(choice)=="ja-JP","save Japanese");
            Step("menu and volume");
            var b=new ControlWindow();
            using(var tray=new Tray()){
                var root=b.VoiceMenu();
                tray.Items.Add(root);b.RestoreVoiceChoice();b.ApplyVoiceStatus(false,true);tray.OpeningTest();
                Require(b.soundEnabled && b.useGsv && !b.useMiniVoice && root.Text.Contains("日语"),"local choice overridden on reopen");
                CheckGain(16384);
                Open(root);
                var aside=Get(root,"voice-asides");
                Require(aside.Checked,"idle voice should follow enabled role by default");
                aside.PerformClick();
                Get(root,"voice-volume-50").PerformClick();Open(root);
                Require(!aside.Checked && Get(root,"voice-volume-50").Checked && b.asideStops>0,"turn off aside independently");
                Require(b.soundEnabled && b.voiceLocale=="ja-JP" && b.useGsv && File.ReadAllText(choice)=="ja-JP","option changed role");
                CheckGain(8192);
                Get(root,"voice-volume-100").PerformClick();
                CheckGain(16384);
                Get(root,"voice-volume-25").PerformClick();
            }
            Step("restore volume and asides");
            var a=new ControlWindow();a.RestoreVoiceChoice();a.ApplyVoiceStatus(false,true);
            using(var root=a.VoiceMenu()){
                Open(root);
                Require(Get(root,"voice-volume-25").Checked && !Get(root,"voice-asides").Checked && a.useGsv && a.voiceLocale=="ja-JP","reopen volume and idle choice");
                CheckGain(4096);
                Get(root,"voice-asides").PerformClick();
                a.SelectVoice("zh-CN",true);
            }
            Step("restore Mandarin");
            var c=new ControlWindow();c.RestoreVoiceChoice();c.ApplyVoiceStatus(false,true);
            Require(c.voiceLocale=="zh-CN" && c.useGsv && !c.useMiniVoice,"Chinese persisted");
            using(var root=c.VoiceMenu()){
                Open(root);Require(Get(root,"voice-asides").Checked,"reopen asides");
            }
            c.SelectVoice("");
            var mute=new ControlWindow();mute.RestoreVoiceChoice();mute.ApplyVoiceStatus(false,true);
            Require(!mute.soundEnabled,"grant overrode explicit mute");
            Require(!File.Exists("started"),"model launched without active desktop");
            c.SelectVoice("ja-JP",true);
            Step("activate model");
            using(var tray=new Tray())
            using(c.gsv){
                var root=c.VoiceMenu();tray.Items.Add(root);c.service=c.LocalAlive=true;
                c.WarmLocalVoice();
                Wait(()=>File.Exists("started"),"model not launched");
                Step("probe greeting while warming");
                tray.OpeningTest();Open(root);
                Wait(()=>Get(root,"voice-cache").Text.Contains("可用"),"fixed audio not checked during warm-up");
                Require(root.Text.Contains("日语") && root.Text.Contains("加载中"),"loading label");
                Step("report ready");
                File.WriteAllText("finish","");
                Wait(()=>{tray.OpeningTest();return root.Text.Contains("就绪");},"no readiness after preload");
                Step("stop previous model");
                c.SelectVoice("");tray.OpeningTest();
                Require(root.Text.Contains("静音") && !root.Text.Contains("就绪"),"stale ready after mute");
                // SelectVoice may start the worker immediately. Configure the
                // simulated failure before starting, even on a warm machine.
                File.WriteAllText("fail","");File.Delete("finish");
                Step("simulate a failed model");
                c.SelectVoice("ja-JP",true);
                Wait(()=>{tray.OpeningTest();return root.Text.Contains("不可用");},"failed loader left loading");
                Require(c.soundEnabled && c.useGsv && !c.useMiniVoice && File.ReadAllText(choice)=="ja-JP","model failure changed preference");
            }
            Step("complete");
            Console.WriteLine("PASS UI language + local gain + asides + mute + status transitions");
        }
    }
}
