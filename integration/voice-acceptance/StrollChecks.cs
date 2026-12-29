using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Amadeus
{
    // Compile the production RequestedStroll path against a renderer that
    // can change cameras, pause or delay a reply. No desktop or audio device.
    static class Program
    {
        internal static string Root=Environment.CurrentDirectory;
        static int Main() { return new ControlWindow().Check().GetAwaiter().GetResult(); }
    }

    sealed class ChatBook
    {
        internal sealed class Turn {internal string Answer;internal string[] Routine;}
        internal List<Turn> Items=new List<Turn>();
        internal bool Pending {get{return Items.Count>0 && Items[Items.Count-1].Answer==null;}}
        internal Turn Add(){var turn=new Turn();Items.Add(turn);return turn;}
    }

    sealed class Camera
    {
        internal string Portrait;
        internal void SelectPortrait(string value){Portrait=value;}
    }

    sealed class Stage
    {
        internal bool Ready=true,Animated2D=true,Paused=false;
        internal int Calls,Direction,Probes;
        internal Stage Core {get{return this;}}
        internal Task<string> Art=Task.FromResult("true"),Result=Task.FromResult("started");
        internal Task<string> ExecuteScriptAsync(string script) {
            if(script!="document.body.dataset.art==='full'")throw new Exception("unknown camera check");
            Probes++;
            return Art;
        }
        internal Task<string> Stroll(int direction) {Calls++;Direction=direction;return Result;}
    }

    sealed partial class ControlWindow
    {
        bool closed=false,OrbitEnabled;
        int idleAt;
        Stage Player=new Stage();
        Camera access=new Camera{Portrait="full"};
        ChatBook chatBook=new ChatBook();
        State current;
        string label,caption,cue;
        int answers,cues;
        void RefreshState() {Require(current.state=="idle" && idleAt==0);}
        void FinishNative(string text,string source,string japanese) {
            Require(chatBook.Pending && !String.IsNullOrEmpty(japanese));
            answers++;
            chatBook.Items[chatBook.Items.Count-1].Answer=text;
            label=source;caption=text;
        }
        void PlayCompanionCue(State owner,string text,bool tap){
            Require(current==owner && !tap && text==caption && JapaneseSource.GestureCaption(text)!=null);
            cue=text;cues++;
        }
        static void Require(bool ok){if(!ok)throw new Exception("stroll outcome mismatch");}

        internal async Task<int> Check() {
            var left=new State("idle","stroll-left","那我去左边看看。");
            var right=new State("idle","stroll-right","那我去右边看看。");
            access.Portrait="front";
            var turn=chatBook.Add();
            await RequestedStroll(left);
            Require(Player.Calls==1 && Player.Probes==1 && Player.Direction==-1 &&
                label=="本机动作" && cue==left.text && turn.Routine[0]=="stroll-left");
            turn=chatBook.Add();
            await RequestedStroll(right);
            Require(Player.Direction==1 && cue==right.text && turn.Routine[0]=="stroll-right");
            foreach(string outcome in new[]{"moving","blocked","reduced","unavailable"}) {
                Player.Result=Task.FromResult(outcome);
                turn=chatBook.Add();
                await RequestedStroll(left);
                Require(cue==StrollProblem(outcome) && turn.Routine==null &&
                        label==(outcome=="moving"?"本机动作":"未执行"));
            }
            int prior=Player.Calls;
            OrbitEnabled=true;
            chatBook.Add();await RequestedStroll(left);
            Require(Player.Calls==prior && cue.Contains("环绕"));
            OrbitEnabled=false;
            Player.Paused=true;
            chatBook.Add();await RequestedStroll(right);
            Require(Player.Calls==prior && label=="未执行");
            Player.Paused=false;

            // A hung camera cannot strand the chat or later start a walk.
            var frozen=new TaskCompletionSource<string>();
            Player.Art=frozen.Task;
            access.Portrait="folded";
            chatBook.Add();
            var timer=Stopwatch.StartNew();
            await RequestedStroll(left);
            frozen.SetResult("true");
            Require(timer.ElapsedMilliseconds<5000 && Player.Calls==prior && label=="未执行");
            int oldAnswers=answers,oldCues=cues;
            // A newer prompt arriving before a camera reply owns the result.
            Player.Art=Task.FromResult("true");
            access.Portrait="front";
            chatBook.Add();
            var pending=RequestedStroll(right);
            chatBook.Add();
            await pending;
            Require(answers==oldAnswers && cues==oldCues && Player.Calls==prior);
            // Also suppress old results if the native stage already submitted.
            var running=new TaskCompletionSource<string>();
            Player.Result=running.Task;
            access.Portrait="full";
            pending=RequestedStroll(right);
            Require(Player.Calls==prior+1);
            var currentTurn=chatBook.Add();
            running.SetResult("started");
            await pending;
            Require(currentTurn.Answer==null && answers==oldAnswers && cues==oldCues);
            Console.WriteLine("PASS requested steps, bilingual results, frozen camera, superseded requests");
            return 0;
        }
    }
}
