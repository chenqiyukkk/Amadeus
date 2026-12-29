using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Amadeus.OrbitV2;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        void TestOrbitComposition(Rectangle bounds) {
            if(!Program.Experience || !Program.NativeTest || bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException();
            NativeAssert(!OrbitEnabled && !RingRaised && !CanUseRing(),"no automatic desktop catalog or orbit lease");
            OpenQuickPanel("consent");
            AcceptRing();
            NativeAssert(!OrbitEnabled,"test host cannot consent or access user desktop items");
            var work=DesktopChrome.Interior(chromeWork,chromeScale);
            var card=ChatSpace(chromeWork,nativeActor,chromeScale,r=>true,true);
            using(var probe=new StockDrift(bounds,work,nativeActor,card,chromeScale)) {
                var motion=probe.Motion;
                for(int i=1;i<=30;i++)motion.Advance(i*100,false);
                double t=motion.Elapsed;
                var hit=motion.Slots()[0];
                var pt=new Point(hit.Bounds.Left+hit.Bounds.Width/2,hit.Bounds.Top+hit.Bounds.Height/2);
                motion.Enter(hit.Index,3001);
                for(int i=31;i<=37;i++)motion.Advance(i*100,false);
                NativeAssert(t>0 && t==motion.Elapsed && motion.ReadyToLook(3700) &&
                    !motion.Down(hit.Index,hit.Bounds,pt,false,3700) &&
                    motion.Down(hit.Index,hit.Bounds,pt,true,3700) &&
                    !motion.Up(hit.Index,hit.Bounds,new Point(pt.X+21,pt.Y),true,3750,new Size(4,4)),
                    "Tide 132s hover holds and untrusted or dragged clicks cancel");
                using(var frame=new Bitmap(Path.Combine(Program.Output,"native-centered.png"))) {
                    using(var g=Graphics.FromImage(frame)) {
                        menuBar.Composite(g,bounds.Location);dockBar.Composite(g,bounds.Location);
                        int count=probe.Draw(g,3700);
                        NativeAssert(count>=4,"Tide Shell stock icons clear actor, Dock and reserved chat count="+count);
                        var pill=new Rectangle(card.Left,card.Top+(card.Height-(int)(44*chromeScale))/2,
                            (int)(268*chromeScale),(int)(44*chromeScale));
                        foldedEntry.Place(pill,"和我聊聊…");
                        using(var b=new Bitmap(pill.Width,pill.Height)) {
                            foldedEntry.DrawToBitmap(b,foldedEntry.ClientRectangle);
                            g.TranslateTransform(pill.Left-bounds.Left,pill.Top-bounds.Top);
                            g.SetClip(foldedEntry.Region,System.Drawing.Drawing2D.CombineMode.Intersect);
                            g.DrawImageUnscaled(b,0,0);
                        }
                    }
                    frame.Save(Path.Combine(Program.Output,"desktop-orbit-fixture.png"),ImageFormat.Png);
                }
                motion.Leave(hit.Index,3800);motion.Advance(4500,true);
                NativeAssert(motion.Elapsed==t,"reduced motion keeps the same icon positions");
                motion.Advance(5200,false);
                NativeAssert(motion.Elapsed>t && !RingRaised,"Tide resumes without requesting Explorer lease or personal catalog");
            }
        }
        void CompositeDesktop(Rectangle bounds,string background,string name,bool stock) {
            if(!Program.Experience || bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Expected isolated surface");
            using(var frame=new Bitmap(Path.Combine(Program.Output,background+".png"))) {
                using(var g=Graphics.FromImage(frame)) {
                    menuBar.Composite(g,bounds.Location);
                    dockBar.Composite(g,bounds.Location);
                    var area=DesktopChrome.Interior(chromeWork,chromeScale);
                    var actor=nativeActor;
                    var block=foldedEntry.Bounds;
                    area.Offset(-bounds.X,-bounds.Y);actor.Offset(-bounds.X,-bounds.Y);block.Offset(-bounds.X,-bounds.Y);
                    if(stock)NativeReport.Write(DesktopShortcuts.CompositeForTest(g,area,actor,chromeScale,
                        r=>!r.IntersectsWith(block)));
                    foreach(Form item in new Form[]{foldedEntry,nativeChat,preferences}) {
                        if(item==null || !item.Visible)continue;
                        if(!bounds.Contains(item.Bounds)||item.ContainsFocus)throw new InvalidOperationException("Invalid popup");
                        using(var bitmap=new Bitmap(item.Width,item.Height)) {
                            item.DrawToBitmap(bitmap,item.ClientRectangle);
                            var state=g.Save();
                            g.TranslateTransform(item.Left-bounds.Left,item.Top-bounds.Top);
                            if(item.Region!=null)g.SetClip(item.Region,System.Drawing.Drawing2D.CombineMode.Intersect);
                            g.DrawImageUnscaled(bitmap,0,0);
                            g.Restore(state);
                        }
                    }
                }
                frame.Save(Path.Combine(Program.Output,name+".png"),ImageFormat.Png);
            }
        }
        void VerifyDesktopControls(Rectangle bounds) {
            if(!Program.Experience || bounds.IntersectsWith(SystemInformation.VirtualScreen))
                throw new InvalidOperationException("Expected isolated desktop");
            NativeReport.Write(DesktopBar.Verify(Program.Output));
            NativeReport.Write(DesktopVisibility.VerifyPolicy());
            NativeReport.Write(VerifyMenuStyle());
            NativeReport.Write(NativeInvite.Verify());
            NativeAssert(DesktopGlass.Ready,"sampled own two canvases for frosted glass");
            NativeReport.Write(DesktopShortcuts.Verify());
            foreach(float ratio in new[]{1f,1.25f,1.5f,1.75f,2f,2.25f,2.5f,3f}) {
                Func<int,int,int,int,Rectangle> at=(x,y,w,h)=>new Rectangle(
                    (int)Math.Round((x-1600)*ratio),(int)Math.Round(y*ratio),
                    (int)Math.Round(w*ratio),(int)Math.Round(h*ratio));
                var stage=at(0,0,1600,952);
                var actor=at(700,150,200,586);
                var clear=ChatSpace(stage,actor,ratio,r=>true);
                var interior=DesktopChrome.Interior(stage,ratio);
                if(clear.IsEmpty || clear.Left<actor.Right || !interior.Contains(clear) ||
                    Math.Abs(interior.Right-clear.Right-20*ratio)>1 ||
                    Math.Abs(AboveSubtitles(stage,ratio).Bottom-clear.Bottom-20*ratio)>1 ||
                    clear.Bottom>stage.Bottom-stage.Height*.14)
                    throw new InvalidOperationException("Chat must track the lower right work area at "+ratio);
                var icons=new[]{at(300,312,72,80),at(1230,312,72,80),at(300,706,72,80),at(1230,706,72,80)};
                Func<Rectangle,bool> fits=r=>Array.TrueForAll(icons,i=>!i.IntersectsWith(r));
                var card=ChatSpace(stage,actor,ratio,fits,false,icons);
                if(card.IsEmpty || card.Left<actor.Right || !fits(card) || !stage.Contains(card) ||
                    !ChatSpace(stage,actor,ratio,r=>false,false,icons).IsEmpty)
                    throw new InvalidOperationException("Irregular icon clearance at "+ratio);
            }
            NativeReport.Write("PASS irregular desktop-icon projections for chat at eight DPIs, negative monitor origin, blocked area refused");
            var reserved=new Rectangle(bounds.Left,bounds.Top,202,202);
            Func<Rectangle,bool> free=r=>chromeWork.Contains(r)&&!reserved.IntersectsWith(r);
            PlaceChrome(true,free);
            NativeAssert(menuBar.Visible && dockBar.Visible && foldedEntry.Visible && !foldedEntry.ContainsFocus &&
                !menuBar.ContainsFocus&&!dockBar.ContainsFocus && !menuBar.ShowInTaskbar &&
                !dockBar.ShowInTaskbar&&!foldedEntry.ShowInTaskbar && !menuBar.TopMost&&!dockBar.TopMost &&
                chromeWork.Contains(menuBar.Bounds)&&chromeWork.Contains(dockBar.Bounds)&&
                chromeWork.Contains(foldedEntry.Bounds),"offscreen live controls, folded edit, no activation or taskbar window");
            CompositeDesktop(bounds,"native-centered","desktop-folded",false);
            CompositeDesktop(bounds,"native-centered","desktop-stock",true);
            TestOrbitComposition(bounds);
            PlaceChrome(true,free);
            foreach(float s in new[]{1f,1.25f,1.5f,2f}) {
                var area=new Rectangle(-5100,20,(int)(1280*s),(int)(680*s));
                var box=SettingsBox(area,s,r=>true);
                if(box.IsEmpty || !area.Contains(box) || !SettingsBox(area,s,r=>false).IsEmpty)
                    throw new InvalidOperationException("Settings keep-out");
            }
            ShowPreferences(true);
            NativeAssert(preferences!=null && !preferences.ContainsFocus && preferences.Welcome &&
                !preferences.KeyBox.Visible && !preferences.ShowInTaskbar && !preferences.TopMost,
                "non-activating setup in local desktop area with no login");
            CompositeDesktop(bounds,"native-centered","desktop-welcome",false);
            preferences.PressForTest("later");
            NativeAssert(preferences.KeyBox.UseSystemPasswordChar && preferences.KeyBox.Visible &&
                preferences.KeyBox.TextLength==0 && !preferences.EnabledCloud,"offline AI panel has blank masked field");
            CompositeDesktop(bounds,"native-centered","desktop-preferences",false);
            foreach(string charge in new[]{"test","enable"}) {
                preferences.Confirming=charge;preferences.Build();
                NativeAssert(!preferences.Agreed,"no pre-approved "+charge);
                preferences.PressForTest("credits");
                NativeAssert(!preferences.Agreed,"credits alone cannot approve "+charge);
                preferences.PressForTest("credits");
                preferences.PressForTest("approved");
                NativeAssert(!preferences.Agreed,"payment alone cannot approve "+charge);
                preferences.PressForTest("credits");
                NativeAssert(preferences.Agreed,"separate confirmations required for "+charge);
                preferences.PressForTest("cancel");
                NativeAssert(!preferences.Agreed && preferences.Confirming=="","cancel clears "+charge);
            }
            preferences.KeyBox.Text="synthetic-unusable";
            preferences.PressForTest("tab1");
            NativeAssert(!preferences.KeyBox.Visible && preferences.KeyBox.TextLength==0,
                "leaving AI panel purges native field");
            for(int i=2;i<=5;i++) {
                preferences.PressForTest("tab"+i);
                if(i!=3)continue;
                preferences.PressForTest("ambient");
                NativeAssert(!ambientEnabled && !preferences.Ambient && !OrbitEnabled,
                    "ambient switch never grants icon permissions");
                CompositeDesktop(bounds,"native-centered","desktop-motion",false);
                preferences.PressForTest("ambient");
                NativeAssert(ambientEnabled && preferences.Ambient,"ambient switch on");
            }
            preferences.PressForTest("close");
            PlaceChrome(true,free);
            NativeAssert(preferences==null && foldedEntry.Visible,"all six sections reachable; closing restores desktop");
            foreach(var key in new[]{"layout","icons"})menuBar.TriggerForTest(key);
            foreach(var key in new[]{"screens","voice"})dockBar.TriggerForTest(key);
            dockBar.TriggerForTest("settings");
            NativeAssert(preferences!=null && preferences.Visible && !preferences.Welcome &&
                preferences.KeyBox.Visible && !preferences.ContainsFocus && !foldedEntry.Visible,
                "Dock gear opens the same native AI settings card without focus");
            preferences.PressForTest("close");
            PlaceChrome(true,free);
            dockBar.TriggerForTest("chat");
            NativeAssert(nativeChat!=null && nativeChat.Visible && !foldedEntry.Visible && nativeChat.Bounds==composerCard,
                "Dock chat expands at folded composer location");
            NativeAssert(nativeChat.Left>nativeActor.Right,"conversation sits to right of centered actor");
            nativeChat.TestDismiss(true);
            PlaceChrome(true,free);
            NativeAssert(foldedEntry.Visible && !nativeChat.Visible,"Esc returns to folded composer");
            menuBar.TriggerForTest("chat");
            PlaceChrome(true,free);
            NativeAssert(!foldedEntry.Visible && nativeChat.Visible,"top bar chat");
        }
    }
}
