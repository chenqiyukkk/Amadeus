using System;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Amadeus
{
    // Deliberately excludes model permission, sound, microphone, memory, the
    // physical screen and auto-start. None of those is granted by appearance.
    internal sealed class CompanionOptions
    {
        public int Version {get;set;}
        public int Size {get;set;}
        public string Side {get;set;}
        public bool Click {get;set;}
        public bool Ambient {get;set;}
        public bool Classic {get;set;}
        public bool StayPut {get;set;}
        public int Pace {get;set;}
        bool Valid() {
            return Version==1 && (Size==58 || Size==72 || Size==80) &&
                (Side=="left" || Side=="center" || Side=="right") && Pace>=0 && Pace<=2;
        }
        static string CheckedPath(string root) {
            var dir=Directory.CreateDirectory(root);
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException();
            string path=Path.Combine(dir.FullName,"companion-v1.json");
            if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            return path;
        }
        internal static CompanionOptions Load(string root) {
            try {
                string path=CheckedPath(root);
                if(!File.Exists(path) || new FileInfo(path).Length>1024)return null;
                var data=new JavaScriptSerializer{MaxJsonLength=1024,RecursionLimit=2}
                    .Deserialize<CompanionOptions>(File.ReadAllText(path));
                return data!=null && data.Valid()?data:null;
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
              catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
            return null;
        }
        internal bool Save(string root) {
            if(!Valid())return false;
            try {
                var file=CheckedPath(root);
                var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool created=false;
                try {
                    using(var stream=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        using(var writer=new StreamWriter(stream))writer.Write(new JavaScriptSerializer().Serialize(this));
                    }
                    if(File.Exists(file))File.Replace(temp,file,null);
                    else File.Move(temp,file);
                    created=false;
                    return true;
                } finally {if(created && File.Exists(temp))File.Delete(temp);}
            } catch(IOException){}catch(UnauthorizedAccessException){}
            return false;
        }
    }

    internal sealed partial class ControlWindow
    {
        // Missing fields on existing v1 profiles retain the lab coat and
        // permit walks only in the two active ambient modes.
        bool classicOutfit,stayPut;
        void RestoreCompanion() {
            var prefs=CompanionOptions.Load(Program.Data);
            if(prefs==null)return;
            actorPosition=prefs.Side;
            actorPercent=prefs.Size;
            allowInvite=prefs.Click;
            ambientEnabled=prefs.Ambient;
            ambientSchedule.Pace=prefs.Pace;
            classicOutfit=prefs.Classic;
            stayPut=prefs.StayPut;
        }
        void SaveCompanion() {
            if(Program.NativeTest || !Program.Native || closed)return;
            var prefs=new CompanionOptions{Version=1,Side=actorPosition,Size=actorPercent,
                Click=allowInvite,Ambient=ambientEnabled,Pace=ambientSchedule.Pace,
                Classic=classicOutfit,StayPut=stayPut};
            if(!prefs.Save(Program.Data))PreferenceNotice("本次调整已生效，但无法保存互动设置。");
        }
        void ToggleActorInput() {
            allowInvite=!allowInvite;
            if(!allowInvite)ambientSchedule.Watch(clock.ElapsedMilliseconds,false);
            SyncInteraction();SaveCompanion();
        }
        void WearClassic(bool classic) {
            classicOutfit=classic;
            if(Player!=null)Player.Outfit(classic);
            SaveCompanion();
        }
        bool OwnsStroll(ChatBook.Turn turn) {
            return !closed && turn!=null && turn.Answer==null && chatBook.Pending &&
                chatBook.Items.Count>0 && chatBook.Items[chatBook.Items.Count-1]==turn;
        }
        async Task RequestedStroll(State request) {
            var stage=Player;
            var turn=chatBook.Pending && chatBook.Items.Count>0?chatBook.Items[chatBook.Items.Count-1]:null;
            if(!OwnsStroll(turn))return;
            string result="unavailable";
            current=new State("idle");idleAt=0;RefreshState();
            if(stage!=null && stage.Ready && stage.Animated2D && !stage.Paused && access!=null && !OrbitEnabled) {
                try {
                    bool full=access.Portrait=="full";
                    if(!full) {
                        access.SelectPortrait("full");
                        // Wait for the renderer to publish its new camera before
                        // asking it to choose a distance or a direction.
                        var deadline=Task.Delay(2100);
                        for(int i=0;i<18 && !deadline.IsCompleted && OwnsStroll(turn) && Player==stage && !stage.Paused;i++) {
                            await Task.Delay(45);
                            if(!OwnsStroll(turn) || Player!=stage || stage.Paused || deadline.IsCompleted)break;
                            var read=stage.Core.ExecuteScriptAsync("document.body.dataset.art==='full'");
                            if(!read.IsCompleted && await Task.WhenAny(read,deadline)!=read)break;
                            if(await read=="true"){full=true;break;}
                        }
                    }
                    if(full && OwnsStroll(turn) && Player==stage && !stage.Paused && !OrbitEnabled)
                        result=await stage.Stroll(request.action=="stroll-left"?-1:request.action=="stroll-right"?1:0);
                }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
                 catch(OperationCanceledException){}
            }
            if(!OwnsStroll(turn))return;
            if(stage!=Player || stage==null || stage.Paused || OrbitEnabled)result="unavailable";
            string response=result=="started"?request.text:StrollProblem(result);
            if(result=="started")turn.Routine=new[]{request.action};
            FinishNative(response,result=="started" || result=="moving"?"本机动作":"未执行",
                JapaneseSource.GestureCaption(response));
            // Speak the result we actually observed, including a blocked path.
            // An inactive or paused player still stays silent.
            PlayCompanionCue(current,response,false);
        }
        string StrollProblem(string result) {
            return result=="moving"?"等我走完这一趟。":
                result=="blocked"?"这边没留够落脚的地方。试试换个方向，或者把聊天窗移开一点。":
                result=="reduced"?"当前已减少动画，我先留在原地。":
                OrbitEnabled?"先退出图标环绕模式，我才能走动。":"现在走不开。等桌面恢复播放后再试试。";
        }
    }
}
