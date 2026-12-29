using System;
using System.Text.RegularExpressions;

namespace Amadeus
{
    // Only the text just submitted by the user may select a language. The
    // service still owns both approved subtitle strings and the right to play.
    internal sealed class CompanionSpeech
    {
        const string Language=@"(?<lang>普通话|中文|汉语|国语|日语|日文|日本語|中国語)";
        const string Lead=@"\A(?:(?:牧濑)?红莉栖[，,]?)?(?:(?:那(?:么)?|然后|现在)[，,]?)?(?:请问|请|麻烦)?你?";
        const string End=@"(?:吧|呀|啊|呗|呢|嘛|吗|么|好吗|可以吗)?\z";
        static readonly Regex Switch=new Regex(Lead+@"(?:
            (?:以后|今后|往后|接下来|从现在(?:开始|起)|后面)[，,]?你?(?:一直|都|只|就|请){0,3}
                (?:用|说|讲|改用|换成|改成|切换到)
            |(?:能不能|可不可以|能否|能|可以)?(?:帮我|给我|替我)?
                (?:把)?(?:语音|朗读语言|语音语言|语言|回复语音)?(?:换回|换成|换到|切换(?:成|到|回|为)|切回|切成|切到|改用|改成|改回|改为)
            )"+Language+@"(?:跟我|和我)?(?:说话|聊天|回复我?|回答我?|交流|朗读|播报)?"+End,
            RegexOptions.IgnorePatternWhitespace);
        // Only explicit switches. Language ability, quotes, translations and
        // one-turn samples must not be interpreted as a new startup setting.
        static readonly Regex SwitchJapanese=new Regex(
            @"\A(?:(?:(?:牧瀬)?紅莉栖|クリス)[、，,]?)?(?:(?:音声|読み上げ言語|読み上げの言語)を)?"+
            @"(?<lang>日本語|中国語)に(?:切り替えて|切り換えて|戻して|変えて)(?:ください|下さい|くれる|もらえる|ほしい)?\z");
        const string Ability=@"(?:能不能|可不可以|能否|会不会|会|能|可以)";
        static readonly Regex Intro=new Regex(Lead+Ability+@"(?:说|讲|用)"+Language+@"(?:说话|聊天)?[吗么][？?，,。]+");
        static readonly Regex Doubt=new Regex(Lead+@"不(?:会|能)(?:说|讲|用)"+Language+@"(?:说话|聊天)?[吗么]\z");
        const string Once=Lead+@"(?:"+Ability+@"|我想听你|试着)?(?:给我|帮我|跟我|和我)?";
        static readonly Regex Demo=new Regex(Once+@"(?:说|讲|用|来|念|读)(?:说|讲|一?下|一?句|几句|两句|一点|点|一?段)?"+
            Language+@"(?:说话|聊天|说一?句|说一?下|说说?|讲一?句)?(?:[，,]?(?:给我|让我)?(?:试一?下|试一?试|听一?下|听听?|看看)){0,2}"+End);
        static readonly Regex Content=new Regex(Once+@"(?:请)?(?:用|以)"+Language+
            @"(?=说|讲|读|念|答|回|朗读|复述|介绍|做|来|打|解释|分析|告诉|和我|跟我|给我|帮我|写|：|:)");
        static readonly Regex Suffix=new Regex(@"[（(](?:请)?用?"+Language+
            @"(?:读|说|念|复述|朗读|回答|回复|播报)(?:出来|一?遍|一?下)?[）)]\z");
        // Identical allowlist on the private /v1/turn endpoint. This is a
        // single sample from the preceding live turn, never a persistent mode.
        static readonly Regex Followup=new Regex(@"\A(?:那就?|然后)?你?(?:给我)?(?:试一?下|试一?试|(?:说|讲)一?句(?:试试|听听)?)[吧呀啊]?\z");

        internal readonly string Locale;
        internal readonly bool Permanent, VoiceOnly;

        CompanionSpeech(Match match,bool permanent,bool voiceOnly) {
            string lang=match.Groups["lang"].Value;
            Locale=lang.StartsWith("日",StringComparison.Ordinal)?"ja-JP":"zh-CN";
            Permanent=permanent;
            VoiceOnly=voiceOnly;
        }

        internal static bool TryAgain(string text) {
            return text!=null && text.Length<=32 && Followup.IsMatch(
                Regex.Replace(text,@"\s+","").TrimEnd('。','！','!','？','?','~','～','.'));
        }

        internal static CompanionSpeech Parse(string text) {
            if(String.IsNullOrWhiteSpace(text) || text.Length>2000)return null;
            var word=Regex.Replace(text,@"\s+","").TrimEnd('。','！','!','？','?','~','～','.');
            Match match=Switch.Match(word);
            if(!match.Success)match=SwitchJapanese.Match(word);
            if(match.Success)return new CompanionSpeech(match,true,true);
            // A preceding ability question may introduce a sample, never a setting change.
            word=Intro.Replace(word,"",1);
            match=Demo.Match(word);
            if(!match.Success)match=Doubt.Match(word);
            if(match.Success)return new CompanionSpeech(match,false,true);
            match=Suffix.Match(word);
            if(!match.Success)match=Content.Match(word);
            return match.Success?new CompanionSpeech(match,false,false):null;
        }
    }

    internal sealed partial class ControlWindow
    {
        bool SpeechTrialFollowup(string question) {
            return Program.Native && chatBook.Pending && chatBook.Items.Count>=2 &&
                chatBook.Items[chatBook.Items.Count-2].TrialLocale!=null && CompanionSpeech.TryAgain(question);
        }

        string RequestedSpeechLocale(string question) {
            if(SpeechTrialFollowup(question))return chatBook.Items[chatBook.Items.Count-2].TrialLocale;
            var request=Program.Native?CompanionSpeech.Parse(question):null;
            return request==null?voiceLocale:request.Locale;
        }

        // Called only when this turn ended without starting audio. Keep the
        // actual answer intact, even if the user asked for content while muted.
        string SpeechReplySource(string question) {
            if(!Program.Native || (!SpeechTrialFollowup(question) && CompanionSpeech.Parse(question)==null))return ReplySource;
            return ReplySource+(soundEnabled?" · 本次未朗读":" · 静音");
        }

        bool HandleSpeechControl(string text) {
            if(!Program.Native || !Program.Local)return false;
            var request=CompanionSpeech.Parse(text);
            bool followup=SpeechTrialFollowup(text);
            if(!followup && (request==null || !request.VoiceOnly))return false;
            string locale=followup?chatBook.Items[chatBook.Items.Count-2].TrialLocale:request.Locale;
            if(!followup && !request.Permanent && chatBook.Pending)
                chatBook.Items[chatBook.Items.Count-1].TrialLocale=locale;
            string label=locale=="ja-JP"?"日语":"普通话";
            if(soundEnabled && (!useMiniVoice || locale=="zh-CN") && (followup || !request.Permanent))return false;
            StopVoice(true);
            string message;
            if(!soundEnabled)
                message="中文和日语都可以。现在是静音，想听的话，请在「设置 → 人物与语音」里选择"+label+"。";
            else if(useMiniVoice && locale!="zh-CN")
                message="当前的 MiniMax 语音只支持普通话。要听日语，请在「设置 → 人物与语音」里选择本机日语。";
            else if(conversation.ProposalTurnId!=null)
                message="上一条提案还在等待确认，朗读语言没有改变。";
            else {
                if(voiceLocale!=locale) {
                    // CancelForModeChange must not close the newly pending chat
                    // when the preceding spoken caption is still on screen.
                    current=new State("idle");
                    SelectVoice(locale,useGsv);
                    if(preferences!=null)PresentConfig(preferences);
                }
                message=voiceLocale==locale
                    ?"好，接下来我用"+label+"说。双语字幕照旧。"
                    :"暂时没能切换朗读语言，原来的设置还在。";
            }
            current=new State("speaking","nod",message,JapaneseSource.GestureCaption(message));
            FinishNative(message,"本机语音",current.Japanese);
            idleAt=clock.ElapsedMilliseconds+Math.Max(3800,message.Length*160);
            RefreshState();
            // The acknowledgement uses only the resulting local voice choice.
            // Mute, test voices and cloud grants do not enable this path.
            if(soundEnabled && useGsv && !useMiniVoice)PlayCompanionCue(current,message,false);
            return true;
        }
    }
}
