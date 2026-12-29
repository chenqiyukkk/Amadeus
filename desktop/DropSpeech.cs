using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Amadeus
{
    internal sealed partial class Stage
    {
        // Overlay only the idle rendering. Keep Stage.sent and the controller's
        // current turn untouched. Pickup owns its own independent phase.
        internal bool DropCaption(State idle,string text,string gesture="none")
        {
            if(disposed || !Ready || !Animated2D || View.IsDisposed || Paused || Core.Source!=Url ||
                sent!=idle)return false;
            Core.PostWebMessageAsJson(json.Serialize(new {type="state",
                detail=text==null?idle:new State("speaking",gesture,text)}));
            return true;
        }
    }

    internal sealed partial class ControlWindow
    {
        sealed class DropCue
        {
            internal Stage Host;
            internal State Idle;
            internal LocalJapaneseAudio Output;
            internal Task Playback;
        }
        DropCue dropCue;

        bool DropAvailable(DropCue cue)
        {
            return cue==dropCue && !closed && !manual && !covered && !switching && !failed &&
                !busy && !actionOpen && !interrupting && current==cue.Idle && idleAt==0 &&
                current.state=="idle" && current.action=="none" && String.IsNullOrEmpty(current.text) &&
                current.Continuing==null && Player!=null && Player==cue.Host &&
                Player.Ready && Player.Animated2D && !Player.Paused && !Player.InStride &&
                audioSource==null && output==null && preparingVoice==null && ambientLine==null &&
                (speech==null || !speech.Busy);
        }

        partial void StopDropSpeech()
        {
            var cue=dropCue;
            if(cue==null)return;
            dropCue=null;
            if(cue.Output!=null)cue.Output.Stop();
            try {
                if(!closed && Player==cue.Host && audioSource==null) {
                    if(current==cue.Idle)cue.Host.DropCaption(cue.Idle,null);
                    if(current.state!="speaking")cue.Host.Mouth(false,0);
                }
            } catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        }

        // Only the enum crosses this boundary. No file identity, chat turn,
        // synthesis, microphone, provider, history or shell action.
        void SpeakDropFeedback(DropStage stage)
        {
            StopDropSpeech();
            if(!Program.Native || Program.Verify || Program.NativeTest || Player==null)return;
            string text,gesture="none";
            switch(stage) {
                case DropStage.Received:text="选一下吧。要怎么处理它？";break;
                case DropStage.Cancelled:text="好，已经取消了。";break;
                // Only a confirmed matching recycle receipt may reach Recycled.
                case DropStage.Recycled:text="已经放进回收站了。";break;
                // Shell launch acceptance does not establish completion.
                case DropStage.Accepted:text="系统已经收到请求了。";break;
                case DropStage.Failed:text="还不能确认结果，请看看提示。";break;
                case DropStage.Running:text="正在请求移到回收站。";break;
                case DropStage.Opening:text="我来请求系统打开它。";gesture="nod";break;
                case DropStage.RequestingAdmin:text="请在系统弹窗中核对程序和发布者。";gesture="raise_hand";break;
                case DropStage.Locating:text="我来查找它所在的文件夹。";gesture="explain";break;
                case DropStage.OpenAccepted:text="系统已接收打开请求，请看应用窗口。";gesture="nod";break;
                case DropStage.AdminAccepted:text="系统已接收管理员运行请求，请查看程序窗口。";gesture="raise_hand";break;
                case DropStage.LocateAccepted:text="已向文件资源管理器发送定位请求。";gesture="explain";break;
                case DropStage.OpenUncertain:text="还不能确认是否打开，请看应用窗口。";gesture="shrug";break;
                case DropStage.AdminUncertain:text="还不能确认管理员运行结果，请查看系统提示。";gesture="shrug";break;
                case DropStage.LocateUncertain:text="还不能确认定位结果，请看文件资源管理器。";gesture="shrug";break;
                default:return;
            }
            var cue=new DropCue{Host=Player,Idle=current};
            dropCue=cue;
            if(!DropAvailable(cue)){dropCue=null;return;}
            cue.Playback=PlayDrop(cue,text,soundEnabled && useGsv && !useMiniVoice?voiceLocale:null,gesture);
        }

        async Task PlayDrop(DropCue cue,string text,string locale,string gesture)
        {
            var timer=Stopwatch.StartNew();
            try {
                if(!cue.Host.DropCaption(cue.Idle,text,gesture)){dropCue=null;return;}
                cue.Host.Mouth(true,0);
                if(locale!=null)try {
                    var load=Task.Run(()=>JapaneseSource.CachedDrop(text,locale));
                    bool ready=await Task.WhenAny(load,Task.Delay(1200))==load;
                    var clip=ready?await load:null;
                    if(!DropAvailable(cue))return;
                    if(!ready || timer.ElapsedMilliseconds>=1200)
                        lastVoiceStatus="拖放语音读取超时 · 仅显示字幕";
                    else if(clip==null)
                        lastVoiceStatus="拖放录音不可用 · 仅显示字幕";
                    else {
                        var previous=releasing;
                        bool released=previous.IsCompleted || await Task.WhenAny(previous,Task.Delay(1500))==previous;
                        if(!DropAvailable(cue) || !soundEnabled || !useGsv || useMiniVoice || voiceLocale!=locale)return;
                        if(!released)
                            lastVoiceStatus="本机音频设备响应超时 · 仅显示字幕";
                        else {
                            await previous;
                            var device=cue.Output=new LocalJapaneseAudio(clip.Pcm,clip.Rate);
                            releasing=device.Completion;
                            await device.Start();
                            if(!DropAvailable(cue))return;
                            VoiceSubmitted(true,locale,clip.Rate);
                            while(DropAvailable(cue) && !device.Completion.IsCompleted) {
                                cue.Host.Mouth(true,clip.Opening(device.PositionMs));
                                await Task.Delay(35);
                            }
                            if(!DropAvailable(cue))return;
                            cue.Host.Mouth(true,0);
                            if(device.Failed)lastVoiceStatus="拖放语音中断 · 仅显示字幕";
                        }
                    }
                } catch(Exception) {
                    if(dropCue==cue)lastVoiceStatus="拖放语音不可用 · 仅显示字幕";
                }
                // Hold silent captions long enough to read. PCM itself is the
                // clock when it is available, even for a very short reply.
                long hold=cue.Output==null || cue.Output.Failed ? 2800 : 1350;
                while(DropAvailable(cue) && timer.ElapsedMilliseconds<hold)await Task.Delay(55);
            } catch(InvalidOperationException) {
            } catch(System.Runtime.InteropServices.COMException) {
            } finally {
                if(dropCue==cue)StopDropSpeech();
                if(cue.Output!=null)cue.Output.Dispose();
            }
        }
    }
}
