using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        async Task VerifyJapanese()
        {
            if (!Program.WallCheck || !Program.Verify || !Player.Animated2D) throw new InvalidOperationException();
            Check.Require(!soundEnabled && output==null && audioSource==null,"Voice output defaults off");
            await LocalJapaneseAudio.VerifySilent();
            Check.Write("PASS Device-free playback clock and cancellation");
            JapaneseSource.Verify(note=>Check.Write("PASS "+note));
            silentVoiceTest=true;
            try
            {
                TestPrompt("こんにちは");
                await Until(()=>!busy,18000);
                Check.Require(output==null && audioSource!=null && activeVoiceId==conversation.TurnId &&
                    captionFrame==current && current.text.Contains("你好") && current.text.Length<=24,
                    "Japanese PCM from owned bilingual turn, short Chinese caption and simulated cursor");
                const string paired="document.getElementById('caption').dataset.ja?.includes('こんにちは') && document.getElementById('caption').textContent.includes('你好') && !document.getElementById('caption').hidden";
                await WaitForMotion("s.audioClock==='true' && Number(s.audioOpening)>.075 && s.state==='speaking' && "+paired,
                    "Visible bilingual captions and opening driven by actual Japanese waveform",3300);
                Check.Require(conversation.Phrase=="greeting" && conversation.SpokenLanguage=="ja-JP","Fixed Japanese greeting from local service");
                await Task.Delay(240);
                Check.Write("Bilingual "+await WallpaperScaler.Verify(Player,ClientSize,Path.Combine(Program.Output,"bilingual-4k.png")));
                await InterruptTurn();
                await WaitForMotion("s.audioClock==='false' && !s.audioOpening && s.state==='idle' && document.getElementById('caption').hidden && !document.getElementById('caption').dataset.ja",
                    "Interrupt clears output clock, avatar mouth and both subtitles");
                SelectVoice("zh-CN");
                TestPrompt("你好");
                await Until(()=>!busy,18000);
                Check.Require(audioSource!=null && output==null && conversation.Phrase=="greeting" &&
                    conversation.SpokenLanguage=="zh-CN" && activeVoiceId==conversation.TurnId,"Mandarin PCM from the same fixed bilingual greeting");
                await WaitForMotion("s.audioClock==='true' && Number(s.audioOpening)>.075 && "+paired,
                    "Both subtitles share the Mandarin playback clock",3300);
                PreserveVoiceCaption();
                Check.Require(audioSource==null && current.text==conversation.SpeechZh &&
                    current.Japanese==conversation.SpeechJa && current.action=="none" && idleAt>clock.ElapsedMilliseconds,
                    "Playback failure preserves the complete bilingual reply without repeating the gesture");
                await InterruptTurn();
                await VerifyVoiceChanges();
                Check.Require(output==null && !simulatedPlayback.IsRunning && audioSource==null,"No audio device opened");
            }
            finally { voiceLocale="ja-JP"; silentVoiceTest=false; StopVoice(true); }
        }

        async Task VerifyVoiceChanges()
        {
            TestPrompt("请预览显示设置");
            await Until(()=>!busy && current.state=="speaking");
            Check.Require(conversation.ProposalTurnId!=null && conversation.ProposalTurnId==conversation.TurnId &&
                audioSource==null && conversation.SpeechJa==null && conversation.SpeechZh==null && !actionOpen,
                "A proposal stays silent even with a voice selected");
            await InterruptTurn();
            Check.Require(interruptedOnServer && conversation.ProposalTurnId==null && current.state=="idle",
                "Dismissal revokes only the displayed proposal turn");

            TestPrompt("你好");
            int pausedTurn=generation;
            ToggleScenePause();
            ToggleScenePause();
            await Until(()=>!busy && !interrupting && turn==null);
            Check.Require(generation!=pausedTurn && current.state=="idle" && audioSource==null && !Player.Paused,
                "Pause and immediate resume cannot start the pending reply");

            TestPrompt("こんにちは");
            int mutedTurn=generation;
            SelectVoice("");
            SelectVoice("zh-CN");
            await Until(()=>!busy && !interrupting && turn==null);
            Check.Require(generation!=mutedTurn && current.state=="idle" && audioSource==null && !soundEnabled,
                "Mute and same-language re-enable discard the in-flight request");

            // Keep a window for cancellation even when the fixed cache is fast.
            await releasing;
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            releasing=gate.Task;
            try
            {
                TestPrompt("你好");
                await Until(()=>preparingVoice!=null,7000);
                SelectVoice("ja-JP");
            }
            finally { gate.TrySetResult(true); }
            await Until(()=>turn==null && preparingVoice==null && !busy);
            Check.Require(current.state=="idle" && Caption.Text=="" && audioSource==null &&
                voiceLocale=="ja-JP" && !soundEnabled,
                "Switching languages during synthesis discards late captions and audio");
        }

        async Task RecordJapanese()
        {
            if(!Program.WallCheck || !Program.Verify || !Player.Animated2D || soundEnabled) throw new InvalidOperationException();
            access.SelectPortrait("front");
            await Task.Delay(310);
            var folder=Directory.CreateDirectory(Path.Combine(Program.Data,"voice")).FullName;
            int offset=-1, changes=0, voiced=0, quiet=0;
            bool sent=false;
            string last=null;
            JapaneseSource track=null;
            silentVoiceTest=true;
            try
            {
                await Recording.Capture(this,folder,Check.Write,ms=>{
                    if (!sent && ms>=380) { TestPrompt("请点头"); sent=true; }
                    if (audioSource!=null)
                    {
                        if(track==null) {
                            track=audioSource;
                            offset=(int)(ms-simulatedPlayback.ElapsedMilliseconds);
                        }
                        if (last!=current.text) { changes++; last=current.text; }
                        voiced++;
                    }
                    else if(track!=null && !busy && current.state=="idle") quiet++;
                },state=>Task.FromResult(true));
                Check.Require(track!=null && offset>=0 && offset+track.DurationMs<=9970 && changes>=2 && voiced>=10 &&
                    quiet>=1 && !busy && output==null, "Captured one Japanese reply with synchronized Chinese clauses and idle return");
                var path=Path.Combine(Program.Data,"voice.pcm");
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                {
                    byte[] pcm=track.Pcm;
                    file.Write(pcm,0,pcm.Length);
                }
                File.WriteAllText(Path.Combine(Program.Data,"voice-offset.txt"),String.Format(CultureInfo.InvariantCulture,"{0} {1}",track.Rate,offset));
                Check.Write("Sample rate="+track.Rate+" startMs="+offset+" durationMs="+track.DurationMs+" Chinese clauses="+changes);
            }
            finally { silentVoiceTest=false; StopVoice(true); }
        }
    }
}
