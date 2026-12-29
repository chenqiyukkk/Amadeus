using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
namespace Amadeus {
 static class Program {
    internal static string Root=Directory.GetCurrentDirectory(), Data=Path.Combine(Root,"prefs");
    internal static bool Native=true,Local=true,Verify=false,NativeTest=false,WallCheck=false;
 }
 sealed class LocalJapaneseAudio:IDisposable {
    internal static int starts,stops,Volume=100;
    internal static bool fail,interrupt,finish;
    internal bool Failed {get{return interrupt;}}
    internal int PositionMs {get{return 700;}}
    TaskCompletionSource<bool> end=new TaskCompletionSource<bool>();
    internal Task Completion {get{return end.Task;}}
    internal LocalJapaneseAudio(byte[] pcm,int rate){if(rate!=48000 || pcm.Length<38400)throw new Exception();}
    internal Task Start(){if(fail)throw new IOException();starts++;if(interrupt || finish)end.SetResult(true);return Task.FromResult(true);}
    internal void Stop(){if(end.TrySetResult(true))stops++;}
    public void Dispose(){Stop();}
 }
 sealed partial class ControlWindow {
    sealed class Mock {
        internal bool Busy=false,SpeechApproved=true,CloudApproved=true,Paused=false;
        internal string ApprovedProvider="minimax",activity="active",mode="offline";
        internal string ModelLabel {get{return "模型就绪";}}
        internal void Reset(){}
        internal void Warm(bool x,bool chinese=false){throw new Exception();}
        internal bool open;
        internal double level;
        internal void Mouth(bool on,double v){open=on;level=v;}
    }
    readonly Stage Player=new Stage();
    readonly Mock conversation=new Mock(),gsv=new Mock(),configuration=new Mock();
    object configOwner=null,backend=null,preparingVoice=null,output=null,audioSource=null;
    bool closed=false,manual=false,covered=false,busy=false,switching=false,failed=false,service=false,LocalAlive=false;
    bool soundEnabled,useGsv,useMiniVoice,silentVoiceTest,ambientEnabled=true;
    string voiceLocale="ja-JP",lastVoiceStatus;
    State current;
    Task releasing=Task.FromResult(true);
    void PreferenceNotice(string s){throw new Exception(s);}
    void CancelForModeChange(){if(current!=null && current.state=="speaking")AmbientPlayback(null);}
    partial void AmbientPlayback(State line);
    static void Check(bool b,string msg){if(!b)throw new Exception(msg);}
    sealed class Menu:ContextMenuStrip {
        internal void OpeningTest(){OnOpening(new System.ComponentModel.CancelEventArgs());}
    }
    static void Preferences(){
        var a=new ControlWindow();
        a.RestoreVoiceChoice();
        Check(!a.soundEnabled,"fresh");
        foreach(string v in new[]{"ja-JP","zh-CN",""}) {
            a.SelectVoice(v,v!="");
            var b=new ControlWindow();
            using(var menu=new Menu()){
                var item=b.VoiceMenu();menu.Items.Add(item);
                b.RestoreVoiceChoice();b.ApplyVoiceStatus(false,true);
                menu.OpeningTest();
                Check(item.Text.Contains(v==""?"静音":v=="ja-JP"?"日语":"普通话"),"tray "+v);
                Check(!b.useMiniVoice && (v==""?!b.soundEnabled:b.soundEnabled && b.useGsv && b.voiceLocale==v),"restore");
                b.SelectVoice("zh-CN",true,true,false);menu.OpeningTest();
                Check(item.Text.Contains("MiniMax"),"grant update");
            }
        }
        Console.WriteLine("PASS isolated preferences, mute over grant, in-memory menu opening");
    }
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    void SequenceCueChecks(){
        var previous=SynchronizationContext.Current;
        var q=new QueueContext();
        SynchronizationContext.SetSynchronizationContext(q);
        try {
            SelectVoice("ja-JP",true);
            var first=current=new State("idle","wave");
            var wait=new TaskCompletionSource<bool>();
            int before=LocalJapaneseAudio.starts;
            releasing=wait.Task;
            string intro="那就从挥手开始，一整套都给你看一遍。";
            PlayCompanionCue(first,intro,false);
            Check(CompanionCuePlaying(first) && LocalJapaneseAudio.starts==before,"sequence wait");
            wait.SetResult(true);
            q.Until(()=>LocalJapaneseAudio.starts>before);
            Check(CompanionCuePlaying(first) && !CompanionCuePlaying(null) &&
                !CompanionCuePlaying(new State("idle","wave")),"only the owner's cue");
            ambientOutput.Stop();
            q.Until(()=>!CompanionCuePlaying(first));
            Check(!Player.open && ambientLine==null,"sequence release");
            current=new State("idle");
            before=LocalJapaneseAudio.starts;
            wait=new TaskCompletionSource<bool>();releasing=wait.Task;
            PlayCompanionCue(current,"好，我按你说的顺序来。",false);
            SelectVoice("zh-CN",true);
            Check(!CompanionCuePlaying(current) && !Player.open,"idle language cancellation");
            wait.SetResult(true);
            PlayCompanionCue(current,"好，我按你说的顺序来。",false);
            q.Drain(100);
            Check(CompanionCuePlaying(current) && LocalJapaneseAudio.starts==before+1,"no stale completion");
            SelectVoice("");
            Check(!CompanionCuePlaying(current) && !Player.open && ambientOutput==null,"idle mute immediately");
            SelectVoice("zh-CN",true);
            before=LocalJapaneseAudio.starts;
            wait=new TaskCompletionSource<bool>();releasing=wait.Task;
            PlayCompanionCue(current,"等我走完这一趟。",false);
            q.Until(()=>!CompanionCuePlaying(current));
            Check(!Player.open && lastVoiceStatus.Contains("超时"),"prior release timeout");
            wait.SetResult(true);q.Drain(100);
            Check(LocalJapaneseAudio.starts==before,"no late audio");
            foreach(string line in new[]{"当前已减少动画，我先留在原地。",
                 "这边没留够落脚的地方。试试换个方向，或者把聊天窗移开一点。",
                 "好，剩下的动作先不做了。","好，接下来我用普通话说。双语字幕照旧。"}){
                current=new State("speaking","none",line);
                PlayCompanionCue(current,line,false);
                Check(CompanionCuePlaying(current) && LocalJapaneseAudio.starts==++before,"local reaction missing");
                AmbientPlayback(null);
            }
            Console.WriteLine("PASS sequence owner, release timing, cancellation, walking and language outcomes");
        } finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    void ContactChecks(){
        var rolls=new AmbientSchedule(new Random(105));
        var unique=new System.Collections.Generic.HashSet<string>();
        foreach(double y in new[]{.04,.14,.24,.49,.83}){
            for(int i=0;i<4;i++){
                var line=rolls.Contact(.5,y,false);
                Check(State.IsGesture(line.action) && unique.Add(line.text),"body region repeated");
                foreach(var lang in new[]{"ja-JP","zh-CN"})
                    Check(JapaneseSource.CachedAside(line.text,lang)!=null,"missing localized tap");
            }
        }
        Check(unique.Count==20,"body response variety");
        string before="";
        for(int i=0;i<12;i++){
            var text=rolls.FootstepAside();
            Check(text!=before && JapaneseSource.CachedAside(text,"ja-JP")!=null,"walk feedback");
            before=text;
        }
        Check(CompanionGesture.ListActions().Length==49,"gesture list");
        foreach(var id in CompanionGesture.ListActions()){
            var line=CompanionGesture.Cue(id);
            foreach(var locale in new[]{"zh-CN","ja-JP"})
                Check(JapaneseSource.CachedGesture(line.text,locale)!=null,"unvoiced "+id);
        }
        Check(CompanionGesture.Request("给我转一圈").action=="spin" &&
              CompanionGesture.Request("一回転してください").action=="spin","bilingual turn");
        Check(CompanionGesture.Request("别转圈")==null && CompanionGesture.Request("转圈时的脚怎么了")==null,
              "discussion must not play");
        Console.WriteLine("PASS 20 localized touch reactions, walk, 49 action cues, spin commands");
    }
    void CueChecks(){
        ContactChecks();
        SelectVoice("ja-JP",true);
        ambientEnabled=false;
        ambientVoiceEnabled=false;
        int prior=LocalJapaneseAudio.starts;
        current=new State("speaking","wink","就这一次。看清楚了吗？");
        PlayCompanionCue(current,current.text,false);
        Check(LocalJapaneseAudio.starts==prior+1 && Player.open,"command must not require asides");
        ChangeVoiceOptions(75,false);
        Check(Player.open,"changing idle voice should not cut a requested gesture");
        AmbientPlayback(null);
        current=new State("idle");
        PlayCompanionCue(current,"在听呢，慢慢说。",true);
        Check(LocalJapaneseAudio.starts==prior+1 && !Player.open,"tap respects idle switch");
        ambientEnabled=ambientVoiceEnabled=true;
        PlayCompanionCue(current,"在听呢，慢慢说。",true);
        Check(LocalJapaneseAudio.starts==prior+2 && Player.open,"tap uses approved voice");
        AmbientPlayback(null);
        PlayCompanionCue(current,"untrusted",false);
        Check(LocalJapaneseAudio.starts==prior+2,"reject noncatalog text");
        PlayCompanionCue(current,"那我去左边看看。",false);
        Check(LocalJapaneseAudio.starts==prior+3 && Player.open,"walk request");
        SelectVoice("");
        Check(!Player.open && ambientOutput==null,"command cancellation");
        PlayCompanionCue(current,"那我去左边看看。",false);
        Check(LocalJapaneseAudio.starts==prior+3,"silent gesture");
        SelectVoice("ja-JP",true);
        current=new State("speaking","ponder","这个嘛……让我换个角度想想。");
        idleAt=clock.ElapsedMilliseconds+3750;
        PlayCompanionCue(current,current.text,false);
        var clip=JapaneseSource.CachedGesture(current.text,"ja-JP");
        Check(idleAt>=clock.ElapsedMilliseconds+clip.DurationMs,"long gesture voice cut off");
        AmbientPlayback(null);
        SelectVoice("");
        Console.WriteLine("PASS gesture / tap / stroll / silent / interruption / long clip");
    }
    void VoiceTailChecks(){
        for(int stop=0;stop<4;stop++){
            var schedule=new AmbientSchedule(new Random(3)){
                ReserveVoice=text=>8000, PreferVoice=true
            };
            schedule.Watch(0,true);
            var owner=schedule.Advance(1700,true,1700,8,new State("idle"));
            Check(owner.state=="speaking","must reserve a spoken aside");
            // A late device starts after 1250 ms. The old reading timer
            // would close this frame 500 ms before playback finished.
            for(int elapsed=250;elapsed<9250;elapsed+=250){
                var value=schedule.Advance(1700+elapsed,true,2000,8,owner,true);
                Check(value==owner,"late speaker cut off by subtitle deadline");
            }
            long now=1700+9250+(stop==3?5000:0);
            var after=schedule.Advance(now,stop!=1,stop==2?0u:2000u,8,owner,stop!=0);
            Check(after!=owner && after.state=="idle","missed completion, pause, input or clock jump");
        }
        Console.WriteLine("PASS delayed aside, completion, pause, input and clock gap");
    }
    void Test(string locale){
        SelectVoice(locale,true);
        var r=new AmbientSchedule(new Random(9)){ReserveVoice=ReserveAside,PreferVoice=true};
        var used=new HashSet<string>();
        var clock=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<48;i++){
            var line=r.Pick(i%24);
            Check(line!=null && reservedAside!=null,"missing audio");
            if(i==0)Check(line.action=="wave","first");
            used.Add(line.text);
            var c=reservedAside;
            bool moves=false;
            for(int t=0;t<c.DurationMs;t+=35)if(c.Opening(t)>0)moves=true;
            Check(moves && c.Opening(0)==0 && c.Opening(c.DurationMs)==0,"envelope");
        }
        Console.WriteLine("{0} lines={1} 48 selections in {2}ms",locale,used.Count,clock.ElapsedMilliseconds);
        Check(used.Count>=25,"at least 25 different recordings in 48 picks");
        r=new AmbientSchedule(new Random(3)){ReserveVoice=ReserveAside,PreferVoice=true};
        r.Watch(0,true);
        current=r.Advance(1700,true,1700,8,new State("idle"));
        Check(current.text.StartsWith("我是") && reservedAside!=null,"intro");
        var clip=reservedAside;
        AmbientPlayback(current);
        Check(Player.open && Player.level==clip.Opening(700) && lastVoiceStatus.Contains("48 kHz"),"mouth");
        SelectVoice("");
        Check(!Player.open && ambientOutput==null,"mute cancellation");
        SelectVoice(locale,true);
        r.Watch(1800,false);
        current=r.Advance(1800,true,0,8,current);
        for(int i=2;i<=37;i++)current=r.Advance(i*1000,true,0,8,current);
        r.Watch(37000,true);
        current=r.Advance(39000,true,2000,8,current);
        Check(current.state=="speaking" && !current.text.StartsWith("我是") && reservedAside!=null,"hover repeat");
        var wait=new TaskCompletionSource<bool>();
        releasing=wait.Task;
        int before=LocalJapaneseAudio.starts;
        AmbientPlayback(current);AmbientPlayback(null);wait.SetResult(true);
        Check(LocalJapaneseAudio.starts==before && !Player.open,"stale start");
        current=r.Pick(8);LocalJapaneseAudio.fail=true;AmbientPlayback(current);
        Check(Player.level==0 && lastVoiceStatus.Contains("失败"),"driver failure");
        LocalJapaneseAudio.fail=false;AmbientPlayback(null);
        LocalJapaneseAudio.interrupt=true;current=r.Pick(8);AmbientPlayback(current);
        Check(Player.level==0 && lastVoiceStatus.Contains("中断"),"driver stopped");
        AmbientPlayback(null);LocalJapaneseAudio.interrupt=false;
        LocalJapaneseAudio.finish=true;current=r.Pick(8);AmbientPlayback(current);
        Check(Player.open && Player.level==0 && ambientOutput==null,"hold mouth closed after sound");
        AmbientPlayback(null);LocalJapaneseAudio.finish=false;
        Check(!Player.open,"release mouth");
        Console.WriteLine("PASS first/hover/repeated hover, position, cancel, failed device");
    }
    [STAThread] static void Main(){
        if(!File.Exists("CompileOnly.exe") || Directory.Exists(Program.Data))throw new Exception("use verify.py");
        var a=new ControlWindow();
        try {new ControlWindow().DropChecks();}catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;return;}
        a.VoiceTailChecks();
        a.CueChecks();
        a.SequenceCueChecks();
        a.Test("ja-JP");a.Test("zh-CN");
        var folder="conversation/.voice_cache/gsv-v5turbo-v1/";
        var path=folder+"wave.ja-JP.wav";
        var data=File.ReadAllBytes(path);
        int meta=52+BitConverter.ToInt32(data,40);
        byte original=data[meta];data[meta]=0xff;File.WriteAllBytes(path,data);
        Check(JapaneseSource.CachedAside("嗨，我在这儿。","ja-JP")==null,"invalid metadata");
        data[meta]=original;
        File.WriteAllBytes(path,File.ReadAllBytes(folder+"wave.zh-CN.wav"));
        Check(JapaneseSource.CachedAside("嗨，我在这儿。","ja-JP")==null,"wrong locale");
        data[100]^=1;File.WriteAllBytes(path,data);
        a.SelectVoice("ja-JP",true);
        var r=new AmbientSchedule(new Random(1)){ReserveVoice=a.ReserveAside};
        Check(a.ReserveAside("嗨，我在这儿。")==0 && r.Pick(8).text!="嗨，我在这儿。","bad hash");
        foreach(var file in Directory.GetFiles(folder,"*.ja-JP.wav"))File.WriteAllBytes(file,new byte[]{0});
        Check(r.Pick(8)==null,"no crossover");
        r.Watch(0,true);
        Check(r.Advance(1700,true,1700,8,new State("idle")).state=="idle","no fake hover");
        data[100]^=1;File.WriteAllBytes(path,data);
        Check(r.Pick(8).text=="嗨，我在这儿。","repaired cache");
        a.SelectVoice("zh-CN",true);
        Check(r.Pick(8)!=null,"zh intact");
        r=new AmbientSchedule(new Random(7)){ReserveVoice=t=>0};
        State f=new State("idle");
        bool motion=false;
        for(int ms=0;ms<=18000;ms+=750){
            f=r.Advance(ms,true,(uint)ms,10,f);
            Check(f.state=="idle","silent fallback");
            motion|=f.action!="none";
        }
        Check(motion,"keep silent motion");
        r=new AmbientSchedule(new Random(12)){ReserveVoice=t=>12000};
        r.Watch(0,true);
        f=r.Advance(1800,true,1800,9,new State("idle"));
        for(int ms=2400;ms<13800;ms+=750)Check(r.Advance(ms,true,(uint)ms,9,f)==f,"long clip");
        Check(r.Advance(13800,false,0,9,f).state=="idle","preempt");
        Console.WriteLine("PASS corrupted/missing language, silent motion, long audio");
        Program.Data=Path.Combine(Program.Root,"menu-profile");
        try {Preferences();}catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message);Environment.ExitCode=1;}
    }
 }
}

