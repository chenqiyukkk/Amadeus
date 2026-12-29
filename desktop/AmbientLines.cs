using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;

namespace Amadeus
{
    // A short local aside. No turn, draft, transcript, synthesis, persistence,
    // notification, online service or content from other applications.
    internal sealed class AmbientSchedule
    {
        readonly Random rng;
        long previous=-1,readyAt=-1,next,watchAt=-1,afterWatch,motionAt;
        int pace=2;
        // A short walk replaces a scheduled aside. It does not add a
        // second timer or run while the next turn is already in progress.
        int asidesBeforeWalk=2;
        internal bool WalkEligible {get;set;}
        internal bool WalkDue {get;private set;}
        internal bool ReduceMotion {get;set;}
        internal bool LegacyActions {get;set;}
        internal bool PreferVoice {get;set;}
        internal bool GentleMotion {get;set;}
        internal bool SpinEligible {get;set;}
        int beforeTurn=4;
        // A successful lookup reserves this exact clip for the next frame.
        internal Func<string,int> ReserveVoice {get;set;}
        int reservedMs;
        bool watched,watching;
        State frame;
        long until;
        string lastAction="",lastSilent="";
        int shown;
        readonly System.Collections.Generic.List<string> recent=new System.Collections.Generic.List<string>();
        internal AmbientSchedule(Random random) {rng=random;}
        internal int Pace {
            get{return pace;}
            set {
                if(value<0 || value>2 || pace==value)return;
                pace=value;
                readyAt=-1;motionAt=0;
                next=previous<0?0:previous+FirstDelay();
            }
        }
        int FirstDelay() {return pace==0?rng.Next(24000,36001):pace==1?rng.Next(12000,18001):rng.Next(7000,11001);}
        int Interval() {return pace==0?rng.Next(80000,140001):pace==1?rng.Next(45000,75001):rng.Next(24000,42001);}
        int Quiet {get{return pace==0?24000:pace==1?12000:7000;}}
        int MotionQuiet {get{return pace==2?(GentleMotion?0:2500):5500;}}
        int MotionInterval() {return pace==2?(GentleMotion?rng.Next(7300,11201):rng.Next(11000,15001)):rng.Next(19000,27001);}

        // Monotonic dwell time only. Moving off the character cancels the cue.
        internal void Watch(long now,bool onActor) {
            if(!onActor) {watchAt=-1;watched=false;}
            else if(!watched && watchAt<0)watchAt=now;
        }

        bool ClockGap(long now) {return previous>=0 && (now<previous || now-previous>4000);}
        internal bool Due(long now,bool eligible,uint quietMs)
        {
            bool jumped=ClockGap(now);
            if(now<previous)next=motionAt=afterWatch=0;
            previous=now;
            if(!eligible || jumped) {
                readyAt=watchAt=-1;
                return false;
            }
            if(readyAt<0) {
                readyAt=now+FirstDelay();
                motionAt=Math.Max(motionAt,now+Math.Max(2200,MotionQuiet));
            }
            if(quietMs<Quiet || now<readyAt || now<next)return false;
            next=now+Interval();
            return true;
        }

        internal bool Owns(State value){return frame!=null && ReferenceEquals(value,frame);}
        internal void WalkBlocked() {
            // Only a failed start from this poll can free its slot. The
            // next tick must still pass every focus, input and layout guard.
            if(WalkDue){WalkDue=false;next=0;}
        }
        internal bool CanShow(State value,long idleAt=0,bool inStride=false,int restOffset=0) {
            return idleAt==0 && !inStride && restOffset==0 &&
                (Owns(value) || (value.state=="idle" && value.action=="none"));
        }
        // The renderer accepts silent gestures in idle state. Leave the main
        // greeting clock alone and allow the hand to settle before the next cue.
        // Quiet observations and small self-directed gestures. Save directed
        // signals, applause and dancing for requests and matching dialogue.
        static readonly string[] movements={"wink","nod","ponder","shrug","raise_hand","shake_head",
            "fix_hair","adjust_tie","check_time","look_left","look_right","listen","tilt_head",
            "cross_arms","stretch","rub_eye","sigh","yawn"};
        readonly Queue<string> quietHistory=new Queue<string>();
        string Available(string action) {return LegacyActions?CompanionGesture.Legacy(action):action;}
        State Silent(int hour) {
            int count=shown==0 && lastSilent.Length==0?2:LegacyActions?6:movements.Length;
            int index=rng.Next(count);
            for(int i=0;i<count;i++) {
                string action=movements[(index+i)%count];
                if(action=="yawn" && hour>=9 && hour<21)continue;
                if(action==lastAction || quietHistory.Contains(action))continue;
                quietHistory.Enqueue(action);
                if(quietHistory.Count>3)quietHistory.Dequeue();
                lastAction=lastSilent=action;
                return new State("idle",action);
            }
            return null;
        }
        internal State Advance(long now,bool eligible,uint quiet,int hour,State current,bool deviceActive=false)
        {
            WalkDue=false;
            bool own=Owns(current);
            bool silent=own && frame.state=="idle";
            if(frame!=null && (!own || !eligible || ClockGap(now) || (silent && (ReduceMotion || pace==0)) ||
                quiet<(silent?MotionQuiet:watching?450:Quiet) || (now>=until && (silent || !deviceActive)))) {
                if(own)current=new State("idle");
                frame=null;watching=false;
            }
            bool due=Due(now,eligible && CanShow(current),quiet);
            if(readyAt<0 || frame!=null)return current;
            if(pace>0 && watchAt>=0 && !watched && now>=afterWatch && now-watchAt>=1600 && quiet>=700) {
                watching=watched=true;
                afterWatch=now+(pace==2?35000:70000);
                frame=ReserveVoice!=null?Recorded(hour,true):
                    PreferVoice && recent.Count==0?Line(hoverLines,0):Select(hoverLines,1);
                if(frame==null && !ReduceMotion)frame=Silent(hour);
                next=now+Interval();
            } else if(due) {
                if(WalkEligible && !ReduceMotion && pace>0 && watchAt<0 && asidesBeforeWalk==0) {
                    asidesBeforeWalk=pace==2?rng.Next(2,4):rng.Next(3,5);
                    motionAt=now+MotionInterval();
                    WalkDue=true;
                    return current;
                }
                if(asidesBeforeWalk>0)--asidesBeforeWalk;
                if(SpinEligible && !LegacyActions && !ReduceMotion && pace==2 && watchAt<0 && --beforeTurn<=0) {
                    beforeTurn=rng.Next(5,9);
                    var spin=CompanionGesture.Cue("spin");
                    if(ReserveVoice==null || (reservedMs=ReserveVoice(spin.text))>0) {
                        frame=spin;
                        lastAction=spin.action;
                    }
                }
                if(frame==null)frame=Pick(hour);
                if(frame==null && !ReduceMotion && pace>0)frame=Silent(hour);
            } else if(!ReduceMotion && pace>0 && watchAt<0 && now>=motionAt && quiet>=MotionQuiet &&
                (now+3500<=Math.Max(next,readyAt) || quiet+3500<=Quiet)) {
                frame=Silent(hour);
            }
            if(frame==null)return current;
            motionAt=now+MotionInterval();
            if(frame.state=="idle") {
                int hold=frame.action=="wink"?1800:frame.action=="nod"?1200:3200;
                until=now+Math.Max(hold,CompanionGesture.Duration(frame.action)+200);
                return frame;
            }
            // Leave enough time for either language of each fixed clip.
            until=now+Math.Max(frame.action=="hands_on_hips"?4000:3500,frame.text.Length*290+500);
            until=Math.Max(until,now+CompanionGesture.Duration(frame.action)+200);
            if(ReserveVoice!=null)until=Math.Max(until,now+reservedMs+750);
            return frame;
        }

        // These exact phrases have local clips in both languages. Keep a
        // share of them in rotation even as the subtitle library grows.
        static readonly string[,] contact_hair={
            {"fix_hair","喂，刘海都被你弄乱了。"},
            {"tilt_head","嗯？我头上沾了什么吗？"},
            {"wink","这次算你偷袭成功。"},
            {"shake_head","别乱动，我自己来。"}
        };
        static readonly string[,] contact_face={
            {"listen","嗯，我在听。"},
            {"blush","看这么近干嘛？"},
            {"wink","眨眼的次数也要记录吗？"},
            {"tilt_head","怎么了？想到什么了？"}
        };
        static readonly string[,] contact_sleeve={
            {"adjust_tie","领带歪了？谢谢提醒。"},
            {"shrug","不用戳啦，叫我就好。"},
            {"cross_arms","说吧，又有什么新理论？"},
            {"nod","嗯，有事找我？"}
        };
        static readonly string[,] contact_hand={
            {"wave","好好，我看见你了。"},
            {"high_five","来，击个掌。"},
            {"raise_hand","等一下，这次换我提问。"},
            {"beckon","过来点，给你看个东西。"}
        };
        static readonly string[,] contact_feet={
            {"look_left","那边有什么吗？"},
            {"balance","等一下，让我站稳。"},
            {"stretch","也是，该起来活动活动了。"},
            {"look_right","是要我往那边走？"}
        };
        static readonly string[,] contact_stroll={
            {"none","我去那边想一想。"},
            {"none","走两步，换换思路。"},
            {"none","坐久了，活动一下。"},
            {"none","等我一下，马上回来。"}
        };
        internal State Contact(double x,double y,bool bust) {
            if(bust)y*=.42;
            var pool=y<.092?contact_hair:y<.186?contact_face:
                y<.420 || (y<.485 && x>.36 && x<.64)?contact_sleeve:
                y<.568?contact_hand:contact_feet;
            return Select(pool);
        }

        int walkIndex=-1;
        internal string FootstepAside() {
            int n=contact_stroll.GetLength(0);
            walkIndex=walkIndex<0?rng.Next(n):(walkIndex+1+rng.Next(n-1))%n;
            return contact_stroll[walkIndex,1];
        }

        static readonly string[,] voiced={
            {"wave","嗨，我在这儿。"},
            {"raise_hand","我有一个假设。先听我说完，再反驳也不迟。"},
            {"shake_head","先别急着下结论。实验条件和上次一样吗？"},
            {"nod","嗯，推理到这里还说得通。然后呢？"},
            {"bow","先休息一下。实验可以重来，睡眠可不能一直欠着。"}
        };
        static readonly string[,] lines={
            {"idea","等一下……我好像想通了。"},
            {"look_left","笔记本呢？啊，在这儿。"},
            {"shush","嗯，偶尔安静一会儿也不错。"},
            {"sigh","咖啡又凉了……"},
            {"tilt_head","今天又冒出什么新假设了？"},
            {"blush","我可没有在发呆。是在思考。"},
            {"present","换个角度看，说不定就简单了。"},
            {"ponder","有点想念实验室的白板了。"},
            {"point_down","把最不可能的那个假设也写下来吧。"},
            {"check_time","猜猜我刚才算了什么？提示，和时间有关。"},
            {"idea","找到了！原来是这个负号。"},
            {"ponder","如果昨天的我看到今天的记录，会怎么想呢？"},
            {"stop_palm","等一等，先说好。今天谁来洗烧杯？"},
            {"cross_arms","你要是想找人抬杠，我倒是有空。"},
            {"bow","实验报告，就拜托你再看一眼啦。"},
            {"shrug","什么叫天才也要查资料啊？当然要啊。"},
            {"point_up","下次试试只改一个变量，看看会发生什么。"},
            {"thumbs_up","嗯，能把问题问清楚，已经解决一半了。"},
            {"check_time","好，这次我来计时。准备好了就告诉我。"},
            {"tilt_head","奇怪，为什么偏偏是第三次才成功呢？"},
            {"look_right","只给你一次机会。猜猜我把笔藏在哪儿了？"},
            {"stop_palm","今天可不准再把饮料放在键盘旁边了。"},
            {"facepalm","哼，我就知道你会漏掉这一步。"},
            {"blush","先声明，我才没有在等你夸我。"},
            {"hands_on_hips","说好只再试一次的。这已经是第几次了？"},
            {"raise_hand","我还有个问题。你相信直觉吗？"},
            {"cheer","就算是偶然，也值得再试一次嘛。"},
            {"thumbs_up","好吧，我承认。刚才那个想法有点意思。"},
            {"peace","终于对上了！这种时候真该拍张照。"},
            {"ponder","如果记忆可以复制，哪份才算原件？"},
            {"beckon","喂，有空的话，陪我做个思想实验吧。"},
            {"point_down","你把想法画出来，我帮你看看哪里有问题。"},
            {"listen","刚才有点走神。现在听你说。"},
            {"look_left","别看我，红笔真的不在我这里。"},
            {"wink","今天的实验代号……这个就交给你想吧。"},
            {"stretch","卡住的时候，先去喝口水。对我也管用。"},
            {"raise_hand","我提议，先把最有趣的那个问题挑出来。"},
            {"check_time","我说的五分钟，当然是指实验室时间。"},
            {"ponder","如果能把此刻存起来，你会给它取什么名字？"},
            {"shush","小声点，我在等灵感自己找上门。"},
            {"hands_on_hips","哼，拿布丁当实验经费，谁会批准啊。"},
            {"look_right","咦？我刚才要拿什么来着……"},
            {"raise_hand","提问。如果时间停了，你怎么知道它停了？"},
            {"victory","太好了，这次总算没把正负号写反！"},
            {"facepalm","不太对。再算一次，这回换我用铅笔。"},
            {"stretch","借我十秒钟。来，跟我一起放松肩膀。"},
            {"nod","辛苦了。歇一小会儿，我陪你。"},
            {"laugh","才没有偷笑。好吧，只有一点点。"},
            {"explain","假如今天能重来，我想先记住现在的答案。"},
            {"clap","多谢陪我发呆。这个实验很成功。"},
            {"blush","别误会，我只是刚好有两张电影票。"},
            {"laugh","哈哈，橡皮终于从笔记本里掉出来了。"},
            {"ponder","做梦的时候，大脑会觉得自己醒着吗？"},
            {"listen","有空的话，教我一句你家乡的话吧。"},
            {"cross_arms","我有异议！最后一口布丁应该留给我。"},
            {"wink","等你有空，试着让我先点头再眨眼吧。"},
            {"shrug","没想到，最难复现的居然是昨天那杯咖啡。"},
            {"fix_hair","慢慢来。想好了再告诉我也来得及。"}
        };
        static readonly string[,] morning={
            {"welcome","早。今天打算从哪个问题开始？"},
            {"wink","早上好，我的咖啡可以分你一半。"},
            {"raise_hand","早晨小测验。先吃早饭，还是先赖床五分钟？"},
            {"rub_eye","明明刚睡着，怎么就早上了……"},
            {"stretch","早安！今天也来找点有意思的事做吧。"}
        };
        static readonly string[,] lunch={
            {"check_time","已经中午了？等我把这一行写完就一起去。"},
            {"ponder","午饭吃什么？这个问题每天都难倒我。"},
            {"beckon","到午饭时间了。要一起走走吗？"},
            {"raise_hand","午休表决。我投小睡十分钟一票。"},
            {"wink","午饭后的甜点，留一口给我就好。"}
        };
        static readonly string[,] afternoon={
            {"stretch","要不要一起歇一会儿？"},
            {"check_time","下午的钟是不是走得慢一点？值得验证。"},
            {"yawn","好困……下午的咖啡因去哪儿了？"},
            {"raise_hand","申请一个下午茶时间。理由是我想吃蛋糕。"},
            {"high_five","精神一点。下午场的实验，换你来出题。"}
        };
        static readonly string[,] evening={
            {"nod","今天辛苦了。晚上就按自己的节奏来吧。"},
            {"ponder","今晚想做个什么梦？说不定能提前设计一下。"},
            {"listen","晚上好。挑件今天最有意思的事讲给我听吧。"},
            {"hands_on_hips","先声明，晚上吃布丁和熬夜是两回事。"},
            {"sigh","今晚先把难题留给明天的我。她会理解的。"}
        };
        static readonly string[,] night={
            {"farewell","晚安。剩下的实验明天再做，别熬夜。"},
            {"yawn","好困……再陪你安静一会儿，我就去睡。"},
            {"shake_head","别硬撑。困了就睡，明天还可以接着来。"},
            {"idea","这么晚了，灵感怎么偏偏现在来敲门？"},
            {"check_time","夜深啦。今天就到这里，怎么样？"}
        };
        static readonly string[,] hoverLines={
            // An introduction works on first contact only.
            {"explain","我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？"},
            {"tilt_head","盯着我看这么久，是有问题想问？"},
            {"adjust_tie","看得到啦。你也在等我先开口吗？"},
            {"blush","嗯？我脸上沾了墨水？"},
            {"idea","等一下，让我猜。你又有新点子了？"},
            {"cross_arms","观察对象是我？好歹先告诉我实验目的吧。"},
            {"hands_on_hips","怎么，打算把我也写进观察记录？"},
            {"listen","在听呢，慢慢说。"},
            {"laugh","哈哈，果然还是你先眨眼！"},
            {"shake_head","不行，光靠眼神可传不了实验数据。"},
            {"wink","抓到了。你在等我眨眼，对吧？"},
            {"beckon","我们来聊聊天，好不好？"},
            {"hands_on_hips","哼，比谁先移开视线吗？我可不会输。"},
            {"ponder","我很好奇。你刚才在想什么？"},
            {"surprised","咦？光标停在这里，是想戳我一下？"},
            {"raise_hand","我也有问题。今天过得怎么样？"}
        };
        State Line(string[,] pool,int index) {
            lastAction=Available(pool[index,0]);
            string text=pool[index,1];
            recent.Remove(text);
            recent.Add(text);
            if(recent.Count>24)recent.RemoveAt(0);
            return new State("speaking",lastAction,text);
        }
        State Select(string[,] pool,int start=0) {
            // Prefer unseen lines. Once a short list has been exhausted,
            // pick the least recent one with a different gesture.
            int index=start,best=Int32.MaxValue,ties=0;
            for(int i=start;i<pool.GetLength(0);i++) {
                if(Available(pool[i,0])==lastAction)continue;
                int age=recent.IndexOf(pool[i,1]);
                if(age<best){best=age;ties=0;}
                if(age==best && rng.Next(++ties)==0)index=i;
            }
            return Line(pool,index);
        }
        State Recorded(int hour,bool hover) {
            if(recent.Count==0) {
                var first=hover?hoverLines:voiced;
                reservedMs=ReserveVoice(first[0,1]);
                if(reservedMs>0)return Line(first,0);
            }
            // Prefer a time-appropriate remark at regular intervals and a
            // cursor-specific reply when watched, with the full pool as fallback.
            bool preferTime=!hover && shown%6==2;
            var candidates=new System.Collections.Generic.List<Tuple<int,string[,],int>>();
            var time=hour<6 || hour>=23?night:hour<11?morning:hour<14?lunch:hour<18?afternoon:evening;
            foreach(var pool in new[]{voiced,lines,time,hoverLines}) {
                if(!hover && pool==hoverLines)continue;
                for(int i=pool==hoverLines?1:0;i<pool.GetLength(0);i++) {
                    int age=recent.IndexOf(pool[i,1]);
                    // Shuffle older clips so a small library does not loop in a fixed order.
                    int rank=age<0?0:age>=recent.Count-3?100+age:1;
                    rank=rank*10000+(Available(pool[i,0])==lastAction?2000:0)+rng.Next(1000);
                    if((hover && pool!=hoverLines) || (preferTime && pool!=time))rank+=4000;
                    candidates.Add(Tuple.Create(rank,pool,i));
                }
            }
            candidates.Sort((a,b)=>a.Item1.CompareTo(b.Item1));
            foreach(var c in candidates) {
                reservedMs=ReserveVoice(c.Item2[c.Item3,1]);
                if(reservedMs>0)return Line(c.Item2,c.Item3);
            }
            return null;
        }
        internal State Pick(int hour)
        {
            if(ReserveVoice!=null) {
                var line=Recorded(hour,false);
                if(line!=null)shown++;
                return line;
            }
            bool frequent=PreferVoice && pace>0;
            int slot=shown++%(frequent?3:5);
            if(shown==1)return Line(voiced,0);
            if(slot==0)return Select(voiced);
            if(slot==2 && (!frequent || shown%6==3))return Select(hour<6 || hour>=23?night:hour<11?morning:
                hour<14?lunch:hour<18?afternoon:evening);
            return Select(lines);
        }
    }

    // These are local animation cues only. Do not intercept longer questions.
    internal static class CompanionGesture
    {
        // Match a whole user request only. Captions, model output, quoted
        // instructions and requests with another question must stay out.
        const string Classic=@"(?:那套|那件)?(?:经典常服|常服|便装|外套)";
        const string Lab=@"(?:那套|那件)?(?:白大褂|实验服)";
        const string Wear=@"(?:换(?:上|回|成|一?身)?|穿(?:上|回|一?身)?|把衣服换成)";
        const string Steps=@"(?:一走|走|一下|几步|两步|2步|一小段|一段)";
        static readonly System.Text.RegularExpressions.Regex WalkOrOutfit=new System.Text.RegularExpressions.Regex(
            @"\A(?:牧濑红莉栖[，, ]*)?(?:(?<show>我想看(?:看)?|让我看看)你|你)?
              (?<question>能不能|可不可以|可以|能否|能)?(?:(?:请|麻烦|拜托)你?)?(?:现在|再|先)?
              (?<show>(?:给我|让我)?演示(?:一下)?|给我)?
              (?:
                  (?:向|往|朝)(?<side>左|右)(?:边|侧)?走"+Steps+@"?
                | (?:来回)?走(?:"+Steps+@"|动一下|一圈|一来回)|来回走动|散个步
                | (?<generic>走路|走动|散步|(?<change>换装|换衣服))
                | (?<change>换(?:一下|一?[套件身]|上?另一[套件身])衣服|换个造型)
                | (?<classic>"+Wear+Classic+@"|把"+Classic+@"(?:换|穿)上|把"+Lab+@"换成"+Classic+@"
                    |脱(?:下|掉)白大褂|把白大褂脱(?:下|掉))
                | (?<lab>"+Wear+Lab+@"|把"+Lab+@"(?:换|穿)上|把"+Classic+@"换成"+Lab+@")
              )
              (?<show>[，, ]*(?:(?:给我|让我)?看(?:看|一下|下)?|试试))?
              (?:吧|呀|嘛|啊|呗|啦|(?<question>吗|呢))?(?:[，, ]*(?:可以吗|好吗|好不好|行吗|行不行))?\z",
            System.Text.RegularExpressions.RegexOptions.IgnorePatternWhitespace);

        static State Appearance(string key) {
            var match=WalkOrOutfit.Match(key);
            if(!match.Success)return null;
            // "你能换装吗" asks about the feature. "换套衣服" or "给我看看"
            // adds the specific request to actually use it.
            var groups=match.Groups;
            if(groups["generic"].Success && groups["question"].Success && !groups["show"].Success)return null;
            if(groups["classic"].Success)return new State("idle","wear-classic","");
            if(groups["lab"].Success)return new State("idle","wear-lab","");
            if(groups["change"].Success)return new State("idle","change-outfit","");
            switch(groups["side"].Value) {
                case "左":return new State("idle","stroll-left","那我去左边看看。");
                case "右":return new State("idle","stroll-right","那我去右边看看。");
                default:return new State("idle","stroll","好，正好活动一下。");
            }
        }

        // <gesture-catalog>
        // Generated by integration/sync-gestures.py from conversation/gestures.py.
        const string CueName=@"^(?:(?:你好|喂|ねえ|ちょっと)[，,、]?)?(?:(?:牧濑|牧瀬)?(?:红莉栖|小?助手|クリスティーナ|クリス|紅莉栖)[，,、：:！!]?)?";
        const string CueHead=@"(?:那(?:就)?|我想看(?:看)?|我想让|让我看(?:看)?|好想看|最后)?你?(?:现在|再|先)?(?:能不能|可不可以|能否|能|可以|麻烦|拜托|请)?你?(?:先|再|现在|试试)?(?:(?:给|对|朝|向|为|帮|跟|和)(?:我们|我)|给大家)?(?:演示(?:一下)?|表演|展示(?:一下)?|来|做出?|摆出?)?(?:一?个|一次|一下)?(?:一?边)?";
        const string CueTail=@"(?:的?(?:动作|姿势|手势|样子|表情))?(?:一?下|一次|试试|就好|就行)?(?:[，,]?(?:给我|让我)?看(?:看|一下|下)?)?[呀嘛啊吧呗啦吗呢么]?(?:[，,]?(?:行吗|好不好|可以吗|怎么样|好吗|好嘛))?";
        const string CueJP=@"(?:みて)?(?:ください|下さい|くれる|くれますか|くれない|ほしい|ね|よ)?$";
        const string CueAskJP=@"(?:の|かな|かい|んですか)$";
        const string CueDemo=@"你?(?:能不能|可不可以|能|可以|请)?(?:给我)?(?:随便|随机)?(?:做|来|演示|表演)一?个动作(?:(?:给我|让我)?看(?:看|一下)?)?[吗呢吧嘛]?";
        const string CueMenu=@"(?:请问|(?:你?(?:能不能|可以|能|请))?告诉我|我想知道|介绍一下)?(?:你|红莉栖)?(?:现在|都|还|到底|一共)*(?:支持|有|会|能|可以|能不能|能够)?(?:做出?|表演|演示|使用|展示|用|支持|有)?(?:些?什么|哪些|多少|几种|啥|一些|些)?(?:样的|种|些|个)?(?:肢体|互动|人物|原地)?(?:动作|手势|姿势)(?:模组)?[呢呀啊吗]?";
        const string CueShort=@"(?:动作|手势)帮助|(?:你能|你会)动吗|何ができるの?|どんな動きができるの?|動きの一覧";
        const string CueFull=@"(?:请|麻烦)?(?:把|查看|显示|列出|打开|给我看|给我看看)?(?:你的)?(?:全部|完整|所有)?(?:的)?(?:动作|手势)(?:列表|清单|目录|菜单|库)(?:给我看看?)?|(?:列出|查看)?(?:全部|所有)动作|全部の動きの一覧|一覧を見せて";
        const string CueGroup=@"(?:你会哪些|你有哪些|有哪些|查看|列出|显示)?(问候|回应|课堂|思考|神态|鼓励|日常|观察|指引|律动)(?:类|组)?(?:的)?(?:动作|手势)(?:有哪些|列表|清单|目录|库|有什么)?[呢呀啊吗]?";
        const string CueAsk=@"(?:请问|我想知道)?你?(?:到底|现在|真的|还|是不是)?(?:会不会|不会|会|能不能|能否|能|可以|支持)(?:做出?|表演)?(.+?)(?:(?:这种|这个|的)?(?:动作|手势|姿势))?(?:吗|么|嘛|呢|不|呀|啊)?";
        const string CueProbe=@"(?:请问|我想知道)?你?(?:到底|现在|真的|还|是不是)?(?:会不会|不会|会|能否|支持)";
        const string CueBareQuestion=@"(?:请问|我想知道)?你(?:到底|现在|真的|还|是不是)?(?:能|可以)(?!做出|表演|演示|展示)(?!.*(?:给我|对我|朝我|帮我|一下|个|看看|跳支|跳一支)).+[吗么]";
        const string SummaryZh=@"我会49种原地动作，有挥手、摇头、眨眼、叉腰、比心、敬礼、整理刘海、跳舞和转圈。还能走两步，换白大褂或常服。想看清单就说“全部动作列表”，想连着看就说“先比心，再鞠躬”。";
        const string SummaryJa=@"その場でできる動きは四十九種類よ。手を振ったり、ウインクしたり、ハートを作ったり、踊ったり、一回転したり。歩いたり白衣と私服を着替えたりもできるわ。全部の動きを知りたかったら、一覧を見せてって言ってね。";
        static readonly Entry[] Library={
            new Entry("wave","wave","问候","挥手",1800,
                @"挥(?:挥|一挥|一?下|个)?手|招(?:招|个)?手|摆摆手|挥手打招呼",
                @"手を振って|手をふって|手振って|バイバイして",@"手を振れる|手を振ることができる",
                @"嗨，我在这儿。",@"やあ、ここにいるわよ。"),
            new Entry("nod","nod","回应","点头",1250,
                @"点(?:点|一点|一?下|个)?头|点头示意",
                @"うなずいて|頷いて|うなづいて",@"うなずける|頷ける",
                @"嗯，推理到这里还说得通。然后呢？",@"うん、ここまでは筋が通ってる。それで？"),
            new Entry("wink","wink","回应","眨单眼",1150,
                @"眨(?:眨|一眨|一?下|个|一只|单)?眼(?:睛)?|单眼眨眼|抛个媚眼|卖个萌|wink",
                @"ウインクして|ウィンクして|ウインクをして|ウィンクをして|片目でウインクして",@"ウインクできる|ウィンクできる",
                @"就这一次。看清楚了吗？",@"一度だけよ。ちゃんと見てた？"),
            new Entry("raise_hand","raise_hand","课堂","举手",1600,
                @"(?:举|抬)(?:一?下|个|起|举)?手|举起(?:一只|右|左)手|把手举起来",
                @"手を挙げて|手を上げて|手をあげて|手挙げて",@"手を挙げられる|手を上げられる",
                @"我有一个假设。先听我说完，再反驳也不迟。",@"一つ仮説があるの。反論は最後まで聞いてからにして。"),
            new Entry("explain","explain","课堂","摊掌讲解",2250,
                @"摊掌讲解|演示讲解|摊开手讲解|做(?:一?个)?讲解(?:的)?(?:动作|手势)",
                @"説明のポーズをして|説明するポーズをして|手を広げて説明して",@"説明のポーズできる",
                @"先从这里看起。发现区别了吗？",@"まずここを見て。違いに気づいた？"),
            new Entry("ponder","ponder","思考","托腮思考",2500,
                @"托腮(?:思考)?|托着腮思考|思考一下|做(?:一?个)?思考(?:的)?(?:动作|姿势)|摆出思考的样子",
                @"頬杖をついて|頬づえをついて|考えるポーズをして|考えるふりをして",@"頬杖をつける|考えるポーズできる",
                @"这个嘛……让我换个角度想想。",@"そうね。ちょっと別の角度から考えてみるわ。"),
            new Entry("shake_head","shake_head","回应","摇头",1550,
                @"摇(?:摇|一?下|个|一摇)?头|摇头否定",
                @"首を振って|首を横に振って|首をふって",@"首を振れる",
                @"不行，结论可没那么好下。",@"だめよ、そう簡単に結論は出せないわ。"),
            new Entry("shrug","shrug","回应","耸肩",1800,
                @"耸(?:耸|一?下|个)?肩(?:膀)?|摊(?:摊|个)?手",
                @"肩をすくめて|肩を竦めて",@"肩をすくめられる",
                @"好吧，这回算你赢。",@"分かったわよ。今回はあなたの勝ちね。"),
            new Entry("hands_on_hips","hands_on_hips","神态","叉腰",2200,
                @"(?:双手)?[叉插](?:着|个|一?下)?腰|把手[叉插]在腰上",
                @"腰に手を当てて|腰に手をあてて|両手を腰に当てて|腰に両手を当てて",@"腰に手を当てられる",
                @"哼，想看我生气的样子？",@"ふん、私が怒るところを見たいの？"),
            new Entry("cheer","cheer","鼓励","加油",1800,
                @"加油|喊加油|欢呼(?:加油)?|打(?:打|个)?气|鼓鼓劲|加加油|加个油",
                @"応援して|応援のポーズをして|エールを送って",@"応援できる",
                @"加油！等你好消息。",@"頑張って！ いい知らせを待ってるわ。"),
            new Entry("bow","bow","问候","鞠躬",2000,
                @"鞠(?:个|一?下|一)?躬|行个礼|弯腰鞠躬",
                @"お辞儀して|お辞儀をして|おじぎして|一礼して",@"お辞儀できる|おじぎできる",
                @"今天也请多指教。",@"今日もよろしくね。"),
            new Entry("salute","raise_hand","问候","敬礼",1750,
                @"敬(?:个|一?个|一?下)?礼|行军礼|敬(?:个|一?个)?军礼|举手敬礼",
                @"敬礼して|敬礼をして",@"敬礼できる",
                @"收到，交给我吧。",@"了解、任せて。"),
            new Entry("peace","wink","鼓励","比耶",1700,
                @"比(?:个|一?个|一?下)?(?:耶|剪刀手|v字?|胜利手势)|剪刀手",
                @"ピースして|ピースサインをして|ピースをして",@"ピースできる",
                @"拍好了吗？就一张哦。",@"撮れた？ 一枚だけよ。"),
            new Entry("thumbs_up","nod","鼓励","点赞",1650,
                @"点(?:个|一?个|一?下)?赞|竖(?:起|个|一?下)?大拇指|翘(?:起|个)?大拇指|比(?:个|一?个)?赞|伸个大拇指",
                @"親指を立てて|グッドして|サムズアップして|いいねして",@"親指を立てられる|サムズアップできる",
                @"这次干得漂亮。",@"今回はお見事ね。"),
            new Entry("heart","cheer","鼓励","双手比心",2250,
                @"(?:(?:用|拿)?(?:双手|两只手|两手)|用手)?比(?:一?个|一?下)?(?:爱)?心|比心心",
                @"両手でハートを作って|ハートを作って|ハート作って|ハートをつくって|ハートして",@"ハートを作れる|ハート作れる",
                @"这样，像颗心了吧？",@"ほら、ハートに見える？"),
            new Entry("clap","nod","鼓励","鼓掌",2200,
                @"鼓(?:鼓|个|一?下|两下)?掌|拍(?:拍|个|一?下|两下)?手|拍(?:拍)?巴掌|拍手鼓掌",
                @"拍手して|拍手をして|手を叩いて|手をたたいて",@"拍手できる|手を叩ける",
                @"这回值得鼓掌。",@"これは拍手ものね。"),
            new Entry("high_five","raise_hand","鼓励","击掌",1600,
                @"击(?:个|一?个|一?下)?掌|碰(?:个|一?下)?掌|highfive|high-five",
                @"ハイタッチして|ハイタッチしよう|ハイタッチをして",@"ハイタッチできる",
                @"来，击个掌！",@"ほら、ハイタッチ！"),
            new Entry("shush","shake_head","回应","嘘",1800,
                @"嘘+|嘘一声|噤声|示意安静|安静的手势|(?:比|做)(?:个|一个)?(?:嘘|安静|噤声)(?:的)?手势",
                @"しーってして|シーってして|静かにのポーズをして|しーっとして",@"しーってできる|シーってできる",
                @"小声点，听听看。",@"静かに。聞こえる？"),
            new Entry("facepalm","shrug","神态","扶额",2000,
                @"扶(?:个|一?下)?额(?:头)?|捂(?:住)?额头|用手扶额",
                @"額に手を当てて|おでこに手を当てて|フェイスパームして",@"額に手を当てられる|フェイスパームできる",
                @"真是败给你了。",@"もう、参ったわね。"),
            new Entry("cross_arms","hands_on_hips","神态","抱臂",2250,
                @"(?:双手|双臂|双臂交叉)?抱臂|抱(?:住|起|着)?(?:双臂|胳膊)|双手抱胸|双臂交叉|交叉双臂|双手交叉抱胸",
                @"腕を組んで|腕組みして|腕をくんで",@"腕を組める|腕組みできる",
                @"证据呢？我可没被说服。",@"証拠は？ まだ納得してないわよ。"),
            new Entry("stretch","shrug","日常","伸懒腰",2700,
                @"伸(?:个|一个|一?下|伸)?懒腰|伸伸胳膊|伸展(?:一?下)?身体",
                @"伸びをして|伸びして|背伸びして|背伸びをして",@"伸びできる|背伸びできる",
                @"伸个懒腰，舒服多了。",@"うん、伸びをすると気持ちいいわね。"),
            new Entry("yawn","shrug","日常","打哈欠",2650,
                @"打(?:个|一个|一?下)?哈欠|打(?:个|一个)?呵欠",
                @"あくびして|あくびをして|欠伸して",@"あくびできる|欠伸できる",
                @"谁说我困了？我还很精神呢。",@"別に眠くなんてないわよ。"),
            new Entry("rub_eye","shrug","日常","揉眼睛",2400,
                @"揉(?:揉|一揉|一?下)?(?:眼睛|眼|眼角)",
                @"目をこすって|目を擦って",@"目をこすれる",
                @"眼睛有点酸了。",@"ちょっと目が疲れたわ。"),
            new Entry("fix_hair","ponder","日常","整理刘海",2100,
                @"(?:轻轻)?(?:(?:整理|梳理|拨弄|理|捋|拨|撩)(?:一?[理捋拨撩下])?(?:头发|刘海|发丝)|(?:把|将)(?:头发|刘海|发丝)(?:整理|梳理|拨弄|理|捋|拨|撩)(?:一?[理捋拨撩下])?)|理理发型",
                @"前髪を直して|髪を直して|髪を整えて|前髪を整えて|前髪直して",@"前髪を直せる|髪を直せる",
                @"刘海又翘起来了？",@"また前髪、はねてる？"),
            new Entry("adjust_tie","ponder","日常","整理领带",2000,
                @"(?:整理|理|拉|调整|扶正|正)(?:理|拉|正|一?下)?领带|把领带扶正",
                @"ネクタイを直して|ネクタイを整えて|ネクタイ直して",@"ネクタイを直せる",
                @"领带，这下正了吧。",@"ネクタイ、これで真っすぐね。"),
            new Entry("check_time","ponder","日常","看手腕",2000,
                @"看(?:看|一看|一?下)?(?:手腕|手表|腕表|表)|抬(?:手|腕)看(?:表|时间)|做(?:个|一个)?看表(?:的)?动作",
                @"腕時計を見て|手首を見て|腕を見て",@"腕時計を見られる|手首を見られる",
                @"咦，都这个点了？",@"あれ、もうこんな時間？"),
            new Entry("look_left","ponder","观察","向左看",1800,
                @"(?:向|往|朝|转头向)左(?:边|侧)?(?:看(?:一?看)?|(?:转|扭)(?:一?下|个)?头)|(?:转头|扭头)?看(?:向|一?看|一?下)?左(?:边|侧)|(?:把|将)?(?:头|脸)(?:转|扭)(?:到|向)左(?:边|侧)?|转头向左",
                @"左を見て|左を向いて|左見て|左に顔を向けて",@"左を向ける|左を見られる",
                @"左边有什么？",@"左に何かあるの？"),
            new Entry("look_right","ponder","观察","向右看",1800,
                @"(?:向|往|朝|转头向)右(?:边|侧)?(?:看(?:一?看)?|(?:转|扭)(?:一?下|个)?头)|(?:转头|扭头)?看(?:向|一?看|一?下)?右(?:边|侧)|(?:把|将)?(?:头|脸)(?:转|扭)(?:到|向)右(?:边|侧)?|转头向右",
                @"右を見て|右を向いて|右見て|右に顔を向けて",@"右を向ける|右を見られる",
                @"右边？让我瞧瞧。",@"右の方？ どれどれ。"),
            new Entry("listen","nod","观察","侧耳倾听",2050,
                @"侧耳(?:倾听|听(?:听|一下)?)|侧(?:着)?耳朵听(?:听)?|竖起耳朵|侧耳聆听",
                @"耳を澄まして|耳をすまして|耳を傾けて|聞くポーズをして",@"耳を澄ませる|耳を傾けられる",
                @"嗯，你接着说。",@"うん、続きを聞かせて。"),
            new Entry("tilt_head","ponder","观察","歪头",1700,
                @"歪(?:歪|一歪|个|一?下)?(?:脑袋|头)|把头歪一下|歪着头",
                @"首をかしげて|首を傾げて|頭を傾けて",@"首をかしげられる|首を傾げられる",
                @"嗯？这就奇怪了。",@"あれ？ おかしいわね。"),
            new Entry("point_left","explain","指引","指左边",1900,
                @"(?:伸手|用手)?指(?:指|向|了指|一指|一?下)?左(?:边|侧|方)?|(?:往|朝|向)左(?:边|侧)?指(?:一?指)?",
                @"左を指して|左を指さして|左を指差して",@"左を指せる",
                @"看这里，左边。",@"こっちよ、左側。"),
            new Entry("point_right","explain","指引","指右边",1900,
                @"(?:伸手|用手)?指(?:指|向|了指|一指|一?下)?右(?:边|侧|方)?|(?:往|朝|向)右(?:边|侧)?指(?:一?指)?",
                @"右を指して|右を指さして|右を指差して",@"右を指せる",
                @"看这里，右边。",@"こっちよ、右側。"),
            new Entry("point_up","raise_hand","指引","指上方",1700,
                @"(?:伸手|用手)?指(?:指|向|了指|一指|一?下)?上(?:边|面|方)?|(?:往|朝|向)上(?:边|面|方)?指(?:一?指)?",
                @"上を指して|上を指さして|上を指差して",@"上を指せる",
                @"再往上看一点，就是那里。",@"もう少し上を見て。"),
            new Entry("point_down","explain","指引","指下方",1700,
                @"(?:伸手|用手)?指(?:指|向|了指|一指|一?下)?下(?:边|面|方)?|(?:往|朝|向)下(?:边|面|方)?指(?:一?指)?",
                @"下を指して|下を指さして|下を指差して",@"下を指せる",
                @"再往下一点。",@"あと少し下よ。"),
            new Entry("idea","raise_hand","思考","灵光一闪",1800,
                @"灵光一闪|灵机一动|突然想到办法|想到好点子(?:的样子)?|恍然大悟",
                @"ひらめいて|ひらめきのポーズをして|ひらめいた顔をして|閃いて",@"ひらめきのポーズできる",
                @"有了！我想到办法了。",@"そうだ！ いいこと思いついた。"),
            new Entry("beckon","wave","指引","招手过来",2150,
                @"招(?:招|个|一?下)?手(?:让我|叫我|示意)?过来|招呼我过来|示意我过来|勾(?:勾|个)?手指",
                @"手招きして|手招きしてみて|手招きをして",@"手招きできる",
                @"过来，给你看个东西。",@"こっちに来て。見せたいものがあるの。"),
            new Entry("stop_palm","raise_hand","指引","示意停下",1600,
                @"示意停下|示意停止|抬手示意停下|伸手示意停下|(?:比|做)(?:个|一个)?(?:暂停|停止|停下)(?:的)?手势|暂停手势|停止手势|伸掌叫停",
                @"ストップのポーズをして|ストップの合図をして|手で止める合図をして|手でストップして",@"ストップのポーズできる",
                @"等一下，先别动。",@"待って、まだ動かないで。"),
            new Entry("present","explain","课堂","双手展示",2200,
                @"双手展示|摊开双手|双手摊开|双手展示一下|双手介绍|两手摊开",
                @"両手で紹介して|両手を広げて見せて|両手で示して|両手で見せて",@"両手で紹介できる",
                @"请看，实验结果。",@"さあ、実験結果をご覧あれ。"),
            new Entry("apologize","bow","问候","双手合十",2000,
                @"双手合十|两手合十|合掌|合十道歉|双手合十道歉|做(?:个|一个)?道歉(?:的)?(?:动作|手势)",
                @"手を合わせて|両手を合わせて|合掌して|ごめんのポーズをして",@"手を合わせられる|合掌できる",
                @"抱歉，刚才是我不对。",@"ごめん、さっきは私が悪かった。"),
            new Entry("surprised","shrug","神态","吓一跳",1500,
                @"吓一跳|装作吓一跳|做(?:个|一个)?惊讶(?:的)?(?:表情|样子)|露出惊讶的表情|吃一惊|惊讶一下",
                @"びっくりして|驚いて|驚いた顔をして",@"びっくりできる|驚いた顔できる",
                @"哎呀，你吓到我了！",@"びっくりした！"),
            new Entry("laugh","wink","神态","掩嘴笑",2200,
                @"(?:掩嘴|捂嘴|捂住嘴|捂着嘴|捂着嘴巴)(?:偷)?笑(?:笑|一个)?|偷笑(?:一下)?|笑(?:笑|一笑|一个|一下)",
                @"口を押さえて笑って|口を隠して笑って|笑って|笑ってみせて",@"笑える|口を隠して笑える",
                @"忍不住了，太好笑了。",@"だめ、笑いが止まらない。"),
            new Entry("blush","wink","神态","捂脸害羞",2350,
                @"(?:捂脸|捂着脸|捂住脸)害羞|害羞(?:一?下|捂脸)?|捂(?:一?下)?脸|脸红(?:一?下)?|做个害羞的表情",
                @"照れて|照れた顔をして|顔を隠して|恥ずかしがって",@"照れた顔できる",
                @"别这么盯着我嘛。",@"そんなに見つめないでよ。"),
            new Entry("sigh","shrug","神态","叹气",2200,
                @"叹(?:叹|口|一口|一声|个)?气|叹息(?:一声)?",
                @"ため息をついて|ため息ついて|溜息をついて",@"ため息をつける",
                @"唉，真拿你没办法。",@"まったく、仕方ないわね。"),
            new Entry("victory","cheer","鼓励","双臂欢呼",2100,
                @"双臂欢呼|双手欢呼|举起双手欢呼|举起双臂欢呼|举双手庆祝|胜利欢呼|举手欢呼|万岁(?:的)?动作",
                @"万歳して|バンザイして|ばんざいして|両手を上げて喜んで",@"万歳できる|バンザイできる",
                @"成功啦！我们做到了！",@"やった！ 成功したわ！"),
            new Entry("balance","shrug","律动","张臂平衡",2450,
                @"张臂平衡|张开双臂(?:保持平衡)?|保持平衡的姿势|张开手臂保持平衡|伸开双臂",
                @"両手を広げてバランスを取って|バランスを取って|両腕を広げて|両手を広げて",@"バランスを取れる",
                @"稳住，差一点就行了。",@"バランスをとって、あと少し。"),
            new Entry("dance","cheer","律动","轻快舞步",3600,
                @"轻快舞步|跳(?:一?个|一?小?段|一?支|跳|一?下)?舞|跳(?:个|一段)?小舞|跳几步舞|(?:来|跳)一?小?段舞蹈",
                @"踊って|ダンスして|踊ってみて|ダンスをして",@"踊れる|ダンスできる",
                @"跟上节奏哦。一，二，三。",@"リズムに合わせて。いち、に、さん。"),
            new Entry("spin","cheer","律动","转一圈",4000,
                @"(?:原地)?(?:转(?:上|个|一|一个|一小)?圈|转一转|转身(?:转)?一圈|旋转(?:一|个)?圈|转(?:360|三百六十)度)",
                @"一回転して|くるっと回って|その場で回って|一周回って|回って|回ってみて|一回回って",@"一回転できる|くるっと回れる",
                @"看好了，转一圈。",@"見てて。くるっと一回転よ。"),
            new Entry("welcome","wave","问候","欢迎",2200,
                @"欢迎|欢迎(?:我|大家|光临|一下)|欢迎我回来|张开双臂欢迎|做(?:个|一个)?欢迎(?:的)?动作",
                @"歓迎して|お出迎えして|出迎えて|歓迎のポーズをして",@"歓迎できる|お出迎えできる",
                @"欢迎来到实验室。",@"ようこそ、ラボへ。"),
            new Entry("farewell","wave","问候","挥手道别",2250,
                @"挥手道别|挥手告别|挥(?:挥)?手(?:说|道)?再见|挥(?:挥)?手拜拜|挥手送别|道个别|挥别|摆手道别",
                @"手を振って見送って|見送って|さよならの手を振って|別れの挨拶をして",@"見送れる",
                @"回头见，路上小心。",@"またね。気をつけて帰ってね。"),
        };
        // </gesture-catalog>

        sealed class Entry {
            internal readonly string Id, Legacy, Group, Label, Pattern, Commands, Questions, Zh, Ja;
            internal readonly int Milliseconds;
            internal Entry(string id,string legacy,string group,string label,int milliseconds,
                           string pattern,string commands,string questions,string zh,string ja) {
                Id=id; Legacy=legacy; Group=group; Label=label; Milliseconds=milliseconds;
                Pattern=pattern; Commands=commands; Questions=questions; Zh=zh; Ja=ja;
            }
            internal State Play() {return new State("speaking",Id,Zh,Ja);}
        }

        static readonly Dictionary<string,Entry> ById=new Dictionary<string,Entry>(StringComparer.Ordinal);
        static readonly Dictionary<string,Entry> RequestsJP=new Dictionary<string,Entry>(StringComparer.Ordinal);
        static readonly Dictionary<string,Entry> QuestionsJP=new Dictionary<string,Entry>(StringComparer.Ordinal);
        static readonly Regex RequestPhrase, Mention;
        static readonly Regex RemoveName=new Regex(CueName);
        static readonly Regex EndJP=new Regex(CueJP);
        static readonly Regex QuestionEndJP=new Regex(CueAskJP);
        static readonly Regex Demo=Exact(CueDemo);
        static readonly Regex Menu=Exact(CueMenu);
        static readonly Regex ShortMenu=Exact(CueShort);
        static readonly Regex FullMenu=Exact(CueFull);
        static readonly Regex GroupMenu=Exact(CueGroup);
        static readonly Regex Ability=Exact(CueAsk);
        static readonly Regex BareQuestion=Exact(CueBareQuestion);
        static readonly Regex Probe=new Regex(@"\A"+CueProbe);

        static Regex Exact(string pattern) {return new Regex(@"\A(?:"+pattern+@")\z",RegexOptions.CultureInvariant);}
        static CompanionGesture() {
            var words=new List<string>();
            foreach(var entry in Library) {
                ById.Add(entry.Id,entry);
                words.Add("(?<"+entry.Id+">"+entry.Pattern+")");
                foreach(string alias in entry.Commands.Split('|'))RequestsJP.Add(alias,entry);
                foreach(string alias in entry.Questions.Split('|'))QuestionsJP.Add(alias,entry);
            }
            string phrase="(?:"+String.Join("|",words)+")";
            RequestPhrase=Exact(CueHead+phrase+CueTail);
            Mention=Exact(phrase);
        }

        static Entry MatchWord(Match match) {
            if(match.Success)foreach(var spec in Library)
                if(match.Groups[spec.Id].Success)return spec;
            return null;
        }
        internal static string Clean(string text) {
            if(String.IsNullOrWhiteSpace(text))return "";
            var word=Regex.Replace(text,@"\s+","").TrimEnd('。','！','!','？','?','~','～','.').ToLowerInvariant();
            return RemoveName.Replace(word,"",1);
        }
        internal static int Duration(string action) {
            Entry spec;
            return action!=null && ById.TryGetValue(action,out spec)?spec.Milliseconds:0;
        }
        internal static int DisplayMs(string action) {
            return Math.Max(action=="hands_on_hips"?4150:3750,Duration(action)+200);
        }
        internal static string Legacy(string action) {
            Entry spec;
            return action!=null && ById.TryGetValue(action,out spec)?spec.Legacy:action;
        }
        // Menu controls receive only library IDs, never untrusted text.
        internal static State Cue(string action) {
            Entry spec;
            return action!=null && ById.TryGetValue(action,out spec)?spec.Play():null;
        }
        internal static string Label(string action) {return ById[action].Label;}
        internal static string Group(string action) {return ById[action].Group;}
        internal static string JapaneseCommand(string action) {return ById[action].Commands.Split('|')[0];}
        internal static string[] ListActions(string group=null,bool legacy=false) {
            var names=new List<string>();
            foreach(var entry in Library)
                if((group==null || group==entry.Group) && (!legacy || entry.Id==entry.Legacy))names.Add(entry.Id);
            return names.ToArray();
        }
        static Entry Example(string key) {
            Entry found;
            if(QuestionsJP.TryGetValue(QuestionEndJP.Replace(key,"",1),out found))return found;
            var match=Ability.Match(key);
            return match.Success && (Probe.IsMatch(key) || BareQuestion.IsMatch(key))?
                MatchWord(Mention.Match(match.Groups[1].Value)):null;
        }
        static string Labels(string group,bool legacy,bool japanese) {
            var names=new List<string>();
            foreach(var entry in Library)
                if(entry.Group==group && (!legacy || entry.Id==entry.Legacy))
                    names.Add(japanese?entry.Label+"　"+entry.Commands.Split('|')[0]:entry.Label);
            return String.Join(japanese?"\r\n":"、",names.ToArray());
        }
        // Long menus live in the scrollable chat card only. Do not synthesize
        // user-provided text, change the language or read the entire list aloud.
        internal static string Directory(string text,bool legacy) {
            if(String.IsNullOrWhiteSpace(text) || text.Length>96)return null;
            string key=Clean(text);
            bool japanese=key=="日语动作列表" || key=="日文动作列表" || key=="日本語の動き一覧" || key=="日语动作口令" ||
                key=="動きの一覧" || key=="全部の動きの一覧" || key=="ポーズ一覧";
            var group=GroupMenu.Match(key);
            if(group.Success) {
                string label=group.Groups[1].Value;
                string names=Labels(label,legacy,false);
                return names.Length==0?"当前使用基础画面。发“动作列表”可以查看可用动作。":
                    label+"动作有"+names+"。说“展示"+label+"动作”就能按顺序看一遍。";
            }
            if(!japanese && !FullMenu.IsMatch(key))return null;
            var result=new StringBuilder(legacy?"基础画面支持 11 个原地动作。":"49 个原地动作，直接说动作名就行。");
            if(!japanese)result.Append(legacy?"试试“先点头，再挥手”。":
                "试试“先比心，再鞠躬”。说“停下”可中断，“再来一次”可重演。");
            result.Append(japanese?"\r\n":"\r\n发“日语动作列表”可查看日语口令。\r\n");
            var groups=new HashSet<string>();
            foreach(var spec in Library) {
                if(!groups.Add(spec.Group))continue;
                string names=Labels(spec.Group,legacy,japanese);
                if(names.Length!=0)result.Append("\r\n").Append(spec.Group).Append(japanese?"\r\n":"　").Append(names);
            }
            return result.ToString();
        }
        // In the normal connected case the fixed bilingual service answer
        // retains its usual audio. Keep capabilities available during startup.
        internal static State Guide(string text,bool legacy,out string example) {
            example=null;
            if(String.IsNullOrWhiteSpace(text) || text.Length>96)return null;
            string key=Clean(text);
            if(Menu.IsMatch(key) || ShortMenu.IsMatch(key)) {
                if(legacy)return new State("speaking","none","当前使用基础画面，支持挥手、举手、点头、摇头、眨眼、叉腰等 11 个原地动作。发“动作列表”能看到全部。");
                return new State("speaking","none",SummaryZh,SummaryJa);
            }
            Entry spec=Example(key);
            if(spec==null)return null;
            if(legacy && spec.Id!=spec.Legacy)return new State("speaking","none",LegacyNotice);
            example=spec.Id;
            return new State("speaking","none","会呀。想看的话，跟我说“"+spec.Label+"给我看看”就好。",
                             "できるわよ。見たかったら、やってみてって言ってね。");
        }
        internal const string LegacyNotice="当前使用基础画面，暂时演示不了这个动作。发“动作列表”可以查看可用动作。";
        internal static State Request(string text) {
            if(String.IsNullOrWhiteSpace(text) || text.Length>96)return null;
            string key=Clean(text);
            if(key.Length==0 || Example(key)!=null)return null;
            Entry jp;
            if(RequestsJP.TryGetValue(key,out jp) || RequestsJP.TryGetValue(EndJP.Replace(key,"",1),out jp))
                return jp.Play();
            var word=MatchWord(RequestPhrase.Match(key));
            if(word!=null)return word.Play();
            if(Demo.IsMatch(key))return ById["wink"].Play();
            // A small, separate allowlist of host controls remains confined
            // to complete, explicit user messages. It is never in State.Decode.
            if(key.StartsWith("请",StringComparison.Ordinal))key=key.Substring(1);
            switch(key) {
                case "常服":return new State("idle","wear-classic","");
                case "白大褂":return new State("idle","wear-lab","");
                case "走一下实时":case "走一下试试":case "走一下试一试":key="走一下";break;
                case "左に歩いて":case "左へ歩いて":case "左に歩いてください":case "左へ歩いてください":key="向左走";break;
                case "右に歩いて":case "右へ歩いて":case "右に歩いてください":case "右へ歩いてください":key="向右走";break;
                case "歩いて":case "歩いてください":key="走两步";break;
            }
            return Appearance(key);
        }
        internal static bool Repeat(string text) {
            if(String.IsNullOrWhiteSpace(text) || text.Length>48)return false;
            string key=Clean(text);
            if(key.StartsWith("请",StringComparison.Ordinal))key=key.Substring(1);
            switch(key) {
                case "再来一次":case "再来一遍":case "再来一次吧":case "再来一次看看":
                case "再做一次":case "再做一遍":case "再演示一次":case "再做一次给我看":
                case "再做一遍刚才的动作":case "重复刚才的动作":case "那你做一个看看":
                case "那做一个看看":case "那你做一下":case "做给我看":case "那演示一下":
                case "那你演示一下":case "那就试试":case "做一个给我看看":case "もう一回":
                case "再来一遍吧":case "再表演一次":case "再演一遍":case "再演示一遍":case "再重复一遍":
                case "再做一遍吧":case "重复一次":case "重播刚才的动作":case "那做给我看":case "那你试试":
                case "那你做给我看":case "给我演示一下":case "那来一个":case "做给我看看":
                case "もう一度":case "もう一回やって":case "もう一度やって":case "もう一度お願いします":
                case "もう一度やってください":case "もう一回お願い":case "もう一回見せて":case "やってみて":
                    return true;
                default:return false;
            }
        }
        internal static State Resolve(State value,string mood) {
            if(value.state!="speaking" || value.action!="none")return value;
            if(value.text.StartsWith("哼，") || value.text.StartsWith("才不是") || value.text.StartsWith("我才没有"))
                return new State(value.state,"hands_on_hips",value.text,value.Japanese);
            string action;
            switch(mood) {
                case "curious":action=value.text.Contains("？")?"tilt_head":"ponder";break;
                case "amused":action=value.text.Contains("哈哈")?"laugh":value.text.Contains("！")?"cheer":"wink";break;
                case "concerned":action=value.text.Contains("说")?"listen":"nod";break;
                case "serious":action="explain";break;
                case "embarrassed":action="blush";break;
                default:return value;
            }
            return new State(value.state,action,value.text,value.Japanese);
        }
    }

    internal static class AmbientDesktop
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LastInput { internal uint size,time; }
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput value);
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr hwnd,StringBuilder name,int size);

        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,uint flags);
        [DllImport("user32.dll")]static extern uint GetWindowLongW(IntPtr window,int index);

        internal static bool Passive(uint style,uint ex)
        {
            // Never rely on a product name. Regular app windows and dialogs
            // remain blockers even if Windows composites them on a layer.
            if((style&0x00c00000U)==0x00c00000U || (ex&0x40000U)!=0)return false;
            return (ex&(0x08000000U|0x20U))!=0 || (ex&0x80080U)==0x80080U;
        }
        static bool DesktopHost(IntPtr h,IntPtr shell,uint shellPid)
        {
            if(h==shell)return true;
            uint pid;
            if(GetWindowThreadProcessId(h,out pid)==0 || shellPid!=pid)return false;
            var name=new StringBuilder(48);
            return GetClassNameW(h,name,name.Capacity)!=0 && name.ToString()=="WorkerW";
        }
        internal static bool Available(Rectangle actor,Rectangle work,IntPtr body,IntPtr editor,out uint quietMs,bool gentle=false)
        {
            quietMs=0;
            var shell=GetShellWindow();
            var fg=GetForegroundWindow();
            if(shell==IntPtr.Zero || fg==IntPtr.Zero)return false;
            uint shellPid;
            if(GetWindowThreadProcessId(shell,out shellPid)==0)return false;
            // A focused, empty Amadeus editor is a desktop companion too.
            // Match only its current handle, never an arbitrary local popup.
            bool quietOnly=false;
            if(fg!=editor && !DesktopHost(fg,shell,shellPid)) {
                uint pid;
                if(GetWindowThreadProcessId(fg,out pid)==0)return false;
                if(pid==shellPid) {
                    var name=new StringBuilder(48);
                    if(GetClassNameW(fg,name,name.Capacity)==0 ||
                       (name.ToString()!="Shell_TrayWnd" && name.ToString()!="Shell_SecondaryTrayWnd"))return false;
                } else if(!Passive(GetWindowLongW(fg,-16),GetWindowLongW(fg,-20))) {
                    // While the user works elsewhere only allow small, quiet
                    // motions on the exposed figure. No speech, walks or spins.
                    if(!gentle)return false;
                    quietOnly=true;
                }
            }
            int x=actor.Left+actor.Width/2;
            bool explorerHit=false;
            foreach(int y in new[]{actor.Top+actor.Height/9,actor.Top+actor.Height/2,
                actor.Top+actor.Height*4/5,Math.Min(work.Bottom-1,actor.Bottom+(work.Bottom-actor.Bottom)/2)}) {
                var p=new Point(x,y);
                if(!work.Contains(p))return false;
                IntPtr h=GetAncestor(WindowFromPoint(p),2);
                if(h==IntPtr.Zero)return false;
                if(body!=IntPtr.Zero && h==body)continue;
                if(!DesktopHost(h,shell,shellPid))return false;
                explorerHit=true;
            }
            if(!explorerHit)return false;
            var info=new LastInput {size=(uint)Marshal.SizeOf(typeof(LastInput))};
            if(!GetLastInputInfo(ref info))return false;
            quietMs=quietOnly?0:unchecked((uint)Environment.TickCount-info.time);
            return fg==GetForegroundWindow();
        }
    }

    internal sealed partial class ControlWindow
    {
        readonly AmbientSchedule ambientSchedule=new AmbientSchedule(new Random());
        bool ambientEnabled=true;

        partial void AmbientPlayback(State line);

        IntPtr VisibleChatHandle {
            get { return nativeChat!=null && !nativeChat.IsDisposed && nativeChat.IsHandleCreated &&
                nativeChat.Visible ? nativeChat.Handle : IntPtr.Zero; }
        }

        void DismissAmbient()
        {
            if(!ambientSchedule.Owns(current))return;
            current=ambientSchedule.Advance(clock.ElapsedMilliseconds,false,0,0,current);
            AmbientPlayback(null);
            RefreshState();
        }

        void PollAmbientLines()
        {
            if(!Program.Native || Program.NativeTest || Program.Verify)return;
            long now=clock.ElapsedMilliseconds;
            uint quiet=0;
            bool eligible=dropCue==null && ambientEnabled && started && !closed && !switching && !manual && !failed && !covered &&
                !screensChanged && !layoutPending && !busy && !actionOpen && !interrupting &&
                surface!=null && !nativeActor.IsEmpty && Player!=null && Player.Ready &&
                Player.Animated2D && !Player.Paused && !Player.LayerHidden &&
                ambientSchedule.CanShow(current,idleAt,Player.InStride,Player.RestOffset) &&
                !chatBook.Pending && !historyBusy &&
                (nativeChat==null || nativeChat.IsDisposed || (nativeChat.Draft.TextLength==0 &&
                    !nativeChat.Draft.UsingIme && !nativeChat.InputGrace && !(nativeChat.Visible && (nativeChat.ShowingInfo || nativeChat.ShowingHistory)))) &&
                audioSource==null && preparingVoice==null && output==null &&
                preferences==null && (shelf==null || !shelf.Visible) && !trayExpanded &&
                (speech==null || !speech.Busy) && AmbientDesktop.Available(CurrentActor,layoutWork,
                    invite==null?IntPtr.Zero:invite.VisibleBodyHandle,VisibleChatHandle,out quiet,ambientSchedule.Pace==2 && (actorOnly || chromeVisible));

            int animate;
            ambientSchedule.GentleMotion=eligible && ambientSchedule.Pace==2;
            ambientSchedule.LegacyActions=Player!=null && !Player.SupportsEnsemble;
            ambientSchedule.ReduceMotion=eligible && (!ReadClientMotion(0x1042,0,out animate,0) || animate==0);
            ambientSchedule.PreferVoice=ambientVoiceEnabled && soundEnabled && useGsv && !useMiniVoice;
            ambientSchedule.ReserveVoice=ambientSchedule.PreferVoice?(Func<string,int>)ReserveAside:null;
            ambientSchedule.WalkEligible=eligible && !stayPut && !OrbitEnabled && access!=null &&
                access.Portrait=="full";
            ambientSchedule.SpinEligible=ambientSchedule.WalkEligible && Player.SupportsEnsemble;
            AdvanceAmbient(now,eligible,quiet,DateTime.Now.Hour);
        }

        async void WalkWhileIdle(Stage stage) {
            try {
                if(stage==null || stage!=Player || closed || !ambientEnabled || stayPut)return;
                string result=await stage.Stroll(0,true);
                if(closed || stage!=Player)return;
                if(result=="started") {
                    NativeReport.Write("companion ambient=walk");
                    if(current.state=="idle" && routineOwner==null && stage==Player && !busy && !manual &&
                       !covered && !chatBook.Pending && ambientEnabled && ambientVoiceEnabled && !stayPut)
                        PlayCompanionCue(current,ambientSchedule.FootstepAside(),true);
                }
                else if(result=="blocked" || result=="reduced")ambientSchedule.WalkBlocked();
            }catch(InvalidOperationException){}catch(COMException){}
        }

        void AdvanceAmbient(long now,bool eligible,uint quiet,int hour)
        {
            if(cueFrame!=null && current==cueFrame)return;
            // A slow driver may still be submitting or playing the aside.
            // Only defer the reading timer, never focus/input or pause guards.
            bool deviceActive=ambientLine==current && ambientOutput!=null && !ambientOutput.Completion.IsCompleted;
            var line=ambientSchedule.Advance(now,eligible,quiet,hour,current,deviceActive);
            if(ambientSchedule.WalkDue)WalkWhileIdle(Player);
            bool speaks=ambientSchedule.Owns(line) && line.state=="speaking";
            if(!ReferenceEquals(line,current) && speaks) {
                try {
                    if(Player.Core.Source!=Player.Url)return;
                    // This tag is consumed by the very next matching visual frame.
                    Player.Core.PostWebMessageAsJson(new System.Web.Script.Serialization.JavaScriptSerializer().
                        Serialize(new {type="ambient-caption", text=line.text}));
                    NativeReport.Write("companion ambient=presented");
                }catch(InvalidOperationException){return;}catch(COMException){return;}
            }
            current=line;
            AmbientPlayback(speaks?line:null);
        }
    }
}
