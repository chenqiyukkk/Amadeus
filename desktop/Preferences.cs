using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class LocalAiStatus
    {
        public sealed class Profile {
            public string id {get;set;}
            public string provider {get;set;}
            public string model {get;set;}
            public string base_url {get;set;}
            public string budget_usd {get;set;}
            public string input_usd_m {get;set;}
            public string output_usd_m {get;set;}
            public int max_output_tokens {get;set;}
            public bool has_key {get;set;}
            public bool auto_resume {get;set;}
            public bool speech_authorized {get;set;}
            internal bool Matches(LocalAiStatus a) {
                return a!=null && id==a.profile_id && provider==a.provider && model==a.model &&
                    base_url==a.base_url && max_output_tokens==a.max_output_tokens && budget_usd==a.budget_usd &&
                    input_usd_m==a.input_usd_m && output_usd_m==a.output_usd_m && has_key==a.has_key &&
                    auto_resume==a.auto_resume && speech_authorized==a.speech_authorized;
            }
        }
        public Profile[] profiles {get;set;}
        public string profile_id {get;set;}
        public bool auto_resume {get;set;}
        public bool speech_authorized {get;set;}
        internal static bool ValidId(string id) {
            Guid value;
            return id!=null && Guid.TryParseExact(id,"N",out value) && value.ToString("N")==id;
        }
        internal Profile FindProfile(string id) {
            return profiles==null || !ValidId(id)?null:Array.Find(profiles,p=>p!=null && p.id==id);
        }
        internal bool ValidProfiles() {
            if(profiles==null || profiles.Length>16)return false;
            var ids=new System.Collections.Generic.HashSet<string>();
            foreach(var p in profiles)
                if(p==null || !ValidId(p.id) || !ids.Add(p.id) || String.IsNullOrEmpty(p.model) ||
                    String.IsNullOrEmpty(p.base_url) || (!p.has_key && p.provider!="local") ||
                    (p.speech_authorized && (!p.auto_resume || p.provider!="minimax")) ||
                    !Array.Exists(providers,v=>v!=null && v.id==p.provider))return false;
            var current=FindProfile(profile_id);
            return saved?current!=null && current.Matches(this):
                profile_id==null && !auto_resume && !speech_authorized && !has_key;
        }
        public sealed class Preset {
            public string id {get;set;}
            public string label {get;set;}
            public string protocol {get;set;}
            public string model {get;set;}
            public string base_url {get;set;}
            public string input_usd_m {get;set;}
            public string output_usd_m {get;set;}
            public int tokens {get;set;}
            public override string ToString(){return label;}
        }
        public sealed class Estimate {
            public string remaining_usd {get;set;}
            public string test_hold_usd {get;set;}
            public bool stopped {get;set;}
            public string window {get;set;}
        }
        public int version {get;set;}
        public string provider {get;set;}
        public Preset[] providers {get;set;}
        public string base_url {get;set;}
        public string input_usd_m {get;set;}
        public string output_usd_m {get;set;}
        public bool saved {get;set;}
        internal Preset Selected {
            get{return providers==null?null:Array.Find(providers,p=>p!=null && p.id==provider);}
        }
        internal bool Usable {get{return saved && (has_key || provider=="local");}}
        public string model {get;set;}
        public string[] models {get;set;}
        public string budget_usd {get;set;}
        public int max_output_tokens {get;set;}
        public string mode {get;set;}
        public string activity {get;set;}
        public bool enabled {get;set;}
        public bool speech_enabled {get;set;}
        public bool verified {get;set;}
        public bool has_key {get;set;}
        public bool credits_confirmed {get;set;}
        public string reason {get;set;}
        public string test {get;set;}
        public string test_error {get;set;}
        public string approval {get;set;}
        public Estimate budget {get;set;}
    }

    internal sealed partial class ControlWindow
    {
        DesktopSettings preferences;
        bool cloudVerified;
        string welcomeMarker {get{return Path.Combine(Program.Data,"welcome-v1");}}
        LocalAiStatus configuration;
        string ActiveModelName {
            get{return configuration!=null && configuration.Selected!=null?configuration.Selected.label:"外接模型";}
        }
        LocalService configOwner, pendingOwner;
        int configRevision;
        static string Money(string raw) {
            decimal n;
            return Decimal.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)?
                n.ToString("0.00#######",CultureInfo.InvariantCulture):"—";
        }
        void SetCloudStatus(LocalAiStatus status,bool justApproved=false,bool requestedSpeech=false,bool restore=false) {
            if(status==null || !Conversation.IsModelSource(status.provider) || status.version!=1 || status.budget==null ||
                status.Selected==null || !status.ValidProfiles() || String.IsNullOrEmpty(status.base_url) ||
                status.models==null || String.IsNullOrEmpty(status.model) || Array.IndexOf(status.models,status.model)<0 ||
                status.max_output_tokens<96 || status.max_output_tokens>8192 ||
                Money(status.budget_usd)=="—" || Money(status.budget.remaining_usd)=="—" ||
                Money(status.budget.test_hold_usd)=="—" ||
                (status.approval!=null && (status.approval.Length!=32 || status.enabled || !status.Usable)) ||
                // A status reply cannot itself authorize a new child or grant.
                (status.enabled && !restore && (!justApproved && (configOwner!=backend || !conversation.CloudApproved) ||
                    configuration==null || configuration.provider!=status.provider || configuration.model!=status.model ||
                    configuration.base_url!=status.base_url || configuration.profile_id!=status.profile_id)) ||
                (status.enabled && (!status.Usable || !status.auto_resume || !status.credits_confirmed ||
                    status.speech_authorized!=status.speech_enabled || status.activity!="active" ||
                    status.mode!=(status.verified?"verified":"configured"))) ||
                (status.speech_enabled && (!status.enabled || status.provider!="minimax" ||
                    (!restore && (justApproved?!requestedSpeech:!conversation.SpeechApproved)))) ||
                (justApproved && requestedSpeech!=status.speech_enabled) ||
                (!status.enabled && status.mode!="offline" && status.mode!="paused"))throw new InvalidDataException();
            configuration=status;
            configOwner=backend;
            conversation.CloudApproved=status.enabled;
            conversation.ApprovedProvider=status.provider;
            conversation.SpeechApproved=status.speech_enabled;
            ApplyVoiceStatus(justApproved,restore);
            cloudVerified=status.enabled && status.verified;
            liveProvider=status.enabled?status.provider:"mock";
        }
        void ConfigLost(LocalService owner) {
            if(owner==null || owner!=backend || closed)return;
            // A failed round trip gives no proof that a pending grant was
            // revoked. Stop only this owned child before accepting more text.
            configuration=null;configOwner=null;cloudVerified=false;
            conversation.CloudApproved=false;
            StopService();LostService();SyncInteraction();
        }
        async void RefreshCloudStatus() {
            var owner=backend;
            int version=configRevision;
            if(owner==null || !service || Program.NativeTest || (preferences!=null && preferences.Saving))return;
            try {
                var reply=await owner.AI("status");
                if(owner!=backend || version!=configRevision || closed)return;
                if(!reply.ok)throw new InvalidDataException();
                SetCloudStatus(reply.ai);SyncInteraction();
                if(preferences!=null && preferences.Confirming=="" && !preferences.EditingTarget)PresentConfig(preferences);
            } catch(Exception) {
                if(owner!=backend || closed || version!=configRevision)return;
                ConfigLost(owner);
                if(preferences!=null) {
                    preferences.ClearApproval();preferences.Warning=true;
                    preferences.Feedback="无法核实联网状态，已断开本机服务。";PresentConfig(preferences);
                }
            }
        }
        void PresentConfig(DesktopSettings p) {
            p.Ambient=ambientEnabled;
            p.AmbientPace=ambientSchedule.Pace;
            p.Classic=classicOutfit;p.Stroll=!stayPut;
            p.ActorPosition=actorPosition;p.ActorPercent=actorPercent;p.PlainBackdrop=plainBackdrop;
            p.ChatStatus=service && LocalAlive?chatBook.StorageLabel:"服务未连接";
            p.Mode=LiveMode;
            p.MiniSpeechAllowed=conversation.SpeechApproved && configuration!=null &&
                configuration.speech_enabled && backend==configOwner && service;
            p.Voice=!soundEnabled?"静音":useMiniVoice?"MiniMax":!useGsv?"Windows":voiceLocale=="ja-JP"?"日语":"普通话";
            p.VoiceVolume=LocalJapaneseAudio.Volume;
            p.VoiceAsides=ambientVoiceEnabled;
            p.Invite=allowInvite;p.Memory=optedIn;p.Paused=manual;p.Orbit=OrbitEnabled;
            p.MemoryPaused=p.Memory && (inhibitMemory || !service || !LocalAlive || !backend.Memory);

            p.ScreenText=(Program.Experience?"3200 × 2000":selected.Bounds.Width+" × "+selected.Bounds.Height);
            p.Actor=(actorPosition=="left"?"靠左":actorPosition=="right"?"靠右":"居中")+"  ·  "+actorPercent+"%";
            var ai=service && LocalAlive && configOwner==backend?configuration:null;
            p.BindTarget(ai);
            if(!p.Dirty)p.Limit=ai==null?"0.02":Money(ai.budget_usd);
            p.EnabledCloud=ai!=null && ai.enabled;
            p.Saved=ai!=null && ai.Usable;
            p.Ready=ai!=null || Program.NativeTest;
            p.StorageFault=ai!=null && ai.reason=="storage_error";
            p.Budget="$"+p.Limit+"   ·   "+p.OutputTokens+" tokens";
            p.Charge=ai==null?"—":Money(ai.budget.test_hold_usd);
            p.Remaining=ai==null || p.Dirty?"—":Money(ai.budget.remaining_usd);
            p.Build();
        }
        static Rectangle SettingsBox(Rectangle work,float ratio,Func<Rectangle,bool> free,Rectangle actor=default(Rectangle)) {
            var area=DesktopChrome.Interior(work,ratio);
            float s=Math.Min(ratio,Math.Min((area.Width-20)/(float)DesktopSettings.WidthUnits,(area.Height-16)/(float)DesktopSettings.HeightUnits));
            float start=s;
            for(int pass=0;pass<2;pass++)
            for(int i=0;i<4;i++) {
                s=start*(float)Math.Pow(.94,i);
                if(s<Math.Max(.8f,ratio*.72f))break;
                int w=(int)Math.Round(s*DesktopSettings.WidthUnits),h=(int)Math.Round(s*DesktopSettings.HeightUnits);
                foreach(double x in new[]{.96,.04,.75,.25,.5})
                    foreach(double y in new[]{.5,.12,.88}) {
                        var r=new Rectangle(area.Left+(int)((area.Width-w)*x),area.Top+(int)((area.Height-h)*y),w,h);
                        if(pass==0 && !actor.IsEmpty && Rectangle.Inflate(actor,(int)(ratio*22),0).IntersectsWith(r))continue;
                        if(area.Contains(r)&&free(r))return r;
                    }
            }
            return Rectangle.Empty;
        }
        void ClosePreferences() {
            if(preferences==null)return;
            var old=preferences;preferences=null;explicitPreferences=false;
            // Closing after an explicit "enable and remember" must not queue
            // ai.disable behind that same grant. A test is still cancellable.
            bool revoke=old.Operation=="test" || old.TestRunning;
            old.Dispose();
            if(revoke)RevokePending(null);
        }
        void ShowPreferences(bool onboarding=false) {
            if(closed || switching || !started || !chromeVisible || covered || (Program.NativeTest&&!Program.Experience))return;
            if(preferences!=null){if(!onboarding)ClosePreferences();return;}
            SuspendTheme();
            if(AwaitNativeIcons(onboarding))return;
            var box=SettingsBox(chromeWork,chromeScale,r=>Program.Experience||desktopVisibility.Free(r),nativeActor);
            if(box.IsEmpty) {
                if(!onboarding && !Program.NativeTest)access.Notice("桌面空间不足。请从托盘使用设置，原图标不会移动。");
                return;
            }
            if(nativeChat!=null)nativeChat.Park();
            if(invite!=null)invite.Hide();
            if(foldedEntry!=null)foldedEntry.Place(Rectangle.Empty,"");
            if(shortcuts!=null)shortcuts.Update(chromeWork,nativeActor,chromeScale,false,r=>false);
            var p=preferences=new DesktopSettings(box,PreferenceCommand);
            p.Tag=presentation;
            p.Welcome=onboarding;

            PresentConfig(p);
            p.Show();
            if(!onboarding && !Program.NativeTest)RunConfig(p,"status");
        }
        void CompleteWelcome() {
            if(!Program.NativeTest)try {
                Directory.CreateDirectory(Program.Data);
                if(!File.Exists(welcomeMarker))using(File.Open(welcomeMarker,FileMode.CreateNew,FileAccess.Write)){}
            } catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void PreferenceCommand(string id) {
            var p=preferences;
            if(p==null || p.IsDisposed || closed)return;
            if(id=="close" || id=="skip" || id=="done") {
                if(p.Welcome)CompleteWelcome();
                ClosePreferences();return;
            }
            if(id=="abort" && p.TestRunning){RevokePending(p);return;}
            if(p.Saving)return;
            if(id=="outfit-lab" || id=="outfit-classic") {
                WearClassic(id=="outfit-classic");PresentConfig(p);return;
            }
            if(id=="stroll") {
                stayPut=!stayPut;
                if(stayPut && Player!=null && routineOwner==null)Player.StopStroll();
                SaveCompanion();PresentConfig(p);return;
            }
            if(id=="ambient") {
                ambientEnabled=!ambientEnabled;
                if(!ambientEnabled){DismissAmbient();StopPassiveCue();}
                if(!ambientEnabled && Player!=null && routineOwner==null)Player.StopStroll();
                SaveCompanion();
                PresentConfig(p);return;
            }
            if(id=="pace-0" || id=="pace-1" || id=="pace-2") {
                ambientSchedule.Pace=id[5]-'0';
                if(ambientSchedule.Pace==0 && Player!=null && routineOwner==null)Player.StopStroll();
                SaveCompanion();PresentConfig(p);return;
            }
            if(id=="backdrop"){ChangeBackdrop();PresentConfig(p);return;}
            p.Warning=false;
            if(id=="later"){
                CompleteWelcome();p.Welcome=false;p.Page=0;PresentConfig(p);
                if(!Program.NativeTest)RunConfig(p,"status");return;
            }
            if(id=="cancel"){p.ClearApproval();p.Feedback="";PresentConfig(p);return;}
            if(id=="retry"){RetryConfig(p);return;}
            if(id=="resume-model") {
                if(Program.NativeTest || p.Dirty || p.KeyBox.TextLength!=0 || configuration==null ||
                    configuration.enabled || !configuration.auto_resume || configOwner!=backend)return;
                var saved=configuration.FindProfile(configuration.profile_id);
                if(saved!=null && saved.auto_resume)RunConfig(p,"select",profile:saved);
                return;
            }
            if(id=="discard-model") {
                p.Erase();p.Dirty=false;p.Feedback="";PresentConfig(p);return;
            }
            if(id.StartsWith("select-")) {
                if(!p.ChoosingProfile || p.Dirty || p.KeyBox.TextLength!=0 || Program.NativeTest ||
                    configuration==null || configOwner!=backend)return;
                var pick=configuration.FindProfile(id.Substring(7));
                if(pick==null || pick.id==configuration.profile_id)return;
                RunConfig(p,"select",profile:pick);return;
            }
            if(id=="model" || id=="add-model" || id=="target-apply" || id=="target-cancel" ||
                id.StartsWith("provider-") || id.StartsWith("profiles")) {
                p.EditTarget(id);return;
            }
            if(id=="test" || id=="delete" || id=="enable") {
                if(p.Dirty || !p.CanUseSaved(id) || Program.NativeTest)return;
                // Refresh both the estimate and the short-lived ticket before
                // presenting the two independent, initially empty choices.
                RunConfig(p,"status",id);return;
            }
            if(id=="confirm" || id=="save" || id=="disable") {
                if(Program.NativeTest){p.Feedback="隔离测试不写入凭据、不联网。";p.Invalidate();return;}
                string op=id=="confirm"?p.Confirming:id;
                string approval=null;
                bool speechRequested=id=="confirm" && p.IncludeSpeech;
                if(id=="confirm") {
                    bool paid=op=="test" || op=="enable";
                    if(!paid && op!="delete")return;
                    if(paid && !p.Agreed)return;
                    var reviewed=p.ApprovalFor;
                    p.ClearApproval();
                    if(reviewed==null || reviewed!=configuration || configOwner!=backend || !p.CanUseSaved(op) ||
                        (paid && (reviewed.approval==null || !p.SameTarget(reviewed) || Money(reviewed.budget_usd)!=p.Limit))) {
                        p.Warning=true;p.Feedback="设置已变化，请重新核对后确认。";PresentConfig(p);return;
                    }
                    if(paid)approval=reviewed.approval;
                }
                if(op=="save" && p.KeyBox.TextLength>0 && String.IsNullOrWhiteSpace(p.KeyBox.Text)) {
                    p.Warning=true;p.Feedback="密钥不能只含空格。";p.Invalidate();return;
                }
                RunConfig(p,op,approval:approval,requestedSpeech:speechRequested);return;
            }
            if(Program.NativeTest)return;
#if AMADEUS_PORTABLE
            if(id=="voice-install"){InstallPortableVoice();return;}
#endif
            if(id=="voice-asides"){
                ChangeVoiceOptions(LocalJapaneseAudio.Volume,!ambientVoiceEnabled);
                PresentConfig(p);return;
            }
            const string volumePrefix="voice-volume-";
            if(id.StartsWith(volumePrefix,StringComparison.Ordinal)){
                int level;
                if(Int32.TryParse(id.Substring(volumePrefix.Length),out level))
                    ChangeVoiceOptions(level,ambientVoiceEnabled);
                PresentConfig(p);return;
            }
            if(id=="mini-voice" && p.MiniSpeechAllowed) {
                SelectVoice("zh-CN",true,true);
                PresentConfig(p);return;
            }
            if(id=="silent"||id=="ja"||id=="zh") {
                SelectVoice(id=="ja"?"ja-JP":id=="zh"?"zh-CN":"",id!="silent");
                PresentConfig(p);return;
            }
            if(id=="invite"){ToggleActorInput();PresentConfig(p);return;}
            if(id=="align-left" || id=="align-center" || id=="align-right"){
                SetComposition(actorPercent,id.Substring(6));PresentConfig(p);return;
            }
            if(id=="size-58" || id=="size-72" || id=="size-80"){
                SetComposition(Int32.Parse(id.Substring(5),CultureInfo.InvariantCulture),actorPosition);PresentConfig(p);return;
            }
            if(id=="center"){SetComposition(72,"center");PresentConfig(p);return;}
            ClosePreferences();
            switch(id) {
                case "exit":BeginInvoke((Action)Close);break;

                case "pause":ToggleScenePause();break;
                case "history":BeginInvoke((Action)ShowHistory);break;
                case "review":BeginInvoke((Action)(async ()=>await Browse()));break;
                case "memory":case "layout":case "screens":
                    BeginInvoke((Action)(()=>OpenQuickPanel(id)));break;
            }
        }
        async void RetryConfig(DesktopSettings p) {
            if(Program.NativeTest || switching || busy || pendingOwner!=null)return;
            if(!LocalAlive || !service || p.StorageFault) {
                p.Saving=true;p.Operation="status";p.Feedback="正在重新连接本机服务…";p.Build();
                await Reconnect(null);
                if(closed || preferences!=p)return;
                p.Saving=false;p.Operation="";
            }
            RunConfig(p,"status");
        }
        async void RevokePending(DesktopSettings p) {
            var owner=pendingOwner;
            if(owner==null || owner!=backend || closed || Program.NativeTest)return;
            int version=++configRevision;
            // Queue cancellation behind the in-flight probe on the same pipe.
            // Do not route any question to this service until it acknowledges.
            service=false;conversation.CloudApproved=false;cloudVerified=false;
            configuration=null;configOwner=null;liveProvider=null;
            if(p!=null) {
                p.Saving=true;p.Operation="cancel_test";p.TestRunning=false;
                p.Feedback="正在停止测试…";p.Build();
            }
            try {
                var result=await owner.AI("cancel_test");
                if(closed || backend!=owner || configRevision!=version)return;
                if(!result.ok || result.ai==null || result.ai.enabled || result.ai.test=="running")
                    throw new InvalidDataException();
                SetCloudStatus(result.ai);service=true;SyncInteraction();
                if(p!=null && p==preferences)p.Feedback="已停止测试。已发出的请求仍可能计费。";
            } catch(Exception) {
                if(version==configRevision)ConfigLost(owner);
            } finally {
                if(version==configRevision) {
                    pendingOwner=null;
                    if(!closed)SyncInteraction();
                    if(p!=null && p==preferences && !closed) {
                        if(!service){p.Warning=true;p.Feedback="无法确认停止，已断开本机服务。";}
                        p.Saving=false;p.Operation="";PresentConfig(p);
                    } else if(!closed && preferences!=null && !preferences.IsDisposed) {
                        preferences.Feedback="";PresentConfig(preferences);
                    }
                }
            }
        }
        static string ConfigError(string code) {
            switch(code) {
                case "storage_error":return "加密配置不可读，请检查权限或从备份恢复。";
                case "profile_limit":return "最多可保存 16 个模型，请先删除不用的模型。";
                case "profile_not_found":return "该模型已不存在，请重新打开设置。";
                case "invalid_key":return "密钥格式不正确，请修改后再保存。";
                case "new_key_required":return "服务或地址已更改，请填写此服务的密钥。";
                case "invalid_settings":return "请核对服务地址、模型 ID、单价及输出上限。";
                case "model_or_endpoint":return "未找到模型或接口，请检查地址和模型 ID。";
                case "provider_error":return "响应格式不符，请核对协议、模型和输出上限。";
                case "rate_limit":case "limit_unknown":return "服务限流，请检查额度或稍后再试。";
                case "budget_storage":case "budget_busy":case "budget_clock":return "预算记录暂不可用，请核对时间或关闭重复实例。";
                case "approval_required":case "stale_approval":return "确认已失效，请重新核对两项授权。";
                case "budget":return "本次剩余预算不足，请检查限额。";
                case "key_unavailable":return "请先保存有效密钥。";
                case "paused":case "busy":return "本机服务暂停或正在忙，请稍后重试。";
                case "authentication":case "access_denied":return "密钥验证失败或没有访问权限。";
                case "quota":case "spend_limit":return "账户额度不足或已到达费用限制。";
                case "network":case "timeout":return "无法连接云端或请求超时，仍为离线。";
                default:return "操作未完成，请检查本机配置或预算。";
            }
        }
        async void RunConfig(DesktopSettings p,string op,string review=null,string approval=null,bool requestedSpeech=false,
                             LocalAiStatus.Profile profile=null) {
            if(p!=preferences || p.Saving || closed || Program.NativeTest)return;
            if(pendingOwner!=null || historyBusy){
                p.Warning=false;p.Feedback="正在处理上一次操作…";PresentConfig(p);return;
            }
            var owner=backend;
            if(!LocalAlive || !service || switching || (busy && op!="disable" && op!="status")) {
                p.Warning=true;p.Feedback=busy?"请在当前回复结束后再试。":"本机服务尚未就绪，请重新连接。";
                PresentConfig(p);return;
            }
            int version=++configRevision, keyRevision=p.KeyRevision;
            p.Saving=true;p.Operation=review==null?op:"review";p.TestRunning=op=="test";
            // A saved target can resume as soon as the child processes
            // "select". Closing settings must not let a question overtake
            // that reply while the chat header still shows the old target.
            if(op!="status") { pendingOwner=owner;SyncInteraction(); }
            p.Warning=false;
            p.Feedback=op=="status"?"正在读取本机配置…":op=="save"?"正在加密保存…":op=="select"?"正在切换模型…":
                op=="test"?"正在测试连接，已发出的请求可能计费…":op=="disable"?"正在停止联网…":
                op=="delete"?"正在删除本机密钥…":"正在确认本次服务授权…";
            p.Build();
            try {
                var reply=await (op=="save"?owner.AI(op,p.Model,p.Limit,p.KeyBox.Text,target:p.Target):
                    owner.AI(op,approval:approval,speech:requestedSpeech,profileId:profile==null?null:profile.id));
                for(int wait=0; ;wait++) {
                    if(closed || owner!=backend || version!=configRevision)return;
                    if(reply.ai==null || (reply.ok && op=="enable" && !reply.ai.enabled) ||
                        ((op=="disable" || op=="delete" || op=="test" || op=="save" && reply.ok) && reply.ai.enabled))
                        throw new InvalidDataException();
                    bool selected=op=="select" && reply.ok;
                    if(selected && (profile==null || !profile.Matches(reply.ai) ||
                        profile.auto_resume!=reply.ai.enabled))throw new InvalidDataException();
                    SetCloudStatus(reply.ai,reply.ok && op=="enable" && approval!=null,requestedSpeech,selected);
                    if(reply.ok && (selected || op=="save" || op=="enable" || op=="disable" || op=="delete"))
                        serviceFault=null;
                    SyncInteraction();
                    if(preferences!=p)return;
                    if(op=="select" && profile!=null && profile.id==reply.ai.profile_id) {
                        p.ChoosingProfile=false;p.Erase();
                    }
                    if(!reply.ok){p.Warning=true;p.Feedback=ConfigError(reply.error);return;}
                    var ai=configuration;
                    if(op=="save" || op=="delete")p.Dirty=false;
                    // A status, failed save or delayed reply must never clear a
                    // user edit made after this particular save was submitted.
                    if(op=="save" && p.KeyRevision==keyRevision)p.Erase();
                    if(ai.test!="running")break;
                    pendingOwner=owner;SyncInteraction();p.TestRunning=true;p.Operation="test";
                    if(wait>=50){RevokePending(p);return;}
                    if(wait==0){p.Feedback="正在测试连接，已发出的请求可能计费…";p.Build();}
                    await Task.Delay(500);
                    if(owner!=backend || p!=preferences || closed || version!=configRevision)return;
                    reply=await owner.AI("status");
                }
                var status=configuration;
                if(review!=null) {
                    bool erase=review=="delete";
                    decimal hold,remaining;
                    bool insufficient=review=="test" &&
                        Decimal.TryParse(status.budget.test_hold_usd,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out hold) &&
                        Decimal.TryParse(status.budget.remaining_usd,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out remaining) &&
                        hold>remaining;
                    if(p.KeyBox.TextLength!=0 || p.KeyRevision!=keyRevision ||
                        (erase ? !status.Usable && status.reason!="storage_error" : status.approval==null || insufficient)) {
                        p.Warning=true;
                        p.Feedback=status.budget.stopped || insufficient?ConfigError("budget"):
                            p.KeyBox.TextLength!=0?"请先保存当前密钥。":"配置已变化，请检查状态后重试。";
                        return;
                    }
                    p.ApprovalFor=status;p.Confirming=review;p.Feedback="";return;
                }
                p.Warning=status.reason=="storage_error" || (op=="test" && status.test!="passed");
                p.Feedback=status.reason=="storage_error"?ConfigError(status.reason):
                    op=="select"?(status.enabled?"已切换并启用，下一条对话将使用该模型。":"已选中，点「启用模型」授权使用。"):
                    op=="save"?"已加密保存。点「启用模型」确认后，重启将自动恢复。":op=="delete"?"已删除，当前为离线模式。":
                    op=="disable"?"已切回离线，下次启动保持离线。":op=="enable"?(status.speech_enabled?
                        "已启用 MiniMax 与普通话朗读。":"已启用，下一条普通提问将使用该模型。"):
                    op=="test"?(status.test=="passed"?"测试成功。正式对话仍需单独授权。":
                        status.test=="cancelled"?"测试已停止。":ConfigError(status.test_error)):
                    !status.Usable?"尚未配置模型。本机规则可用。":
                    status.budget.stopped?ConfigError("budget"):"";
            } catch(Exception) {
                if(version==configRevision && owner==backend && !closed) {
                    ConfigLost(owner);
                    if(p==preferences){p.Warning=true;p.Feedback="未能确认配置，已断开本机服务。";}
                }
            } finally {
                if(version==configRevision) {
                    pendingOwner=null;
                    SyncInteraction();
                    if(preferences!=null && preferences!=p && !closed && !preferences.IsDisposed) {
                        preferences.Feedback="";PresentConfig(preferences);
                    }
                    if(p==preferences && !closed) {
                        if(backend!=owner && !p.Warning){p.Warning=true;p.Feedback="本机服务已切换，请重新核对配置。";}
                        p.Operation="";p.Saving=p.TestRunning=false;PresentConfig(p);
                    }
                }
            }
        }
    }
}
