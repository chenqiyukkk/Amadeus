using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        static string MiniVoiceFailure(string error)
        {
            switch(error) {
                case "budget":return "语音失败 · 本机预算不足";
                case "quota":return "语音失败 · MiniMax 额度不足";
                case "authentication":return "语音失败 · 请检查密钥的语音权限";
                case "timeout":return "语音失败 · 合成超时";
                case "rate_limit":return "语音失败 · MiniMax 请求过于频繁";
                default:return "MiniMax 语音失败 · 仅显示字幕";
            }
        }

        async Task<JapaneseSource> RenderMiniPart(string turn,int index,CancellationToken token)
        {
            var pcm=await conversation.ReplyAudio(turn,index,token);
            return JapaneseSource.FromMiniMax(pcm);
        }

        static async void CancelMiniVoice(Conversation owner,string key)
        {
            try {await owner.CancelReplyAudio(key);} catch(Exception) {}
        }

        long localWaitStarted=-1;
        string LocalWaitLabel {
            get {
                if(localWaitStarted<0 || !busy || !chatBook.Pending || preparingVoice==null ||
                    preparingVoice.IsCancellationRequested)return "";
                long seconds=(clock.ElapsedMilliseconds-localWaitStarted)/1000;
                return (gsv.WaitingForModel?"本机语音加载中":"本机语音合成中")+
                    (seconds>0?" · "+seconds+" 秒":"");
            }
        }
        void SkipLocalVoice()
        {
            if(LocalWaitLabel.Length==0)return;
            lastVoiceStatus="本次仅显示文字";
            preparingVoice.Cancel();
        }

        bool OwnsGsv(int id,string key,CancellationTokenSource pending)
        {
            return preparingVoice==pending && !pending.IsCancellationRequested && useGsv &&
                CanVoice(id) && conversation.TurnId==key;
        }

        async Task<bool> BeginGsv(State answer,int id,string key,string locale,string phrase,
                                  CancellationToken cancellation)
        {
            if (answer.text!=conversation.SpeechZh || answer.Japanese!=conversation.SpeechJa ||
                conversation.ProposalTurnId!=null) return false;
            bool mini=useMiniVoice && conversation.LastSource=="minimax";
            if(mini && (!conversation.SpeechApproved || conversation.SpeechParts==null)) {
                lastVoiceStatus=MiniVoiceFailure("unavailable");return false;
            }
            bool dynamicLine=!mini && String.IsNullOrEmpty(phrase);
#if AMADEUS_PORTABLE
            if(dynamicLine && !PortableSpeech.Installed) {
                lastVoiceStatus=PortableSpeech.MissingNotice;
                return false;
            }
#endif
            var pending=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            preparingVoice=pending;
            localWaitStarted=dynamicLine?clock.ElapsedMilliseconds:-1;
            bool started=false,completed=false;
            var owner=conversation;
            try
            {
                var parts=mini?SpeechPart.Mandarin(owner.SpeechParts,answer.text,answer.Japanese):
                    SpeechPart.Build(answer.text,answer.Japanese,locale,!String.IsNullOrEmpty(phrase));
                int requested=0;
                Caption.Text=mini?"正在准备 MiniMax 语音…":"正在准备红莉栖（A）语音…";
                await GsvSequence.Run<JapaneseSource>(parts,
                    line=>mini?RenderMiniPart(key,requested++,pending.Token):gsv.Next(line,locale,pending.Token,dynamicLine),
                    async (clip,part,index)=>{
                        if (!OwnsGsv(id,key,pending)) throw new OperationCanceledException();
                        if (output!=null)
                        {
                            if (!output.Completed || output.Failed || output.Stopped) throw new IOException();
                            output.Dispose();
                            output=null;
                        }
                        var next=new LocalJapaneseAudio(clip.Pcm,clip.Rate);
                        // Never mix the next device clock with the preceding PCM.
                        if (started) { mouthTick.Stop(); Player.Mouth(true,0); }
                        output=next;
                        releasing=next.Completion;
                        using(pending.Token.Register(next.Stop)) await next.Start();
                        if (!OwnsGsv(id,key,pending) || output!=next) throw new OperationCanceledException();
                        if(mini)lastVoiceStatus="上次播放 · MiniMax 普通话 · 24 kHz";
                        else VoiceSubmitted(true,locale,clip.Rate);
                        audioSource=clip;
                        voiceGeneration=id;
                        activeVoiceId=key;
                        fullVoiceReply=answer;
                        captionFrame=current=new State("speaking",index==0 ? answer.action : "none",part.Zh,part.Ja,
                            index==0 ? null : answer.action);
                        idleAt=0;
                        busy=false;
                        StartSpokenPart(answer,index,parts.Length,part.Zh);
                        Caption.Text=current.text;
                        Player.Mouth(true,0);
                        if (!started)
                        {
                            started=true;
                            mouthTick.Tick+=UpdateVoice;
                        }
                        mouthTick.Start();
                        RefreshState();
                        return next.Completion;
                    },releasing,pending.Token);
                if (OwnsGsv(id,key,pending))
                {
                    if (output==null || !output.Completed || output.Failed) PreserveVoiceCaption();
                    else {completed=true;StopVoice(true,true);}
                }
                return true;
            }
            catch (Exception failure)
            {
                // A stale continuation cannot touch a replacement stream or its captions.
                if (preparingVoice!=pending || generation!=id || closed)return true;
                if(pending.IsCancellationRequested) {
                    if(!started && output!=null)StopVoice(false);
                    return started;
                }
                lastVoiceStatus=mini?MiniVoiceFailure(owner.SpeechFault):failure is TimeoutException?
                    "本机语音准备失败 · 等待超时，已显示全文":"红莉栖（A）播放失败 · 仅显示字幕";
                if (started) PreserveVoiceCaption();
                else StopVoice(false);
                return started;
            }
            finally
            {
                if (preparingVoice==pending) {preparingVoice=null;localWaitStarted=-1;}
                pending.Dispose();
                if(mini && !completed)CancelMiniVoice(owner,key);
                if(mini && !closed && generation==id && owner==conversation && owner.CloudApproved)
                    RefreshCloudStatus();
            }
        }
    }
}
