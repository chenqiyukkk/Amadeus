using System;
using System.IO;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // This preference cannot authorize speech, grant microphone access or
        // contact a provider. Only an authenticated service can restore MiniMax.
        bool followSpeechGrant=true, voicePreferenceSaved;
        static bool RememberVoice {
            get { return Program.Native && !Program.NativeTest && !Program.Verify; }
        }
        static string VoiceChoicePath(string name="voice-v1.txt")
        {
            var dir=Directory.CreateDirectory(Program.Data);
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException();
            var file=Path.Combine(dir.FullName,name);
            if(File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                throw new IOException();
            return file;
        }
        partial void RestoreVoiceOptions();
        void RestoreVoiceChoice()
        {
            if(!RememberVoice)return;
            RestoreVoiceOptions();
            followSpeechGrant=false;
            try {
                string file=VoiceChoicePath();
                // Before this preference existed, an explicit MiniMax grant
                // selected that voice. Keep that behaviour for existing grants.
#if AMADEUS_PORTABLE
                if(!File.Exists(file)) {SelectVoice("ja-JP",true,remember:false);return;}
#else
                if(!File.Exists(file)) {followSpeechGrant=true;return;}
#endif
                if(new FileInfo(file).Length>16)return;
                string choice=File.ReadAllText(file);
                followSpeechGrant=choice=="authorized";
                if(choice=="ja-JP" || choice=="zh-CN")SelectVoice(choice,true,remember:false);
            } catch(IOException){}catch(UnauthorizedAccessException){}
        }
        static bool SaveVoiceChoice(string choice,string name="voice-v1.txt")
        {
            try {
                var file=VoiceChoicePath(name);
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool created=false;
                try {
                    using(var stream=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        using(var writer=new StreamWriter(stream))writer.Write(choice);
                    }
                    if(File.Exists(file))File.Replace(temp,file,null);
                    else File.Move(temp,file);
                    created=false;
                    return true;
                } finally {if(created && File.Exists(temp))File.Delete(temp);}
            } catch(IOException){}catch(UnauthorizedAccessException){}
            return false;
        }

        partial void StopDropSpeech();
        partial void StopCompanionAudio();
        void SelectVoice(string locale, bool roleVoice=false,bool mini=false,bool remember=true)
        {
            if(mini && (Program.Verify || !conversation.SpeechApproved || !conversation.CloudApproved ||
                conversation.ApprovedProvider!="minimax" || locale!="zh-CN" || !roleVoice))return;
            if(closed || !Program.Local || (Program.Verify && !Program.WallCheck) ||
                (locale!="" && locale!="ja-JP" && locale!="zh-CN")) return;
            if(remember && RememberVoice) {
                // An explicit mute overrides even a retained cloud speech grant.
                // Debug voices never become an automatic startup choice.
                followSpeechGrant=mini;
                voicePreferenceSaved=SaveVoiceChoice(mini?"authorized":roleVoice && locale!=""?locale:"silent");
                if(!voicePreferenceSaved)PreferenceNotice("语音仅本次调整，下次启动可能恢复先前的选择。");
            }
            bool enabled = Program.Verify ? silentVoiceTest : soundEnabled;
            if (locale == (enabled ? voiceLocale : "") && roleVoice==useGsv && mini==useMiniVoice) return;
            StopDropSpeech();
            // Tap and walk audio also play while the render state is idle.
            // The normal speaking-turn cancellation path will not see them.
            StopCompanionAudio();
            useMiniVoice=mini;
            lastVoiceStatus=mini?"MiniMax 语音已启用，等待模型回复":"本次选择尚未播放";
            if (useGsv && (!roleVoice || mini)) gsv.Reset();
            useGsv=roleVoice && locale!="" && !Program.Verify;
            if (Program.Verify) silentVoiceTest = locale != "";
            else soundEnabled = locale != "";
            if (locale != "") voiceLocale = locale;
            CancelForModeChange();
            WarmLocalVoice();
        }

        bool LocalVoiceActive {
            get {
                return configuration!=null && configOwner==backend && configuration.activity=="active" &&
                    configuration.mode!="paused";
            }
        }
        void ApplyVoiceStatus(bool justApproved,bool restore)
        {
            if(conversation.SpeechApproved && (justApproved || (restore && followSpeechGrant)))
                SelectVoice("zh-CN",true,true,remember:justApproved);
            if(!conversation.SpeechApproved && useMiniVoice)SelectVoice("",remember:false);
            if(!LocalVoiceActive)gsv.Reset();
            else if(justApproved || restore)WarmLocalVoice();
        }
        void WarmLocalVoice()
        {
#if !AMADEUS_PORTABLE
            // Start only after private service startup and desktop transitions
            // finish. Warm sends the local worker a readiness probe, never text.
            if(!RememberVoice || closed || manual || switching || !useGsv || useMiniVoice ||
                !soundEnabled || !service || !LocalAlive || !LocalVoiceActive)return;
            gsv.Warm(true,voiceLocale=="zh-CN");
#endif
        }
    }
}
