using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Amadeus.OrbitV2;
using Amadeus.OrbitV3;
using Microsoft.Web.WebView2.Core;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        // Tests and recording exercise production layout, time and paint with Windows
        // stock glyphs only. No item list, paths, real input, lease or activation.
        sealed class StockDrift : IDisposable {
            [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
            struct StockInfo {
                internal uint Size;
                internal IntPtr Icon;
                internal int Index,Resource;
                [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]internal string PathIgnored;
            }
            [DllImport("shell32.dll")]static extern int SHGetStockIconInfo(int id,uint flags,ref StockInfo info);
            [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
            static Bitmap Stock(int id) {
                var info=new StockInfo{Size=(uint)Marshal.SizeOf(typeof(StockInfo))};
                if(SHGetStockIconInfo(id,0x100,ref info)<0 || info.Icon==IntPtr.Zero)
                    throw new InvalidOperationException("Stock icon unavailable "+id);
                try {using(var icon=Icon.FromHandle(info.Icon))return icon.ToBitmap();}
                finally {DestroyIcon(info.Icon);}
            }
            readonly List<OrbitEntry> icons=new List<OrbitEntry>();
            readonly Rectangle work,actor,card,screen;
            readonly float scale;
            internal readonly DriftMotion Motion;
            internal StockDrift(Rectangle display,Rectangle inside,Rectangle subject,Rectangle chat,float ratio) {
                if(!Program.Experience || !Program.NativeTest || display.IntersectsWith(SystemInformation.VirtualScreen))
                    throw new InvalidOperationException("Offscreen stock icons only");
                work=inside;actor=subject;card=chat;scale=ratio;screen=display;
                int[] ids={3,71,22,73,77,16,72,31,8,13,47,40,17,82};
                string[] names={"文件夹","音乐","搜索","视频","安全","打印机","图片","回收站","磁盘","网络","隐私","音乐光盘","局域网","应用"};
                try {
                    for(int i=0;i<ids.Length;i++)icons.Add(new OrbitEntry("stock-"+ids[i],names[i],Stock(ids[i])));
                    var plan=DriftLayout.Create(work,actor,card,scale,68,icons.Select(x=>x.Id).ToArray(),CurrentStyle.Tide);
                    if(plan==null || card.IsEmpty || !work.Contains(card))throw new InvalidOperationException("Tide clearance");
                    Motion=new DriftMotion(plan,icons.Count,132,0);
                } catch {Dispose();throw;}
            }
            internal int Draw(Graphics g,long now) {
                var state=g.Save();
                g.TranslateTransform(-screen.Left,-screen.Top);
                var slots=Motion.Slots();
                try {
                    foreach(var s in slots) {
                        var b=s.Bounds;
                        if(b.Width!=Motion.Layout.Size || b.Height!=b.Width || !work.Contains(b) ||
                            b.IntersectsWith(actor) || b.IntersectsWith(card) || b.IntersectsWith(Motion.Layout.Pager))
                            throw new InvalidOperationException("Tide overlaps reserved area");
                        using(var tile=DriftArt.Tile(icons[s.Index],b.Width,Motion.Heat(s.Index),false))
                            g.DrawImage(tile,b);
                    }
                    using(var bar=DriftBar.Bar(Motion,-1))g.DrawImage(bar,Motion.Layout.Pager);
                    if(Motion.ReadyToLook(now)) {
                        var label=icons[Motion.Attention].Label;
                        var r=DriftLabels.Place(work,actor,card,Motion.Layout.Pager,slots,Motion.Attention,scale,label);
                        if(!r.IsEmpty)using(var name=DriftArt.Nameplate(r.Size,label))g.DrawImage(name,r);
                    }
                    return slots.Length;
                } finally {g.Restore(state);}
            }
            internal void Advance(long now,bool show,ControlWindow owner) {
                var m=Motion;
                if(show && now>=300 && now<900) {
                    if(m.Hover<0)m.Enter(m.Slots()[0].Index,now);
                    if(m.ReadyToLook(now)) {
                        var b=m.Slots()[0].Bounds;
                        owner.RingLook((b.Left+b.Width*.5-screen.Left)/screen.Width,(b.Top+b.Height*.5-screen.Top)/screen.Height);
                    }
                } else if(m.Hover>=0) {
                    m.Leave(m.Hover,now);owner.RingLook(Double.NaN,Double.NaN);
                }
                m.Advance(now,!show);
            }
            public void Dispose(){foreach(var item in icons)item.Icon.Dispose();icons.Clear();}
        }
        StockDrift filmDrift;
        bool filmSpace;
        bool DriftFrame {get{return Program.Experience && filmDrift!=null && preferences==null &&
            current.state!="speaking" && !manual && !covered && chromeVisible;}}

        // The only source of background pixels is the private test WebView.
        // Composite only the five known app-owned controls, never the desktop,
        // shortcuts, Explorer, input devices, or the machine's cursor.
        void GuardProductFilm(Rectangle bounds)
        {
            if(!Program.Record || !Program.Experience || !Program.NativeTest || !Program.Verify ||
                !Program.Local || Program.SimulatedOnline || soundEnabled || optedIn || closed ||
                !service || !LocalAlive || backend==null || backend.Memory || liveProvider!="mock" ||
                !DesktopGlass.Ready || DesktopGlass.ClearScene.Key!=bounds ||
                conversation==null || conversation.CloudApproved || Player==null || !Player.Ready ||
                Player.Paused || !Player.Wallpaper || !Player.Animated2D || Player.Placeholder ||
                Player.Core.Source!=Player.Url || bounds.Width<=0 || bounds.Height<=0 ||
                bounds.IntersectsWith(SystemInformation.VirtualScreen) || !bounds.Contains(chromeWork) ||
                !Program.Data.StartsWith(Path.Combine(Program.Home,@".cache\acceptance\"),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Product recording requires the silent, volatile, offscreen mock fixture.");
            foreach(Form form in new Form[]{menuBar,dockBar,foldedEntry,nativeChat,preferences})
                if(form!=null && form.Visible && (form.ContainsFocus || !bounds.Contains(form.Bounds)))
                    throw new InvalidOperationException("Unexpected popup position or focus in recording.");
            if(preferences!=null && (preferences.KeyBox.TextLength!=0 || preferences.EnabledCloud))
                throw new InvalidOperationException("Expected blank offline settings.");
        }

        Bitmap ProductLayers(Rectangle bounds,Size size,long time)
        {
            var layer=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            try {
                using(var g=Graphics.FromImage(layer)) {
                    g.ScaleTransform(size.Width/(float)bounds.Width,size.Height/(float)bounds.Height);
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    menuBar.Composite(g,bounds.Location);
                    dockBar.Composite(g,bounds.Location);
                    if(filmDrift!=null) {
                        bool show=DriftFrame;
                        filmDrift.Advance(time,show,this);
                        if(show)filmDrift.Draw(g,time);
                    }
                    foreach(Form form in new Form[]{foldedEntry,nativeChat,preferences}) {
                        if(form==null || !form.Visible)continue;
                        using(var print=new Bitmap(form.Width,form.Height)) {
                            form.DrawToBitmap(print,form.ClientRectangle);
                            var state=g.Save();
                            g.TranslateTransform(form.Left-bounds.Left,form.Top-bounds.Top);
                            if(form.Region!=null)g.SetClip(form.Region,CombineMode.Intersect);
                            g.DrawImage(print,new Rectangle(0,0,form.Width,form.Height));
                            g.Restore(state);
                        }
                    }
                }
                return layer;
            } catch { layer.Dispose();throw; }
        }

        // The worker only owns a JPEG and a frozen overlay. All WinForms/WebView
        // operations stay on the UI thread. Limit queued images in RecordProduct.
        static void SaveProductFrame(byte[] jpeg,Bitmap layer,Size source,string path,ImageCodecInfo codec)
        {
            using(layer)
            using(var buffer=new MemoryStream(jpeg,false))
            using(var view=Image.FromStream(buffer,false,false))
            using(var frame=new Bitmap(layer.Width,layer.Height,PixelFormat.Format24bppRgb)) {
                if(view.Size!=source || view.RawFormat.Guid!=ImageFormat.Jpeg.Guid)
                    throw new InvalidDataException("Unexpected product surface size or image type.");
                using(var graphics=Graphics.FromImage(frame)) {
                    graphics.InterpolationMode=InterpolationMode.Bilinear;
                    graphics.PixelOffsetMode=PixelOffsetMode.Half;
                    graphics.DrawImage(view,new Rectangle(0,0,frame.Width,frame.Height),
                        0,0,view.Width,view.Height,GraphicsUnit.Pixel);
                    graphics.DrawImageUnscaled(layer,0,0);
                }
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var quality=new EncoderParameters(1)) {
                    quality.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,94L);
                    frame.Save(file,codec,quality);
                }
            }
        }

        async Task RecordProduct(Rectangle bounds)
        {
            GuardProductFilm(bounds);
            filmSpace=true;
            try {
                PlaceChrome(true,r=>true);
                using(filmDrift=new StockDrift(bounds,DesktopChrome.Interior(chromeWork,chromeScale),nativeActor,composerCard,chromeScale)) {
                    NativeReport.Write("Film stock source=SHGetStockIconInfo count=14 drift=Tide referenceSeconds=132 speed=1x desktopCatalog=false");
                    await CaptureProduct(bounds);
                }
            } finally {
                filmDrift=null;filmSpace=false;RingLook(Double.NaN,Double.NaN);
                PlaceChrome(true,r=>true);
            }
        }
        async Task<byte[]> ProductJpeg(bool scaled,Rectangle bounds) {
            GuardProductFilm(bounds);
            if(scaled) {
                // Controlled test document only, using the existing local WebView.
                // Clip is in CSS pixels; reduce only the recorded copy at source.
                var json=new System.Web.Script.Serialization.JavaScriptSerializer();
                var response=await Player.Core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot",
                    "{\"format\":\"jpeg\",\"quality\":94,\"fromSurface\":true,\"optimizeForSpeed\":true,"+
                    "\"clip\":{\"x\":0,\"y\":0,\"width\":1600,\"height\":1000,\"scale\":0.5}}");
                return Convert.FromBase64String(json.Deserialize<Dictionary<string,string>>(response)["data"]);
            }
            using(var data=new MemoryStream()) {
                await Player.Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg,data);
                return data.ToArray();
            }
        }
        async Task CaptureProduct(Rectangle bounds)
        {
            GuardProductFilm(bounds);
            await InterruptTurn(false);
            nativeChat.Conceal();
            chatBook.Items.Clear();
            nativeChat.Latest();
            PlaceChrome(true,r=>true);
            GuardProductFilm(bounds);
            if(!foldedEntry.Visible || !menuBar.Visible || !dockBar.Visible || busy || chatBook.Pending ||
                nativeChat.Visible || preferences!=null || switching || (shelf!=null && shelf.Visible))
                throw new InvalidOperationException("Expected restored folded controls.");
            string name="product-film-"+Guid.NewGuid().ToString("N");
            string directory=Path.Combine(Program.Output,name);
            if((File.GetAttributes(Program.Output)&FileAttributes.ReparsePoint)!=0 || Directory.Exists(directory))
                throw new IOException("Invalid recording target.");
            Directory.CreateDirectory(directory);
            if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Redirected recording directory.");
            var size=new Size(Math.Min(1600,bounds.Width),0);
            size.Height=(int)Math.Round(size.Width*bounds.Height/(double)bounds.Width);
            var codec=ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==ImageFormat.Jpeg.Guid);
            NativeReport.Write("Product film directory="+name+" size="+size.Width+"x"+size.Height+
                " source=WebView2-JPEG+native-controls audio=none");
            var jobs=new Queue<Task>();
            int count=0,firstTen=0,phase=0,waiting=0,spoken=0,settings=0;
            long last=0,lastTen=0,gap=0;
            int responses=conversation.Responses;
            bool caption=false;
            Exception failure=null;
            var evidence=new List<string>{"file,start_ms,capture_end_ms,phase,chat_pending,speaking,settings"};
            // Warm the capture API before setting the zero epoch. Never invent or respace samples.
            bool scaled=false;
            if(bounds.Size==new Size(3200,2000) && chromeScale==2f) {
                try {
                    using(var warm=new MemoryStream(await ProductJpeg(true,bounds)))
                    using(var test=Image.FromStream(warm))scaled=test.Size==size;
                } catch(Exception e) {
                    NativeReport.Write("local capture fallback="+e.GetType().Name);
                }
            }
            var source=scaled?size:bounds.Size;
            NativeReport.Write("Film local image source="+(scaled?"WebView2 CDP scaled copy":"CapturePreviewAsync")+
                " glassRevision="+DesktopGlass.Revision+" surface="+bounds.Size);
            if(!scaled)await ProductJpeg(false,bounds);
            var timer=Stopwatch.StartNew();
            try {
                while(timer.ElapsedMilliseconds<10300) {
                    if(jobs.Count>=3)await jobs.Dequeue();
                    GuardProductFilm(bounds);
                    long t=timer.ElapsedMilliseconds;
                    if(phase==0 && t>=730) {
                        dockBar.HoverForTest("chat");phase++;
                    } else if(phase==1 && t>=1500) {
                        dockBar.HoverForTest(null);
                        dockBar.TriggerForTest("chat");
                        PlaceChrome(true,r=>true);
                        if(!nativeChat.Visible || foldedEntry.Visible)throw new InvalidOperationException("Chat did not expand.");
                        phase++;
                    } else if(phase==2 && t>=2010) {
                        nativeChat.Draft.Text="你";phase++;
                    } else if(phase==3 && t>=2350) {
                        nativeChat.Draft.Text="你好";phase++;
                    } else if(phase==4 && t>=2950) {
                        if(!nativeChat.Visible || nativeChat.Draft.Text!="你好" || !nativeChat.SendButton.Enabled)
                            throw new InvalidOperationException("Unexpected greeting editor.");
                        nativeChat.SendButton.PerformClick();phase++;
                    } else if(phase==5 && t>=6030 && !busy && !chatBook.Pending) {
                        if(conversation.Responses!=responses+1 || conversation.LastSource!="mock" || chatBook.Items.Count!=1)
                            throw new InvalidOperationException("Expected exactly one offline greeting.");
                        nativeChat.TestDismiss(true);
                        PlaceChrome(true,r=>true);phase++;
                    } else if(phase==6 && t>=6420) {
                        dockBar.HoverForTest("settings");phase++;
                    } else if(phase==7 && t>=7050) {
                        dockBar.HoverForTest(null);
                        dockBar.TriggerForTest("settings");
                        if(preferences==null || !preferences.Visible)throw new InvalidOperationException("No settings panel.");
                        phase++;
                    } else if(phase==8 && t>=9140) {
                        preferences.PressForTest("close");
                        PlaceChrome(true,r=>true);phase++;
                    }

                    GuardProductFilm(bounds);
                    bool wait=nativeChat.Visible && chatBook.Pending && nativeChat.SendButton.Text=="取消";
                    bool talk=nativeChat.Visible && current.state=="speaking" && !chatBook.Pending &&
                        !String.IsNullOrWhiteSpace(current.text) && nativeChat.Body.Text.Contains(current.text);
                    bool prefs=preferences!=null && preferences.Visible;
                    long stamp=count==0 ? 0 : timer.ElapsedMilliseconds;
                    if(count>0 && stamp<=last) { await Task.Delay(1); continue; }
                    string file="frame-"+stamp.ToString("D6",CultureInfo.InvariantCulture)+".jpg";
                    string path=Path.Combine(directory,file);
                    // Snapshot synchronous UI state first, including short-lived pending
                    // feedback. Only the browser and its own animation clock supply the page.
                    var layer=ProductLayers(bounds,size,stamp);
                    try {
                        byte[] jpeg=await ProductJpeg(scaled,bounds);
                        long end=timer.ElapsedMilliseconds;
                        jobs.Enqueue(Task.Run(()=>SaveProductFrame(jpeg,layer,source,path,codec)));
                        evidence.Add(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6}",
                            file,stamp,end,phase,wait?1:0,talk?1:0,prefs?1:0));
                    } catch { layer.Dispose();throw; }
                    if(wait)waiting++;
                    if(prefs)settings++;
                    if(talk) {
                        spoken++;
                        if(!caption && spoken%3==0) {
                            var layout=LayoutData(await NativeLayout.Measure(Player));
                            caption=layout.safe && layout.caption!=null && layout.caption.top>layout.feetY;
                        }
                    }
                    if(stamp<10000) {
                        firstTen++;
                        gap=Math.Max(gap,stamp-lastTen);
                        lastTen=stamp;
                    }
                    last=stamp;count++;
                    int delay=(int)(stamp+33-timer.ElapsedMilliseconds);
                    if(delay>0)await Task.Delay(delay);
                }
            } catch(Exception ex) { failure=ex; }
            await Task.WhenAll(jobs);
            File.WriteAllLines(Path.Combine(directory,"timing.csv"),evidence);
            gap=Math.Max(gap,10000-lastTen);
            NativeReport.Write("Product film directory="+name+" frames="+count+" lastMs="+last+
                " first10s="+firstTen+" last10sMs="+lastTen+" maxGapMs="+gap+
                " waiting="+waiting+" reply="+spoken+" caption="+caption+" settings="+settings+
                " phase="+phase+" encode=encode-product.py evidence=timing.csv");
            if(failure!=null)throw new InvalidOperationException("Product film capture failed.",failure);
            if(phase!=9 || !foldedEntry.Visible || nativeChat.Visible || preferences!=null ||
                conversation.Responses!=responses+1 || conversation.LastSource!="mock")
                throw new InvalidOperationException("Incomplete silent recording sequence.");
            if(waiting==0 || spoken==0 || !caption || settings==0)
                NativeReport.Write("Product film: inspect measured phase coverage before encoding.");
        }
    }
}
