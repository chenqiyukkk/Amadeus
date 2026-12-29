using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
namespace Amadeus {
    sealed partial class Stage {
        internal bool disposed=false,Ready=true,Animated2D=true,Paused=false,InStride=false,IsDisposed=false;
        internal State sent;
        internal string Source="test",Url="test",last;
        internal Stage Core {get{return this;}}
        internal Stage View {get{return this;}}
        readonly System.Web.Script.Serialization.JavaScriptSerializer json=new System.Web.Script.Serialization.JavaScriptSerializer();
        internal bool Placeholder=false;
        internal string pickup;
        internal void PostWebMessageAsJson(string s){
            if(s.Contains("\"pickup\""))pickup=s;
            else last=s;
        }
        internal bool open;
        internal double level;
        internal void Mouth(bool on,double v){open=on;level=v;}
    }
    sealed class QueueContext:SynchronizationContext {
        readonly ConcurrentQueue<Action> pending=new ConcurrentQueue<Action>();
        public override void Post(SendOrPostCallback f,object state){pending.Enqueue(()=>f(state));}
        internal void Until(Func<bool> done){
            var start=System.Diagnostics.Stopwatch.StartNew();
            while(!done()){
                Action a;
                if(pending.TryDequeue(out a))a();else Thread.Sleep(3);
                if(start.ElapsedMilliseconds>5000)throw new Exception("drop timeout");
            }
        }
        internal void Drain(int ms){
            var start=System.Diagnostics.Stopwatch.StartNew();Until(()=>start.ElapsedMilliseconds>=ms);
        }
    }
    sealed partial class ControlWindow {
        bool actionOpen=false,interrupting=false;
        long idleAt=0;
        Mock speech=null;
        void DismissAmbient() {}
        void CheckPickup() {
            SelectVoice("");
            var phases=new[]{DropStage.Received,DropStage.Running,DropStage.Recycled,DropStage.Cancelled,
                DropStage.Failed,DropStage.Opening,DropStage.OpenAccepted,DropStage.Clear};
            var poses=new[]{"preview","reach","store","return","return","clear","clear","clear"};
            foreach(bool shortcut in new[]{false,true}){
                for(int i=0;i<phases.Length;i++){
                    Player.pickup=null;
                    DropFeedback(phases[i],shortcut);
                    string expected="{\"type\":\"pickup\",\"phase\":\""+poses[i]+"\",\"shortcut\":"+
                                    (shortcut?"true":"false")+"}";
                    Check(Player.pickup==expected,"pickup payload carries exactly phase and shortcut flag");
                }
            }
            Console.WriteLine("PASS file and shortcut pickup signals, no file identity");
        }
        void DropChecks(){
            var q=new QueueContext();
            SynchronizationContext.SetSynchronizationContext(q);
            var idle=current=Player.sent=new State("idle");
            CheckPickup();
            foreach(var lang in new[]{"ja-JP","zh-CN"}){
                SelectVoice(lang,true);
                foreach(var stage in new[]{DropStage.Received,DropStage.Cancelled,DropStage.Recycled,
                    DropStage.Running,DropStage.Accepted,DropStage.Failed}){
                    int starts=LocalJapaneseAudio.starts;
                    SpeakDropFeedback(stage);
                    Check(Player.last.Contains("speaking") && Player.last.Contains("none") && !Player.last.Contains("pickup") &&
                        !Player.last.Contains("path") && current==idle && Player.sent==idle,"isolated caption");
                    q.Until(()=>LocalJapaneseAudio.starts>starts);
                    string text=stage==DropStage.Received?"选一下吧。要怎么处理它？":
                        stage==DropStage.Cancelled?"好，已经取消了。":
                        stage==DropStage.Running?"正在请求移到回收站。":
                        stage==DropStage.Accepted?"系统已经收到请求了。":
                        stage==DropStage.Failed?"还不能确认结果，请看看提示。":"已经放进回收站了。";
                    var clip=JapaneseSource.CachedDrop(text,lang);
                    Check(Player.open && Player.level==clip.Opening(700) && Player.last.Contains(text),"matching drop PCM");
                    Check(Player.last.Contains("已经放进回收站了")== (stage==DropStage.Recycled),"receipt only");
                    int stops=LocalJapaneseAudio.stops;
                    SpeakDropFeedback(DropStage.Clear);
                    Check(LocalJapaneseAudio.stops==stops+1 && !Player.open && dropCue==null && Player.last.Contains("idle"),"release");
                }
            }
            int before=LocalJapaneseAudio.starts;
            current=Player.sent=new State("idle","none","private");
            SpeakDropFeedback(DropStage.Received);
            Check(dropCue==null && !Player.last.Contains("private"),"unrelated idle frame");
            current=Player.sent=idle;
            Program.NativeTest=true;SpeakDropFeedback(DropStage.Received);Program.NativeTest=false;
            Check(dropCue==null,"native test");
            SelectVoice("zh-CN",true,true);
            SpeakDropFeedback(DropStage.Received);q.Drain(110);
            Check(LocalJapaneseAudio.starts==before && Player.level==0,"no local substitution for cloud");
            SelectVoice("zh-CN",true);
            SpeakDropFeedback(DropStage.Received);
            SpeakDropFeedback(DropStage.Running);
            SpeakDropFeedback(DropStage.Accepted);
            q.Until(()=>LocalJapaneseAudio.starts>before);
            Check(Player.last.Contains("系统已经收到请求了") && LocalJapaneseAudio.starts==before+1,"only newest drop feedback speaks");
            before=LocalJapaneseAudio.starts;
            SpeakDropFeedback(DropStage.Failed);
            q.Until(()=>LocalJapaneseAudio.starts>before);
            Check(Player.last.Contains("不能确认") && LocalJapaneseAudio.starts==before+1,"uncertain failure");
            before=LocalJapaneseAudio.starts;
            var stages=new[]{DropStage.Opening,DropStage.RequestingAdmin,DropStage.Locating,
                DropStage.OpenAccepted,DropStage.AdminAccepted,DropStage.LocateAccepted,
                DropStage.OpenUncertain,DropStage.AdminUncertain,DropStage.LocateUncertain};
            var phrases=new[]{"打开","系统弹窗","文件夹","打开请求","管理员运行请求","定位请求",
                "是否打开","管理员运行结果","定位结果"};
            var actions=new[]{"nod","raise_hand","explain","nod","raise_hand","explain","shrug","shrug","shrug"};
            foreach(var locale in new[]{"zh-CN","ja-JP"}){
              SelectVoice(locale,true);
              for(int i=0;i<stages.Length;i++){
                SpeakDropFeedback(stages[i]);
                q.Until(()=>LocalJapaneseAudio.starts>before);
                Check(Player.last.Contains(phrases[i]) && Player.last.Contains(actions[i]) &&
                    !Player.last.Contains("完成") && !Player.last.Contains("成功") &&
                    !Player.last.Contains("path") && LocalJapaneseAudio.starts==before+1 &&
                    Player.open && current==idle && Player.sent==idle,"spoken gesture "+stages[i]);
                before=LocalJapaneseAudio.starts;
              }
            }
            SpeakDropFeedback(DropStage.Clear);
            Check(Player.last.Contains("idle")&&!Player.open&&dropCue==null,"clear operation gesture");
            Console.WriteLine("PASS 9 bilingual spoken operation captions and gestures, clear");
            SelectVoice("");
            SpeakDropFeedback(DropStage.Cancelled);
            Check(Player.last.Contains("取消") && LocalJapaneseAudio.starts==before && Player.level==0,"muted");
            SelectVoice("ja-JP",true);
            var wait=new TaskCompletionSource<bool>();
            releasing=wait.Task;
            SpeakDropFeedback(DropStage.Recycled);q.Drain(110);
            SelectVoice("zh-CN",true);wait.SetResult(true);q.Drain(110);
            Check(LocalJapaneseAudio.starts==before && dropCue==null,"stale language");
            wait=new TaskCompletionSource<bool>();
            releasing=wait.Task;
            SpeakDropFeedback(DropStage.Received);
            q.Until(()=>lastVoiceStatus.Contains("音频设备响应超时"));
            wait.SetResult(true);q.Drain(100);
            Check(LocalJapaneseAudio.starts==before && Player.last.Contains("选一下吧"),"no late drop audio");
            SpeakDropFeedback(DropStage.Received);
            q.Until(()=>LocalJapaneseAudio.starts>before);
            current=Player.sent=new State("thinking");Player.last="new turn";
            busy=true;
            q.Until(()=>dropCue==null);
            SpeakDropFeedback(DropStage.Cancelled);
            Check(Player.last=="new turn" && dropCue==null && !Player.open,"preemption");
            busy=false;current=Player.sent=idle;
            before=LocalJapaneseAudio.starts;
            System.IO.File.WriteAllBytes("conversation/.voice_cache/gsv-v5turbo-v1/companion.drop.received.zh-CN.wav",new byte[]{0});
            SpeakDropFeedback(DropStage.Received);
            q.Until(()=>dropCue==null);
            Check(LocalJapaneseAudio.starts==before && !Player.open && Player.last.Contains("idle") &&
                lastVoiceStatus.Contains("拖放录音不可用"),"invalid drop clip");
            SynchronizationContext.SetSynchronizationContext(null);
            Console.WriteLine("PASS 12 bilingual drop clips, receipt, caption only, mute, rapid transitions, preemption, timeout, damaged clip");
        }
    }
}
