// Synthetic clock only. No real windows, input hooks, voices or network.
using System;
namespace Amadeus {
    // Compile NativeInvite's production placement checks without a host or HWND.
    static class Program {
        internal static bool Native { get { return false; } }
        internal static bool Verify { get { return true; } }
        internal static bool NativeTest { get { return true; } }
    }
    static class DesktopChrome {
        internal static System.Windows.Forms.Cursor Pointer { get { throw new InvalidOperationException("unexpected window"); } }
    }
    class AmbientChecks {
        static void Assert(bool condition,string detail) {
            if(!condition)throw new InvalidOperationException(detail);
        }
        static bool Aside(AmbientSchedule schedule,State frame) {
            return schedule.Owns(frame) && frame.state=="speaking";
        }
        static void VoiceSlots(int seed) {
            // Cache availability and PCM length are verified by GsvCheck.
            var fixedLines=new System.Collections.Generic.HashSet<string>{
                "嗨，我在这儿。","我有一个假设。先听我说完，再反驳也不迟。","嗯，推理到这里还说得通。然后呢？",
                "先别急着下结论。实验条件和上次一样吗？","先休息一下。实验可以重来，睡眠可不能一直欠着。"
            };
            var r=new AmbientSchedule(new Random(seed)){PreferVoice=true};
            var idle=new State("idle");
            r.Watch(0,true);
            var intro=r.Advance(1750,true,1750,8,idle);
            Assert(Aside(r,intro) && intro.text=="我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？",
                "an early hover can use its cached introduction");
            r.Watch(2000,false);
            var used=new System.Collections.Generic.HashSet<string>();
            long current=2000;
            var frame=intro;
            for(int i=0;i<12;i++) {
                frame=r.Advance(current,true,0,8,frame);
                for(int tick=1;tick<=60;tick++) {
                    current+=750;
                    frame=r.Advance(current,true,500,8,frame);
                }
                r.Watch(current,true);
                current+=2000;
                frame=r.Advance(current,true,2000,8,frame);
                Assert(Aside(r,frame) && frame.text!=intro.text && used.Add(frame.text),
                    "vary repeated hover reactions without repeating the introduction");
                r.Watch(current,false);
            }
            r=new AmbientSchedule(new Random(seed)){PreferVoice=true};
            used.Clear();
            int lastVoice=-1;
            for(int i=0;i<90;i++) {
                var line=r.Pick(15);
                if(fixedLines.Contains(line.text)) {
                    Assert(i==0 || i-lastVoice==3,"cache cadence");
                    lastVoice=i;used.Add(line.text);
                }
                Assert(lastVoice>=0 && i-lastVoice<=2,"too many caption-only slots");
            }
            Assert(used.Count==fixedLines.Count,"rotate the fixed phrases");
            var suspended=new AmbientSchedule(new Random(seed)){PreferVoice=true};
            suspended.Watch(0,true);
            var greeting=suspended.Advance(1750,true,1750,8,idle);
            Assert(suspended.Advance(6000,true,6000,8,greeting).state=="idle","discard stale speech after a clock gap");
            var walk=new AmbientSchedule(new Random(seed)){WalkEligible=true};
            frame=idle;
            current=0;
            while(!walk.WalkDue && current<100000) {
                current+=750;
                frame=walk.Advance(current,true,(uint)current,19,frame);
            }
            Assert(walk.WalkDue,"first scheduled walk");
            walk.WalkBlocked();
            current+=750;
            frame=walk.Advance(current,true,(uint)current,19,frame);
            Assert(!walk.WalkDue && Aside(walk,frame),"a blocked route should not waste an idle slot");
        }
        static void TimeSlots(int seed) {
            var all=new System.Collections.Generic.HashSet<string>();
            foreach(int hour in new[]{6,11,14,18,23}) {
                var choices=new System.Collections.Generic.HashSet<string>();
                var r=new AmbientSchedule(new Random(seed));
                for(int i=0;i<100;i++) {
                    State line=r.Pick(hour);
                    if(i%5==2)choices.Add(line.text);
                }
                Assert(choices.Count==5 && !all.Overlaps(choices),"five different lines for each time band");
                all.UnionWith(choices);
                Assert(hour==6?choices.Contains("早。今天打算从哪个问题开始？"):
                    hour==11?choices.Contains("已经中午了？等我把这一行写完就一起去。"):
                    hour==14?choices.Contains("要不要一起歇一会儿？"):
                    hour==18?choices.Contains("今天辛苦了。晚上就按自己的节奏来吧。"):
                    choices.Contains("晚安。剩下的实验明天再做，别熬夜。"),"wrong time slot");
            }
        }
        static void AppearanceRequests() {
            string[,] shortCues={
                {"stroll","走动 走一走 走走 走几步 走两步 走动一下 走路 来回走走 散个步 散步 走一圈 来回走动 走一来回"},
                {"stroll-left","往左走 向左走 往左走两步 向左走两步"},
                {"stroll-right","往右走 向右走 往右走两步 向右走两步"},
                {"change-outfit","换装 换衣服 换套衣服 换一套衣服 换件衣服 换个造型"},
                {"wear-classic","常服 换常服 换上常服 穿常服 换回常服 换上经典常服 换上便装 换便装 换上外套 脱下白大褂 脱掉白大褂"},
                {"wear-lab","白大褂 换白大褂 穿白大褂 穿上白大褂 换回白大褂 换上白大褂 换实验服 换上实验服 换回实验服"}
            };
            int originals=0;
            for(int i=0;i<shortCues.GetLength(0);i++)foreach(string text in shortCues[i,1].Split(' ')) {
                var cue=CompanionGesture.Request("红莉栖，请"+text+"！");
                Assert(cue!=null && cue.state=="idle" && cue.action==shortCues[i,0],"lost original command "+text);
                originals++;
            }
            string[,] commands={
                {"红莉栖，你可以往右边走几步给我看看吗？","stroll-right"},
                {"牧濑红莉栖，能不能请你往左边走两步让我看看呢？","stroll-left"},
                {"往左边走走","stroll-left"},{"请往右走一下","stroll-right"},
                {"来回走两步","stroll"},{"能不能走动一下？","stroll"},
                {"你能走两步吗","stroll"},{"走一走，好吗？","stroll"},
                {"我想看你走路","stroll"},{"给我演示一下走动吧","stroll"},
                {"可以换套衣服让我看看吗","change-outfit"},{"请你换个造型吧","change-outfit"},
                {"能不能换身便装","wear-classic"},{"把白大褂脱掉吧","wear-classic"},
                {"穿上经典常服给我看看吧","wear-classic"},{"我想看看你换上外套","wear-classic"},
                {"把白大褂换上吧","wear-lab"},{"请穿上白大褂给我看看","wear-lab"},
                {"麻烦你换回实验服，好不好？","wear-lab"},{"换回白大褂","wear-lab"},
                {"你可不可以向左边走几步给我看呀","stroll-left"},{"你能走动给我看看吗？","stroll"},
                {"换一下衣服吧","change-outfit"},{"你可以换上另一套衣服吗？","change-outfit"},
                {"把衣服换成白大褂","wear-lab"},{"请你再穿回那件白大褂","wear-lab"},
                {"能换上那套常服吗？","wear-classic"},{"能把白大褂换成便装吗","wear-classic"}
            };
            for(int i=0;i<commands.GetLength(0);i++) {
                var cue=CompanionGesture.Request(commands[i,0]);
                Assert(cue!=null && cue.state=="idle" && cue.action==commands[i,1],"expected "+commands[i,1]+" for "+commands[i,0]);
            }
            string[] questions={
                "你会走路吗？","你能换装吗？","你能不能换衣服？","可以走动吗","你会不会走两步？",
                "你走路吗？","你换装吗？","你能散步吗？","你可以走路吗","你换衣服吗？",
                "你能换哪些衣服？","能换装或走动吗？","请问你能换装吗？","你有白大褂吗？",
                "不要向右走","能不能别走两步","请你先不要换上白大褂","不能换身便装吗",
                "如果换件衣服会怎样？","你要是能来回走两步就好了","“请穿上白大褂给我看看”",
                "重复这句话：往左边走走","为什么不能换衣服？","帮我解释怎么换回白大褂",
                "往左走两步然后挥手","先走两步，再说下原理","你可以往右边走几步给我看看吗？还想问点别的。",
                "我往右边走几步","我想换件衣服","我想看你走路的动画是怎么做的？",
                "常服和白大褂哪个好看","如果换上白大褂","换上白大褂的你很可爱","往左边走走能到哪？"
            };
            foreach(string text in questions)Assert(CompanionGesture.Request(text)==null,"unexpected local cue for "+text);
            Console.WriteLine("PASS "+originals+" original cues, "+commands.GetLength(0)+" walk/outfit requests and "+questions.Length+" non-commands");
        }
        static void BetweenLines(int seed) {
            var idle=new State("idle");
            var live=new AmbientSchedule(new Random(seed));
            State frame=idle;
            // Brief returns to the desktop used to miss every cue.
            for(long t=0;t<=3750;t+=750)frame=live.Advance(t,true,(uint)t,13,frame);
            Assert(live.Owns(frame) && frame.state=="idle" && frame.text=="" &&
                (frame.action=="wink" || frame.action=="nod"),"brief idle should get a silent glance");
            Assert(live.CanShow(frame,0,false,0) && !live.CanShow(idle,20000,false,0) &&
                !live.CanShow(idle,0,true,0) && !live.CanShow(idle,0,false,140) &&
                !live.CanShow(new State("idle","wave"),0,false,0),"respect explicit action sequences and travel");
            Assert(live.Advance(4500,true,15,13,frame).action=="none","silent response dismissed on input");
            for(long t=5250;t<9000;t+=750)
                Assert(!live.Owns(live.Advance(t,true,(uint)(t-4500),13,idle)),"no immediate replay");
            var paused=new AmbientSchedule(new Random(seed));
            frame=idle;
            for(int t=0;t<=3750;t+=750)frame=paused.Advance(t,true,(uint)t,16,frame);
            Assert(paused.Advance(4500,false,4500,16,frame).action=="none","hide on pause");
            Assert(!paused.Owns(paused.Advance(90000,true,90000,16,idle)),"no wake backlog");
            var touched=new AmbientSchedule(new Random(seed));
            frame=idle;
            for(int t=0;t<=3750;t+=750)frame=touched.Advance(t,true,(uint)t,16,frame);
            State reply=new State("speaking","wave","real");
            Assert(ReferenceEquals(reply,touched.Advance(4500,true,4500,16,reply)),
                "never overwrite a real turn when a glance ends");
            foreach(int pace in new[]{0,1,2}) {
                var schedule=new AmbientSchedule(new Random(seed)){Pace=pace};
                int gestures=0,spoken=0;
                long last=-1;
                frame=idle;
                string lastAction="";
                for(long t=0;t<600000;t+=750) {
                    var next=schedule.Advance(t,true,(uint)t,19,frame);
                    if(schedule.Owns(next) && !ReferenceEquals(next,frame)) {
                        Assert(next.action!=lastAction,"adjacent gestures should vary");
                        lastAction=next.action;
                        if(next.state=="idle") {
                            Assert(next.text=="" && State.IsGesture(next.action),"silent gesture contract");
                            Assert(last<0 || t-last>=(pace==2?10000:18000),"gesture cooldown");
                            last=t;gestures++;
                        } else spoken++;
                    }
                    frame=next;
                }
                Assert(pace==0?gestures==0:gestures>=(pace==1?10:20),"pace controls silent motion");
                Assert(pace==0?spoken>=4 && spoken<=8:pace==1?spoken>=8 && spoken<=14:
                    spoken>=14 && spoken<=27,"small movements must not replace or add speech");
            }
            var reduced=new AmbientSchedule(new Random(seed)){ReduceMotion=true,WalkEligible=true};
            frame=idle;
            for(long t=0;t<180000;t+=750) {
                frame=reduced.Advance(t,true,(uint)t,8,frame);
                Assert(!reduced.WalkDue && (!reduced.Owns(frame) || Aside(reduced,frame)),
                    "respect reduced motion");
            }
        }
        static void Run(int seed) {
            BetweenLines(seed);
            VoiceSlots(seed);
            TimeSlots(seed);
            var r=new AmbientSchedule(new Random(seed));
            r.Pace=1;
            long t=0;
            var idle=new State("idle");
            State frame=idle;
            for(;t<20000;t+=250) {
                frame=r.Advance(t,true,(uint)t,9,frame);
                if(Aside(r,frame))break;
            }
            Assert(t>=12000 && t<=18250,"initial interval");
            Assert(frame.state=="speaking" && frame.action=="wave" && frame.text=="嗨，我在这儿。" &&
                frame.Japanese==null,"initial fixed greeting");
            long first=t;
            if(seed%4==0) {
                var real=new State("speaking","wave","real");
                Assert(ReferenceEquals(real,r.Advance(t+250,false,9000,9,real)),"real reply preemption");
            }else if(seed%4==1) {
                Assert(r.Advance(t+250,false,9000,9,frame).state=="idle","app switch, chat or pause");
            }else if(seed%4==2) {
                Assert(r.Advance(t+250,true,35,9,frame).state=="idle","recent input");
            }else {
                do {t+=250;frame=r.Advance(t,true,18000,9,frame);} while(t-first<6000 && r.Owns(frame));
                Assert(!r.Owns(frame)&&t-first>=3500 && t-first<6000,"expired");
            }
            for(t+=500;t-first<80000;t+=250)if(Aside(r,r.Advance(t,true,(uint)t,12,idle)))break;
            Assert(t-first>=45000 && t-first<=75250,"cooldown");
            var unattended=new AmbientSchedule(new Random(seed));
            unattended.Pace=1;
            long last=-1;
            int count=0;
            frame=idle;
            for(t=0;t<=600000;t+=750) {
                var next=unattended.Advance(t,true,(uint)t,12,frame);
                if(Aside(unattended,next) && !ReferenceEquals(next,frame)) {
                    if(last>=0)Assert(t-last>=45000 && t-last<=75750,"sustained idle cadence");
                    last=t;
                    ++count;
                }
                frame=next;
            }
            Assert(count>=8 && last>525000,"no 150-second cutoff");
            var block=new AmbientSchedule(new Random(seed));
            for(t=0;t<800000;t+=750) {
                Assert(!block.Due(t,false,10000),"blocked");
            }
            Assert(!block.Due(t,true,12000),"no backlog");
            Assert(!block.Due(t+70000,true,12000),"resume gap");
            for(int i=0;i<160;i++)Assert(!block.Due(t+71000+i*750,true,500),"typing");
            var actions=new System.Collections.Generic.HashSet<string>();
            var samples=new System.Collections.Generic.HashSet<string>();
            var recent=new System.Collections.Generic.Queue<string>();
            string priorAction="";
            for(int i=0;i<100;i++){
                var line=r.Pick(i%24);
                Assert(!recent.Contains(line.text) && line.action!=priorAction,"recent repetition");
                Assert(line.text.Length<=32 && State.IsGesture(line.action),"each local line has a gesture");
                samples.Add(line.text);actions.Add(line.action);
                recent.Enqueue(line.text);if(recent.Count>12)recent.Dequeue();priorAction=line.action;
            }
            Assert(actions.Count>=9 && samples.Count>=50,"limited range of gestures or asides");
            var lively=new AmbientSchedule(new Random(seed));
            var slow=new AmbientSchedule(new Random(seed)){Pace=0};
            int a=0,b=0;
            for(t=0;t<600000;t+=750) {
                if(lively.Due(t,true,(uint)t))a++;
                if(slow.Due(t,true,(uint)t))b++;
            }
            Assert(a>=14 && a<=27 && b>=4 && b<=8,"pace control changed no timing");
            var watch=new AmbientSchedule(new Random(seed));
            watch.Watch(100,true);
            Assert(!watch.Owns(watch.Advance(750,true,700,9,idle)),"brief hover should stay silent");
            frame=watch.Advance(2250,true,1700,9,idle);
            Assert(watch.Owns(frame) && frame.action!="none","sustained hover response");
            Assert(!watch.Owns(watch.Advance(2500,true,0,9,frame)),"real input cancels hover reply");
            watch.Watch(2750,false);
            watch.Watch(2900,true);
            Assert(!watch.Owns(watch.Advance(5100,true,2000,9,idle)),"hover chatter throttle");
            watch.Watch(5200,false);
            Assert(CompanionGesture.Request("请摇一下头！").action=="shake_head" &&
                CompanionGesture.Request("红莉栖，叉腰！").action=="hands_on_hips" &&
                CompanionGesture.Request("请双手叉腰").action=="hands_on_hips" &&
                CompanionGesture.Request("请走两步").action=="stroll" &&
                CompanionGesture.Request("向左走两步").action=="stroll-left" &&
                CompanionGesture.Request("向右走").action=="stroll-right" &&
                CompanionGesture.Request("换套衣服").action=="change-outfit" &&
                CompanionGesture.Request("换上白大褂").action=="wear-lab" &&
                CompanionGesture.Request("请换上常服").action=="wear-classic" &&
                CompanionGesture.Request("怎么画双手叉腰？")==null &&
                CompanionGesture.Request("走路时脚疼怎么办？")==null &&
                CompanionGesture.Request("换一套衣服有什么好处？")==null,
                "explicit local motions and costumes only");
            foreach(bool enabled in new[]{false,true}) {
                var stride=new AmbientSchedule(new Random(seed)){WalkEligible=enabled};
                var rest=new State("idle");
                int walks=0,asides=0;
                long previousWalk=-1;
                for(t=0;t<600000;t+=500) {
                    var next=stride.Advance(t,true,(uint)t,13,rest);
                    if(stride.WalkDue) {
                        Assert(enabled && asides>=2 && next.state=="idle" && !stride.Owns(next) &&
                            (previousWalk<0 || t-previousWalk>=72000),"walk interrupted the greeting or cooldown");
                        walks++;previousWalk=t;
                    }
                    if(Aside(stride,next) && !ReferenceEquals(next,rest))asides++;
                    rest=next;
                }
                Assert(enabled?walks>=3:walks==0,"walk schedule");
                stride.Advance(t,false,(uint)t,13,rest);
                Assert(!stride.WalkDue,"movement continued into busy input");
            }
            var gesture=CompanionGesture.Request("请眨眨眼！");
            Assert(gesture!=null && gesture.action=="wink" && gesture.state=="speaking" &&
                CompanionGesture.Request("如何用摄像头检测眨眼？")==null &&
                CompanionGesture.Request("挥手").action=="wave","all direct performance cues stay on device");
            Assert(CompanionGesture.Resolve(new State("speaking","none","我明白了。"),"curious").action=="ponder" &&
                CompanionGesture.Resolve(new State("speaking","wave","你好！"),"serious").action=="wave",
                "honor a deliberate gesture and use model emotion on plain replies");
        }
        static int Main() {
            try {
                AppearanceRequests();
                Assert(!AmbientDesktop.Passive(0xc00000,0x80080),"normal app caption");
                Assert(!AmbientDesktop.Passive(0,0x40020),"task-switchable app");
                Assert(!AmbientDesktop.Passive(0,0),"fullscreen");
                Assert(AmbientDesktop.Passive(0,0x80080),"overlay candidate");
                Assert(AmbientDesktop.Passive(0,0x8000020),"transparent candidate");
                for(int seed=0;seed<100;seed++)Run(seed);
                Console.WriteLine("PASS 100 schedules, 10000 regular and 9000 voice-enabled picks, short idle, blocked walk, quiet/reduced modes, foreground, typing, pause, sequence and reply preemption");
                Assert(typeof(NativeInvite).GetMethod("RenderForTest",System.Reflection.BindingFlags.NonPublic|
                    System.Reflection.BindingFlags.Static,null,new[]{typeof(int)},null)==null &&
                    typeof(NativeInvite).GetProperty("VisibleHandle",System.Reflection.BindingFlags.NonPublic|
                        System.Reflection.BindingFlags.Instance)==null,"removed floating invitation still exists");
                Console.WriteLine("PASS "+NativeInvite.Verify());
                return 0;
            }catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}
        }
    }
}
