using System;
using System.Threading.Tasks;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        JapaneseSource reservedAside;
        int ReserveAside(string text) {
            reservedAside=JapaneseSource.CachedAside(text,voiceLocale) ?? JapaneseSource.CachedGesture(text,voiceLocale);
            return reservedAside==null?0:reservedAside.DurationMs;
        }

        // Keep the renderer on the device clock through the entire gesture.
        // Releasing it early restarts the subtitle-driven mouth animation.
        bool ambientMouth;
        void AsideMouth(bool hold) {
            ambientMouth=hold;
            try {if(!closed && Player!=null && audioSource==null)Player.Mouth(hold,0);}
            catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        }

        // Explicit local cues reuse the same output lifetime as asides.
        // Their owner may be an idle walk. Never change that render state.
        State cueFrame;
        bool cueIsTap,cuePlaying;
        int cueVersion;
        // A sequence can advance when the introductory cue has really ended.
        // Include the wait for the previous output, exclude the held mouth pose.
        bool CompanionCuePlaying(State owner)
        {
            return owner!=null && owner==current && owner==cueFrame && cuePlaying;
        }
        partial void StopCompanionAudio() { AmbientPlayback(null); }
        void StopPassiveCue()
        {
            if(cueFrame==null || cueIsTap)AmbientPlayback(null);
        }
        void PlayCompanionCue(State owner,string text,bool tap)
        {
            if(owner==null || owner!=current || !Program.Native || Program.Verify || Program.NativeTest ||
                !soundEnabled || !useGsv || useMiniVoice || closed || covered || manual || busy || switching ||
                failed || Player==null || Player.Paused || dropCue!=null || ambientLine!=null ||
                preparingVoice!=null || output!=null || audioSource!=null ||
                (tap && (!ambientEnabled || !ambientVoiceEnabled)))return;
            var clip=tap?JapaneseSource.CachedAside(text,voiceLocale):JapaneseSource.CachedGesture(text,voiceLocale);
            if(clip==null) {
                lastVoiceStatus="本机动作录音不可用 · 仅显示字幕";
                return;
            }
            cueFrame=owner;
            cueIsTap=tap;
            reservedAside=clip;
            AmbientPlayback(owner);
        }

        State ambientLine;
        LocalJapaneseAudio ambientOutput;

        partial void AmbientPlayback(State line)
        {
            if(line==ambientLine)return;
            ++cueVersion;
            cuePlaying=false;
            if(line==null || line!=cueFrame){cueFrame=null;cueIsTap=false;}
            ambientLine=line;
            if(ambientOutput!=null) {
                ambientOutput.Stop();
                ambientOutput=null;
            }
            if(ambientMouth)AsideMouth(false);
            var clip=reservedAside;
            reservedAside=null;
            if(line!=null && clip!=null && (ambientVoiceEnabled || (line==cueFrame && !cueIsTap)) && soundEnabled && useGsv && !useMiniVoice && !Program.Verify && !Program.NativeTest)
                PlayAside(line,voiceLocale,clip,cueVersion);
        }

        bool CanPlayAside(State line,string locale,int version)
        {
            return !closed && version==cueVersion && ((cueFrame==line && !cueIsTap) || (ambientEnabled && ambientVoiceEnabled)) && line==ambientLine && current==line && soundEnabled && useGsv &&
                !useMiniVoice && voiceLocale==locale && !manual && !covered && !busy && !switching && !failed &&
                preparingVoice==null && output==null && audioSource==null && Player!=null && !Player.Paused;
        }

        async void PlayAside(State line,string locale,JapaneseSource clip,int version)
        {
            LocalJapaneseAudio device=null;
            try {
                if(!CanPlayAside(line,locale,version))return;
                cuePlaying=cueFrame==line;
                AsideMouth(true);
                var previous=releasing;
                if(!previous.IsCompleted && await Task.WhenAny(previous,Task.Delay(1500))!=previous) {
                    if(CanPlayAside(line,locale,version))lastVoiceStatus="本机音频设备响应超时 · 仅显示字幕";
                    return;
                }
                await previous;
                if(!CanPlayAside(line,locale,version))return;
                device=ambientOutput=new LocalJapaneseAudio(clip.Pcm,clip.Rate);
                releasing=device.Completion;
                await device.Start();
                if(CanPlayAside(line,locale,version)) {
                    if(line==cueFrame && line.state=="speaking" && idleAt>0)
                        idleAt=Math.Max(idleAt,clock.ElapsedMilliseconds+clip.DurationMs+450);
                    VoiceSubmitted(true,locale,clip.Rate);
                }
                while(CanPlayAside(line,locale,version) && !device.Completion.IsCompleted) {
                    Player.Mouth(true,clip.Opening(device.PositionMs));
                    await Task.Delay(35);
                }
                if(device.Failed && CanPlayAside(line,locale,version))
                    lastVoiceStatus="闲聊音频输出中断 · 仅显示字幕";
            } catch(Exception) {
                if(CanPlayAside(line,locale,version))lastVoiceStatus="闲聊音频输出失败 · 仅显示字幕";
            } finally {
                if(version==cueVersion)cuePlaying=false;
                if(device!=null) {
                    device.Dispose();
                    if(ambientOutput==device) {
                        ambientOutput=null;
                        if(ambientMouth)AsideMouth(true);
                    }
                }
                if(cueFrame==line && version==cueVersion && (line.state=="idle" || device==null))
                    AmbientPlayback(null);
            }
        }
    }
}
