using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

internal sealed partial class Bench
{
    async Task Segment(string label) {
        CheckBounds();
        string s=await Core.ExecuteScriptAsync("window.__first.sample()");
        if(s=="null"||s.Length<8||s.Length>400000)throw new Exception("Missing probe");
        Log(new {phase="segment",label=label,at=R(clock.Elapsed.TotalSeconds),data=Json.DeserializeObject(s)});
    }

    void Play(string mode) {
        string action=mode=="caption"?"none":"wave";
        string state=mode=="motion"?"idle":"speaking";
        string text=mode=="motion"||mode=="silent"?"":"Hello.";
        Post(new {type="state",detail=new {state=state,action=action,text=text}});
    }

    async Task Gesture(string label,string mode){
        if(mode=="lead"){Rate(30);await Task.Delay(110);}
        if(mode!="auto"&&mode!="lead")Rate(30);
        Play(mode);
        await Task.Delay(2430);
        await Segment(label);
        Post(new {type="state",detail=new {state="idle",action="none",text=""}});
        Rate(12);
    }

    async Task FirstAction(){
        if(family=="soak"){await Soak();return;}
        if(family=="dialog"||family=="nocap"||family=="ready"){await Dialogue();return;}
        await Task.Delay(2200);
        await Segment("startup");
        await Gesture("first",family);
        await Task.Delay(900);
        await Segment("return");
        await Gesture("repeat","base");
        await Task.Delay(750);
        await Segment("finish");
        await Take("settled",1050);
    }

    // Match Stage.Update's order and avoid resending an unchanged rate.
    void Idle(){
        Rate(12);
        Post(new{type="state",detail=new{state="idle",action="none",text=""},ja=""});
    }
    async Task Speak(string label,bool alreadyFast=false){
        if(!alreadyFast)Rate(30);
        Post(new{type="state",detail=new{state="speaking",action="wave",text="嗯，我在听。"},ja="うん、聞いてるわ。"});
        await Task.Delay(2460);
        await Segment(label);
        Idle();
        await Task.Delay(860);
        await Segment("rest_"+label);
    }
    async Task Dialogue(){
        await Task.Delay(1480);
        if(family=="ready"){
            Rate(30);
            Post(new{type="state",detail=new{state="thinking",action="none",text=""},ja=""});
        }
        await Task.Delay(720);
        await Segment("startup");
        await Speak("first",family=="ready");
        await Speak("repeat");
        await Speak("same");
        await Take("settled",1050);
    }
    async Task Soak(){
        await Task.Delay(2250);
        await Segment("startup");
        await Speak("first");
        for(int cycle=1;cycle<=3;cycle++){
            string suffix=cycle.ToString();
            for(int p=0;p<4;p++){
                int rate=p==2?30:12;
                if(p>=2)Rate(rate);
                await Task.Delay(400);
                await Segment("transition_"+suffix+"_"+p);
                string label="idle"+rate+"_"+suffix+"_"+p;
                await Take(label,27000);
                await Segment(label);
            }
            await Speak("after_idle_"+suffix);
            Rate(0);await Task.Delay(450);
            await Segment("stop_"+suffix);
            await Take("paused_"+suffix,32000);
            await Segment("paused_"+suffix);
            view.Visible=false;
            if(!await Core.TrySuspendAsync())throw new Exception("Suspend refused");
            await Task.Delay(650);
            await Take("suspend_"+suffix,44000,true);
            if(!Core.IsSuspended)throw new Exception("Wake during sleep");
            var watch=Stopwatch.StartNew();
            Core.Resume();view.Visible=true;
            Idle();
            await WaitFor("window.__lab.t>0&&!document.hidden","resume");
            Log(new {phase="wake",cycle=cycle,wakeMs=watch.ElapsedMilliseconds});
            await Task.Delay(550);
            await Segment("resume_"+suffix);
            await Speak("after_resume_"+suffix);
            await Take("final12_"+suffix,8500);
            await Segment("final12_"+suffix);
        }
    }
}
