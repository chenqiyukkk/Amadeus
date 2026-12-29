"""Offscreen UI smoke test using real WinForms settings and a synthetic status."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

if __package__:
    from .model_providers import CATALOG
else:
    from model_providers import CATALOG


ROOT = Path(__file__).resolve().parents[1]
HARNESS = r"""
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

namespace Amadeus {
    static class Program {
        internal static bool Native=true,NativeTest=true,Experience=true;
        internal static string Root;
    }
    static class DesktopChrome {
        internal static Cursor Pointer {get{return Cursors.Hand;}}
    }
    class Stage {
        internal bool Animated2D, Paused, Ready;
        internal string Url,Source;
        internal Stage Core;
        internal Task<string> ExecuteScriptAsync(string unused){throw new Exception("No renderer expected");}
    }
    static class NativeReport {
        internal static void Write(string unused){throw new Exception("No external environment expected");}
    }
    class ControlWindow {
        internal class Presentation {internal bool Enabled;}
    }
    sealed partial class DesktopSettings {
        string lastCommand="";
        // Exercise only the edit subclass on this offscreen form. No SendKeys,
        // message dispatch to other windows or access to the system clipboard.
        object EditHandler(string name,params object[] args) {
            if(!Program.NativeTest || !Visible || ContainsFocus || !KeyBox.Visible ||
                Bounds.IntersectsWith(SystemInformation.VirtualScreen))throw new Exception("Unisolated edit");
            var type=KeyBox.GetType();
            var handler=type.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);
            if(type==typeof(TextBox) || handler==null)throw new Exception("Missing edit override: "+name);
            return handler.Invoke(KeyBox,args);
        }
        void EditKey(Keys keys) {
            var msg=Message.Create(KeyBox.Handle,0x0100,(IntPtr)(int)(keys&Keys.KeyCode),IntPtr.Zero);
            if(!(bool)EditHandler("ProcessCmdKey",msg,keys))throw new Exception("Key not handled: "+keys);
        }
        void PasteMessage() {
            EditHandler("WndProc",Message.Create(KeyBox.Handle,0x0302,IntPtr.Zero,IntPtr.Zero));
        }
        void CheckPasteMenu(bool enabled) {
            var menu=KeyBox.ContextMenuStrip;
            if(menu==null || menu.Items.Count==0)throw new Exception("Missing paste menu");
            bool opened=false;
            System.ComponentModel.CancelEventHandler cancel=(s,e)=>{e.Cancel=true;opened=true;};
            menu.Opening+=cancel;
            try {
                Point at=KeyBox.PointToScreen(new Point(KeyBox.Width/2,KeyBox.Height/2));
                int xy=(at.X&65535)|(at.Y<<16);
                var msg=Message.Create(KeyBox.Handle,0x007b,KeyBox.Handle,(IntPtr)xy);
                EditHandler("WndProc",msg);
                if(!opened || menu.Visible || menu.Items[0].Enabled!=enabled)
                    throw new Exception("Context menu activation or read-only state");
            } finally {menu.Opening-=cancel;}
        }
        void ExpectKey(string expected,string path) {
            if(!KeyBox.UseSystemPasswordChar || KeyBox.CanUndo || KeyBox.Text!=expected)
                throw new Exception("Key mask, undo or content: "+path);
        }
        void TestPaste() {
            var original=readKeyText;
            string sample="\r\n  synthetic-alpha  \n";
            int reads=0;
            try {
                readKeyText=()=>{reads++;return sample;};
                var button=buttons.Find(b=>(string)b.Tag=="paste-key");
                if(button==null || !button.Visible || !button.Enabled ||
                    !KeyArea.Contains(KeyBox.Bounds) || button.Left<KeyArea.Right ||
                    !ClientRectangle.Contains(button.Bounds))throw new Exception("Paste button geometry");
                foreach(Control other in Controls)
                    if(other!=button && other.Visible && other.Bounds.IntersectsWith(button.Bounds))
                        throw new Exception("Overlapping paste button");

                EditKey(Keys.Control|Keys.V);
                ExpectKey("synthetic-alpha","Ctrl+V trim");
                sample="beta";
                KeyBox.Select(10,5);
                EditKey(Keys.Shift|Keys.Insert);
                ExpectKey("synthetic-beta","Shift+Insert selection");
                EditKey(Keys.Control|Keys.A);
                if(KeyBox.SelectionLength!=KeyBox.TextLength)throw new Exception("Ctrl+A");
                sample="message";
                PasteMessage();
                ExpectKey("message","WM_PASTE");
                CheckPasteMenu(true);
                KeyBox.Select(1,5);
                sample="enu-us";
                KeyBox.ContextMenuStrip.Items[0].PerformClick();
                ExpectKey("menu-use","menu selection");
                KeyBox.Select(2,1);
                sample="\n synthetic-button\r\n";
                PressForTest("paste-key");
                ExpectKey("synthetic-button","replace draft");
                if(reads!=5)throw new Exception("Duplicate or missing paste");

                int before=KeyRevision;
                foreach(var rejected in new[]{"first\r\nsecond"," \t\n",new string('x',KeyBox.MaxLength+1)}) {
                    sample=rejected;
                    PressForTest("paste-key");
                    ExpectKey("synthetic-button","invalid paste");
                    if(KeyRevision!=before || pasteIssue.Length==0)throw new Exception("Invalid key accepted");
                }
                sample=new string('x',KeyBox.MaxLength);
                KeyBox.Select(1,2);
                EditKey(Keys.Control|Keys.V);
                ExpectKey("synthetic-button","combined length");
                if(KeyRevision!=before)throw new Exception("Truncated paste");

                int beforeRead=reads;
                sample="blocked";
                KeyBox.ReadOnly=true;
                EditKey(Keys.Control|Keys.V);
                EditKey(Keys.Shift|Keys.Insert);
                PasteMessage();
                CheckPasteMenu(false);
                button.PerformClick();
                ExpectKey("synthetic-button","read-only");
                if(reads!=beforeRead)throw new Exception("Read-only attempted paste");
                EnabledCloud=true;Build();
                if(!KeyBox.ReadOnly || buttons.Exists(b=>(string)b.Tag=="paste-key" && b.Enabled))
                    throw new Exception("Paste available during active service");
            } finally {
                readKeyText=original;
                EnabledCloud=false;
                Erase();Build();
            }
        }
        void TestMiniMax() {
            int index=Array.FindIndex(catalog,c=>c.id=="minimax");
            if(index<0 || catalog[index].label!="MiniMax" || catalog[index].protocol!="chat")
                throw new Exception("Missing MiniMax preset");
            foreach(var item in buttons) {
                if(!((string)item.Tag).StartsWith("provider-"))continue;
                if(!R(226,90,520,350).Contains(item.Bounds))throw new Exception("Provider outside picker");
                foreach(var other in buttons)
                    if(item!=other && other.Visible && item.Bounds.IntersectsWith(other.Bounds))
                        throw new Exception("Overlapping provider controls");
            }
            // A preset should never bypass validation or submit the old key.
            string originalPrice=catalog[index].input_usd_m;
            catalog[index].input_usd_m="";
            try {PressForTest("provider-"+index);}
            finally {catalog[index].input_usd_m=originalPrice;}
            if(!EditingTarget || !Warning || Target.provider!="openai" || Dirty)
                throw new Exception("Invalid preset accepted");
            PressForTest("target-cancel");
            ExpectKey("dummy","cancelled endpoint change");
            PressForTest("model");PressForTest("provider-picker");
            PressForTest("provider-"+index);
            if(EditingTarget || !KeyBox.Visible || KeyBox.ReadOnly || KeyBox.TextLength!=0 || !Dirty ||
               Target.provider!="minimax" || Provider!="MiniMax" || Target.base_url!="https://api.minimax.cn/v1" ||
               Target.model!="MiniMax-M3.1-Flash" || Model!=Target.model || Target.max_output_tokens!=2048 ||
               Target.input_usd_m!="0.15" || Target.output_usd_m!="0.60" || EnabledCloud ||
               Confirming!="" || CanUseSaved("test") || CanUseSaved("enable"))
                throw new Exception("MiniMax preset did not return to the key field");
            Capture("minimax");
            Confirming="enable";Feedback="";Remaining="0.02";Build();
            if(Agreed || IncludeSpeech || miniSpeech==null)throw new Exception("Unexpected default consent");
            CheckDisclosure("向云端");
            Capture("minimax-enable");
            PressForTest("speech");
            if(!IncludeSpeech || Agreed)throw new Exception("Separate MiniMax speech approval");
            PressForTest("credits");PressForTest("approved");
            if(!Agreed || !IncludeSpeech)throw new Exception("MiniMax consent");
            ClearApproval();Confirming="test";Build();
            if(Agreed || IncludeSpeech || miniSpeech!=null)throw new Exception("Speech during text probe");
            if(charges.AccessibleDescription==null || !charges.AccessibleDescription.Contains("固定测试句") ||
               charges.AccessibleDescription.Contains("本会话"))throw new Exception("Probe has wrong disclosure");
            ClearApproval();Build();
            var original=readKeyText;
            try {
                readKeyText=()=>"synthetic-minimax-key";
                PressForTest("paste-key");
                ExpectKey("synthetic-minimax-key","MiniMax paste");
            } finally {readKeyText=original;}
            PressForTest("model");
            if(!addressField.ReadOnly || addressField.Text!=Target.base_url || modelField.ReadOnly ||
               modelField.Text!=Target.model || inputField.Text!=Target.input_usd_m ||
               outputField.Text!=Target.output_usd_m || tokenField.Text!="2048")
                throw new Exception("MiniMax advanced defaults");
            Capture("minimax-model");
            modelField.Text="MiniMax-Test";inputField.Text="0.25";outputField.Text="1.5";
            PressForTest("target-apply");
            if(EditingTarget || Model!="MiniMax-Test" || Target.input_usd_m!="0.25" || Target.output_usd_m!="1.5")
                throw new Exception("MiniMax model override");
            ExpectKey("synthetic-minimax-key","same endpoint");
            PressForTest("model");PressForTest("provider-picker");
        }
        void CheckDisclosure(string destination) {
            string text=charges.AccessibleDescription;
            if(text==null || !text.StartsWith(destination) || !text.Contains("当前提问") ||
               !text.Contains("本会话同配置最近 8 轮") || !text.Contains("最多 2400 字"))
                throw new Exception("Incomplete context disclosure");
            Size drawn=TextRenderer.MeasureText(text,Face(13,true),Size.Empty,
                TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
            if(drawn.Width>P(481) || drawn.Height>P(27))throw new Exception("Clipped disclosure at "+scale);
        }
        void Capture(string name) {
            if(Bounds.IntersectsWith(SystemInformation.VirtualScreen) || ContainsFocus)throw new Exception("Onscreen or active");
            foreach(Control c in Controls) {
                if(!c.Visible)continue;
                if(!ClientRectangle.Contains(c.Bounds))throw new Exception(name+" overflow: "+c.Tag+" "+c.Bounds+" in "+ClientRectangle+" at "+scale);
                foreach(Control other in Controls)
                    if(other!=c && other.Visible && c.Bounds.IntersectsWith(other.Bounds))
                        throw new Exception(name+" overlap: "+c.AccessibleName+" and "+other.AccessibleName);
            }
            if(!Directory.Exists("art") || !(Width==WidthUnits || Width==WidthUnits*1.5 ||
                Width==WidthUnits*.75 && name=="settings" || Width==WidthUnits*2 && name=="interaction"))return;
            using(var image=new Bitmap(Width,Height)){
                DrawToBitmap(image,ClientRectangle);
                image.Save(Path.Combine("art",name+"-"+Width+".png"),ImageFormat.Png);
            }
        }
        void TestProfiles(LocalAiStatus state) {
            var saved=new LocalAiStatus.Profile[6];
            for(int i=0;i<saved.Length;i++)saved[i]=new LocalAiStatus.Profile{id=Guid.NewGuid().ToString("N"),
                provider=i==0?state.provider:i==1?"local":i==2?"minimax":"custom",
                base_url=i==0?state.base_url:i==1?"http://127.0.0.1:11434/v1":i==2?"https://api.minimax.cn/v1":"https://example.org/v1",
                model=i==0?state.model:i==1?"qwen3:8b":i==2?"MiniMax-M3.1-Flash":"org/model-"+i,has_key=i!=1,auto_resume=i<2};
            state.profiles=saved;state.profile_id=saved[0].id;
            state.saved=state.has_key=Saved=true;Remaining="0.018";
            saved[0].auto_resume=false;
            BindTarget(state);Build();
            if(!CanUseSaved("enable") || !KeyBox.Visible || KeyBox.ReadOnly ||
               buttons.Exists(b=>(string)b.Tag=="save" && b.Enabled))throw new Exception("Unchanged saved model");
            Capture("saved");
            PressForTest("model");PressForTest("target-apply");
            if(Dirty || !CanUseSaved("enable"))throw new Exception("No-op made model dirty");
            PressForTest("budget");PressForTest("limit-1");
            if(Dirty)throw new Exception("Same budget changed model");
            saved[0].auto_resume=state.enabled=state.has_key=state.auto_resume=state.verified=true;
            EnabledCloud=Saved=true;BindTarget(state);Build();
            if(KeyBox.Visible || buttons.Exists(b=>(string)b.Tag=="paste-key"))
                throw new Exception("Enabled model should show saved status, not an empty key field");
            Capture("enabled");
            state.enabled=state.verified=EnabledCloud=false;
            state.reason="network";
            BindTarget(state);Build();
            if(KeyBox.Visible || !KeyBox.ReadOnly || CanUseSaved("enable") || CanUseSaved("test") ||
               !CanUseSaved("delete") || !AiSubtitle.Contains("授权") ||
               buttons.Exists(b=>(string)b.Tag=="enable" || (string)b.Tag=="paste-key" || (string)b.Tag=="save"))
                throw new Exception("Paused grant should not request a new key or another enable approval");
            Capture("resume-pending");
            PressForTest("resume-model");
            if(lastCommand!="resume-model" || Confirming!="")throw new Exception("Resume should not request a second grant");
            state.mode="paused";state.activity="privacy";state.reason=null;
            BindTarget(state);Build();
            if(KeyBox.Visible || !buttons.Exists(b=>(string)b.Tag=="resume-model" && !b.Enabled) ||
               !buttons.Exists(b=>(string)b.Tag=="disable" && b.Enabled) || !PauseDetail.Contains("暂停"))
                throw new Exception("Privacy pause should block recovery but not revocation");
            state.mode="offline";state.activity="active";state.reason="budget_clock";state.budget.stopped=true;
            BindTarget(state);Build();
            if(!PauseDetail.Contains("本机时间") || KeyBox.Visible || !CanUseSaved("delete"))
                throw new Exception("Ledger failure incorrectly handled as a reconnect");
            state.reason="budget";state.budget.stopped=true;Remaining="0.00";
            BindTarget(state);Build();Capture("resume-budget");
            if(KeyBox.Visible || !buttons.Exists(b=>(string)b.Tag=="resume-model") ||
               !buttons.Exists(b=>(string)b.Tag=="disable" && b.Enabled) || !AiSubtitle.Contains("授权"))
                throw new Exception("Budget error hid the retained grant or its revocation");
            PressForTest("disable");
            if(lastCommand!="disable")throw new Exception("Paused grant not revocable");
            state.reason=null;state.budget.stopped=false;Remaining="0.018";
            state.auto_resume=saved[0].auto_resume=false;BindTarget(state);Build();
            if(!KeyBox.Visible || !CanUseSaved("enable") || buttons.Exists(b=>(string)b.Tag=="resume-model"))
                throw new Exception("Revoking did not restore manual control");
            state.auto_resume=saved[0].auto_resume=state.enabled=state.verified=EnabledCloud=true;
            state.budget.stopped=true;Remaining="0.00";BindTarget(state);Build();Capture("budget-stop");
            state.budget.stopped=false;Remaining="0.018";BindTarget(state);Build();
            Mode="回复异常";Build();Capture("request-failed");Mode="离线规则";
            Confirming="delete";Build();Capture("delete");ClearApproval();Build();
            PressForTest("model");PressForTest("target-apply");
            if(Dirty || !EnabledCloud || KeyBox.Visible)throw new Exception("No-op invalidated active model");
            PressForTest("profiles");
            if(KeyBox.Visible || !ChoosingProfile || buttons.Find(b=>(string)b.Tag=="select-"+saved[0].id).Enabled)
                throw new Exception("Saved picker selection");
            Capture("profiles");
            OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,0,0,-120));
            if(!buttons.Exists(b=>(string)b.Tag=="select-"+saved[5].id && b.Enabled))
                throw new Exception("Profile page");
            Shortcut(Keys.PageUp);
            if(profilePage!=0)throw new Exception("Profile page up");
            PressForTest("profiles-next");PressForTest("profiles-prev");PressForTest("profiles-back");
            if(ChoosingProfile || KeyBox.Visible || !KeyBox.ReadOnly)throw new Exception("Active profile");
            PressForTest("add-model");Shortcut(Keys.Escape);
            if(EditingTarget || Dirty || !EnabledCloud)throw new Exception("Esc cancelled active model");
            PressForTest("add-model");
            PressForTest("provider-"+Array.FindIndex(catalog,c=>c.id=="minimax"));
            if(!Dirty || !EnabledCloud || KeyBox.ReadOnly || !KeyBox.Visible || !buttons.Exists(b=>(string)b.Tag=="save" && b.Enabled))
                throw new Exception("Add profile while connected");
            state.enabled=state.saved=state.has_key=state.auto_resume=state.verified=false;
            state.profiles=null;state.profile_id=null;Dirty=EnabledCloud=Saved=false;
            Feedback="";BindTarget(state);Build();
        }
        void CheckDpiChange() {
            if(Width!=WidthUnits)return;
            var area=new Rectangle(SystemInformation.VirtualScreen.Left-4800,0,2800,1900);
            Point here=Location;
            Action<float> move=ratio=>{
                ChangeDpi(area,here,ratio);
                if(!area.Contains(Bounds) || Width!=(int)Math.Round(WidthUnits*ratio) ||
                    Height!=(int)Math.Round(HeightUnits*ratio))throw new Exception("Moving to another DPI");
            };
            KeyBox.Text="synthetic-dpi";
            int revision=KeyRevision;
            ChangeDpi(area,here,1.25f,true);
            if(Left!=area.Left+(area.Width-Width)/2 || Top!=area.Top+(area.Height-Height)/2)
                throw new Exception("Initial monitor centering");
            move(1.75f);move(1f);
            ExpectKey("synthetic-dpi","DPI");
            if(KeyRevision!=revision)throw new Exception("DPI changed key revision");
            Erase();
            PressForTest("model");modelField.Text="test-draft";
            move(1.5f);move(1f);
            if(modelField.Text!="test-draft")throw new Exception("DPI lost edit");
            PressForTest("target-cancel");
            Confirming="test";Build();PressForTest("credits");
            move(1.25f);move(1f);
            if(Agreed || !credits.Checked || charges.Checked || submit.Enabled)throw new Exception("DPI changed consent");
            ClearApproval();Build();
        }
        void CheckLateStatus(LocalAiStatus state) {
            var before=Target.base_url;
            KeyBox.Text="synthetic-late";
            var replacement=new LocalAiStatus{model="local",base_url="http://127.0.0.1:11434/v1",provider="local",
                providers=state.providers,budget=state.budget,max_output_tokens=1024};
            BindTarget(replacement);Build();
            if(!Dirty || !Warning || Target.base_url!=before || Target.provider!=state.provider ||
                KeyBox.Text!="synthetic-late")throw new Exception("Delayed status reassigned a draft credential");
            Erase();Dirty=Warning=false;Feedback="";BindTarget(state);Build();
        }
        void Shortcut(Keys key) {
            var msg=Message.Create(Handle,0x0100,(IntPtr)(int)(key&Keys.KeyCode),IntPtr.Zero);
            if(!ProcessCmdKey(ref msg,key))throw new Exception("Missing settings shortcut "+key);
        }
        void TestPages(LocalAiStatus state) {
            Feedback="";Warning=false;BindTarget(state);
            ScreenText="3200 × 2000";Voice="日语";ChatStatus="本机加密";Invite=Ambient=true;
            Mode="服务中断";Ready=false;BindTarget(null);Build();Capture("unavailable");
            if(KeyBox.Visible || !buttons.Exists(b=>(string)b.Tag=="retry" && b.Enabled))
                throw new Exception("Model key exposed while local service is unavailable");
            Mode="离线规则";Ready=true;StorageFault=true;BindTarget(state);Build();Capture("storage-fault");
            if(KeyBox.Visible || buttons.Exists(b=>(string)b.Tag=="save" && b.Enabled))
                throw new Exception("Unreadable configuration could be overwritten");
            StorageFault=false;Build();
            Shortcut(Keys.Control|Keys.S);
            if(pasteIssue=="" || KeyBox.TextLength!=0)throw new Exception("Missing API key warning");
            Erase();
            PressForTest("budget");Capture("budget");
            Shortcut(Keys.Escape);
            if(!KeyBox.Visible || Dirty)throw new Exception("Esc changed the budget");
            PressForTest("budget");PressForTest("limit-3");
            if(!Dirty || Limit!="0.10" || !KeyBox.Visible)throw new Exception("Budget selection");
            Dirty=false;Limit="0.02";Budget="$0.02   ·   256 tokens";Feedback="";BindTarget(state);Build();
            KeyBox.Text="synthetic-unusable";
            Shortcut(Keys.Control|Keys.Tab);
            if(Page!=1 || KeyBox.TextLength!=0 || KeyBox.Visible)throw new Exception("Keyboard navigation purge");
            Capture("character");
            foreach(string id in new[]{"outfit-lab","outfit-classic"})
                if(!buttons.Exists(b=>(string)b.Tag==id && b.Visible && b.Enabled))throw new Exception("Missing "+id);
            Classic=true;Build();Capture("character-classic");
            if((buttons.Find(b=>(string)b.Tag=="outfit-classic").AccessibilityObject.State&AccessibleStates.Checked)==0)
                throw new Exception("Classic outfit selection");
            MiniSpeechAllowed=true;Voice="MiniMax";Build();Capture("voice");
            Shortcut(Keys.Control|Keys.D3);Capture("display");
            Classic=false;
            PlainBackdrop=true;ActorPercent=58;ActorPosition="left";Build();Capture("display-plain");
            PlainBackdrop=false;ActorPercent=80;ActorPosition="right";Build();Capture("display-right");
            ActorPosition="center";ActorPercent=72;
            Shortcut(Keys.Control|Keys.D4);Capture("interaction");
            foreach(string id in new[]{"invite","ambient","pause","stroll","pace-0","pace-1","pace-2"})
                if(!buttons.Exists(b=>(string)b.Tag==id && b.Visible && b.Enabled))throw new Exception("Missing "+id);
            foreach(string id in new[]{"tab3","ambient","pace-2"}) {
                var a=buttons.Find(b=>(string)b.Tag==id).AccessibilityObject;
                var expected=id=="tab3"?AccessibleRole.PageTab:id=="ambient"?AccessibleRole.CheckButton:AccessibleRole.RadioButton;
                if(a.Role!=expected || (a.State&(id=="tab3"?AccessibleStates.Selected:AccessibleStates.Checked))==0)
                    throw new Exception("Accessibility state for "+id);
            }
            Ambient=false;Build();Capture("quiet");
            if(buttons.Exists(b=>((string)b.Tag).StartsWith("pace-") && b.Enabled))throw new Exception("Pace enabled");
            if(buttons.Exists(b=>(string)b.Tag=="stroll" && b.Enabled))throw new Exception("Stroll enabled");
            Shortcut(Keys.Control|Keys.D5);Capture("privacy");
            if(!buttons.Exists(b=>(string)b.Tag=="history" && b.Enabled))throw new Exception("Missing history");
            if(!StepChoice("tab4",1) || Page!=5 || !StepChoice("tab5",-1) || Page!=4)
                throw new Exception("Arrow navigation");
            PressForTest("tab5");Capture("about");
            Shortcut(Keys.Control|Keys.Shift|Keys.Tab);
            if(Page!=4)throw new Exception("Reverse navigation");
            Voice="静音";Welcome=true;Build();Capture("welcome");
        }
        void Test(LocalAiStatus status) {
            Ready=true;
            Mode="离线规则";
            BindTarget(status);
            Budget="$0.02   ·   256 tokens";
            Build();Show();
            if(!KeyBox.Visible || !KeyBox.UseSystemPasswordChar || KeyBox.TextLength!=0)throw new Exception("Key");
            Capture("settings");
            CheckDpiChange();CheckLateStatus(status);
            TestPages(status);Welcome=false;Page=0;Voice="静音";MiniSpeechAllowed=false;Build();
            TestPaste();
            TestProfiles(status);
            KeyBox.Text="dummy";
            PressForTest("model");
            if(!EditingTarget || KeyBox.Visible)throw new Exception("Edit panel");
            PressForTest("provider-picker");
            Capture("providers");
            TestMiniMax();
            PressForTest("provider-"+Array.FindIndex(catalog,c=>c.id=="local"));
            modelField.Text="qwen3:8b";
            Capture("local");
            PressForTest("target-apply");
            if(EditingTarget || !Dirty || KeyBox.TextLength!=0 || Model!="qwen3:8b" || Target.provider!="local")
                throw new Exception("Local failed");
            Confirming="enable";Build();CheckDisclosure("向本机服务");ClearApproval();Build();
            PressForTest("model");
            PressForTest("provider-picker");
            PressForTest("provider-"+Array.FindIndex(catalog,c=>c.id=="custom"));
            addressField.Text="http://example.org/v1";modelField.Text="org/model-1";
            PressForTest("target-apply");
            if(!EditingTarget || !Warning)throw new Exception("Bad URL");
            if(addressField.ReadOnly || !addressField.ShortcutsEnabled || modelField.ReadOnly || !modelField.ShortcutsEnabled)
                throw new Exception("Editable provider fields do not support paste");
            // The string overload directly replaces the selection without clipboard I/O.
            addressField.SelectAll();
            addressField.Paste("https://example.org/v1");
            PressForTest("target-apply");
            if(EditingTarget || !Dirty || Model!="org/model-1" || Target.provider!="custom" ||
                Target.base_url!="https://example.org/v1")
                throw new Exception("Custom failed");
            Dirty=false;Feedback="";Confirming="test";Charge="0.008";Remaining="0.02";
            Build();
            Capture("test");
            if(Agreed)throw new Exception("No default opt-in");
            PressForTest("credits");PressForTest("approved");
            if(!Agreed)throw new Exception("Agreement");
            ClearApproval();Build();
            PressForTest("model");PressForTest("provider-picker");
            PressForTest("provider-"+Array.FindIndex(catalog,c=>c.id=="anthropic"));
            Capture("anthropic");
            PressForTest("tab1");
            if(EditingTarget || aiEdits.Count!=0 || KeyBox.Visible)throw new Exception("Switch tab");
        }
        [STAThread] static int Main(string[] args){
            try {
                Program.Root=args[0];
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                var state=new JavaScriptSerializer().Deserialize<LocalAiStatus>(File.ReadAllText("status.json"));
                foreach(double ratio in new[]{0.75,1.0,1.25,1.5,1.75,2.0,2.5}){
                    var area=new Rectangle(SystemInformation.VirtualScreen.Left-4000,64,
                                           (int)Math.Round(WidthUnits*ratio),(int)Math.Round(HeightUnits*ratio));
                    DesktopSettings host=null;
                    using(host=new DesktopSettings(area,id=>{host.lastCommand=id;host.EditTarget(id);})) {
                        host.Test(state);
                        if(host.ClientSize!=area.Size)throw new Exception("Clamped at "+ratio+": "+host.ClientSize);
                    }
                }
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
"""


@unittest.skipUnless(os.name == "nt", "WinForms")
class SettingsEditor(unittest.TestCase):
    def test_editor_offscreen(self):
        desktop = ROOT / "desktop"
        directory = Path(self.enterContext(tempfile.TemporaryDirectory()))
        data = {"model":"gpt-6-luna", "provider":"openai", "providers":CATALOG,
                "max_output_tokens":256, "base_url":CATALOG[0]["base_url"], "budget":{"window":"cumulative"},
                "input_usd_m":"", "output_usd_m":""}
        (directory/"status.json").write_text(json.dumps(data), encoding="utf-8")
        contract = (desktop/"Preferences.cs").read_text("utf-8-sig")
        contract = contract[contract.index("internal sealed class LocalAiStatus"):
                            contract.index("internal sealed partial class ControlWindow")]
        (directory/"Host.cs").write_text(HARNESS + "\nnamespace Amadeus {\n"+contract+"\n}\n", encoding="utf-8-sig")
        compiler = Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        options = dict(cwd=directory, creationflags=subprocess.CREATE_NO_WINDOW, capture_output=True,
                       stdin=subprocess.DEVNULL, timeout=100)
        result = subprocess.run([compiler, "/nologo","/platform:x64","/codepage:65001","/out:Test.exe",
                                 "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll","/r:System.Web.Extensions.dll",
                                 "Host.cs", desktop/"DesktopSettings.cs", desktop/"DesktopSettings.Ai.cs",
                                 desktop/"DesktopGlass.cs", desktop/"GlassArt.g.cs"], **options)
        self.assertEqual(result.returncode,0,result.stdout.decode(errors="replace")[-1400:])
        if os.getenv("AMADEUS_TEST_EDITOR_ART") == "1":
            (directory/"art").mkdir()
        result = subprocess.run([directory/"Test.exe", ROOT], **options)
        self.assertEqual(result.returncode,0,result.stderr.decode(errors="replace")[-1200:])
        if (directory/"art").is_dir():
            target = Path(tempfile.mkdtemp(prefix="amadeus-editor-"))
            for img in (directory/"art").glob("*.png"):
                img.rename(target/img.name)
            print(target)


if __name__ == "__main__":
    unittest.main()
