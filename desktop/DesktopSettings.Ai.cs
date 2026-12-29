using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class DesktopSettings
    {
        // Keep model and endpoint edits completely separate from the masked key.
        // Catalog data comes only from the authenticated local service.
        internal LocalAiStatus Target = new LocalAiStatus();
        internal bool EditingTarget;
        internal bool ChoosingProfile;
        const int ProfilesPerPage=4;
        int profilePage;
        string selectedProfile;
        LocalAiStatus.Profile[] profiles=new LocalAiStatus.Profile[0];
        bool choosingService, storedKey, fromAdd, ChoosingBudget, activeVerified, budgetStopped;
        bool autoResume,activityPaused;
        string activeModel="",modelReason="";
        static readonly string[] limits={"0.01","0.02","0.05","0.10","0.25","0.50","1.00"};
        string budgetWindow="", savedProvider="", savedUrl="";
        LocalAiStatus.Preset[] catalog=new LocalAiStatus.Preset[0];
        LocalAiStatus.Preset editing;
        readonly List<TextBox> aiEdits=new List<TextBox>();
        TextBox addressField, modelField, inputField, outputField, tokenField;
        string draftUrl="", draftModel="", draftInput="", draftOutput="", draftTokens="";

        static string Protocol(string p) {
            switch(p) {
                case "responses":return "Responses";
                case "messages":return "Messages";
                case "gemini":return "generateContent";
                default:return "Chat Completions";
            }
        }
        string BudgetWindow {
            get{return budgetWindow=="24h"?"24 小时":budgetWindow=="30d"?"30 天":
                budgetWindow=="process"?"本次服务":"本机累计";}
        }
        bool ChangedEndpoint {
            get{return Target.provider!=savedProvider || Target.base_url!=savedUrl;}
        }
        bool HasKeyForTarget {
            get{return storedKey && !ChangedEndpoint || Array.Exists(profiles,p=>p.has_key &&
                p.provider==Target.provider && p.base_url==Target.base_url && p.model==Model);}
        }
        bool CanSave {
            get{return Ready && !StorageFault && !Saving && (!HasGrant || Dirty) &&
                (!Saved || Dirty || KeyBox.TextLength>0);}
        }
        // A provider failure, privacy pause or budget hold can stop this
        // process without revoking the saved approval. Only the authenticated
        // status decides whether recovery is available.
        bool HasGrant {get{return EnabledCloud || Saved && autoResume;}}
        bool ResumePending {get{return Saved && autoResume && !EnabledCloud;}}
        bool LedgerBlocked {get{return modelReason=="budget_busy" || modelReason=="budget_clock" ||
            modelReason=="budget_storage";}}
        string PauseDetail {
            get {
                if(modelReason=="budget_busy")return "预算记录正被占用。请关闭其他实例后重启程序。";
                if(modelReason=="budget_clock")return "预算记录时间异常。请核对本机时间后再试。";
                if(modelReason=="budget_storage")return "预算记录不可读，请检查本机数据目录的读写权限。";
                if(activityPaused)return "本机服务已暂停，恢复服务后可继续使用。";
                if(budgetStopped)return "请核对预算，额度恢复后可继续使用，无需重新授权。";
                switch(modelReason) {
                    case "authentication":case "access_denied":return "服务商未接受请求，请核对账户或访问权限。";
                    case "quota":case "spend_limit":return "服务商的账户额度不足，恢复额度后请重试。";
                    case "model_or_endpoint":return "服务商未找到模型或接口，请检查地址和模型 ID。";
                    case "network":case "timeout":return "上次连接未完成。网络恢复后点「恢复模型」即可。";
                    default:return "可直接恢复模型。下次启动时也会尝试自动恢复。";
                }
            }
        }
        bool ActiveOverview {
            get{return HasGrant && Saved && !Dirty && KeyBox.TextLength==0;}
        }
        bool ServiceNotice {
            get{return !Dirty && KeyBox.TextLength==0 && Confirming=="" && !EditingTarget &&
                !ChoosingBudget && !ChoosingProfile && (StorageFault ||
                    !Ready && (Mode=="服务中断" || Mode=="连接中"));}
        }
        string AiTitle {
            get{return ChoosingBudget?"选择预算限额":choosingService?"选择服务商":EditingTarget?"模型参数":
                ChoosingProfile?"已保存的模型":Confirming=="delete"?"删除模型":Confirming=="test"?"测试连接":
                Confirming=="enable"?"启用模型":"AI 模型";}
        }
        string AiSubtitle {
            get {
                if(ChoosingBudget)return "选择本机费用上限，保存后生效。";
                if(choosingService)return "选择预设服务商，或根据接口协议接入自己的服务。";
                if(EditingTarget)return "完成后返回模型页，核对密钥再加密保存。";
                if(ChoosingProfile)return "切换只影响后续消息。已授权的模型会自动启用。";
                if(Confirming=="delete")return "删除后，若要再次使用，需要重新配置。";
                if(Confirming=="test")return "仅发送一次测试，之后仍需单独启用。";
                if(Confirming=="enable")return "确认一次，下次启动自动启用。切回离线可取消授权。";
                if(StorageFault)return "本机加密配置不可读，已停用模型编辑。";
                if(!Ready)return Saving?"正在读取本机配置…":"暂时无法读取模型配置，请重新连接本机服务。";
                if(Dirty || KeyBox.TextLength>0)return Saved?"有尚未保存的修改。保存后需要重新启用模型。":
                    "先加密保存，再启用模型。授权一次后即可自动恢复。";
                if(ResumePending)return "自动恢复授权已保留。切回离线可取消该模型的自动启用。";
                if(budgetStopped)return "本机预算不足，请核对限额和统计周期。";
                if(EnabledCloud)return "普通提问会交给此模型，问候和固定动作由本机处理。";
                return Saved?"已加密保存。点「启用模型」完成一次授权，之后自动恢复。":
                    "选择模型，保存配置后再启用。测试连接是可选步骤。";
            }
        }
        internal void BindTarget(LocalAiStatus state) {
            profiles=state==null || state.profiles==null?new LocalAiStatus.Profile[0]:state.profiles;
            selectedProfile=state==null?null:state.profile_id;
            activeModel=state==null?"":state.model;
            activeVerified=state!=null && state.verified;
            autoResume=state!=null && state.auto_resume;
            activityPaused=state!=null && (state.mode=="paused" || state.activity=="privacy" || state.activity=="paused");
            modelReason=state==null?"":state.reason;
            budgetStopped=state!=null && (state.budget.stopped || state.reason=="budget");
            profilePage=Math.Min(profilePage,Math.Max(0,(profiles.Length-1)/ProfilesPerPage));
            storedKey=state!=null && state.has_key;
            savedProvider=state==null?"openai":state.provider;
            savedUrl=state==null?"https://api.openai.com/v1":state.base_url;
            budgetWindow=state==null?"":state.budget.window;
            if(state!=null && state.providers!=null)catalog=state.providers;
            // Never re-associate a key draft with another endpoint when a
            // deferred status response or a service restart changes selection.
            if(!Dirty && KeyBox.TextLength>0 && !String.IsNullOrEmpty(Target.provider) &&
                (state==null || ChangedEndpoint)) {
                Dirty=true;Warning=true;
                Feedback="本机服务已变化，输入的密钥仍属于原地址。请核对后再保存。";
            }
            if(Dirty)return;
            Model=state==null?"gpt-6-luna":state.model;
            Provider=state==null?"OpenAI":state.Selected.label;
            OutputTokens=state==null?256:state.max_output_tokens;
            Target=new LocalAiStatus{provider=savedProvider,base_url=savedUrl,model=Model,
                input_usd_m=state==null?"":state.input_usd_m,output_usd_m=state==null?"":state.output_usd_m,
                max_output_tokens=OutputTokens};
        }
        internal bool SameTarget(LocalAiStatus a) {
            return a.provider==Target.provider && a.base_url==Target.base_url && a.model==Model &&
                a.max_output_tokens==OutputTokens && a.input_usd_m==Target.input_usd_m &&
                a.output_usd_m==Target.output_usd_m;
        }
        void ClearAi() {
            foreach(var field in aiEdits)field.Dispose();
            aiEdits.Clear();
            if(Page!=0 || Welcome)EditingTarget=choosingService=ChoosingProfile=ChoosingBudget=fromAdd=false;
        }
        TextBox Edit(string label,string value,int x,int y,int w,int max,bool locked=false) {
            var field=new TextBox{BorderStyle=BorderStyle.None,AutoSize=false,Text=value,
                ReadOnly=locked,MaxLength=max,Multiline=false,AllowDrop=false,AccessibleName=label,
                BackColor=KeyBox.BackColor,ForeColor=KeyBox.ForeColor,Font=Face(13),
                Bounds=R(x+10,y+9,w-20,22),TabStop=!locked};
            WatchFocus(field);Controls.Add(field);aiEdits.Add(field);
            return field;
        }
        void ReadEdits() {
            draftUrl=addressField.Text.Trim().TrimEnd('/');
            draftModel=modelField.Text.Trim();
            draftInput=inputField.Text.Trim();
            draftOutput=outputField.Text.Trim();
            draftTokens=tokenField.Text.Trim();
        }
        static bool PriceValid(string input) {
            decimal n;
            return Regex.IsMatch(input,@"^(?:0|[1-9][0-9]{0,4})(?:\.[0-9]{1,3})?$") &&
                Decimal.TryParse(input,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n) && n>0;
        }
        static bool IsStandard(string provider,string model) {
            return provider=="openai" && (model=="gpt-6-luna" || model=="gpt-5.6-luna");
        }
        void EditWarning(string message,TextBox field) {
            Warning=true;Feedback=message;
            // Preset validation can run while the picker owns the card and
            // the advanced fields have been disposed.
            if(field==null || field.IsDisposed){Build();return;}
            Invalidate();
            if(!Program.NativeTest){field.Focus();field.SelectAll();}
        }
        void PickLimit(string id) {
            if(Saving || Page!=0 || Welcome || EditingTarget || ChoosingProfile || Confirming!="")return;
            Feedback="";Warning=false;
            if(id=="budget")ChoosingBudget=true;
            else if(!ChoosingBudget)return;
            else {
                ChoosingBudget=false;
                int choice;
                if(id.StartsWith("limit-") && Int32.TryParse(id.Substring(6),out choice) &&
                    choice>=0 && choice<limits.Length && Limit!=limits[choice]) {
                    Limit=limits[choice];Dirty=true;Remaining="—";
                    Budget="$"+Limit+"   ·   "+OutputTokens+" tokens";
                    Feedback="预算已调整，点「加密保存」后生效。";
                }
            }
            Build();
            if(!ChoosingBudget)FocusButton("budget");
        }
        internal void EditTarget(string commandId) {
            if(Saving || Page!=0 || Welcome || Confirming!="")return;
            Feedback="";Warning=false;
            bool preset=false;
            if(commandId=="profiles" || commandId=="profiles-back" ||
                commandId=="profiles-prev" || commandId=="profiles-next") {
                if(commandId=="profiles") {
                    if(KeyBox.TextLength>0 || Dirty) {
                        Warning=true;Feedback="请先保存或清空已输入的密钥，再切换模型。";Invalidate();return;
                    }
                    ChoosingProfile=true;
                    profilePage=Math.Max(0,Array.FindIndex(profiles,p=>p.id==selectedProfile))/ProfilesPerPage;
                } else if(commandId=="profiles-back")ChoosingProfile=false;
                else if(commandId=="profiles-prev" && profilePage>0)profilePage--;
                else if(commandId=="profiles-next" && (profilePage+1)*ProfilesPerPage<profiles.Length)profilePage++;
                Build();return;
            }
            if(commandId=="model" || commandId=="add-model") {
                if(commandId=="add-model" && (KeyBox.TextLength>0 || Dirty)) {
                    Warning=true;Feedback="请先保存或清空已输入的密钥，再添加模型。";Invalidate();return;
                }
                editing=Array.Find(catalog,t=>t.id==Target.provider);
                if(editing==null){Warning=true;Feedback="请先连接本机设置服务。";Invalidate();return;}
                draftUrl=Target.base_url;draftModel=Model;
                draftInput=Target.input_usd_m;draftOutput=Target.output_usd_m;
                draftTokens=OutputTokens.ToString(CultureInfo.InvariantCulture);
                ChoosingProfile=false;EditingTarget=true;choosingService=fromAdd=commandId=="add-model";
            } else if(!EditingTarget)return;
            else if(commandId=="provider-picker") {
                ReadEdits();choosingService=true;fromAdd=false;
            } else if(commandId=="provider-back"){
                if(fromAdd)EditingTarget=false;
                fromAdd=choosingService=false;
            }
            else if(commandId.StartsWith("provider-")) {
                int i;
                if(!choosingService || !Int32.TryParse(commandId.Substring(9),out i) || i<0 || i>=catalog.Length)return;
                choosingService=false;
                if(fromAdd || editing.id!=catalog[i].id) {
                    editing=catalog[i];
                    draftUrl=editing.base_url;draftModel=editing.model;
                    bool local=editing.id=="local",standard=IsStandard(editing.id,draftModel);
                    draftInput=local?"0":standard?"":"1";
                    draftOutput=local?"0":standard?"":"5";
                    draftTokens=editing.tokens.ToString(CultureInfo.InvariantCulture);
                    if(editing.id=="minimax") {
                        draftInput=editing.input_usd_m??"";
                        draftOutput=editing.output_usd_m??"";
                        preset=true;
                    }
                }
                fromAdd=false;
            } else if(commandId=="target-cancel")EditingTarget=choosingService=fromAdd=false;
            // A complete preset follows exactly the same validation as a
            // manual edit. Saving and granting network access remain separate.
            if(preset || commandId=="target-apply") {
                if(!preset)ReadEdits();
                bool local=editing.id=="local";
                Uri uri;
                if(!Uri.TryCreate(draftUrl,UriKind.Absolute,out uri) || !String.IsNullOrEmpty(uri.UserInfo) ||
                    !String.IsNullOrEmpty(uri.Query) || !String.IsNullOrEmpty(uri.Fragment) ||
                    (uri.Scheme!="https" && (!local || uri.Scheme!="http")) ||
                    (local && !uri.IsLoopback) || draftUrl.EndsWith("/chat/completions") ||
                    draftUrl.EndsWith("/responses") || draftUrl.EndsWith("/messages")) {
                    EditWarning(local?"本机只接受回环地址，例如 http://127.0.0.1:11434/v1":
                        "填写 HTTPS 根地址，保留版本路径，去掉具体方法和参数。",addressField);return;
                }
                string pattern=editing.protocol=="gemini"?@"^[A-Za-z0-9][A-Za-z0-9._-]{0,159}$":
                    @"^[A-Za-z0-9][A-Za-z0-9_./:+@-]{0,159}$";
                if(!Regex.IsMatch(draftModel,pattern)) {
                    EditWarning("请输入服务商提供的模型 ID，最长 160 个字符。",modelField);return;
                }
                bool standard=IsStandard(editing.id,draftModel) && draftInput=="" && draftOutput=="";
                if(!local && !standard && (!PriceValid(draftInput) || !PriceValid(draftOutput))) {
                    EditWarning("请填写输入和输出估算单价，最多三位小数。",!PriceValid(draftInput)?inputField:outputField);return;
                }
                int cap;
                if(!Int32.TryParse(draftTokens,NumberStyles.None,CultureInfo.InvariantCulture,out cap) ||
                    cap<96 || cap>(standard?512:8192)) {
                    EditWarning(standard?"内置费率的输出上限可填 96 至 512。":"输出上限可填 96 至 8192。",tokenField);return;
                }
                if(Target.provider==editing.id && Target.base_url==draftUrl && Model==draftModel &&
                   OutputTokens==cap && Target.input_usd_m==draftInput && Target.output_usd_m==draftOutput) {
                    EditingTarget=choosingService=false;
                    Feedback=Saved && !Dirty?"参数未更改，已保留当前设置。":"核对密钥和预算后，点「加密保存」。";
                    Build();return;
                }
                if(Target.provider!=editing.id || Target.base_url!=draftUrl)Erase();
                Provider=editing.label;Model=draftModel;OutputTokens=cap;
                Target=new LocalAiStatus{provider=editing.id,base_url=draftUrl,model=draftModel,
                    max_output_tokens=cap,input_usd_m=draftInput,output_usd_m=draftOutput};
                Dirty=true;EditingTarget=choosingService=false;
                Budget="$"+Limit+"   ·   "+cap+" tokens";Remaining="—";
                bool exists=Array.Exists(profiles,p=>p.provider==Target.provider && p.base_url==Target.base_url && p.model==Model);
                Feedback=exists?"已存在这个模型。保存后会更新该项。":
                    ChangedEndpoint && !local?"输入新服务的密钥并保存，其他模型会保留。":"保存后会添加到模型列表。";
                if(preset && (ChangedEndpoint || !storedKey))
                    Feedback=exists?"此模型已保存，密钥留空可保留原值。":"粘贴 MiniMax API Key 后点「加密保存」。";
            }
            Build();
            if(preset && !Program.NativeTest && ContainsFocus && KeyBox.CanFocus)KeyBox.Focus();
        }

        void BuildEditor() {
            KeyBox.Visible=false;
            if(choosingService) {
                // Keep the picker inside the card so the desktop visibility
                // guard does not mistake a native popup for another app.
                int rows=Math.Max(1,(catalog.Length+1)/2);
                int step=Math.Min(41,287/rows);
                for(int i=0;i<catalog.Length;i++)
                    Add("provider-"+i,catalog[i].label,242+248*(i%2),101+step*(i/2),239,step-1,
                        !fromAdd && catalog[i].id==editing.id);
                Add("provider-back","返回",606,390,123,40);
                return;
            }
            bool fixedUrl=editing.base_url!="" && editing.id!="local" && editing.id!="qwen";
            bool local=editing.id=="local";
            Add("provider-picker",editing.label,348,102,380,44);
            addressField=Edit("API 根地址",draftUrl,350,157,376,384,fixedUrl);
            modelField=Edit("模型 ID",draftModel,350,208,376,160);
            inputField=Edit("每百万输入 token 的美元估价",draftInput,350,259,106,9,local);
            outputField=Edit("每百万输出 token 的美元估价",draftOutput,620,259,106,9,local);
            tokenField=Edit("最大输出 token",draftTokens,350,310,106,4);
            Add("target-cancel","取消",475,380,114,43);
            Add("target-apply","完成",597,380,131,43,true);
        }
        void PaintEdits(Graphics g) {
            foreach(var field in aiEdits)DrawField(g,field,Rectangle.Inflate(field.Bounds,P(10),P(9)));
        }
        string PaintEditor(Graphics g) {
            if(choosingService)return "本机模式支持 Ollama 和 LM Studio。自定义服务需要 HTTPS 根地址。";
            Line(g,"服务商",246,104,95,40,14,true);
            Line(g,addressField!=null && addressField.ReadOnly?"固定地址":"API 根地址",246,157,98,40,14,true);
            Line(g,"模型 ID",246,208,96,40,14,true);
            Line(g,"输入单价",246,259,96,40,14,true);
            Line(g,"输出单价",512,259,99,40,14,true);
            Line(g,"输出上限",246,310,96,40,14,true);
            Line(g,"tokens   ·   "+Protocol(editing.protocol),471,310,255,40,13,false,soft);
            PaintEdits(g);
            if(editing.id=="local")return "使用已加载的本机模型 ID。仅允许回环地址，LM Studio 常用端口为 1234。";
            if(editing.id=="minimax")return "MiniMax 国内站。切换模型时，请核对单价（美元 / 百万 token）。";
            if(editing.id=="qwen")return "填写百炼工作空间地址。单价为每百万 token 的美元估值。";
            if(editing.id=="openai")return "内置模型的单价可留空。其余按美元 / 百万 token 填写。";
            if(editing.id=="ark")return "填写方舟模型或接入点 ID。单价为美元 / 百万 token 估值。";
            return "单价仅用于本机估算（美元 / 百万 token）。请按账单调整。";
        }
        void BuildProfiles() {
            Add("profiles-back","返回",486,15,98,39);
            Add("add-model","添加模型",590,15,114,39,true,Ready && !StorageFault);
            for(int i=profilePage*ProfilesPerPage;i<Math.Min(profiles.Length,(profilePage+1)*ProfilesPerPage);i++) {
                var p=profiles[i];
                bool current=p.id==selectedProfile;
                Add("select-"+p.id,current?(EnabledCloud?"使用中":ResumePending?"已授权 · 暂停":"已选中"):p.auto_resume?"切换并启用":"选择",
                    603,112+69*(i%ProfilesPerPage),124,41,current,!current && Ready && !StorageFault);
                buttons[buttons.Count-1].AccessibleName=buttons[buttons.Count-1].Text+" "+p.model+" "+p.base_url;
            }
            if(profiles.Length>ProfilesPerPage) {
                Add("profiles-prev","上一页",515,387,101,39,false,profilePage>0);
                Add("profiles-next","下一页",625,387,101,39,false,(profilePage+1)*ProfilesPerPage<profiles.Length);
            }
        }
        string PaintProfiles(Graphics g) {
            if(profiles.Length==0) {
                Line(g,"还没有保存的模型",246,213,480,36,18,true,null,TextFormatFlags.HorizontalCenter);
                Line(g,"点右上方「添加模型」选择服务商。",246,254,480,26,14,false,soft,TextFormatFlags.HorizontalCenter);
            }
            for(int i=profilePage*ProfilesPerPage;i<Math.Min(profiles.Length,(profilePage+1)*ProfilesPerPage);i++) {
                var p=profiles[i];
                var provider=Array.Find(catalog,v=>v.id==p.provider);
                int y=105+69*(i%ProfilesPerPage);
                if(i%ProfilesPerPage!=0)Rule(g,y-9);
                Line(g,p.model,246,y,347,28,15,true,p.id==selectedProfile?blue:ink);
                Line(g,(provider==null?p.provider:provider.label)+"   ·   "+p.base_url,246,y+28,347,23,12,false,soft);
            }
            if(profiles.Length>ProfilesPerPage) {
                Rule(g,374);
                Line(g,"第 "+(profilePage+1)+" / "+((profiles.Length+ProfilesPerPage-1)/ProfilesPerPage)+" 页",
                    246,387,210,39,13,false,soft);
                return "用滚轮或 Page Up / Page Down 翻页。下次启动沿用上次选择。";
            }
            return "最多保存 16 个模型。密钥仅在本机加密保存。";
        }
        void BuildBudget() {
            for(int i=0;i<limits.Length;i++)
                Add("limit-"+i,"$"+limits[i],245+247*(i%2),168+51*(i/2),235,44,limits[i]==Limit);
            Add("budget-back","取消",602,381,125,42);
        }
        string PaintBudget(Graphics g) {
            Line(g,"当前限额  $"+Limit,246,101,476,32,16,true);
            Line(g,"统计周期  ·  "+BudgetWindow+"      所有模型共用同一份费用记录。",246,133,478,24,13,false,soft);
            Rule(g,372);
            return "达到预算后将暂停请求。费用为本机估算，实际金额以服务商账单为准。";
        }
        string ApprovalDisclosure {
            get{return Confirming=="test"?"仅发送一次固定测试句，不包含对话或记忆。":
                (Target.provider=="local"?"向本机服务":"向云端")+"发送当前提问和本会话同配置最近 8 轮对话（最多 2400 字）。";}
        }
        void BuildApproval(bool local) {
            bool erase=Confirming=="delete",test=Confirming=="test";
            // Never make the destination impossible to inspect by truncating
            // a long model ID or URL. Both controls scroll horizontally.
            Edit("模型与服务商",Provider+"  ·  "+Model,246,104,480,256,true).TabStop=true;
            Edit("接收地址",Target.base_url,246,150,480,384,true).TabStop=true;
            if(!erase) {
                credits=Agreement(local?"我已核对本机服务地址和模型":"我已核对服务地址、费率和账户额度",255);
                charges=Agreement(local?(test?"仅发送一次固定测试句":"同意发送提问和同会话上下文，下次自动启用"):
                    test?"同意为这一次连接测试付费":"同意发送上述内容并按用量付费，下次启动自动启用",291);
                charges.AccessibleDescription=ApprovalDisclosure;
                if(Confirming=="enable" && Target.provider=="minimax")
                    miniSpeech=Agreement("可选，发送回复给 MiniMax 朗读，另计 2 元 / 万字符",327);
            }
            Add("cancel","取消",366,382,125,42);
            Add("confirm",erase?"确认删除":test?"发送一次测试":"启用并记住",501,382,227,42,true,erase);
            submit=buttons[buttons.Count-1];
        }
        string PaintApproval(Graphics g,bool local) {
            bool erase=Confirming=="delete",test=Confirming=="test";
            PaintEdits(g);
            if(erase) {
                Line(g,"确定删除这个模型和密钥吗？",246,224,480,36,17,true,ruby);
                Line(g,"其他模型和聊天记录不受影响。",246,266,480,27,14,false,soft);
            } else {
                Line(g,ApprovalDisclosure,246,194,481,27,13,true);
                string rate=String.IsNullOrEmpty(Target.input_usd_m)?"内置费率  ·  输出上限 "+OutputTokens+" token":
                    "每百万 token 输入 $"+Target.input_usd_m+"，输出 $"+Target.output_usd_m;
                Line(g,local?"只连接回环地址，请确认本机服务是否会转发请求。":
                    (test?"本次估算预留 $"+Charge:rate)+"   ·   估算剩余 "+
                    (Remaining=="—"?"待核对":"$"+Remaining),246,222,480,25,13,false,soft);
            }
            Rule(g,370);
            if(erase)return "取消会保留当前配置和密钥。";
            if(Confirming=="enable" && Target.provider=="minimax")
                return "朗读费用计入预算，每个汉字按 2 字符估算。实际费用以服务商账单为准。";
            return local?"使用可信任的本机服务。":"实际费用以服务商账单为准，失败请求也可能计费。";
        }
        void BuildAi() {
            if(EditingTarget){BuildEditor();return;}
            if(ChoosingProfile){BuildProfiles();return;}
            if(ChoosingBudget){BuildBudget();return;}
            bool local=Target.provider=="local";
            if(Confirming!=""){BuildApproval(local);return;}
            if(ServiceNotice) {
                if(!Saving)Add("retry",StorageFault?"重新读取配置":"重新连接本机",535,338,191,44,true);
                return;
            }
            if(Dirty)Add("discard-model","放弃修改",589,15,115,39);
            else {
                Add("profiles","已保存 ("+profiles.Length+")",468,15,116,39,false,Ready);
                Add("add-model","添加模型",590,15,114,39,!Saved,Ready && !StorageFault);
            }
            Add("model",Provider+"  ·  "+Model,345,103,383,44,false,Ready && !StorageFault);
            if(!ActiveOverview)Add("paste-key","粘贴",639,209,89,46,false,!KeyBox.ReadOnly);
            Add("budget",Budget,345,269,383,44,false,Ready && !StorageFault);
            if(TestRunning)Add("abort","停止测试",559,378,169,45,true);
            else if(!Ready && !Saving && !Program.NativeTest)Add("retry","重新连接本机",555,378,173,45,true);
            else {
                if(Saved && !Dirty)Add("delete","删除",244,378,73,45,false,CanUseSaved("delete"),true);
                if(ResumePending && !Dirty) {
                    Add("disable","切回离线",438,378,138,45);
                    Add("resume-model","恢复模型",585,378,143,45,true,Ready && !StorageFault && !activityPaused);
                    buttons[buttons.Count-1].AccessibleDescription="自动恢复授权已保留。"+PauseDetail;
                }
                else if(EnabledCloud && !Dirty)Add("disable","切回离线",585,378,143,45);
                else {
                    if(Saved && !Dirty)Add("test","测试连接",350,378,112,45,false,CanUseSaved("test"));
                    Add("save","加密保存",469,378,116,45,!Saved || Dirty || KeyBox.TextLength>0,CanSave);
                    Add("enable",local?"启用本机":"启用模型",593,378,135,45,
                        Saved && !Dirty && KeyBox.TextLength==0,CanUseSaved("enable"));
                }
            }
        }
        string PaintAi(Graphics g) {
            if(EditingTarget)return PaintEditor(g);
            if(ChoosingProfile)return PaintProfiles(g);
            if(ChoosingBudget)return PaintBudget(g);
            bool local=Target.provider=="local";
            if(Confirming!="")return PaintApproval(g,local);
            if(ServiceNotice) {
                // A lost local pipe says nothing about the saved provider.
                // Do not present a placeholder model or ask for another key.
                Tile(g,R(252,124,45,45),Saving?blue:Color.FromArgb(176,94,35),12);
                g.DrawImage(GlassArt.Get("white-screen"),R(262,134,25,25));
                Line(g,Saving?"正在核对配置":StorageFault?"无法读取加密配置":"本机服务未连接",252,189,466,36,19,true);
                Line(g,StorageFault?"请检查当前 Windows 账户和本机配置目录的访问权限。":
                    "先连接本机服务，即可查看和使用已保存的模型。",252,237,467,25,14,false,soft);
                Line(g,"这里不会发送测试请求，也无需重新输入密钥。",252,267,466,25,14,false,soft);
                return "离线时仍然可以调整人物、背景和闲时互动。";
            }
            Line(g,"模型",246,105,93,40,14,true);
            Line(g,Target.base_url,348,146,379,25,12,false,soft);
            if(ActiveOverview) {
                bool issue=ResumePending || budgetStopped || Mode=="回复异常";
                Tile(g,R(246,179,480,76),issue?Color.FromArgb(255,245,235):Color.FromArgb(232,248,244),10,
                    issue?Color.FromArgb(244,214,187):Color.FromArgb(183,229,216));
                Color tone=HighContrast?SystemColors.WindowText:issue?Color.FromArgb(153,83,18):good;
                using(var pen=new Pen(tone,Math.Max(1,2*scale)){StartCap=LineCap.Round,
                    EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
                    g.DrawEllipse(pen,R(264,205,23,23));
                    if(issue) {
                        g.DrawLine(pen,P(275.5f),P(211),P(275.5f),P(217));
                        g.DrawLine(pen,P(275.5f),P(221),P(275.5f),P(222));
                    } else g.DrawLines(pen,new[]{new Point(P(270),P(217)),new Point(P(274),P(221)),
                        new Point(P(281),P(213))});
                }
                Line(g,ResumePending?(LedgerBlocked?"预算不可用，授权仍保留":budgetStopped?"预算不足，授权仍保留":"模型已暂停，授权仍保留"):
                    budgetStopped?"预算不足，已暂停请求":issue?"已授权，上次请求未完成":"已启用，下次启动自动恢复",
                    301,189,409,28,15,true,tone);
                Line(g,ResumePending?PauseDetail:budgetStopped?"检查剩余额度和预算限额，无需重新输入密钥。":
                    issue?"模型配置仍保存在本机。请检查服务状态后再试。":
                    local && !HasKeyForTarget?"本机服务无需密钥，启动时不会发送测试请求。":
                    "密钥已加密保存在本机，无需重复输入或测试连接。",301,218,408,25,13,false,soft);
            } else {
                Line(g,"API Key",246,178,95,26,14,true);
                Line(g,KeyBox.TextLength>0?"尚未保存，离开此页将清空":StorageFault?"加密配置不可读":
                    !Ready && !Program.NativeTest?(Saving?"正在核对配置…":"本机配置暂不可用"):
                    HasKeyForTarget?"已在本机加密保存":local?"本机服务可留空":
                    ChangedEndpoint?"请填写新服务的密钥":"仅保存在这台电脑上",
                    348,178,379,26,13,false,HasKeyForTarget && KeyBox.TextLength==0?good:soft,TextFormatFlags.Right);
                DrawField(g,KeyBox,KeyArea);
            }
            Line(g,"预算限额",246,271,101,40,14,true);
            Line(g,local?"使用回环端口，按本机估价 $0 记录。":BudgetWindow+"   ·   "+
                (Remaining=="—"?"估算以保存后的配置为准":"估算剩余 $"+Remaining),348,315,379,28,13,false,soft);
            Rule(g,359);
            if(StorageFault)return "请检查本机文件权限，或从备份恢复加密配置。";
            if(KeyBox.TextLength>0)return "点「加密保存」保存密钥，不会发送测试请求。";
            if(Dirty)return EnabledCloud?"当前模型仍在使用。保存会切换到新配置，需要再次授权。":
                "加密保存后，点「启用模型」即可开始使用。";
            if(ResumePending && modelReason=="budget_busy")
                return "其他实例退出后，请重启程序再恢复模型或切回离线。";
            if(ResumePending)return budgetStopped && !LedgerBlocked?
                "调整预算后需要保存并重新授权。保留原配置可直接恢复模型。":
                "恢复模型沿用原授权，不会自动重发上一条消息。";
            if(EnabledCloud)return "需要更换密钥时，请先切回离线。此操作会取消当前模型的自动启用。";
            if(Saved)return "测试连接会发送一次请求，正式聊天无需先测试。";
            return "使用其他服务时，请点「添加模型」选择服务商。";
        }
    }
}
