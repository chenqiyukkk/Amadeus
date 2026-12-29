using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus {
    // Compiled only by test-companion-startup.py. Program.Root is a disposable
    // project with a loopback-only worker and a generated, test-only DPAPI path.
    internal sealed partial class DesktopSettings {
        internal void ConsentToSyntheticTarget() {
            if(!Program.Verify || Visible || Confirming!="enable" || Agreed ||
                Target.base_url!="https://desktop-fixture.invalid/v1")throw new InvalidOperationException();
            credits.Checked=charges.Checked=true;
        }
    }
    internal sealed partial class ControlWindow {
        static void Expect(bool result,string message) {
            if(!result)throw new InvalidOperationException(message);
        }
        static async Task AwaitIdle(Func<bool> done) {
            for(int i=0;i<400 && !done();++i)await Task.Delay(25);
            Expect(done(),"Timed out waiting for desktop status");
        }
        int SyntheticCalls {
            get {
                var log=Path.Combine(Program.Root,"synthetic-calls");
                return File.Exists(log)?(int)new FileInfo(log).Length:0;
            }
        }
        DesktopSettings TestPreferences() {
            var panel=preferences=new DesktopSettings(new Rectangle(
                SystemInformation.VirtualScreen.Left-1900,50,DesktopSettings.WidthUnits,DesktopSettings.HeightUnits),
                PreferenceCommand);
            PresentConfig(panel);
            Expect(!Visible && !panel.Visible && !panel.Bounds.IntersectsWith(SystemInformation.VirtualScreen),
                "Unexpected visible test window");
            return panel;
        }
        async Task AskFixture(string question) {
            var answer=await conversation.SendAsync(question,CancellationToken.None);
            Expect(conversation.LastHistory=="saved" && conversation.LastSource=="custom" &&
                conversation.LastRoute=="cloud" && answer.text=="这是本机联测。","Unexpected synthetic reply");
        }
        const int GestureCalls=6;
        async Task AskGesture(string question,string expected,string answer) {
            int calls=SyntheticCalls, replies=conversation.Responses;
            Expect(!chatBook.Pending && chatBook.Temporary && !Visible && !busy && previewWall &&
                !Player.Ready && !soundEnabled && access==null && surface==null,"Gesture test lost isolation");
            chatBook.Ask(question,LiveMode);
            // Use the real prompt, hand-off to the service, decoder, and mood
            // resolver. Inspect the final state immediately before rendering.
            await SubmitPrompt(question);
            var turn=chatBook.Items[chatBook.Items.Count-1];
            Expect(SyntheticCalls==calls+1 && conversation.Responses==replies+1 &&
                conversation.LastHistory=="temporary" && conversation.LastSource=="custom" &&
                conversation.LastRoute=="cloud" && conversation.ProposalTurnId==null,
                "Expected exactly one private provider response for "+question+
                ", calls="+(SyntheticCalls-calls)+", replies="+(conversation.Responses-replies)+
                ", route="+conversation.LastRoute+", source="+conversation.LastSource+
                ", history="+conversation.LastHistory+", fallback="+conversation.LastFallback+
                ", fault="+conversation.LastFault);
            Expect(!chatBook.Pending && !busy && turn.Question==question && turn.Answer==answer &&
                !String.IsNullOrEmpty(turn.Japanese) && current.Japanese==turn.Japanese &&
                current.text==answer && current.state=="speaking" && current.action==expected &&
                (expected=="none" ? !State.IsGesture(turn.Gesture) : turn.Gesture==expected),
                "Gesture mismatch for "+question+" expected "+expected+" got "+current.action);
        }
        async Task<ChatBook.Turn> AskLocalGesture(string question,string expected,bool transcriptOnly=false) {
            int calls=SyntheticCalls;
            chatBook.Ask(question,LiveMode);
            await SubmitPrompt(question);
            var turn=chatBook.Items[chatBook.Items.Count-1];
            Expect(!chatBook.Pending && !busy && calls==SyntheticCalls && turn.Question==question &&
                !String.IsNullOrEmpty(turn.Answer) && current.action==expected &&
                (transcriptOnly ? current.state=="idle" && String.IsNullOrEmpty(current.text) &&
                    audioSource==null && output==null && cueFrame==null : current.text==turn.Answer),
                "Local gesture or capability failed for "+question+" expected="+expected+" actual="+current.action+
                " source="+turn.Source+" pending="+chatBook.Pending+" repeated="+CompanionGesture.Repeat(question));
            return turn;
        }
        async Task CheckProviderGestures() {
            // SubmitPrompt requires a scene. This flag deliberately does not
            // call PreparePreview, open a WebView, or attach a shell surface.
            Expect(!Scene,"Unexpected live desktop in gesture test");
            previewWall=true;
            try {
                Expect(String.Join(",",CompanionRoutine.Parse("先向左走，再向右走"))=="stroll-left,stroll-right" &&
                    String.Join(",",CompanionRoutine.Parse("红莉栖，先往右走两步然后向左走，接着挥挥手，最后鞠个躬。"))==
                        "stroll-right,stroll-left,wave,bow" &&
                    String.Join(",",CompanionRoutine.Parse("请先点头再摇头再点头"))=="nod,shake_head,nod" &&
                    CompanionRoutine.Parse("你能做什么动作？随便做一些动作").Length==3 &&
                    CompanionRoutine.Parse("把你能做的动作全部展示一遍").Length==49 &&
                    CompanionGesture.Request("走一下实时").action=="stroll","Missing requested choreography");
                foreach(string phrase in new[]{"先往左边走，然后再往右边走，好吗？","先向左走，后向右走",
                    "你先向左走，再向右走试一试","我想让你先向左走，再向右走"})
                    Expect(String.Join(",",CompanionRoutine.Parse(phrase))=="stroll-left,stroll-right","Missing route "+phrase);
                Expect(CompanionRoutine.Stop("红莉栖，停下！") && CompanionRoutine.Stop("先停一下") &&
                    !CompanionRoutine.Stop("他说停下") &&
                    String.Join(",",CompanionRoutine.Parse("你可以先点头，再挥手吗？"))=="nod,wave","Routine control");
                foreach(string phrase in new[]{"请举手","别先向左走，再向右走","你会先向左走再向右走吗","你能向左走和向右走吗？",
                    "如果冷就挥手再点头","先向左走，再帮我删掉软件","翻译“先挥手，再摇头”","点头，接着退出",
                    "先鞠躬然后讲讲重力","先摇头再换装","先摇头再抬手再点头再挥手再眨眼再鞠躬再叉腰"})
                    Expect(CompanionRoutine.Parse(phrase)==null,"Unrequested sequence for "+phrase);
                var blocked=await AskLocalGesture("先向左走，再向右走","none",transcriptOnly:true);
                Expect(blocked.Source=="未执行" && blocked.Routine==null && blocked.Answer.Contains("画面还没准备好"),
                    "No live renderer must not be reported as success");
                var app=await AskLocalGesture("帮我卸载一下 示例软件","nod");
                Expect(app.Source=="本机应用管理" && app.Answer.Contains("确认") &&
                    !app.Answer.Contains("已卸载"),"No execution on an app request in isolation");
                int priorCalls=SyntheticCalls;
                try {
                    soundEnabled=true;
                    voiceLocale="ja-JP";
                    foreach(string question in new[]{"你会说中文吗？","那就试试","给我说一下中文，试一下","你好"}) {
                        chatBook.Ask(question,LiveMode);
                        await SubmitPrompt(question);
                        Expect(!chatBook.Pending && !busy && conversation.LastRoute=="fixed" &&
                            voiceLocale=="ja-JP" && conversation.SpokenLanguage==(question=="你好"?"ja-JP":"zh-CN") &&
                            !String.IsNullOrWhiteSpace(conversation.SpeechZh) && !String.IsNullOrWhiteSpace(conversation.SpeechJa) &&
                            conversation.Phrase==(question=="你会说中文吗？"?"offline.intro":"greeting") &&
                            priorCalls==SyntheticCalls && audioSource==null && output==null,
                            "Wrong language or unexpected model/device access for "+question);
                    }
                } finally {soundEnabled=false;}
                await AskGesture("边叉腰边解释一下惯性","hands_on_hips","惯性就是物体保持原有运动状态的性质。");
                await AskGesture("眨眨眼，然后说说水为什么会结冰","wink","温度降低时，水分子会排列成晶体。");
                await AskGesture("不要叉腰，别做任何动作，只解释一下重力","none","地球会吸引它附近的物体。");
                await AskGesture("给我摇摇头，顺便解释一下重力","shake_head","重力会让松手的苹果落向地面。");
                // No action words in the request and a neutral model mood.
                // The provider's cheer must survive decoding on its own.
                await AskGesture("我今天终于把实验做成了！","cheer","实验成功了，值得庆祝。");
                var guide=await AskLocalGesture("动作列表","none",transcriptOnly:true);
                Expect(guide.Source=="动作清单" && guide.Answer.Contains("转一圈") && !State.IsGesture(guide.Gesture),
                    "The full directory belongs only in the transcript");
                var menu=await AskLocalGesture("你能做哪些动作？","none");
                Expect(menu.Answer.Contains("叉腰") && menu.Answer.Contains("摇头") && menu.Answer.Contains("转") &&
                    !State.IsGesture(menu.Gesture),"Capability list unexpectedly selected one gesture");
                var capability=await AskLocalGesture("你会叉腰吗？","none");
                Expect(capability.Answer.Contains("叉腰") && capability.Gesture=="hands_on_hips",
                    "Specific capability must remember the example without playing it");
                foreach(string followup in new[]{"那你做一个看看","再来一次"}) {
                    var replay=await AskLocalGesture(followup,"hands_on_hips");
                    Expect(replay.Gesture=="hands_on_hips" && replay.Source=="本机动作",
                        "Local follow-up lost the selected example");
                }
                // Build the actual tray controls offscreen. No HWND is shown
                // and no action can contact the model or start an audio device.
                var all=CompanionGesture.ListActions();
                Expect(all.Length==49,"Expected 49 stage actions");
                using(var library=LibraryBranch("动作库")) {
                    FillActionLibrary(library);
                    foreach(string action in all) {
                        bool found=false;
                        foreach(ToolStripItem section in library.DropDownItems) {
                            var group=section as ToolStripMenuItem;
                            if(group==null || group.Text!=CompanionGesture.Group(action))continue;
                            foreach(ToolStripItem item in group.DropDownItems)
                                if(item.Text==CompanionGesture.Label(action) &&
                                    item.ToolTipText.Contains(CompanionGesture.JapaneseCommand(action)))found=true;
                        }
                        Expect(found,"Action omitted from tray "+action);
                    }
                }
                foreach(string action in all) {
                    var zh=await AskLocalGesture(CompanionGesture.Label(action),action);
                    var ja=await AskLocalGesture(CompanionGesture.JapaneseCommand(action),action);
                    Expect(zh.Gesture==action && zh.Source=="本机动作" && zh.Answer==ja.Answer &&
                        zh.Japanese==ja.Japanese && !String.IsNullOrWhiteSpace(ja.Japanese) &&
                        audioSource==null && output==null,"Local bilingual command "+action);
                }
                var query=await AskLocalGesture("你能比心吗？","none");
                Expect(query.Gesture=="heart" && query.Answer.Contains("比心"),"New ability query");
                await AskLocalGesture("那你做给我看","heart");
                await AskLocalGesture("もう一回","heart");
                await AskLocalGesture("停下","none");
                // This is an in-memory temporary thread, never the user's chat.
                string previous=conversation.ThreadId;
                var clear=await backend.Chat("clear");
                Expect(clear.ok && ApplySnapshot(clear.chat,"clear") && chatBook.Temporary &&
                    chatBook.Items.Count==0 && previous!=conversation.ThreadId,"Temporary thread did not reset");
                await AskGesture("再来一次","none","你想看哪个动作呢？");
            } finally { previewWall=false; }
        }
        async Task ColdLaunch(string step) {
            Expect(!Visible && Player==null && !started && optedIn==(step!="authorize") && !soundEnabled,"Initial test state");
            Player=new Stage(display,true);
            int before=SyntheticCalls;
            await StartLocal(0);
            Expect(!Visible && service && LocalAlive && backend.Port!=0 && backend.Memory==(step=="resume" || step=="offline") &&
                conversation.ThreadId==chatBook.ActiveId && chatBook.Stored && !chatBook.Temporary &&
                configuration!=null && configOwner==backend && SyntheticCalls==before,
                "Startup did not complete in isolation, fault "+serviceFault+", available "+service);
            if(step=="authorize") {
                Expect(!configuration.Usable && !conversation.CloudApproved && chatBook.Items.Count==0,
                    "Expected a fresh synthetic user");
                var target=new LocalAiStatus {provider="custom",base_url="https://desktop-fixture.invalid/v1",
                    input_usd_m="1",output_usd_m="2",max_output_tokens=512};
                var saved=await backend.AI("save","fixture-C","1","synthetic-"+Guid.NewGuid().ToString("N"),target:target);
                Expect(saved.ok && !saved.ai.enabled && saved.ai.Usable,"Save custom profile");
                SetCloudStatus(saved.ai);
                var panel=TestPreferences();
                PreferenceCommand("enable");
                await AwaitIdle(()=>!panel.Saving);
                Expect(panel.Confirming=="enable" && !panel.Agreed && SyntheticCalls==0,"Grant must be explicit");
                panel.ConsentToSyntheticTarget();
                PreferenceCommand("confirm");
                Expect(pendingOwner==backend || conversation.CloudApproved,"Grant did not lock routing");
                ClosePreferences();
                await AwaitIdle(()=>pendingOwner==null);
                Expect(configuration!=null && configuration.enabled && configuration.auto_resume &&
                    conversation.CloudApproved && !cloudVerified && LiveMode=="模型已启用" && SyntheticCalls==0,
                    "Closing settings lost the newly approved grant");
                await AskFixture("蓝莓实验的简称定为小蓝。");
                Expect(SyntheticCalls==1,"One outgoing turn expected");
            } else if(step=="blocked") {
                Expect(configuration.enabled && configuration.auto_resume && conversation.CloudApproved &&
                    chatBook.Items.Count==1 && chatBook.Items[0].Question.Contains("小蓝") &&
                    memoryButton.Text.Contains("停") && Directory.Exists(database) && optedIn,
                    "Unavailable optional memory must not block a saved grant or encrypted chat");
            } else if(step=="resume") {
                Expect(before==1 && chatBook.Items.Count==1 && chatBook.Items[0].Question.Contains("小蓝") &&
                    configuration.enabled && configuration.auto_resume && !configuration.verified &&
                    liveProvider=="custom" && conversation.CloudApproved && conversation.ApprovedProvider=="custom",
                    "Custom model and active thread should resume before opening settings");
                await AskFixture("刚刚说的简称是什么？");
                Expect(SyntheticCalls==2,"Exactly one follow-up after restart");
                var events=await backend.Review("events","",0);
                Expect(events.ok && events.items.Length==2,"Isolated SQLite and thread storage should coexist");
                var wanted=conversation.ThreadId;
                var temporary=await backend.Chat("temporary");
                Expect(temporary.ok && ApplySnapshot(temporary.chat,"temporary") && chatBook.Temporary,"Temporary + memory");
                await conversation.SendAsync("你好",CancellationToken.None);
                await CheckProviderGestures();
                events=await backend.Review("events","",0);
                Expect(events.ok && events.items.Length==2 && conversation.LastHistory=="temporary",
                    "A temporary turn must not enter long-term memory");
                var restored=await backend.Chat("select",wanted);
                Expect(restored.ok && ApplySnapshot(restored.chat,"select") && chatBook.Items.Count==2 &&
                    !chatBook.Temporary,"Return to the original saved context");
                await conversation.SendAsync("模拟网络断开。",CancellationToken.None);
                Expect(conversation.LastSource=="mock" && conversation.LastFallback=="network" &&
                    conversation.LastHistory=="skipped","Network failure must be explicit and unrecorded");
                RefreshCloudStatus();
                await AwaitIdle(()=>configuration==null || !configuration.enabled);
                Expect(service && configuration!=null && configuration.auto_resume && !conversation.CloudApproved &&
                    LiveMode=="恢复受限","Failed connection must keep its saved grant");
                TestPreferences();
                PreferenceCommand("resume-model");
                Expect(pendingOwner==backend || conversation.CloudApproved,"Recovery did not lock routing");
                ClosePreferences();
                await AwaitIdle(()=>pendingOwner==null);
                Expect(configuration!=null && configuration.enabled && conversation.CloudApproved && SyntheticCalls==2+GestureCalls,
                    "Restore model without credential re-entry or a probe");
                var fresh=await backend.Chat("new");
                Expect(fresh.ok && ApplySnapshot(fresh.chat,"new") && chatBook.Items.Count==0,"New conversation");
                await AskFixture("从头开始测试。");
                Expect(SyntheticCalls==3+GestureCalls,"Extra requests while switching");
                TestPreferences();
                PreferenceCommand("disable");
                ClosePreferences();
                await AwaitIdle(()=>pendingOwner==null);
                Expect(configuration!=null && !configuration.enabled && !configuration.auto_resume &&
                    !conversation.CloudApproved,"Disable must revoke even with immediate window close");
            } else if(step=="offline") {
                Expect(before==3+GestureCalls && configuration.Usable && !configuration.enabled && !configuration.auto_resume &&
                    !conversation.CloudApproved && liveProvider=="mock" && chatBook.Threads.Length==2 &&
                    chatBook.Items.Count==1 && chatBook.Items[0].Question=="从头开始测试。" &&
                    ConnectionReason.Contains("离线"),"Explicit offline mode and latest chat must survive restart");
            } else throw new InvalidOperationException("Unknown test phase");
            Expect(!Visible && !soundEnabled && surface==null && access==null,"Host isolation");
        }
        [STAThread] static int Main(string[] args) {
            if(args.Length!=1 || !Path.GetFileName(Program.Root).StartsWith("amadeus-cold-") ||
                Program.Root!=Environment.CurrentDirectory || !File.Exists(Path.Combine(Program.Root,"fixture-only")) ||
                !File.Exists(Path.Combine(Program.Root,@"integration\service.py")))return 2;
            Program.Args=new string[0];
            Console.OutputEncoding=System.Text.Encoding.UTF8;
            Program.Native=Program.Local=Program.Verify=true;
            typeof(Program).GetProperty("Data",BindingFlags.Static|BindingFlags.NonPublic)
                .SetValue(null,Path.Combine(Program.Home,"test-data"),null);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try {
                using(var control=new ControlWindow()) {
                    var check=control.ColdLaunch(args[0]);
                    while(!check.IsCompleted){Application.DoEvents();Thread.Sleep(4);}
                    check.GetAwaiter().GetResult();
                }
                return 0;
            } catch(Exception ex) {
                Console.Error.WriteLine(ex.GetType().Name+" "+(ex is InvalidOperationException?ex.Message:"")+
                    Environment.NewLine+ex.StackTrace);
                return 1;
            }
        }
    }
}
