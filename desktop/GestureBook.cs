using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Amadeus
{
    // Native and offline. A selection is an array of known gesture IDs,
    // never text in the conversation nor a command supplied by the page.
    internal sealed class GestureBook : Form
    {
        static readonly bool Contrast=SystemInformation.HighContrast;
        static readonly Color Paper=Contrast?SystemColors.Window:Color.FromArgb(249,250,252);
        static readonly Color Card=Contrast?SystemColors.Window:Color.White;
        static readonly Color Ink=Contrast?SystemColors.WindowText:Color.FromArgb(32,45,61);
        static readonly Color Sub=Contrast?SystemColors.WindowText:Color.FromArgb(79,96,112);
        static readonly Color Line=Contrast?SystemColors.WindowText:Color.FromArgb(215,222,230);
        static readonly Color Wine=Contrast?SystemColors.Highlight:Color.FromArgb(136,50,50);
        static readonly Color Scene=Contrast?SystemColors.Window:Color.FromArgb(238,241,245);
        static readonly Color Tint=Contrast?SystemColors.Window:Color.FromArgb(248,236,232);
        static readonly Color Light=Contrast?SystemColors.HighlightText:Color.White;
        const TextFormatFlags Caption=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        readonly List<string> order=new List<string>();
        readonly List<GestureCell> all=new List<GestureCell>(),shown=new List<GestureCell>();
        readonly ToolTip tips=new ToolTip {InitialDelay=450,ReshowDelay=100,AutoPopDelay=8000,ShowAlways=true};
        readonly TextBox find=new TextBox {BorderStyle=BorderStyle.FixedSingle,MaxLength=64,AccessibleName="搜索动作名或日语口令"};
        readonly ComboBox section=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="动作分类",IntegralHeight=true};
        readonly Button allResults=Make("全选结果"),clear=Make("清空"),submit=Make("播放");
        readonly Label title=Word("动作图鉴"),hint=Word("悬停预览，按点选顺序播放，再点一次可取消"),count=Word(""),
            track=Word(""),searchLabel=Word("搜索"),empty=Word("没有找到这个动作，请换个词或分类。");
        readonly ScrollView view=new ScrollView();
        readonly Point origin;
        readonly bool classic;
        Bitmap poster;
        // The gallery reads one verified local sheet at a time. Its timer never
        // enters the real player and has no access to speech or commands.
        readonly string projectRoot;
        readonly Timer previewTimer=new Timer {Interval=33};
        readonly System.Diagnostics.Stopwatch previewClock=new System.Diagnostics.Stopwatch();
        GestureCell audition;
        System.Threading.Tasks.Task<Bitmap> pendingStrip;
        Bitmap strip;
        int slot=-1,slotFrame=-1;
        bool allowMotion;
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW",ExactSpelling=true,SetLastError=true)]
        static extern bool ReadAnimation(uint action,uint param,out int value,uint flags);
        static bool Animations(){
            int value=0;
            return !Contrast && ReadAnimation(0x1042,0,out value,0) && value!=0;
        }
        static Bitmap LoadReel(string root,int at){
            try{
                if(at<0||at>=GesturePosters.Hashes.Length||String.IsNullOrEmpty(root)||!Path.IsPathRooted(root))return null;
                root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                var file=Path.Combine(root,@"avatar\offline-stage\ensemble\gestures-motion.pak");
                for(string p=file;!String.Equals(p,root,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
                   if(p==null||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
                int start=GesturePosters.Starts[at];
                int end=at+1==GesturePosters.Starts.Length?GesturePosters.MotionBytes:GesturePosters.Starts[at+1];
                if(start<8||end<=start||end>GesturePosters.MotionBytes||end-start>5000000)return null;
                byte[] png;
                using(var f=File.OpenRead(file))
                using(var reader=new BinaryReader(f)){
                    if(f.Length!=GesturePosters.MotionBytes||System.Text.Encoding.ASCII.GetString(reader.ReadBytes(8))!="AMDbooks")return null;
                    f.Position=start;png=reader.ReadBytes(end-start);
                    if(png.Length!=end-start)return null;
                }
                using(var hash=SHA256.Create()){
                    if(BitConverter.ToString(hash.ComputeHash(png)).Replace("-","")!=GesturePosters.Hashes[at])return null;
                }
                int a=GesturePosters.Across,b=2*GesturePosters.Bleed;
                int width=a*(GesturePosters.TileW+b),height=(GesturePosters.TileH+b)*((GesturePosters.Counts[at]+a-1)/a);
                using(var data=new MemoryStream(png,false))
                using(var image=Image.FromStream(data,false,true)){
                    if(image.Width!=width||image.Height!=height)return null;
                    var owned=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
                    try{
                        using(var painter=Graphics.FromImage(owned)){
                            painter.CompositingMode=CompositingMode.SourceCopy;
                            // PNG physical resolution metadata must not rescale the atlas.
                            var px=new Rectangle(0,0,width,height);
                            painter.DrawImage(image,px,px,GraphicsUnit.Pixel);
                        }
                        return owned;
                    }catch{owned.Dispose();throw;}
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
             catch(System.Runtime.InteropServices.ExternalException){}catch(OutOfMemoryException){}
            return null;
        }
        void Preview(GestureCell cell){
            if(!allowMotion||poster==null||cell==null||cell==audition||!ready||IsDisposed||Disposing||!shown.Contains(cell))return;
            Release(null);
            audition=cell;
            slot=all.IndexOf(cell)+(classic?0:GesturePosters.Keys.Length);
            previewClock.Restart();previewTimer.Start();
        }
        void Release(GestureCell cell){
            if(cell!=null && cell!=audition)return;
            previewTimer.Stop();previewClock.Stop();
            var previous=audition;audition=null;slot=slotFrame=-1;
            var read=pendingStrip;pendingStrip=null;
            if(read!=null)read.ContinueWith(t=>{
                if(t.IsFaulted){var ignored=t.Exception;}
                else if(!t.IsCanceled&&t.Result!=null)t.Result.Dispose();
            },System.Threading.Tasks.TaskScheduler.Default);
            if(strip!=null){strip.Dispose();strip=null;}
            if(previous!=null&&!previous.IsDisposed&&!IsDisposed&&!Disposing)previous.Invalidate();
        }
        void PreviewTick(){
            if(audition==null||!allowMotion||Disposing||IsDisposed){Release(null);return;}
            if(strip==null){
                if(previewClock.ElapsedMilliseconds<215)return;
                if(pendingStrip==null){
                    string root=projectRoot;int at=slot;
                    pendingStrip=System.Threading.Tasks.Task.Run(()=>LoadReel(root,at));
                    return;
                }
                if(!pendingStrip.IsCompleted)return;
                if(pendingStrip.IsFaulted||pendingStrip.IsCanceled){Release(null);return;}
                strip=pendingStrip.Result;pendingStrip=null;
                if(strip==null){Release(null);return;}
                previewClock.Restart();
            }
            int ms=GesturePosters.Millis[slot],n=GesturePosters.Counts[slot];
            long elapsed=previewClock.ElapsedMilliseconds;
            if(elapsed>=ms*2){Release(null);return;}
            int next=(int)((GesturePosters.Covers[slot]+(elapsed*n+ms/2)/ms)%n);
            if(next!=slotFrame){slotFrame=next;audition.Invalidate();}
        }
        bool Sample(GestureCell cell,out Rectangle crop){
            crop=Rectangle.Empty;
            if(strip==null||slotFrame<0||cell!=audition)return false;
            int z=GesturePosters.Bleed,w=GesturePosters.TileW,h=GesturePosters.TileH;
            crop=new Rectangle(slotFrame%GesturePosters.Across*(w+2*z)+z,slotFrame/GesturePosters.Across*(h+2*z)+z,w,h);
            return true;
        }

        Font body,strong,small,headline;
        float scale;
        int columns,rowsTop,rowsBottom;
        bool ready;
        internal string[] Plan {get;private set;}

        static Label Word(string text) {
            return new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Sub,
                BackColor=Color.Transparent,AutoEllipsis=true,UseMnemonic=false,TabStop=false};
        }
        static Button Make(string label) {
            return new Button {Text=label,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=Card,ForeColor=Ink,Cursor=Cursors.Hand,UseMnemonic=false,Margin=System.Windows.Forms.Padding.Empty};
        }
        internal GestureBook(Point origin,bool classic,string project)
        {
            this.origin=origin;this.classic=classic;projectRoot=project;
            allowMotion=Animations();
            if(!allowMotion)hint.Text="按点选顺序播放，再点一次可取消";
            previewTimer.Tick+=(s,e)=>PreviewTick();
            view.Scroll+=(s,e)=>Release(null);
            Deactivate+=(s,e)=>Release(null);
            VisibleChanged+=(s,e)=>{if(!Visible)Release(null);};
            Activated+=(s,e)=>{allowMotion=Animations();};
            Text="Amadeus · 动作图鉴";
            StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.FixedDialog;
            ShowIcon=MaximizeBox=MinimizeBox=ShowInTaskbar=false;
            Location=origin;AutoScaleMode=AutoScaleMode.None;KeyPreview=true;
            BackColor=Paper;DoubleBuffered=true;AccessibleName="Amadeus 动作图鉴";
            poster=ReadPoster(project,classic);
            section.Items.Add("全部分类");
            int at=0;
            foreach(string id in GesturePosters.Keys){
                string group=CompanionGesture.Group(id);
                if(!section.Items.Contains(group))section.Items.Add(group);
                var cell=new GestureCell(this,id,at++);
                all.Add(cell);view.Controls.Add(cell);
                tips.SetToolTip(cell,cell.NameText+"    "+cell.Spoken+"\r\n空格选择    回车播放");
            }
            BuildControls();
            section.SelectedIndex=0;
            submit.Click+=(s,e)=>Play();
            clear.Click+=(s,e)=>{order.Clear();Synchronize();};
            allResults.Click+=(s,e)=>{
                foreach(var cell in shown)if(!order.Contains(cell.Id))order.Add(cell.Id);
                Synchronize();
            };
            find.TextChanged+=(s,e)=>Filter();
            section.SelectedIndexChanged+=(s,e)=>Filter();
            Load+=(s,e)=>{
                using(var canvas=CreateGraphics())Arrange(Screen.FromPoint(origin).WorkingArea,canvas.DpiX/96f);
                ActiveControl=find;
            };
            Shown+=(s,e)=>find.Focus();
        }

        void BuildControls()
        {
            Controls.AddRange(new Control[]{title,hint,section,searchLabel,find,count,view,empty,track,allResults,clear,submit});
            title.ForeColor=Ink;track.ForeColor=Ink;
            hint.TextAlign=count.TextAlign=ContentAlignment.MiddleRight;
            empty.TextAlign=ContentAlignment.MiddleCenter;
            section.TabIndex=1;find.TabIndex=0;view.TabIndex=2;
            allResults.TabIndex=3;clear.TabIndex=4;submit.TabIndex=5;
            view.BackColor=Paper;view.AutoScroll=true;view.TabStop=false;
            foreach(var item in new[]{allResults,clear,submit}){
                item.FlatAppearance.BorderColor=Line;
                item.FlatAppearance.MouseOverBackColor=Scene;
                item.FlatAppearance.MouseDownBackColor=Tint;
            }
            submit.FlatAppearance.BorderSize=0;
            submit.FlatAppearance.MouseOverBackColor=Contrast?SystemColors.Highlight:Color.FromArgb(113,43,43);
            submit.FlatAppearance.MouseDownBackColor=Contrast?SystemColors.Highlight:Color.FromArgb(98,39,39);
            tips.SetToolTip(find,"输入中文名、分类、日语口令或英文动作名。Ctrl+F 可回到搜索。");
            tips.SetToolTip(allResults,"把当前筛选结果依次加在已选动作之后。");
        }

        // Accept only our own two generated PNGs. Invalid illustrations never
        // disable playback or make us fall back to arbitrary art on disk.
        static Bitmap ReadPoster(string root,bool classic) {
            try {
                if(!Path.IsPathRooted(root))return null;
                root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                string file=Path.Combine(root,@"avatar\offline-stage\ensemble",classic?"gestures-classic.png":"gestures-lab.png");
                for(string p=file;!String.Equals(p,root,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
                    if(p==null||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
                using(var stream=File.OpenRead(file))
                using(var hash=SHA256.Create()){
                    if(stream.Length<50||stream.Length>12*1024*1024 ||
                       BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=(classic?GesturePosters.Classic:GesturePosters.Lab))return null;
                    stream.Position=0;
                    using(var source=Image.FromStream(stream,false,true)){
                        if(source.Width!=GesturePosters.Width*GesturePosters.Columns ||
                           source.Height!=GesturePosters.Height*GesturePosters.Rows)return null;
                        var b=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppPArgb);
                        // Some PNG encoders write low DPI metadata. Copy in pixels,
                        // independent of the source's declared physical dimensions.
                        using(var g=Graphics.FromImage(b)){
                            var pixels=new Rectangle(0,0,b.Width,b.Height);
                            g.DrawImage(source,pixels,pixels,GraphicsUnit.Pixel);
                        }
                        return b;
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            return null;
        }
        int D(double value) {return (int)Math.Round(value*scale);}
        void Arrange(Rectangle area,float factor){
            if(ready)return;
            scale=Math.Max(.72f,Math.Min(factor,Math.Min(area.Width/554f,area.Height/424f)));
            var font=SystemFonts.MessageBoxFont.FontFamily;
            body=new Font(font,D(14),FontStyle.Regular,GraphicsUnit.Pixel);
            strong=new Font(font,D(15),FontStyle.Bold,GraphicsUnit.Pixel);
            small=new Font(font,D(12.5),FontStyle.Regular,GraphicsUnit.Pixel);
            headline=new Font(font,D(23),FontStyle.Bold,GraphicsUnit.Pixel);
            Font=body; title.Font=headline;hint.Font=count.Font=small;submit.Font=strong;
            int pad=D(23),gap=D(10),space=D(9);
            int w=Math.Min(D(924),area.Width-D(36)),h=Math.Min(D(672),area.Height-D(86));
            ClientSize=new Size(w,h);
            if(Width>area.Width||Height>area.Height){
                ClientSize=new Size(w=Math.Max(D(450),w-Math.Max(0,Width-area.Width)-4),
                                    h=Math.Max(D(295),h-Math.Max(0,Height-area.Height)-4));
            }
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            title.SetBounds(pad,D(10),D(144),D(39));
            hint.SetBounds(title.Right,D(12),w-title.Right-pad,D(36));
            section.SetBounds(pad,D(57),D(132),D(29));
            searchLabel.SetBounds(section.Right+D(17),D(57),D(38),section.Height);
            int countW=w>=D(690)?D(198):D(95);
            count.SetBounds(w-countW-pad,D(57),countW,section.Height);
            find.SetBounds(searchLabel.Right,section.Top+(section.Height-find.PreferredHeight)/2,count.Left-gap-searchLabel.Right,find.PreferredHeight);
            rowsTop=section.Bottom+D(15);rowsBottom=h-D(67);
            view.SetBounds(pad,rowsTop,w-2*pad,rowsBottom-rowsTop);
            empty.Bounds=view.Bounds;
            int y=h-D(50),big=D(36);
            submit.SetBounds(w-pad-D(128),y,D(128),big);
            clear.SetBounds(submit.Left-gap-D(67),y,D(67),big);
            allResults.SetBounds(clear.Left-gap-D(92),y,D(92),big);
            track.SetBounds(pad,y,allResults.Left-pad-space,big);track.Font=w<D(672)?small:body;
            ready=true;
            Filter();
        }
        void Filter(){
            if(!ready)return;
            Release(null);
            string query=find.Text.Trim().ToLowerInvariant(),group=section.SelectedIndex>0?section.Text:null;
            view.SuspendLayout();
            try{
                view.AutoScrollPosition=Point.Empty;
                shown.Clear();
                foreach(var tile in all){
                    bool show=(group==null||tile.Group==group)&&(query.Length==0||tile.FilterKey.Contains(query));
                    tile.Visible=show;
                    if(show)shown.Add(tile);
                }
                int gap=D(11),available=view.Width-SystemInformation.VerticalScrollBarWidth-D(4);
                columns=Math.Min(5,Math.Max(2,(available+gap)/D(170)));
                int width=(available-(columns-1)*gap)/columns;
                int high=poster!=null?(int)Math.Round(width*.61)+D(56):D(82);
                for(int i=0;i<shown.Count;i++){
                    var cell=shown[i];cell.TabIndex=i;
                    cell.SetBounds((i%columns)*(width+gap),(i/columns)*(high+gap),width,high);
                }
                int lines=(shown.Count+columns-1)/columns;
                view.AutoScrollMinSize=new Size(0,Math.Max(0,lines*(high+gap)-gap));
                empty.Visible=shown.Count==0;
                view.Visible=shown.Count!=0;
                count.Text=(count.Width>D(130)?(classic?"经典装":"白大褂")+"    ·    ":"")+shown.Count+" / "+all.Count;
                Synchronize();
            }finally{view.ResumeLayout(true);}
        }
        void Toggle(GestureCell cell){
            if(!order.Remove(cell.Id))order.Add(cell.Id);
            Synchronize();
        }
        void Synchronize(){
            foreach(var item in all)item.Position=order.IndexOf(item.Id)+1;
            bool any=order.Count>0;
            string caption=any?String.Join("  →  ",order.Select(CompanionGesture.Label).ToArray()):"选择一个或多个动作";
            track.Text=caption;track.AccessibleName=caption;tips.SetToolTip(track,caption);
            allResults.Enabled=shown.Any(c=>!order.Contains(c.Id));clear.Enabled=any;
            submit.Enabled=any; submit.BackColor=any?Wine:Line;submit.ForeColor=any?Light:Sub;
            submit.Text=any?"播放 "+order.Count+" 个动作":"播放";
        }
        void Play(){
            if(order.Count==0&&shown.Count==1)order.Add(shown[0].Id);
            if(order.Count==0){
                if(shown.Count>0)shown[0].Focus();
                return;
            }
            Plan=order.ToArray();Close();
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape && !section.DroppedDown){Close();return true;}
            if(key==(Keys.Control|Keys.F)){find.Focus();find.SelectAll();return true;}
            if(key==Keys.Enter&&!section.DroppedDown&&!(ActiveControl is Button)){
                Play();return true;
            }
            if(key==(Keys.Control|Keys.Enter)){Play();return true;}
            int at=shown.FindIndex(t=>t.Focused);
            if(key==Keys.Down&&find.Focused&&shown.Count>0){shown[0].Focus();return true;}
            if(at>=0){
                int shift=key==Keys.Right?1:key==Keys.Left?-1:key==Keys.Down?columns:key==Keys.Up?-columns:0;
                if(key==Keys.Home||key==Keys.End){shown[key==Keys.Home?0:shown.Count-1].Focus();return true;}
                if(shift!=0){
                    int next=Math.Max(0,Math.Min(shown.Count-1,at+shift));
                    if(next==at&&key==Keys.Up)find.Focus();else shown[next].Focus();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(!ready)return;
            using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,0,rowsBottom+D(7),ClientSize.Width,rowsBottom+D(7));
        }
        protected override void Dispose(bool disposing){
            if(disposing){Release(null);previewTimer.Dispose();tips.Dispose();}
            base.Dispose(disposing);
            if(disposing){
                if(poster!=null){poster.Dispose();poster=null;}
                if(body!=null){body.Dispose();strong.Dispose();small.Dispose();headline.Dispose();body=null;}
            }
        }
        sealed class ScrollView:Panel {
            internal ScrollView(){DoubleBuffered=true;}
        }
        sealed class GestureCell : CheckBox
        {
            internal readonly string Id,NameText,Spoken,Group,FilterKey;
            readonly GestureBook owner;
            readonly int tile;
            readonly string duration;
            int position;
            bool hot;
            internal GestureCell(GestureBook owner,string id,int tile)
            {
                this.owner=owner;Id=id;this.tile=tile;
                NameText=CompanionGesture.Label(id);Spoken=CompanionGesture.JapaneseCommand(id);
                Group=CompanionGesture.Group(id);
                FilterKey=(NameText+" "+Spoken+" "+Group+" "+id.Replace('_',' ')+" "+id).ToLowerInvariant();
                duration=(CompanionGesture.Duration(id)/1000d).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" s";
                AutoCheck=false;AutoSize=false;UseMnemonic=false;UseVisualStyleBackColor=false;
                AccessibleName=Group+"，"+NameText+"，日语口令 "+Spoken;
                AccessibleDescription="选中后按回车播放。";TabStop=true;Cursor=Cursors.Hand;
                DoubleBuffered=true;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
                Click+=(s,e)=>owner.Toggle(this);
                MouseEnter+=(s,e)=>{hot=true;owner.Preview(this);Invalidate();};
                MouseLeave+=(s,e)=>{hot=false;owner.Release(this);Invalidate();};
                GotFocus+=(s,e)=>{owner.view.ScrollControlIntoView(this);owner.Preview(this);Invalidate();};
                LostFocus+=(s,e)=>{owner.Release(this);Invalidate();};
            }
            internal int Position {set{
                if(position==value)return;
                position=value;Checked=value>0;
                AccessibleDescription=value>0?"播放顺序第 "+value+" 位":"选中后按回车播放。";
                Invalidate();
            }}
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;int w=ClientSize.Width,h=ClientSize.Height;
                int dp=owner.D(1),padding=owner.D(10),bottom=owner.D(54);
                g.Clear(Card);
                int photo=h-bottom;
                using(var background=new SolidBrush(Checked?Tint:Scene))g.FillRectangle(background,0,0,w,photo);
                if(owner.poster!=null){
                    int r=GesturePosters.Width,b=GesturePosters.Height;
                    var crop=new Rectangle(tile%GesturePosters.Columns*r,tile/GesturePosters.Columns*b,r,b);
                    var state=g.Save();
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    Rectangle motion;
                    if(owner.Sample(this,out motion))
                        g.DrawImage(owner.strip,new Rectangle(0,0,w,photo),motion,GraphicsUnit.Pixel);
                    else g.DrawImage(owner.poster,new Rectangle(0,0,w,photo),crop,GraphicsUnit.Pixel);
                    g.Restore(state);
                }else{
                    TextRenderer.DrawText(g,Group,owner.small,new Rectangle(padding,0,w-2*padding,photo),Sub,Caption);
                }
                int d=owner.D(48);
                TextRenderer.DrawText(g,NameText,owner.strong,new Rectangle(padding,photo+owner.D(3),w-d-padding,owner.D(25)),Ink,Caption);
                TextRenderer.DrawText(g,duration,owner.small,new Rectangle(w-d-padding,photo+owner.D(4),d,owner.D(24)),Sub,Caption|TextFormatFlags.Right);
                TextRenderer.DrawText(g,Spoken,owner.small,new Rectangle(padding,photo+owner.D(26),w-2*padding,owner.D(21)),Sub,Caption);
                if(Checked){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    int size=owner.D(24);
                    var count=new Rectangle(owner.D(7),owner.D(7),size,size);
                    using(var b=new SolidBrush(Wine))g.FillEllipse(b,count);
                    TextRenderer.DrawText(g,position.ToString(),owner.small,count,Light,Caption|TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter);
                }
                bool focus=Focused&&ShowFocusCues;
                int width=Checked||focus?Math.Max(2,owner.D(2)):Math.Max(1,dp);
                g.SmoothingMode=SmoothingMode.None;
                using(var pen=new Pen(Checked||focus?Wine:hot?Sub:Line,width))
                    g.DrawRectangle(pen,width/2,width/2,w-width,h-width);
                if(focus)ControlPaint.DrawFocusRectangle(g,new Rectangle(width+2,width+2,w-2*width-4,h-2*width-4),Ink,Card);
            }
        }
    }
}
