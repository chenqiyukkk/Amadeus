using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    // Isolated controls for integration/test_ensemble_controller.py.
    // The real parser, schedule, transcript, stop/replay logic, audio gate
    // and renderer callbacks are compiled directly from the production files.
    internal sealed partial class ChatBook { internal string HistoryNote; }
    static class Program {internal static bool Native=true, Verify=false, NativeTest=false, Local=true;}
    sealed class JapaneseSource {
        internal static bool Missing;
        internal static int Lookups;
        internal string Clip;
        internal static string GestureCaption(string key){return null;}
        internal static JapaneseSource CachedGesture(string key,string locale) {
            ++Lookups;
            return Missing?null:new JapaneseSource{Clip=key};
        }
        internal static JapaneseSource CachedAside(string key,string locale) {
            throw new InvalidOperationException("This harness only requests explicit gestures.");
        }
    }
    sealed class Stage {
        internal bool SupportsEnsemble=true, Ready=true, Animated2D=true, Paused, InStride, IsDisposed;
        internal int RestOffset, FirstDelay, FinishDelay, Rejected;
        internal bool NeverFinish, NeverStart, DrawingPending;
        internal int CancelMessages, WaitingOnDraw;
        internal bool Motion(string mode) {
            if(mode!="cancel-gesture" || !SupportsEnsemble || !Ready || Paused || IsDisposed)
                throw new ArgumentException("Invalid renderer cancellation");
            ++CancelMessages;
            return true;
        }
        internal Stage View {get{return this;}}
        internal Stage Core {get{return this;}}
        internal State Frame;
        internal string StrollResponse="started";
        internal readonly List<string> Seen=new List<string>();
        internal int Frames, Boundaries;
        internal void Present(State value) {
            if(Frame==value)return;
            if(value.action!="none" && State.IsGesture(value.action)) {
                if(Frame!=null && Frame.action==value.action)throw new InvalidOperationException("Missing reset on repeat");
                Seen.Add(value.action);
            }
            Frame=value;
            ++Frames;
        }
        internal Task<string> Stroll(int direction,bool ambient,bool follow) {
            if(ambient || !follow || Frame.state!="idle")throw new InvalidOperationException("Walk did not start from idle");
            Seen.Add(direction<0?"stroll-left":direction>0?"stroll-right":"stroll");
            return Task.FromResult(StrollResponse);
        }
        internal async Task<string> ExecuteScriptAsync(string js) {
            if(js.Contains("s.art==='full'") || js.Contains("s.stroll==="))return "true";
            if(js.Contains("s.state==='idle'")) {
                ++Boundaries;
                return Frame.state=="idle" && Frame.action=="none"?"true":"null";
            }
            var owner=Frame;
            if(js.Contains("s.action==='none'")) {
                if(Rejected>0 && Seen.Count==Rejected)return "null";
                if(FinishDelay>0)await Task.Delay(FinishDelay);
                return NeverFinish || owner!=Frame?"false":"true";
            }
            if(js.Contains("s.action==='"+Frame.action+"'")) {
                if(!js.Contains("!('visibleAction' in s) || s.visibleAction==='"+Frame.action+"'"))
                    throw new ArgumentException("Missing draw predicate or old renderer fallback");
                if(SupportsEnsemble && DrawingPending) {
                    ++WaitingOnDraw;
                    return "false";
                }
                if(FirstDelay>0)await Task.Delay(FirstDelay);
                return NeverStart || owner!=Frame?"false":"true";
            }
            throw new InvalidOperationException("Unknown renderer predicate");
        }
    }
    sealed class ViewAccess {
        internal string Portrait="full";
        internal string LastNotice;
        internal void Notice(string message){LastNotice=message;}
        internal void SelectPortrait(string name){Portrait=name;}
    }
    sealed class SpeechStub {internal bool Busy;}
    sealed class ConversationStub {internal string ProposalTurnId;}
    sealed class ChatStub {
        internal bool IsDisposed;
        internal void ShowSpoken(ChatBook.Turn t){}
    }
    internal sealed partial class ControlWindow
    {
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly ChatBook chatBook=new ChatBook();
        readonly ViewAccess access=new ViewAccess();
        readonly Stage Player=new Stage();
        readonly ChatStub nativeChat=new ChatStub();
        readonly SpeechStub speech=new SpeechStub();
        readonly ConversationStub conversation=new ConversationStub();
        readonly List<string> Voices=new List<string>(), Phrases=new List<string>();
        State current=new State("idle"), ambientLine, demonstrationOwner;
        object pendingOwner, dropCue, preparingVoice, output, audioSource, preferences;
        bool Scene=true, DirectSession=true, started=true, service, LocalAlive, manual, covered, closed, failed,
            switching, busy, actionOpen, interrupting, historyBusy, OrbitEnabled, classicOutfit, useMiniVoice,
            ambientEnabled=true, ambientVoiceEnabled=true, soundEnabled, useGsv=true, HoldVoice;
        int Unhandled;
        long idleAt;
        string voiceLocale="ja-JP", lastVoiceStatus, LastTrial, ReplySource="mock";
        string[] Selected;
        JapaneseSource reservedAside;
        void AmbientPlayback(State line) {
            ambientLine=line;
            if(line==null){cueFrame=null;cuePlaying=false;return;}
            if(reservedAside==null || line!=current || line!=cueFrame)throw new InvalidOperationException("Wrong cue owner");
            Voices.Add(voiceLocale);
            Phrases.Add(reservedAside.Clip);
            cuePlaying=HoldVoice;
        }
        void RefreshState(){Player.Present(current);}
        void StopVoice(bool clear){AmbientPlayback(null);}
        void SelectVoice(string locale,bool local){voiceLocale=locale;useGsv=local;}
        void QueueLibrary(string[] plan){Selected=plan;}
        void WearClassic(bool value){classicOutfit=value;}
        void PresentConfig(object o){}
        Task RequestedStroll(State request) {FinishNative(request.text,"本机动作");return Task.FromResult(true);}
        string StrollProblem(string status){return "walk-"+status;}
        void FinishNative(string text,string source,string ja=null,string gesture=null) {
            if(!chatBook.Pending)return;
            Last.Gesture=gesture;chatBook.Finish(text,source,ja);
        }
        ChatBook.Turn Last {get{return chatBook.Items.Last();}}
        Task Send(string text) {
            if(chatBook.Pending)throw new InvalidOperationException("Still waiting for acknowledgement");
            chatBook.Ask(text,"test");
            return SubmitPrompt(text);
        }
        static void Check(bool value,string detail) {
            if(!value)throw new InvalidOperationException(detail);
        }
        static void Plan(string text,params string[] expected) {
            var plan=CompanionRoutine.Parse(text);
            Check(plan!=null && plan.SequenceEqual(expected),"Bad plan for "+text+" got "+(plan==null?"none":String.Join(",",plan)));
        }
        static void NoPlan(params string[] tests) {
            foreach(string phrase in tests)
                Check(CompanionRoutine.Parse(phrase)==null && !CompanionRoutine.Stop(phrase) &&
                    !CompanionGesture.Repeat(phrase) && CompanionGesture.Request(phrase)==null,"False command for "+phrase);
        }
        static void CheckWords(string[][] rows) {
            int accepted=0,questions=0,denied=0;
            Check(rows.Length==49 && rows.Select(r=>r[0]).Distinct().Count()==49,"Manifest size");
            Check(CompanionGesture.ListActions().SequenceEqual(rows.Select(r=>r[0])),"Native IDs");
            string full=CompanionGesture.Directory("动作列表",false), jp=CompanionGesture.Directory("日语动作列表",false);
            for(int i=0;i<rows.Length;i++) {
                var row=rows[i];string name=row[0],group=row[1],label=row[2],id;
                int ms=Int32.Parse(row[3]);
                Check(State.IsGesture(name) && State.Decode("{\"text\":\"ok\",\"action\":\""+name+"\"}").action==name,"Not admitted "+name);
                Check(CompanionGesture.Duration(name)==ms && CompanionGesture.DisplayMs(name)>=ms+200,"Timing "+name);
                Check(full.Contains(label) && jp.Contains(row[4].Split('|')[0]) &&
                    CompanionGesture.Directory(group+"动作有哪些",false).Contains(label),"Absent in menu "+name);
                var aliases=new List<string>{label,"请给我做个"+label+"的动作。","我想看看你"+label+"，可以吗？","红莉栖，能不能帮我"+label+"一下？"};
                foreach(string alias in row[4].Split('|')) {aliases.Add(alias);aliases.Add("紅莉栖、"+alias+"ください！");}
                foreach(string phrase in aliases) {
                    var frame=CompanionGesture.Request(phrase);
                    Check(frame!=null && frame.action==name && frame.text==row[6] && frame.Japanese==row[7],"Bad cue "+phrase+" for "+name);
                    Check(CompanionRoutine.Parse(phrase)==null && !CompanionRoutine.Stop(phrase),"Single parsed as routine "+phrase);
                    ++accepted;
                }
                foreach(string phrase in new[]{"你会"+label+"吗？","你会不会"+label,"你不会"+label+"吗",
                    "你支持"+label+"这个动作吗","你能"+label+"吗","你可以"+label+"吗"}.Concat(row[5].Split('|').Select(q=>q+"？"))) {
                    State answer=CompanionGesture.Guide(phrase,false,out id);
                    Check(answer!=null && id==name && answer.action=="none" && CompanionGesture.Request(phrase)==null &&
                        CompanionRoutine.Parse(phrase)==null,"Query started gesture "+phrase);
                    ++questions;
                }
                NoPlan("请不要"+label,"你说的“"+label+"”是什么意思","如果有时间就"+label,"我想看你"+label+"的原理",
                    "今天她"+label+"了","他说请你"+label,"别"+label+"，然后向右走","「"+row[4].Split('|')[0]+"」を翻訳して");
                denied+=8;
                var next=rows[(i+1)%rows.Length];
                Plan("先"+label+"，再"+next[2],name,next[0]);
                Plan("まず"+row[4].Split('|')[0]+"、次に"+next[4].Split('|')[0],name,next[0]);
            }
            foreach(string group in rows.Select(r=>r[1]).Distinct())
                Plan("展示"+group+"动作",rows.Where(r=>r[1]==group).Select(r=>r[0]).ToArray());
            foreach(string name in new[]{"stroll","stroll-right","wear-classic","shutdown","delete","admin","wave;nod","system.open","repeat"}) {
                Check(!State.IsGesture(name) && State.Decode("{\"text\":\"ok\",\"action\":\""+name+"\"}").action=="none","Unsafe model action "+name);
            }
            Console.WriteLine("PASS 49 actions, "+accepted+" bilingual cues, "+questions+" capability questions, "+
                denied+" negative controls, 98 ordered pairs and 10 gallery groups");
        }
        static void CheckSequences() {
            Plan("请先点头再摇头再点头","nod","shake_head","nod");
            Plan("我想让你先往左边走，然后再往右边走，好吗？","stroll-left","stroll-right");
            Plan("先向左走，再向右走，最后挥手","stroll-left","stroll-right","wave");
            Plan("先向左看，再向右看，最后挥手道别","look_left","look_right","farewell");
            Plan("左右看看","look_left","look_right");
            Plan("先向左边扭一下头，再轻轻拨一下刘海，最后转头看看右边","look_left","fix_hair","look_right");
            Plan("请把头转向左边，然后捋一捋头发，最后把头转向右边","look_left","fix_hair","look_right");
            Plan("先点头，再ハートを作って","nod","heart");
            Plan("你可以先比个心，再给我点个赞吗","heart","thumbs_up");
            Plan("红莉栖，伸个懒腰，然后整理一下刘海，最后敬个礼。","stretch","fix_hair","salute");
            Plan("先双手比心，再歪头，接着向右边指一指，最后跟我击掌","heart","tilt_head","point_right","high_five");
            Plan("请先比耶，然后和我击个掌","peace","high_five");
            Plan("连续拍手三次","clap","clap","clap");
            Plan("挥手两次，再点头三遍，最后鞠躬","wave","wave","nod","nod","nod","bow");
            Plan("先比心再比心","heart","heart");
            Plan("先转一圈再挥手","spin","wave");
            NoPlan("别转圈","不要转一圈","转一圈是什么意思");
            Plan("手を振ってから、右を見て、最後にお辞儀して","wave","look_right","bow");
            Plan("まず左に歩いて、次に右へ歩いて、最後に踊って","stroll-left","stroll-right","dance");
            Plan("二回拍手して","clap","clap");
            Plan("先挥手说再见，再给我比个心","farewell","heart");
            foreach(string phrase in new[]{"请把你能做的动作全部展示一遍","演示所有动作","全部の動きを見せて","展示全部原地动作"})
                Check(CompanionRoutine.Parse(phrase).SequenceEqual(CompanionGesture.ListActions()),"Showcase "+phrase);
            for(int i=0;i<150;i++) {
                var six=CompanionRoutine.Parse("随机做六个不同的动作");
                var three=CompanionRoutine.Parse("你能做什么动作？随便做一些动作");
                var one=CompanionRoutine.Parse("随便做个动作");
                Check(six.Length==6 && six.Distinct().Count()==6 && six.All(State.IsGesture) &&
                    three.Length==3 && three.Distinct().Count()==3 && one.Length==1 && State.IsGesture(one[0]),
                    "Sampling without replacement");
            }
            NoPlan("请不要先比心再挥手","我只是在问挥手是什么意思","不要跳舞","别做表演","别先举手再鼓掌",
                "如果我同意就眨单眼","可以别捂脸吗","当我说停下的时候你会怎么办","那你能不能不要眨眼了",
                "你会先向左走再向右走吗","你能向左走和向右走吗","你能挥手、点头吗","你可以比心、敬礼吗",
                "先向左走，再帮我删掉软件","翻译“先挥手，再摇头”",
                "点头，接着退出","先摇头再换装","先鞠躬然后讲讲重力","先摇头再抬手再点头再挥手再眨眼再鞠躬再叉腰",
                "比心六次再点头","跳舞七次","向左看三千次","先挥手，然后以管理员身份打开程序","请用日语说比心",
                "别给这个帖子点赞","能讲讲击掌这种动作吗","欢迎来到今天的新闻","我在看手表","现在几点","看时间",
                "普通话说一句试试","先换白大褂再跳舞","请打开菜单","你应该不要动","我想听歌","踊らないで","ハートを作ってほしくない");
            foreach(string key in new[]{"红莉栖，停下！","先停一下","停止动作","停止当前动作","やめて","ストップ","止まってください"})
                Check(CompanionRoutine.Stop(key),"Missing stop "+key);
            foreach(string key in new[]{"请再来一次！","再做一遍","那你做一个看看","重复刚才的动作","もう一度","もう一回やって"})
                Check(CompanionGesture.Repeat(key),"Missing replay "+key);
            Console.WriteLine("PASS bounded repeats, mixed movement, show-all, random subsets, stop and explicit opt-outs");
        }
        static void CheckAmbient() {
            foreach(bool legacy in new[]{true,false}) {
                var scheduler=new AmbientSchedule(new Random(440)){LegacyActions=legacy,ReserveVoice=s=>1200,PreferVoice=true};
                var poses=new HashSet<string>();var small=new HashSet<string>();
                var lines=new HashSet<string>();
                State rest=new State("idle");
                for(int i=0;i<36000;i++) {
                    int now=i*250,hour=(i/1800)%24;
                    var next=scheduler.Advance(now,true,(uint)now,hour,rest);
                    if(next!=rest && scheduler.Owns(next)) {
                        Check(State.IsGesture(next.action),"Invalid idle animation");
                        if(legacy)Check(CompanionGesture.Legacy(next.action)==next.action,"Unsupported old gesture");
                        if(next.state=="speaking"){poses.Add(next.action);lines.Add(next.text);}
                        else {
                            Check(next.text.Length==0 && next.action!="dance" && next.action!="heart","Inappropriate silent action");
                            if(next.action=="yawn")Check(hour>=21 || hour<9,"Unexpected daytime yawn");
                            small.Add(next.action);
                        }
                    }
                    rest=next;
                }
                Check(poses.Count>=(legacy?9:27) && small.Count>=(legacy?5:14) && lines.Count>=80,"Idle rotation too narrow");
                Console.WriteLine("PASS "+(legacy?"classic":"ensemble")+" idle schedule "+poses.Count+" spoken poses, "+small.Count+
                    " small gestures and "+lines.Count+" distinct cached lines");
            }
        }
        async Task CheckFlow(string[][] rows) {
            foreach(var row in rows) {
                await Send(row[2]);
                Check(!chatBook.Pending && Last.Source=="本机动作" && Last.Gesture==row[0] && current.action==row[0] &&
                    Last.Answer==row[6] && Last.Japanese==row[7],"Native gesture "+row[0]);
                Check(idleAt-clock.ElapsedMilliseconds>=Int32.Parse(row[3])+150,"Truncated gesture "+row[0]);
            }
            Check(Voices.Count==0 && JapaneseSource.Lookups==0 && Unhandled==0,"Muted cue or model callback");
            await Send("随便给我演示一个动作");
            Check(State.IsGesture(Last.Gesture) && Last.Source=="本机动作","No random direct action");
            string sampled=Last.Gesture;
            await Send("再来一次");
            Check(Last.Gesture==sampled,"Random action selected again instead of replayed");
            await Send("动作列表");
            Check(Last.Answer.Contains("49") && Last.Answer.Contains("眨单眼") && Last.Answer.Contains("舞步") &&
                current.state=="idle" && Last.Gesture==null,"Large menu leaked to avatar");
            await Send("你会双手比心吗？");
            Check(current.action=="none" && Last.Gesture=="heart","Unexpected demo on query");
            await Send("那你做一个看看");
            Check(current.action=="heart" && Last.Gesture=="heart","Lost immediate example");
            await Send("もう一回");
            Check(current.action=="heart","Japanese repeat");
            int cancelled=Player.CancelMessages;
            await Send("停下");
            Check(current.action=="none" && Last.Source=="本机动作" && Player.CancelMessages==cancelled+1,
                "Single gesture did not stop");
            Player.Paused=true;
            await Send("跳支舞");
            Check(Last.Source=="未执行" && Last.Gesture=="dance" && current.action=="none","Paused gesture");
            Player.Paused=false;
            await Send("再来一次");
            Check(current.action=="dance","Resume one paused gesture");
            soundEnabled=true;ambientEnabled=false;ambientVoiceEnabled=false;
            foreach(string lang in new[]{"ja-JP","zh-CN"}) {
                voiceLocale=lang;
                await Send("敬礼");
                Check(Voices.Last()==lang && Last.Gesture=="salute","Explicit cue ignored locale");
            }
            JapaneseSource.Missing=true;
            await Send("歪头");
            Check(Voices.Count==2 && current.action=="tilt_head" && lastVoiceStatus.Contains("字幕"),"Missing audio fallback");
            JapaneseSource.Missing=false;
            foreach(int guard in new[]{0,1,2,3,4}) {
                useMiniVoice=guard==0;useGsv=guard!=1;preparingVoice=guard==2?new object():null;
                output=guard==3?new object():null;audioSource=guard==4?new object():null;
                await Send("敬礼");
                Check(Voices.Count==2,"Overlapping cue for guard "+guard);
            }
            useMiniVoice=false;useGsv=true;preparingVoice=output=audioSource=null;
            dropCue=new object();
            int n=Player.Seen.Count;
            await Send("先敬礼再鞠躬");
            Check(Last.Source=="未执行" && Player.Seen.Count==n && Voices.Count==2,"Drop interrupted");
            dropCue=null;
            actionOpen=true;
            await Send("敬礼");
            Check(Last.Source=="未执行" && Player.Seen.Count==n,"Action panel interrupted");
            actionOpen=false;
            // The monitoring callback only reports steps it has actually seen.
            Player.Seen.Clear();Voices.Clear();
            Player.DrawingPending=true;
            Task delayed=Send("双手比心");
            Check(!delayed.IsCompleted && Voices.Count==0 && Player.WaitingOnDraw>0,"Cue played before first paint");
            Player.DrawingPending=false;
            await delayed;
            Check(Voices.Count==1 && Last.Gesture=="heart","Cue did not follow first paint");
            Player.DrawingPending=true;
            Task loading=Send("先点头再挥手");
            Check(!loading.IsCompleted && Voices.Count==1 && Player.Seen.Count==2,"Plan played before first paint");
            Player.DrawingPending=false;
            await loading;
            Check(Voices.Count==3 && Player.Seen.Count==3,"Expected one voice per visible gesture");
            Player.Seen.Clear();Voices.Clear();
            Phrases.Clear();
            await Send("展示所有动作");
            Check(Player.Seen.SequenceEqual(rows.Select(r=>r[0])) && Last.Routine.Length==49 && Last.Source=="本机动作" &&
                Last.Answer=="那就从挥手开始，一整套都给你看一遍。" && Voices.Count==49 && Phrases.SequenceEqual(rows.Select(r=>r[6])) && routineOwner==null && idleAt==0,"Incomplete showcase");
            Player.Seen.Clear();
            await Send("再来一次");
            Check(Player.Seen.SequenceEqual(rows.Select(r=>r[0])) && Voices.Count==98 && Phrases.Skip(49).SequenceEqual(rows.Select(r=>r[6])),"Incomplete replay");
            Player.Seen.Clear();
            await Send("拍手三次");
            Check(Player.Boundaries==2 && Player.Seen.SequenceEqual(new[]{"clap","clap","clap"}),"Same action did not restart");
            Player.Seen.Clear();
            Phrases.Clear();
            await Send("先点头，再向左走，最后敬礼");
            Check(Phrases.Count==3 && Phrases[1]=="那我去左边看看。","Missing walk voice");
            Check(Player.Seen.SequenceEqual(new[]{"nod","stroll-left","salute"}),"Walk after gesture");
            Player.Seen.Clear();
            Player.StrollResponse="blocked";
            await Send("先向左走，再比心");
            Check(Last.Source=="未执行" && Last.Routine==null && Last.Answer=="walk-blocked" && Player.Seen.Count==1,"Blocked walk");
            Player.StrollResponse="started";
            Player.Seen.Clear();
            Player.Rejected=2;
            await Send("先比心再点头最后敬礼");
            Check(Last.Source=="已中断" && Player.Seen.Count==2 && Last.Answer.Contains("前 1 个") &&
                Last.Japanese==null && current.action=="none","Oversold interrupted plan");
            Player.Rejected=0;
            Player.Seen.Clear();
            HoldVoice=true;
            Task waiting=Send("先点头再比心");
            await Task.Delay(140);
            Check(CompanionCuePlaying(current) && Player.Seen.Count==1,"Cut off the lead audio");
            HoldVoice=cuePlaying=false;
            await waiting;
            Check(Player.Seen.Count==2 && routineOwner==null,"Held lead did not release");
            soundEnabled=false;
            Player.Seen.Clear();Voices.Clear();
            Player.FinishDelay=200;
            Task interrupted=Send("先比心再点头最后敬礼");
            Check(!chatBook.Pending && routineOwner!=null,"Missing live owner");
            cancelled=Player.CancelMessages;
            await Send("停下");
            await interrupted;
            Check(routineOwner==null && Player.Seen.Count==1 && Voices.Count==0 && Last.Answer.Contains("剩下") &&
                Player.CancelMessages==cancelled+1,
                "Stopped routine resumed");
            Player.Seen.Clear();
            Task paused=Send("先比心再点头最后敬礼");
            Player.Paused=true;
            await paused;
            Check(routineOwner==null && Player.Seen.Count==1 && Last.Source!="本机动作","Pause did not cancel");
            Player.Paused=false;
            Player.Seen.Clear();
            Task replaced=Send("先比心再点头最后敬礼");
            await Send("向左看");
            await replaced;
            Check(Player.Seen.SequenceEqual(new[]{"heart","look_left"}) && Last.Gesture=="look_left" && current.action=="look_left",
                "Stale task overwrote a later message");
            Player.FinishDelay=0;
            Player.SupportsEnsemble=false;
            Player.Seen.Clear();
            await Send("动作列表");
            Check(Last.Answer.Contains("11") && !Last.Answer.Contains("跳舞"),"Classic menu");
            await Send("双手比心");
            Check(Last.Source=="未执行" && Player.Seen.Count==0,"Unsupported gesture reported");
            await Send("先比心再挥手");
            Check(Last.Source=="未执行" && Player.Seen.Count==0,"Unsupported plan reported");
            await Send("展示日常动作");
            Check(Last.Source=="未执行" && Player.Seen.Count==0,"Unsupported group sent to service");
            await Send("展示全部动作");
            Check(Player.Seen.Count==11 && Player.Seen.All(id=>CompanionGesture.Legacy(id)==id),"Classic show-all");
            cancelled=Player.CancelMessages;
            await Send("停下");
            Check(Player.CancelMessages==cancelled,"Classic player received an unsupported command");
            Player.SupportsEnsemble=true;
            Player.Seen.Clear();
            await Send("不要给我比心");
            await Send("再来一次");
            Check(Player.Seen.Count==0 && Unhandled==2,"Replayed older turn across unrelated message");
            int prior=chatBook.Items.Count;
            var last=Last;
            Player.Seen.Clear();
            await PlayLibrary(new[]{"heart"});
            Check(current.action=="heart" && lastMenuPlan.SequenceEqual(new[]{"heart"}),"Tray direct");
            await PlayLibrary(new[]{"clap","dance","bow"});
            Check(Player.Seen.SequenceEqual(new[]{"heart","clap","dance","bow"}) && lastMenuPlan.Length==3 &&
                libraryStage==Player && libraryOwner==null,"Tray sequence");
            await PlayLibrary(lastMenuPlan);
            Check(Player.Seen.Count==7,"Tray replay");
            Player.Paused=true;
            await PlayLibrary(new[]{"peace"});
            Player.Paused=false;
            speech.Busy=true;
            await PlayLibrary(new[]{"wave"});
            speech.Busy=false;
            covered=true;
            await PlayLibrary(new[]{"heart"});
            covered=false;
            await PlayLibrary(new[]{"stroll-left","wave"});
            Check(Player.Seen.Count==7 && access.LastNotice!=null,"Tray unavailable or invalid input");
            Player.FinishDelay=130;
            Task menu=PlayLibrary(new[]{"wink","peace","salute"});
            cancelled=Player.CancelMessages;
            await PlayLibrary(null);
            await menu;
            Check(Player.Seen.Count==8 && current.action=="none" && libraryOwner==null && routineOwner==null &&
                Player.CancelMessages==cancelled+1,"Tray stop");
            Check(prior==chatBook.Items.Count && last==Last && Unhandled==2,"Tray modified conversation");
            Player.FirstDelay=150;
            Task slow=Send("敬礼");
            await Send("停下");
            await slow;
            Check(Last.Source=="本机动作" && current.action=="none" && Last.Answer.Contains("停"),
                "A late render acknowledgement overwrote a stop");
            Player.FirstDelay=0;
            Player.DrawingPending=true;
            cancelled=Player.CancelMessages;
            await Send("跳支舞");
            Check(Last.Source=="未执行" && current.action=="none" && Last.Gesture=="dance" &&
                Player.CancelMessages==cancelled+1,
                "No renderer start treated as success");
            Player.DrawingPending=false;
            Console.WriteLine("PASS deferred first paint for gesture and sequence, explicit cancellation and legacy fallback");
            Console.WriteLine("PASS tray single, group, repeat, busy, stop, session isolation and first-frame timeout");
            Console.WriteLine("PASS native prompt, 49-step dispatch and replay, actual mute guard, interruption, "+
                "voice completion barrier, pause, busy, missing clip and legacy paths with synthetic devices");
        }
        async Task CheckLanguage() {
            soundEnabled=true;
            ambientEnabled=ambientVoiceEnabled=false;
            await Send("双手比心");
            Check(Voices.Last()=="ja-JP" && Last.Gesture=="heart","Initial language");
            await Send("以后都用普通话跟我说话");
            Check(Last.Source=="本机语音" && voiceLocale=="zh-CN" && Voices.Last()==voiceLocale,"Persistent Chinese");
            await Send("前髪を直して");
            Check(Last.Gesture=="fix_hair" && Voices.Last()=="zh-CN","Japanese command changed the selected voice");
            int count=Voices.Count;
            await Send("你会说日语吗？");
            Check(Last.TrialLocale=="ja-JP" && Last.Gesture==null && LastTrial=="ja-JP","Language trial");
            await Send("那就试试");
            Check(LastTrial=="ja-JP" && Last.Gesture==null && voiceLocale=="zh-CN" &&
                Voices.Count==count,"Language follow-up repeated gesture or changed preference");
            await Send("请用日语说“拍手”");
            Check(Last.Gesture==null && Voices.Count==count,"Quoted performance as a command");
            await Send("请拍手");
            Check(Last.Gesture=="clap" && Voices.Last()=="zh-CN","Trial leaked to next action");
            Player.FinishDelay=120;
            Task playing=Send("先挥手，再叹气，最后敬礼");
            await Send("切换到日语");
            await playing;
            Check(Last.Source=="本机语音" && voiceLocale=="ja-JP" && Voices.Last()=="ja-JP" &&
                routineOwner==null && !Player.Seen.Contains("sigh"),"Language change failed to cancel pending steps");
            Player.FinishDelay=0;
            await PlayLibrary(new[]{"peace"});
            Check(current.action=="peace" && Voices.Last()=="ja-JP","Menu ignored selected language");
            conversation.ProposalTurnId="synthetic";
            await Send("切回中文");
            Check(voiceLocale=="ja-JP" && Last.Answer.Contains("确认"),"Language changed during proposal");
            conversation.ProposalTurnId=null;
            await Send("伸个懒腰");
            soundEnabled=false;
            count=Voices.Count;
            await Send("切换到普通话");
            Check(!soundEnabled && Last.Answer.Contains("静音") && Voices.Count==count,"Requested language overrode mute");
            await Send("给我比个心");
            await PlayLibrary(new[]{"look_left","look_right"});
            Check(Voices.Count==count && !soundEnabled,"Muted menu or conversation spoke");
            Console.WriteLine("PASS real speech-command parser, Chinese/Japanese selection, one-shot trial, quoted text, "+
                "mid-routine change, pending proposal and mute");
        }
        static Size Layout(ToolStripDropDown box,Font font,string key) {
            Check(!box.Visible,"Menu must stay offscreen");
            box.Font=font;
            box.AutoSize=false;
            var size=box.GetPreferredSize(Size.Empty);
            box.Size=size;box.PerformLayout();
            int bottom=0;
            foreach(ToolStripItem item in box.Items) {
                if(!item.Available || item is ToolStripSeparator)continue;
                var measured=TextRenderer.MeasureText(item.Text,item.Font,Size.Empty,
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                var actual=item.Bounds;
                Check(actual.Top>=bottom && actual.Bottom<=box.Height && actual.Right<=box.Width &&
                    actual.Width>=measured.Width && actual.Height>=measured.Height-1,
                    "Clipping or overlap "+key+" "+item.Text+" item="+actual+" text="+measured+" box="+size);
                bottom=actual.Bottom;
            }
            Check(bottom>0 && size.Width<700 && size.Height<=720,"Menu does not fit "+key+" "+size);
            Check(!box.Visible,"Layout displayed a menu");
            return size;
        }
        void CheckMenu() {
            foreach(int percent in new[]{100,125,150,175,200}) {
                using(var font=new Font(SystemFonts.MenuFont.FontFamily,12f*percent/100f,FontStyle.Regular,GraphicsUnit.Pixel))
                using(var root=LibraryBranch("动作库")) {
                    FillActionLibrary(root);
                    var main=Layout(root.DropDown,font,"main-"+percent);
                    int groups=0,items=0;
                    var max=Size.Empty;
                    foreach(ToolStripItem child in root.DropDownItems) {
                        var branch=child as ToolStripMenuItem;
                        if(branch==null || !branch.HasDropDownItems)continue;
                        var size=Layout(branch.DropDown,font,branch.Text+"-"+percent);
                        if(size.Width>max.Width)max.Width=size.Width;
                        if(size.Height>max.Height)max.Height=size.Height;
                        ++groups;
                        foreach(ToolStripItem action in branch.DropDownItems) {
                            if(!(action is ToolStripMenuItem))continue;
                            Selected=null;
                            action.PerformClick();
                            if(action.Text=="演示整组") {
                                Check(Selected.SequenceEqual(CompanionGesture.ListActions(branch.Text)),"Group menu wiring");
                            } else {
                                ++items;
                                Check(Selected.Length==1 && action.Text==CompanionGesture.Label(Selected[0]) &&
                                    action.ToolTipText.Contains(CompanionGesture.JapaneseCommand(Selected[0])),"Menu wiring or tooltip");
                            }
                        }
                    }
                    Check(groups==10 && items==49,"Lost a menu item");
                    Check(!root.DropDown.Visible && Application.OpenForms.Count==0,"A visible control escaped the test");
                    Console.WriteLine("PASS menu at "+percent+"% text scale, main "+main.Width+"x"+main.Height+
                        ", largest group "+max.Width+"x"+max.Height+", 49 items and 10 group bindings");
                }
            }
        }
        [STAThread]
        static int Main() {
            Console.OutputEncoding=new UTF8Encoding(false);
            try {
                WindowsFormsSynchronizationContext.AutoInstall=false;
                Application.EnableVisualStyles();
                var rows=File.ReadAllLines("actions.tsv",Encoding.UTF8).Select(line=>line.Split('\t')).ToArray();
                CheckWords(rows);CheckSequences();CheckAmbient();
                new ControlWindow().CheckFlow(rows).GetAwaiter().GetResult();
                new ControlWindow().CheckLanguage().GetAwaiter().GetResult();
                new ControlWindow().CheckMenu();
                return 0;
            } catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
