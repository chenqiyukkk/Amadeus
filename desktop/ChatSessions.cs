using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Amadeus.ClearUI;

namespace Amadeus
{
    internal sealed partial class ChatBook
    {
        internal string ActiveId {get;private set;}
        internal ChatSnapshot.Summary[] Threads {get;private set;}
        internal bool Temporary {get;private set;}
        internal bool Stored {get;private set;}
        internal string HistoryNote="";
        bool savedSinceList;
        readonly Dictionary<string,string> drafts=new Dictionary<string,string>();
        internal string StorageLabel {get{return ActiveId==null?"尚未连接":!Stored?"仅本次可用":Temporary?"临时会话":"本机加密";}}
        internal bool Saved(string id) {
            return id!=null && ((savedSinceList && id==ActiveId) ||
                Threads!=null && Array.Exists(Threads,x=>x.id==id));
        }
        internal void KeepDraft(string text) {
            if(!Temporary && ActiveId!=null) {
                if(String.IsNullOrEmpty(text))drafts.Remove(ActiveId);
                else drafts[ActiveId]=text;
            }
        }
        internal string TakeDraft() {
            string draft;
            if(ActiveId==null || !drafts.TryGetValue(ActiveId,out draft))return "";
            drafts.Remove(ActiveId);
            return draft;
        }
        internal bool Bind(ChatSnapshot snapshot,bool reset) {
            if(snapshot==null || !snapshot.Valid() || Pending)return false;
            bool reload=reset || snapshot.thread_id!=ActiveId;
            ActiveId=snapshot.thread_id;
            savedSinceList=false;
            Stored=snapshot.stored;Temporary=snapshot.temporary;
            Threads=snapshot.threads;
            foreach(string id in new List<string>(drafts.Keys))if(!Saved(id))drafts.Remove(id);
            if(!reload)return true;
            HistoryNote="";
            Items.Clear();
            foreach(var pair in snapshot.turns) {
                var stamp=DateTimeOffset.Parse(pair.created_at).LocalDateTime;
                Items.Add(new Turn {Question=pair.user,Answer=pair.assistant,Japanese=pair.japanese,
                    Time=stamp.ToString(stamp.Date==DateTime.Today?"HH:mm":"MM-dd HH:mm"),
                    Source=pair.source=="mock"?"本机":pair.source=="local"?"本机模型":pair.source});
            }
            return true;
        }
        internal void Disposition(string disposition,string fallback=null) {
            HistoryNote="";
            switch(disposition) {
                case "saved":savedSinceList=true;break;
                case "storage_error":Stored=false;Temporary=true;savedSinceList=false;break;
                case "skipped":HistoryNote="本轮未加入会话记录";break;
                case "full":HistoryNote="记录已满，本轮未保存。请新建或删除旧会话。";break;
            }
            // A successful local response need not be a successful model call.
            // Only display known causes, never provider text or raw diagnostics.
            switch(fallback) {
                case "input_limit":HistoryNote="本机回复 · 模型输入请控制在 512 字以内";break;
                case "local_only":HistoryNote="仅本机处理 · 本轮不加入会话记录";break;
                case "offline_recall":HistoryNote="仅回顾当前会话，不另存这一轮";break;
                case "budget":HistoryNote="本机回复 · 剩余预算不足，请检查限额";break;
                case "budget_storage":case "budget_busy":case "budget_clock":case "budget_closed":
                    HistoryNote="本机回复 · 预算记录暂不可用，请检查时间及其他实例";break;
                case "authentication":case "access_denied":case "key_unavailable":case "credits_unconfirmed":
                    HistoryNote="本机回复 · 请在设置中检查模型密钥与授权";break;
                case "model_or_endpoint":HistoryNote="本机回复 · 请检查模型 ID 和接口地址";break;
                case "quota":case "spend_limit":HistoryNote="本机回复 · 模型额度不足或已到费用上限";break;
                case "rate_limit":case "limit_unknown":HistoryNote="本机回复 · 模型服务限流，请稍后再试";break;
                case "network":HistoryNote="本机回复 · 模型连接中断，请检查网络后恢复";break;
            }
        }
    }

    internal sealed partial class NativeChat
    {
        SessionLibrary library;
        internal Action<string,string> ManageHistory;
        internal bool ShowingHistory {get{return library!=null;}}
        internal void OpenHistory() {
            if(!Visible || locked || book.Pending || stopping || Draft.UsingIme || ShowingHistory)return;
            capture.Cancel();
            library=new SessionLibrary(book,RequestHistory,()=>CloseHistory(true));
            Controls.Add(library);
            AcceptButton=null;
            view.Visible=false;
            library.BringToFront();
            SizeHistory();
            if(!Program.NativeTest)library.SelectNextControl(null,true,true,true,true);
            if(ManageHistory!=null)ManageHistory("list",null);
        }
        void SizeHistory() {
            library.Bounds=ClientRectangle;
            library.Arrange(ratio);
            using(var path=GlassSurface.Rounded(ClientRectangle,P(18)))Region=new Region(path);
        }
        void CloseHistory(bool focus) {
            if(!ShowingHistory || Disposing || IsDisposed)return;
            var old=library;
            library=null;
            Controls.Remove(old);
            old.Dispose();
            view.Visible=true;
            AcceptButton=SendButton;
            if(view.Region!=null)Region=view.Region.Clone();
            Render();
            if(focus && Visible && !Program.NativeTest)Draft.Focus();
        }
        void RequestHistory(string op,string id) {
            if(locked || book.Pending || stopping || Draft.UsingIme || !Visible)return;
            if(op=="select" && id==book.ActiveId){CloseHistory(true);Latest();return;}
            if(op=="temporary" && book.Temporary){CloseHistory(true);return;}
            if(op=="new" || op=="temporary" || op=="select") {
                if(Draft.TextLength>0 && !book.Saved(book.ActiveId) && !book.Temporary) {
                    HistoryError("这份草稿还没有所属会话，请先发送或清空。");
                    return;
                }
                if(book.Temporary && (Draft.TextLength>0 || book.Items.Count>0) &&
                   (library==null || !library.Confirmed)) {
                    if(library==null)OpenHistory();
                    if(library!=null)library.Confirm(op,id,"离开临时会话？","这段临时对话和草稿不会保存。","离开");
                    return;
                }
            }
            if(ManageHistory!=null)ManageHistory(op,id);
            else if(op=="clear" && book.ActiveId==null) {
                book.Items.Clear();Latest();CloseHistory(true);
            } else HistoryError("请先连接本机服务。");
        }
        internal void HistoryError(string text) {
            if(ShowingHistory)library.Error(text);
            else { book.HistoryNote=text;SyncButtons(); }
        }
        internal bool ApplyHistory(ChatSnapshot snapshot,string op) {
            if(book.Pending || snapshot==null || !snapshot.Valid())return false;
            bool change=book.ActiveId!=snapshot.thread_id;
            // A user may already be typing while the first child starts. This
            // draft has no prior thread and still belongs in the open editor.
            bool retainInput=op=="restore" && (book.ActiveId==null || book.Temporary && snapshot.temporary);
            bool switchTopic=op=="new" || op=="select" || op=="temporary" || op=="clear";
            if(change)book.KeepDraft(Draft.Text);
            if(!book.Bind(snapshot,op=="restore" || switchTopic))return false;
            if(change && !retainInput) {
                capture.Cancel();
                voiceNote="";
                Draft.Discard();
                Draft.Text=book.TakeDraft();
                Draft.SelectionStart=Draft.TextLength;
            }
            if(change || switchTopic || op=="restore")Latest();
            if(ShowingHistory) {
                if(switchTopic)CloseHistory(true);
                else library.Arrange(ratio);
            }
            return true;
        }
    }

    internal sealed partial class ControlWindow
    {
        bool historyBusy;
        bool ApplySnapshot(ChatSnapshot snapshot,string op) {
            if(snapshot==null || !snapshot.Valid() || chatBook.Pending)return false;
            var card=nativeChat??retryCard;
            if(!(card==null || card.IsDisposed ? chatBook.Bind(snapshot,op=="restore") :
                card.ApplyHistory(snapshot,op)))return false;
            conversation.ThreadId=snapshot.thread_id;
            return true;
        }
        void ShowHistory() {
            ShowNativeChat();
            if(!closed && nativeChat!=null && !nativeChat.IsDisposed)nativeChat.OpenHistory();
        }
        async void ManageHistory(string op,string id) {
            var card=nativeChat;
            var owner=backend;
            if(closed || historyBusy || busy || switching || chatBook.Pending || card==null || card.IsDisposed)return;
            if(!LocalAlive || !service || pendingOwner!=null) {
                card.HistoryError("请先连接本机服务。");return;
            }
            historyBusy=true;
            SyncInteraction();
            try {
                var reply=await owner.Chat(op,id);
                if(closed || owner!=backend)return;
                if(reply.chat!=null) {
                    bool changed=reply.chat.thread_id!=chatBook.ActiveId;
                    if(!ApplySnapshot(reply.chat,reply.ok?op:"list"))throw new InvalidDataException();
                    if(changed) {
                        StopVoice(true);
                        current=new State("idle");
                        idleAt=0;
                        RefreshState();
                    }
                }
                if(reply.ok && reply.chat==null)throw new InvalidDataException();
                if(!reply.ok && !card.IsDisposed) {
                    string error=reply.error=="busy"?"请在回复结束后再切换。":
                        reply.error=="thread_not_found"?"找不到这段会话，请重新打开记录。":
                        reply.error=="history_full"?"最多可保存 64 段会话，请先删除旧会话。":
                        "这段会话暂时无法读写，请检查本机存储。";
                    card.HistoryError(error);
                }
            } catch(Exception) {
                if(closed || owner!=backend)return;
                if(!LocalAlive)LostService();
                if(!card.IsDisposed)card.HistoryError("无法更新会话，请重新连接本机服务。");
            } finally {
                historyBusy=false;
                if(!closed)SyncInteraction();
            }
        }
    }
}
