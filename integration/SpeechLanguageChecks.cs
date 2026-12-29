using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Amadeus
{
    internal static class Program
    {
        internal static readonly bool Experience=false, SimulatedOnline=false, Native=true, NativeTest=false, Local=true;
    }

    internal static class JapaneseSource {
        // This routing fixture excludes the real PCM player. The full bank
        // and its captions are checked by voice-acceptance/LibraryCheck.cs.
        internal static string GestureCaption(string text){
            return text.StartsWith("好，接下来我用")?"確認テスト":null;
        }
    }

    internal sealed class ChatBook {
        internal sealed class Turn { internal string TrialLocale; }
        internal readonly List<Turn> Items=new List<Turn>();
        internal bool Pending { get {return Items.Count>0;} }
    }

    // Only the rendering and settings surfaces are fakes. The actual language
    // router, conversation transport and private reply validation run together.
    internal sealed partial class ControlWindow
    {
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly ChatBook chatBook=new ChatBook();
        Conversation conversation;
        State current=new State("idle");
        string voiceLocale="ja-JP", message, ReplySource="fixture";
        bool soundEnabled=true, useGsv=true, useMiniVoice;
        object preferences=null;
        long idleAt;
        int changes,cues;
        void PlayCompanionCue(State owner,string phrase,bool tap){
            Check(!tap && owner==current && soundEnabled && !useMiniVoice && useGsv &&
                  phrase==message && current.Japanese=="確認テスト" &&
                  phrase.Contains(voiceLocale=="ja-JP"?"日语":"普通话"),"wrong voice cue");
            cues++;
        }
        void RefreshState(){}
        void PresentConfig(object config){}
        void StopVoice(bool clear){}
        void FinishNative(string text,string source,string japanese=null,string gesture=null){message=text;}
        void SelectVoice(string locale,bool roleVoice=false,bool mini=false){
            if(current.state!="idle" || !soundEnabled || !roleVoice || mini)throw new Exception("unsafe switch");
            changes++;
            voiceLocale=locale;
        }
        static void Check(bool ok,string check){if(!ok)throw new Exception(check);}
        static void PoliteSwitches(){
            foreach(string text in new[]{"能不能帮我换成日语","能不能改成日语","能切成日语吗？",
                 "可以帮我把朗读语言切换为日文吗","红莉栖，请帮我换回日语","日本語に切り替えて",
                 "クリス、読み上げの言語を日本語に戻してください"}){
                var choice=CompanionSpeech.Parse(text);
                Check(choice!=null && choice.Permanent && choice.VoiceOnly && choice.Locale=="ja-JP",text);
            }
            foreach(string text in new[]{"请帮我切换到普通话","可以替我切到中文吗","麻烦你给我把语音改成普通话",
                 "你能否把回复语音切换到汉语","音声を中国語に変えてくれる？"}){
                var choice=CompanionSpeech.Parse(text);
                Check(choice!=null && choice.Permanent && choice.VoiceOnly && choice.Locale=="zh-CN",text);
            }
            foreach(string text in new[]{"你会说日语吗","你能不能说日语","帮我用普通话说你好","你能说中文吗？"}){
                var choice=CompanionSpeech.Parse(text);
                Check(choice!=null && !choice.Permanent,text);
            }
            foreach(string text in new[]{"不要给我换成日语","能不能不要切到日语","帮我把系统语言切到普通话",
                 "字幕能切成日语吗","切成日语是什么意思","请将文件名改成日语","请不要帮我换成日语",
                 "他说能不能帮我换成日语","请告诉我怎么改成中文","「日本語に切り替えて」と言って",
                 "中国語に切り替えないで","音声を日本語に戻してから英語で話して"}){
                var choice=CompanionSpeech.Parse(text);
                Check(choice==null || !choice.Permanent,"unexpected persistent switch: "+text);
            }
        }
        void Trial(string input,string locale,string keyword){
            chatBook.Items.Add(new ChatBook.Turn());
            string original=voiceLocale;
            Check(!HandleSpeechControl(input),"trial treated as a switch: "+input);
            string requested=RequestedSpeechLocale(input);
            Check(requested==locale && voiceLocale==original,"incorrect language: "+input);
            bool follow=SpeechTrialFollowup(input);
            State reply=conversation.SendAsync(input,CancellationToken.None,requested,follow).GetAwaiter().GetResult();
            if(follow)Check(conversation.Phrase=="greeting","missing cached follow-up");
            if(keyword=="牧濑")Check(conversation.Phrase=="offline.intro","missing cached introduction");
            Check(conversation.SpokenLanguage==locale && conversation.LastRoute=="fixed" &&
                  conversation.SpeechZh==reply.text && conversation.SpeechJa==reply.Japanese &&
                  conversation.ProposalTurnId==null && reply.text.Contains(keyword),"unexpected reply: "+input);
        }
        void Run(){
            PoliteSwitches();
            Trial("你会说中文吗？","zh-CN","牧濑");
            Trial("那就试试","zh-CN","你好");
            chatBook.Items.Add(new ChatBook.Turn());
            Check(!SpeechTrialFollowup("那就试试") && RequestedSpeechLocale("试一下")=="ja-JP","trial persisted");
            Trial("你能讲普通话吗？","zh-CN","牧濑");
            Trial("那你说一句试试","zh-CN","你好");
            Trial("你不会说中文吗？","zh-CN","牧濑");
            Trial("给我说一下中文，试一下","zh-CN","你好");
            Trial("你能说中文吗？然后你给我说一下中文，试一下","zh-CN","你好");
            Trial("能说两句普通话给我听吗？","zh-CN","你好");
            Trial("那你给我说句中文听听","zh-CN","你好");
            Trial("用中文说你好","zh-CN","你好");
            Trial("你好（用中文读）","zh-CN","你好");
            Trial("试着用普通话打个招呼","zh-CN","你好");
            Trial("用中文讲个笑话","zh-CN","实验");
            Trial("用中文介绍自己","zh-CN","牧濑");
            Trial("复述“你好”（用中文读）","zh-CN","你好");
            Check(changes==0 && RequestedSpeechLocale("接着聊吧")=="ja-JP","one-shot leaked");
            Check(RequestedSpeechLocale("请复述这句话（用中文读）")=="zh-CN","suffix hint");
            Check(RequestedSpeechLocale("用中文解释一下雨为什么会下")=="zh-CN","content request");
            foreach(var negative in new[]{"别说中文","你不能说中文","他说“以后说中文”","我在学中文","说中文和日语有什么区别",
                                         "你觉得以后说中文好不好","不要把语音切换到中文","中文怎么读"})
                Check(!HandleSpeechControl(negative) && RequestedSpeechLocale(negative)=="ja-JP","false match: "+negative);
            current=new State("speaking");
            Check(HandleSpeechControl("以后都说中文吧") && voiceLocale=="zh-CN" && changes==1 && cues==1,"persistent");
            Trial("你能说日语吗？","ja-JP","牧濑");
            Trial("试一下","ja-JP","你好");
            Trial("用日语做个自我介绍","ja-JP","牧濑");
            Check(HandleSpeechControl("换回日语") && voiceLocale=="ja-JP" && changes==2 && cues==2,"switch back");
            soundEnabled=false;
            Check(HandleSpeechControl("你会说中文吗") && message.Contains("静音"),"mute feedback");
            Check(HandleSpeechControl("以后说中文") && !soundEnabled && changes==2,"muted switch");
            Check(HandleSpeechControl("能不能帮我换成日语") && !soundEnabled && changes==2,"muted polite switch");
            Check(HandleSpeechControl("中国語に切り替えて") && !soundEnabled && changes==2,"muted Japanese command");
            Check(!HandleSpeechControl("用中文解释惯性") && SpeechReplySource("用中文解释惯性").Contains("静音"),
                  "substantive text lost");
            soundEnabled=useMiniVoice=true;
            voiceLocale="zh-CN";
            Check(HandleSpeechControl("换回日语") && changes==2 && useMiniVoice,"cloud provider changed");
            Check(cues==2,"mute or different provider spoke a local acknowledgement");
        }
        static int Main(){
            try {
                using(var c=new Conversation(null,Int32.Parse(Console.ReadLine()),Console.ReadLine()))
                    new ControlWindow{conversation=c}.Run();
                return 0;
            } catch(Exception e) {Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
