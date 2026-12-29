using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Amadeus
{
    // Only complete user utterances can create a sequence. No provider,
    // transcript, setting, external target or script can add a step.
    internal static class CompanionRoutine
    {
        static readonly Random Shuffle=new Random();
        static readonly Regex Prefix=new Regex(@"\A(?:那就|那|我想让|我想看(?:看)?|麻烦|请)?你?(?:给我|帮我)?(?:依次|按顺序|连续)?");
        const string Next=@"(?:然后再?|接下来|接着再?|再(?!见)|最后再?|并且|和(?!我)|次に|次は|その後|それから|そして|最後に)";
        static readonly Regex Separator=new Regex(@"(?:[，,、；;。]+(?:"+Next+@"|后)?|"+Next+@"|(?<=[てで])から[，,、]?)");
        static readonly Regex ShowAll=new Regex(@"\A(?:把)?(?:你(?:能做|会做|会|支持)的)?(?:所有|全部|每个|各种)?(?:的)?(?:原地)?动作(?:都|全部|全都)?(?:展示|演示|表演|来|做)(?:一遍|一轮|一次)(?:给我看)?\z");
        static readonly Regex Showcase=new Regex(@"\A(?:展示|演示|表演)(?:一下)?(?:所有|全部|每个)(?:的)?(?:原地)?动作(?:一遍|一轮|一次)?\z");
        static readonly Regex Category=new Regex(@"\A(?:展示|演示|表演|来一组|做一组)(?:一下)?(.{2})(?:类|组)?(?:的)?动作(?:一遍|一轮|一次)?\z");
        static readonly Regex Surprise=new Regex(@"\A(?:能做什么动作[?？,，]?)?(?:随便|随机)(?:给我)?(?:做|来|展示|演示|表演)(?:一?些|几个|两三个|(?<count>[一二两三四五六1-6]?)个)(?:不同的)?动作\z");
        static readonly Regex RepeatCount=new Regex(@"\A(?:(?<count>[二两三四五六2-6])回(?<step>.+)|(?<step>.+?)(?<count>[二两三四五六2-6])(?:次|遍|回))\z");
        static readonly Regex Halt=new Regex(@"\A(?:(?:请|快)?先?(?:停(?:一下|下|下来|止|止动作|止表演|止演示|止播放)?|别走了|别动了?|不用继续了|取消动作|停止当前动作|取消表演|不用再做了|别跳了)[吧呀啦]?|(?:やめて|止めて|止まって)(?:ください)?|ストップ|中止して)\z");

        static int Times(string value) {
            if(value.Length==0)return 1;
            if(value=="两")return 2;
            int n="零一二三四五六".IndexOf(value[0]);
            return n>=1?n:value[0]-'0';
        }
        static string Step(string part) {
            part=Regex.Replace(part,@"\A(?:先|再|然后|最后|首先|首先请|まず|次に|次は|そして|最後に|それから)?(?:给我|向我|对我)?","");
            part=Regex.Replace(part,@"(?:给我看看?|试一试|试试|吧|呢|呀|哦|啊)$","");
            switch(part) {
                case "思考":return "ponder";
                case "走":case "走动":return "stroll";
                case "左走":case "向左":case "往左":case "左边走":case "走到左边":return "stroll-left";
                case "右走":case "向右":case "往右":case "右边走":case "走到右边":return "stroll-right";
            }
            var cue=CompanionGesture.Request(part);
            return cue!=null && (State.IsGesture(cue.action)||Walk(cue.action))?cue.action:null;
        }
        internal static bool Walk(string action) {
            return action=="stroll" || action=="stroll-left" || action=="stroll-right";
        }
        internal static string[] Sample(int count,bool legacy) {
            if(count<1 || count>6)throw new ArgumentOutOfRangeException("count");
            string[] pool=CompanionGesture.ListActions(null,legacy);
            lock(Shuffle)for(int i=0;i<count;i++) {
                int next=Shuffle.Next(i,pool.Length);
                string value=pool[i];pool[i]=pool[next];pool[next]=value;
            }
            Array.Resize(ref pool,count);
            return pool;
        }
        internal static string[] Parse(string text,bool legacy=false) {
            if(String.IsNullOrWhiteSpace(text) || text.Length>192)return null;
            string key=Prefix.Replace(CompanionGesture.Clean(text),"",1).TrimEnd('吧');
            if(ShowAll.IsMatch(key) || Showcase.IsMatch(key) || key=="全部の動きを見せて" ||
                key=="全部やってみて" || key=="全部のポーズを見せて")return CompanionGesture.ListActions(null,legacy);
            var group=Category.Match(key);
            if(group.Success) {
                var items=CompanionGesture.ListActions(group.Groups[1].Value,legacy);
                if(legacy && items.Length==0)items=CompanionGesture.ListActions(group.Groups[1].Value);
                if(items.Length!=0)return items;
                return null;
            }
            var sample=Surprise.Match(key);
            if(sample.Success || key=="ランダムに三つやって") {
                int count=sample.Groups["count"].Success?Times(sample.Groups["count"].Value):3;
                return Sample(count,legacy);
            }
            if(key=="左右走一走" || key=="左右走走" || key=="左右走一下")return new[]{"stroll-left","stroll-right"};
            if(key=="左右看一看" || key=="左右看看" || key=="左右看一下" || key=="左顾右盼" || key=="左右を見て")
                return new[]{"look_left","look_right"};
            bool ordered=Regex.IsMatch(key,@"先|然后|再(?!见)|接着|最后");
            if(!ordered && Regex.IsMatch(key,@"\A(?:能不能|可不可以|可以|能|会|支持).+(?:和|[、,，]).+(?:吗|么)\z"))return null;
            if(ordered) {
                key=Regex.Replace(key,@"\A(?:能不能|可不可以|可以|能)(?:给我|帮我)?","");
                key=Regex.Replace(key,@"[，,]?(?:好吗|好不好|可以吗|行吗|试一试|试试|吗|么)?\z","");
            }
            string[] parts=Separator.Split(key);
            if(parts.Length>6 || (parts.Length==1 && !RepeatCount.IsMatch(key)))return null;
            var result=new List<string>();
            foreach(string clause in parts) {
                var repeat=RepeatCount.Match(clause);
                string action=Step(repeat.Success?repeat.Groups["step"].Value:clause);
                int n=Times(repeat.Groups["count"].Value);
                if(action==null || result.Count+n>6)return null;
                for(int j=0;j<n;j++)result.Add(action);
            }
            return result.Count>=2?result.ToArray():null;
        }
        internal static bool Stop(string text) {
            return !String.IsNullOrWhiteSpace(text) && text.Length<=48 && Halt.IsMatch(CompanionGesture.Clean(text));
        }
        // Only these fixed keys are eligible for a local audio lookup.
        internal static State Lead(string action,bool all) {
            return all?
                new State("speaking",action,"那就从挥手开始，一整套都给你看一遍。","手を振るところから、順番に全部見せるわね。"):
                new State("speaking",action,"好，我按你说的顺序来。","よく見てて。順番にやるわよ。");
        }
        internal static State Brake(bool walking,bool sequence) {
            if(walking)return new State("speaking","none","好，先停一下，等会儿我就回原位。","わかった、いったん止まるわ。あとで元の場所に戻るわね。");
            if(sequence)return new State("speaking","none","好，剩下的动作先不做了。","わかった、残りの動きはやめておくわ。");
            return new State("speaking","none","好，先停一下。","わかった、ちょっと止まるわね。");
        }
    }

    internal sealed partial class ControlWindow
    {
        ChatBook.Turn routineOwner, libraryOwner;
        Stage libraryStage;
        string[] lastMenuPlan;
        bool ActionBusy {
            get { return busy || historyBusy || actionOpen || interrupting || pendingOwner!=null || dropCue!=null; }
        }
        bool BasicActor {get{return Player!=null && Player.Ready && !Player.SupportsEnsemble;}}
        bool LibraryAvailable {
            get { return started && Scene && !closed && !switching && !failed && !manual && !covered &&
                !ActionBusy && !chatBook.Pending && Player!=null && Player.Ready && Player.Animated2D &&
                !Player.Paused && !Player.View.IsDisposed && (speech==null || !speech.Busy) &&
                preparingVoice==null && output==null && audioSource==null && preferences==null; }
        }
        void NoticeLibrary(string problem) {
            if(!closed && access!=null)access.Notice(problem);
        }
        bool VisibleTurn(ChatBook.Turn item) {
            return chatBook.Items.Count>0 && chatBook.Items[chatBook.Items.Count-1]==item;
        }
        bool CancelRoutine() {
            if(routineOwner==null)return false;
            routineOwner=libraryOwner=null;
            if(cueFrame==current)AmbientPlayback(null);
            current=new State("idle");
            idleAt=0;
            RefreshState();
            return true;
        }
        bool AtRoutine(ChatBook.Turn item,Stage stage) {
            return !closed && !switching && !manual && !covered && !failed && !ActionBusy && Scene && Player==stage &&
                stage!=null && stage.Ready && stage.Animated2D && !stage.Paused && !stage.View.IsDisposed &&
                routineOwner==item && (item==libraryOwner?!chatBook.Pending:VisibleTurn(item));
        }
        // The old renderer exposes only action. The ensemble sets action as
        // soon as it queues a request, and visibleAction after drawing it.
        static string GestureVisible(string id) {
            if(!State.IsGesture(id))throw new ArgumentException("Unknown gesture");
            return "s.action==='"+id+"' && (!('visibleAction' in s) || s.visibleAction==='"+id+"')";
        }
        void CancelGesture(Stage stage) {
            if(stage==null || stage!=Player || !stage.SupportsEnsemble || !stage.Ready ||
                stage.Paused || stage.View.IsDisposed || closed || switching)return;
            // A queued clip can still be loading when the user stops or when
            // the first-frame deadline expires. Do not start it afterwards.
            try { stage.Motion("cancel-gesture"); }
            catch(InvalidOperationException){}
            catch(System.Runtime.InteropServices.COMException){}
        }
        // Observe the renderer starting and finishing each clip. The duration
        // is only a watchdog, never the cue to begin a following movement.
        Task<bool> AwaitStep(ChatBook.Turn item,Stage stage,State frame,string test,int timeout) {
            return AwaitFrame(stage,test,timeout,()=>AtRoutine(item,stage) && current==frame);
        }
        async Task<bool> AwaitFrame(Stage stage,string test,int timeout,Func<bool> active) {
            long limit=clock.ElapsedMilliseconds+timeout;
            var deadline=Task.Delay(timeout);
            string script="(()=>{const s=document.body.dataset;return "+test+"})()";
            while(active() && clock.ElapsedMilliseconds<limit) {
                var read=stage.Core.ExecuteScriptAsync(script);
                if(!read.IsCompleted && await Task.WhenAny(read,deadline)!=read)
                    return false;
                string result=await read;
                if(result!="false")return result=="true" && active();
                await Task.Delay(70);
            }
            return false;
        }
        void RoutineResponse(ChatBook.Turn item,string response,string source) {
            if(closed)return;
            if(libraryOwner==item){NoticeLibrary(response);return;}
            if(!VisibleTurn(item))return;
            if(item.Answer==null)FinishNative(response,source,JapaneseSource.GestureCaption(response));
            else {
                item.Answer=response;item.Source=source;item.Japanese=JapaneseSource.GestureCaption(response);
                if(nativeChat!=null && !nativeChat.IsDisposed)nativeChat.ShowSpoken(item);
            }
        }
        void ActionNotice(string text,bool menu,ChatBook.Turn item) {
            string japanese=JapaneseSource.GestureCaption(text);
            if(menu)NoticeLibrary(text);
            else if(item!=null)RoutineResponse(item,text,"未执行");
            else FinishNative(text,"未执行",japanese);
            if(closed || switching || manual || covered || ActionBusy || failed || Player==null ||
                !Player.Ready || Player.Paused || Player.View.IsDisposed)return;
            StopVoice(true);
            current=new State("speaking","none",text,japanese);
            idleAt=clock.ElapsedMilliseconds+Math.Max(3900,text.Length*180);
            RefreshState();
            PlayCompanionCue(current,text,false);
        }
        // The menu speaks and animates without opening, submitting to, or
        // changing the conversation. Only the current renderer owns a replay.
        async Task PlayLibrary(string[] plan) {
            if(!LibraryAvailable) {
                NoticeLibrary("请先显示桌面，等当前操作结束后再试。");
                return;
            }
            if(plan==null) {
                Brake(CancelRoutine(),true);
                return;
            }
            if(plan.Length<1 || plan.Length>49 || Array.Exists(plan,x=>!State.IsGesture(x) ||
                (BasicActor && CompanionGesture.Legacy(x)!=x))) {
                NoticeLibrary(CompanionGesture.LegacyNotice);
                return;
            }
            CancelRoutine();
            var stage=Player;
            if(plan.Length==1) {
                StopVoice(true);
                if(await PlayGesture(CompanionGesture.Cue(plan[0]),plan[0],true) && stage==Player) {
                    libraryStage=stage; lastMenuPlan=(string[])plan.Clone();
                }
                return;
            }
            libraryOwner=new ChatBook.Turn();
            await Perform(libraryOwner,stage,plan);
        }
        async Task<bool> PlayGesture(State gesture,string replay,bool fromMenu) {
            var stage=Player;
            var item=!fromMenu && chatBook.Pending?chatBook.Items[chatBook.Items.Count-1]:null;
            if(replay!=null && BasicActor && CompanionGesture.Legacy(replay)!=replay) {
                ActionNotice(CompanionGesture.LegacyNotice,fromMenu,item);
                return false;
            }
            if(replay!=null && (covered || (stage!=null && (stage.Paused ||
                (started && (!stage.Ready || !stage.Animated2D || stage.View.IsDisposed)))))) {
                current=new State("idle");idleAt=0;
                if(fromMenu)NoticeLibrary("桌面画面暂停了。恢复播放后再试试吧。");
                else FinishNative("桌面画面暂停了。回到桌面后说“再来一次”，我再做给你看。","未执行",null,replay);
                RefreshState();
                return false;
            }
            // A second submitted command is a distinct performance.
            if(current.action==gesture.action) {
                current=new State("idle");
                RefreshState();
            }
            current=demonstrationOwner=gesture;
            if(!fromMenu)FinishNative(gesture.text,"本机动作",gesture.Japanese,replay);
            idleAt=clock.ElapsedMilliseconds+CompanionGesture.DisplayMs(gesture.action);
            RefreshState();
            if(replay!=null && stage!=null && stage.Ready && stage.SupportsEnsemble) {
                Func<bool> owner=()=>!closed && Player==stage && current==gesture &&
                    (item==null?!chatBook.Pending:VisibleTurn(item));
                bool seen=false;
                try {
                    seen=await AwaitFrame(stage,GestureVisible(replay),3000,
                        ()=>owner() && !manual && !covered && !switching && !ActionBusy && stage.Ready &&
                            !stage.Paused && !stage.View.IsDisposed);
                } catch(InvalidOperationException){}
                  catch(TaskCanceledException){}
                  catch(System.Runtime.InteropServices.COMException){}
                if(!owner())return false;
                if(!seen) {
                    CancelGesture(stage);
                    const string problem="这个动作还没加载好。稍后再试一次吧。";
                    ActionNotice(problem,fromMenu,item);
                    return false;
                }
                idleAt=Math.Max(idleAt,clock.ElapsedMilliseconds+CompanionGesture.Duration(replay)+200);
            }
            PlayCompanionCue(gesture,gesture.text,false);
            return true;
        }
        void Brake(bool prior,bool fromMenu) {
            var stage=Player;
            StopVoice(true);
            CancelGesture(stage);
            // A speaking state lets the walk controller brake on a planted
            // foot. A forced viewport reset would snap straight to home.
            current=CompanionRoutine.Brake(stage!=null && (stage.InStride || stage.RestOffset!=0),prior);
            idleAt=clock.ElapsedMilliseconds+Math.Max(2800,current.text.Length*210);
            if(!fromMenu)FinishNative(current.text,"本机动作",current.Japanese);
            RefreshState();
            PlayCompanionCue(current,current.text,false);
        }
        bool GuideAction(string text) {
            var directory=CompanionGesture.Directory(text,BasicActor);
            if(directory!=null) {
                // The list is scrollable and selectable in chat. Keep it off
                // the wallpaper and out of the selected voice output.
                StopVoice(true);
                current=new State("idle");idleAt=0;
                FinishNative(directory,"动作清单");
                RefreshState();
                return true;
            }
            if(!BasicActor && service && LocalAlive)return false;
            string id;
            var answer=CompanionGesture.Guide(text,BasicActor,out id);
            if(answer==null)return false;
            if(answer.text==CompanionGesture.LegacyNotice) {
                ActionNotice(answer.text,false,null);
                return true;
            }
            StopVoice(true);
            current=answer;idleAt=clock.ElapsedMilliseconds+Math.Max(4000,answer.text.Length*135);
            FinishNative(answer.text,"动作说明",answer.Japanese,id);
            RefreshState();
            return true;
        }
        async Task<bool> HandleRoutine(string text) {
            var item=chatBook.Items[chatBook.Items.Count-1];
            var stage=Player;
            if(ActionBusy) {
                if(text!="演示收纳" && text!="演示放回" && !CompanionRoutine.Stop(text) && !CompanionGesture.Repeat(text) &&
                    CompanionRoutine.Parse(text,BasicActor)==null && CompanionGesture.Request(text)==null &&
                    CompanionGesture.Directory(text,BasicActor)==null)return false;
                FinishNative("等当前操作结束后再试试吧。","未执行");
                return true;
            }
            bool prior=CancelRoutine();
            if(CompanionRoutine.Stop(text)) {
                Brake(prior,false);
                return true;
            }
            var plan=CompanionRoutine.Parse(text,BasicActor);
            if(plan==null && chatBook.Items.Count>=2 && CompanionGesture.Repeat(text) && !SpeechTrialFollowup(text))
                plan=chatBook.Items[chatBook.Items.Count-2].Routine;
            if(plan==null)return false;
            if(BasicActor && Array.Exists(plan,x=>CompanionGesture.Legacy(x)!=x)) {
                ActionNotice(CompanionGesture.LegacyNotice,false,item);
                return true;
            }
            if(plan.Length==1 && State.IsGesture(plan[0])) {
                StopVoice(true);
                await PlayGesture(CompanionGesture.Cue(plan[0]),plan[0],false);
                return true;
            }
            return await Perform(item,stage,plan);
        }
        async Task<bool> Perform(ChatBook.Turn item,Stage stage,string[] plan) {
            StopVoice(true);
            routineOwner=item;
            State frame=current=new State("idle");
            idleAt=long.MaxValue;
            RefreshState();
            int done=0;
            string problem="桌面画面还没准备好，等恢复播放后再试试吧。";
            try {
                if(!AtRoutine(item,stage))return true;
                if(Array.Exists(plan,CompanionRoutine.Walk)) {
                    if(OrbitEnabled){problem="先退出图标环绕模式，我才能走动。";return true;}
                    if(access==null)return true;
                    if(access.Portrait!="full")access.SelectPortrait("full");
                    if(!await AwaitStep(item,stage,frame,"s.art==='full'",3000))return true;
                }
                // The transcript acknowledges the order once. Every step owns its own voice.
                var lead=CompanionRoutine.Lead(CompanionRoutine.Walk(plan[0])?"none":plan[0],plan.Length==49 && plan[0]=="wave");
                foreach(string action in plan) {
                    if(!AtRoutine(item,stage) || current!=frame)return true;
                    bool walk=CompanionRoutine.Walk(action);
                    string until;
                    problem="刚才的动作中断了，先停一下吧。";
                    // A distinct boundary restarts a repeated gesture. Walking
                    // must start from idle to avoid triggering the braking path.
                    if(walk || frame.action==action) {
                        frame=current=new State("idle");
                        RefreshState();
                        if(!await AwaitStep(item,stage,frame,"s.state==='idle' && s.action==='none'",3000))return true;
                    }
                    string spoken;
                    if(walk) {
                        if(OrbitEnabled)return true;
                        spoken=action=="stroll-left"?"那我去左边看看。":action=="stroll-right"?
                            "那我去右边看看。":"好，正好活动一下。";
                        int direction=action=="stroll-left"?-1:action=="stroll-right"?1:0;
                        string result=await stage.Stroll(direction,false,true);
                        if(result!="started" && result!="returning") {
                            problem=StrollProblem(result);return true;
                        }
                        until=result=="returning"?"s.stroll==='home'":"s.stroll==='out'?false:s.stroll==='rest'?true:null";
                    } else {
                        if(!State.IsGesture(action))return true;
                        frame=current=CompanionGesture.Cue(action);
                        spoken=frame.text;
                        RefreshState();
                        if(!await AwaitStep(item,stage,frame,GestureVisible(action),3000))return true;
                        until="s.action==='none'";
                    }
                    if(!AtRoutine(item,stage) || current!=frame)return true;
                    if(done==0) {
                        item.Routine=(string[])plan.Clone();
                        if(item==libraryOwner){libraryStage=stage; lastMenuPlan=item.Routine;}
                        else FinishNative(lead.text,"本机动作",lead.Japanese);
                    }
                    PlayCompanionCue(frame,spoken,false);
                    int timeout=walk?16000:Math.Max(8500,CompanionGesture.Duration(action)+3200);
                    if(!await AwaitStep(item,stage,frame,until,timeout))return true;
                    ++done;
                    if(CompanionCuePlaying(frame) || cueFrame==frame) {
                        long limit=clock.ElapsedMilliseconds+16000;
                        while(CompanionCuePlaying(frame) && clock.ElapsedMilliseconds<limit) {
                            if(!AtRoutine(item,stage) || current!=frame)return true;
                            await Task.Delay(45);
                        }
                        if(cueFrame==frame)AmbientPlayback(null);
                    }
                }
                return true;
            } catch(InvalidOperationException){return true;}
              catch(TaskCanceledException){return true;}
              catch(System.Runtime.InteropServices.COMException){return true;}
            finally {
                if(routineOwner==item) {
                    // A covered direct chat may still receive the problem in
                    // its transcript. Never queue it for a later resume.
                    bool explain=done==0 && current==frame && AtRoutine(item,stage);
                    routineOwner=null;
                    if(!closed && current==frame) {
                        if(done<plan.Length && State.IsGesture(frame.action))CancelGesture(stage);
                        idleAt=0;
                        current=explain?new State("speaking","none",problem,JapaneseSource.GestureCaption(problem)):new State("idle");
                        if(explain)idleAt=clock.ElapsedMilliseconds+4100;
                        RefreshState();
                        if(explain)PlayCompanionCue(current,problem,false);
                    }
                    if(done<plan.Length)RoutineResponse(item,(done>0?"做完了前 "+done+" 个。":"")+problem,
                        done>0?"已中断":"未执行");
                    if(libraryOwner==item)libraryOwner=null;
                }
            }
        }
    }
}
