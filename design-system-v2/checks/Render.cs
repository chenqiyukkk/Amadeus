using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Diagnostics;
using Amadeus.ClearUI;

static class Render
{
    static readonly string Out=Path.Combine(Samples.Root,"proof");
    static readonly StringBuilder report=new StringBuilder();
    static void Log(string text) {Console.WriteLine(text);report.AppendLine(text);}
    static void Assert(bool ok,string what) {if(!ok)throw new InvalidOperationException(what);}
    static int Different(Bitmap before,Bitmap after,Rectangle slot){
        int count=0;
        for(int y=slot.Top;y<slot.Bottom;y++)for(int x=slot.Left;x<slot.Right;x++)
            if(before.GetPixel(x,y)!=after.GetPixel(x,y))count++;
        return count;
    }
    static void Measure(ClearChat chat,string name){
        var ms=new double[31];
        using(var output=new Bitmap(chat.Width,chat.Height)){
            var watch=new Stopwatch();
            for(int i=-5;i<ms.Length;i++){
                watch.Restart();
                chat.DrawToBitmap(output,chat.ClientRectangle);
                watch.Stop();
                if(i>=0)ms[i]=watch.Elapsed.TotalMilliseconds;
            }
        }
        Array.Sort(ms);
        Log(name+" / cached WinForms DrawToBitmap, text and children, n=31, median "+ms[15].ToString("F3")+" ms, p95 "+ms[29].ToString("F3")+" ms.");
    }
    static void Board(Bitmap wallpaper,string scene,Rectangle card){
        const int w=1076,h=1024,gap=18,start=140;
        var crop=Rectangle.Inflate(card,100,100);
        using(var sheet=new Bitmap(3*w+4*gap,h+start+gap))
        using(var g=Graphics.FromImage(sheet))
        using(var title=new Font("Microsoft YaHei UI",37,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var note=new Font("Microsoft YaHei UI",23,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(Color.FromArgb(28,45,57)))
        using(var muted=new SolidBrush(Color.FromArgb(71,92,109))){
            g.Clear(Color.FromArgb(242,245,247));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var subtitle=new[]{"接近透明　·　4.7% 轻染色","增强磨砂　·　19.9% 轻染色","系统前景与实色背景"};
            var names=new[]{"Clear　清透","Frost　柔雾","Contrast　高对比"};
            for(int i=0;i<3;i++){
                int x=gap+(w+gap)*i;
                g.DrawString(names[i],title,ink,x+18,27);
                g.DrawString(subtitle[i],note,muted,x+20,82);
                g.DrawImage(wallpaper,new Rectangle(x,start,w,h),crop,GraphicsUnit.Pixel);
                string id=scene+"-"+((GlassStyle)i).ToString().ToLowerInvariant();
                using(var content=new Bitmap(Path.Combine(Out,id+".png")))
                    Samples.Compose(g,content,new Rectangle(x+100,start+100,card.Width,card.Height),2);
            }
            sheet.Save(Path.Combine(Out,"compare-"+scene+".png"),ImageFormat.Png);
        }
    }
    static void Raise(Control control,string name,EventArgs args) {
        var m=control.GetType().GetMethod("On"+name,BindingFlags.Instance|BindingFlags.NonPublic);
        m.Invoke(control,new object[]{args});
    }
    sealed class Isolated : Form {
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
        internal Isolated() {
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=false;
            Bounds=new Rectangle(SystemInformation.VirtualScreen.Left-4500,-3200,876,824);
        }
    }
    [STAThread]
    static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Directory.CreateDirectory(Out);
        using(var owner=new Isolated())
        using(var c=new ClearChat(new TextBox())) {
            owner.Controls.Add(c);c.Size=owner.ClientSize;
            Assert(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"offscreen parent");
            owner.Show();Application.DoEvents();
            Assert(!owner.ContainsFocus&&!owner.TopMost,"no activation");
            int revision=0;
            var monitor=new Rectangle(-3200,-360,3200,2000);
            var pos=new Rectangle(1992,430,876,824);
            var card=pos;card.Offset(monitor.Location);
            foreach(var scene in new[]{"host","light","busy"}){
                using(var bmp=new Bitmap(Samples.Asset(scene))){
                    Assert(bmp.Size==monitor.Size,"scene size");
                    foreach(GlassStyle style in Enum.GetValues(typeof(GlassStyle))){
                        string name=scene+"-"+style.ToString().ToLowerInvariant();
                        c.SetScene(bmp,monitor,card,2,++revision,style);
                        Samples.Show(c,0,false,"好，回来再聊。");
                        using(var view=Samples.Capture(c)){
                            view.Save(Path.Combine(Out,name+".png"),ImageFormat.Png);
                            if(style==GlassStyle.Clear)
                                using(var full=(Bitmap)bmp.Clone()){
                                    using(var g=Graphics.FromImage(full))Samples.Compose(g,view,pos,2);
                                    full.Save(Path.Combine(Out,scene+"-3200.png"),ImageFormat.Png);
                                }
                        }
                        Log(name+" / sampled minimum incl. local protection = "+c.LowestRatio.ToString("F2")+
                            ", contrast interventions (including repaints) = "+c.ProtectedRuns);
                        if(scene=="busy")Measure(c,name);
                        if(style!=GlassStyle.Clear)continue;
                        if(scene=="light"){
                            Samples.Show(c,1,true);
                            using(var wait=Samples.Capture(c))wait.Save(Path.Combine(Out,"waiting.png"));
                            Samples.Show(c,1);
                            var slot=c.Shelf.Bounds;
                            using(var normal=Samples.Capture(c)){
                                Raise(c.Shelf,"MouseEnter",EventArgs.Empty);
                                using(var hover=Samples.Capture(c)){
                                    hover.Save(Path.Combine(Out,"hover.png"));
                                    Assert(Different(normal,hover,slot)>200,"visible hover");
                                    Raise(c.Shelf,"MouseLeave",EventArgs.Empty);
                                    Raise(c.Shelf,"Enter",EventArgs.Empty);
                                    using(var focus=Samples.Capture(c)){
                                        focus.Save(Path.Combine(Out,"focus.png"));
                                        Assert(Different(hover,focus,slot)>200,"distinct focus");
                                        Raise(c.Shelf,"KeyDown",new KeyEventArgs(Keys.Space));
                                        using(var press=Samples.Capture(c))
                                            Assert(Different(focus,press,slot)>200,"visible key press");
                                        Raise(c.Shelf,"KeyUp",new KeyEventArgs(Keys.Space));
                                    }
                                    Raise(c.Shelf,"Leave",EventArgs.Empty);
                                }
                            }
                            Assert(c.Shelf.Bounds==slot&&!owner.ContainsFocus,"stationary hit bounds");
                            Log("Settings button: hover, Enter focus event and Space each visibly distinct (synthetic events, same bounds).");
                        }
                        Samples.Show(c,2);
                        int max=c.Body.MaxScroll;Assert(max>0,"long text");
                        c.Body.ScrollTo(0);
                        if(scene=="busy")using(var top=Samples.Capture(c))top.Save(Path.Combine(Out,"long-start.png"));
                        Raise(c.Body,"MouseWheel",new MouseEventArgs(MouseButtons.None,0,30,30,-120));
                        Assert(c.Body.ScrollOffset>0,"wheel");
                        Raise(c.Body,"KeyDown",new KeyEventArgs(Keys.End));
                        Assert(c.Body.ScrollOffset==max,"end key");
                        if(scene=="busy")using(var bottom=Samples.Capture(c))bottom.Save(Path.Combine(Out,"long-end.png"));
                        Samples.Show(c,2);
                        Assert(c.Body.ScrollOffset==max,"scroll preservation");
                        Raise(c.Body,"KeyDown",new KeyEventArgs(Keys.Home));
                        Assert(c.Body.ScrollOffset==0,"home key");
                        Raise(c.Body,"KeyDown",new KeyEventArgs(Keys.PageDown));
                        Assert(c.Body.ScrollOffset>0,"page down");
                        Raise(c.Body,"KeyDown",new KeyEventArgs(Keys.PageUp));
                        Assert(c.Body.ScrollOffset==0,"page up");
                        Raise(c.Body,"KeyDown",new KeyEventArgs(Keys.Control|Keys.A));
                        Assert(c.Body.AccessibilityObject.Value==c.Body.Text&&c.Body.Text.Contains("まず"),"accessible bilingual value");
                        if(scene=="light")using(var sel=Samples.Capture(c))sel.Save(Path.Combine(Out,"selection.png"));
                        int before=c.SceneBuilds;
                        c.SetScene(bmp,monitor,card,2,revision,style);
                        Assert(c.SceneBuilds==before,"repeated layout rebuilt scene");
                        Assert(c.Region.IsVisible(24,120)&&!c.Region.IsVisible(0,0),"corner clipping");
                        Log(scene+" / long scroll: 0.."+max+" px, wheel/end/home, cache hit, corner hit tests passed");
                    }
                    Board(bmp,scene,pos);
                }
            }
            using(var busy=new Bitmap(Samples.Asset("busy"))){
                int count=0;
                foreach(float k in new[]{.75f,1f,1.25f,1.5f,2f})
                    foreach(var size in new[]{new Size(438,412),new Size(438,352),new Size(438,304),new Size(382,270),new Size(370,238)}) {
                        c.Size=owner.ClientSize=new Size((int)Math.Round(size.Width*k),(int)Math.Round(size.Height*k));
                        c.SetScene(busy,monitor,new Rectangle(card.Location,c.Size),k,++revision,GlassStyle.Clear);
                        Samples.Show(c,2,false,"これは入力テスト。");
                        Assert(c.Body.MaxScroll>0,"DPI scroll");
                        c.Body.ScrollTo(c.Body.MaxScroll);
                        foreach(Control b in c.Controls)if(b.Visible){
                            Assert(c.ClientRectangle.Contains(b.Bounds),"bounds "+b.GetType());
                            if(b is Button)Assert(!String.IsNullOrEmpty(b.AccessibleName),"unnamed button");
                        }
                        Assert(c.Draft.Width>115*k&&c.Draft.Right<c.Voice.Left&&!c.Voice.Bounds.IntersectsWith(c.SendButton.Bounds),"editor hit");
                        using(var screen=Samples.Capture(c)){
                            if(k==2&&size.Width==370)screen.Save(Path.Combine(Out,"compact.png"));
                        }
                        count++;
                    }
                Log(count+" native DPI/size pairs / on-control paint, scroll range, accessible button names, input bounds passed");
            }
            owner.Hide();
        }
        File.WriteAllText(Path.Combine(Out,"controls.txt"),report.ToString(),new UTF8Encoding(false));
    }
}
