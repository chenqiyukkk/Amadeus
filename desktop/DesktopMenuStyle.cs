using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Amadeus
{
    // The drop-down supplies outside-click dismissal and keyboard routing.
    // It contains one painted control and never opens a child drop-down.
    internal sealed class DesktopMenuStyle : ContextMenuStrip
    {
        const int WidthUnits=368;
        static Color Ink {get{return SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(31,31,36);}}
        static Color Soft {get{return SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(86,86,96);}}
        static Color Blue {get{return SystemInformation.HighContrast?SystemColors.Highlight:Color.FromArgb(0,99,210);}}
        internal sealed class Tile {
            internal string Key,Title,Detail;
            internal Rectangle Bounds;
            internal bool Selected,Enabled=true,Link;
            internal Action Run;
        }
        internal sealed class Page : IDisposable {
            internal readonly List<Tile> Tiles=new List<Tile>();
            internal readonly List<KeyValuePair<int,string>> Notes=new List<KeyValuePair<int,string>>();
            internal readonly string Title;
            internal readonly int Height;
            internal readonly bool Back;
            internal bool Compact;
            internal DateTime? Month;
            internal DateTime Today;
            internal string Caption {get{return Month.HasValue ? Month.Value.ToString("yyyy 年 M 月",CultureInfo.InvariantCulture) : Title;}}
            internal IDisposable Owner;
            internal Page(string title,int height,bool back) {
                Title=title; Height=height; Back=back;
                if(back)Add("back","",14,10,30,30);
                Add("close","",WidthUnits-44,10,30,30);
            }
            internal Tile Add(string key,string title,int x,int y,int w,int h,bool selected=false) {
                var t=new Tile{Key=key,Title=title,Bounds=new Rectangle(x,y,w,h),Selected=selected};
                Tiles.Add(t);
                return t;
            }
            internal void Card(string key,string title,string detail,int col,int row) {
                var t=Add(key,title,14+col*174,50+row*(Compact?52:64),166,Compact?46:56);
                t.Detail=detail;
            }
            internal void Note(int y,string text) {Notes.Add(new KeyValuePair<int,string>(y,text));}
            Tile Get(string key) {
                foreach(var tile in Tiles)if(tile.Key==key)return tile;
                throw new InvalidOperationException("Unknown panel command");
            }
            internal void Bind(string key,Action action,bool enabled=true) {
                Tile t=Get(key); t.Run=action;t.Enabled=enabled;
            }
            internal void Link(string key,bool enabled) {
                Tile t=Get(key);t.Link=true;t.Enabled=enabled;
            }
            internal void Display(int index,string title,string detail,bool current,Action action,bool enabled) {
                string key="monitor"+index;
                Card(key,title,detail,index%2,index/2);
                Get(key).Selected=current;
                Bind(key,action,enabled);
            }
            internal int Hit(Point p) {
                for(int i=0;i<Tiles.Count;i++)if(Tiles[i].Enabled && Tiles[i].Bounds.Contains(p))return i;
                return -1;
            }
            internal bool Valid() {
                var area=new Rectangle(0,0,WidthUnits,Height);
                for(int i=0;i<Tiles.Count;i++) {
                    Tile t=Tiles[i];
                    if(!area.Contains(t.Bounds) || (!t.Link && t.Run==null && t.Key!="close" && t.Key!="back"))return false;
                    for(int j=0;j<i;j++)if(t.Bounds.IntersectsWith(Tiles[j].Bounds))return false;
                }
                return Tiles.Count>=2;
            }
            public void Dispose() { if(Owner!=null){Owner.Dispose();Owner=null;} }
        }

        internal static Page Dashboard(bool compact,bool paused,bool chrome,bool invite,
            string mode,string layout,string audio,string memory,string display,bool back=true) {
            var p=new Page("控制中心",compact?310:364,back){Compact=compact};
            p.Card("history","对话","查看记录",0,0);
            p.Card("status","连接状态",mode,1,0);
            p.Card("layout","人物显示",layout,0,1);
            p.Card("voice","朗读声音",audio,1,1);
            p.Card("icons","环绕图标","管理快捷方式",0,2);
            p.Card("screens","壁纸屏幕",display,1,2);
            p.Card("memory","本地记忆",memory,0,3);
            p.Card("hover","人物互动",invite?"已开启":"已关闭",1,3);
            int y=p.Height-48;
            p.Add("pause",paused?"恢复壁纸":"暂停壁纸",14,y,106,34);
            p.Add("chrome",chrome?"收起菜单栏":"显示菜单栏",127,y,114,34);
            p.Add("quit","退出",248,y,106,34);
            return p;
        }
        internal static Page Voices(bool back,bool enabled,bool role,string locale,string last) {
            var p=new Page("朗读声音",230,back);
            p.Note(49,"红莉栖");
            p.Add("ja","日语",14,73,108,36,enabled&&role&&locale=="ja-JP");
            p.Add("zh","普通话",130,73,108,36,enabled&&role&&locale=="zh-CN");
            p.Add("silent","静音",246,73,108,36,!enabled);
#if AMADEUS_PORTABLE
            p.Note(119,"自由对话 · 本机合成");
            p.Add("voice-install",PortableSpeech.InstallLabel,14,143,340,34);
#else
            p.Note(119,"Windows 测试音");
            p.Add("testJa","日语",14,143,166,34,enabled&&!role&&locale=="ja-JP");
            p.Add("testZh","普通话",188,143,166,34,enabled&&!role&&locale=="zh-CN");
#endif
            p.Note(190,last);
            return p;
        }
        internal static Page Composition(bool back,int percent,string position) {
            var p=new Page("人物显示",196,back);
            p.Note(49,"全身大小");
            p.Note(119,"屏幕位置");
            int i=0;
            foreach(int n in new[]{58,72,80}) {
                p.Add(n.ToString(),(n==58?"小":n==72?"标准":"大")+"  "+n+"%",14+116*i,73,108,36,n==percent);
                ++i;
            }
            p.Add("left","靠左",14,143,108,36,position=="left");
            p.Add("center","居中",130,143,108,36,position=="center");
            p.Add("right","靠右",246,143,108,36,position=="right");
            return p;
        }
        internal static Page Displays(bool back,int count) {
            var p=new Page("壁纸屏幕",96+64*((count+1)/2),back);
            p.Note(p.Height-36,"选中后仅切换壁纸所在的屏幕。");
            return p;
        }

        // Local, read-only calendar. Month changes stay in this drop-down and
        // never invoke a shell shortcut or change the Windows clock.
        internal static Page Calendar(DateTime today) {
            var p=new Page("日历",298,false){Today=today.Date};
            DateTime first=new DateTime(today.Year,today.Month,1);
            p.Month=first;
            p.Add("previous","上个月",187,10,30,30).Run=()=>{
                if(p.Month.Value>DateTime.MinValue)p.Month=p.Month.Value.AddMonths(-1);
            };
            p.Add("today","今天",218,10,61,30).Run=()=>p.Month=first;
            p.Add("next","下个月",280,10,30,30).Run=()=>{
                if(p.Month.Value<new DateTime(9999,12,1))p.Month=p.Month.Value.AddMonths(1);
            };
            return p;
        }

        struct Placement {
            internal Rectangle Bounds;
            internal float Scale;
        }
        static Placement Position(Rectangle work,float dpi,Point anchor,bool above,int units) {
            int margin=(int)Math.Ceiling(6*dpi);
            var area=Rectangle.Inflate(work,-margin,-margin);
            if(!work.Contains(anchor)) {
                anchor=new Point(area.Right-margin,area.Top+margin);
                above=false;
            }
            int edge=anchor.Y+(above?-margin:margin);
            int space=above?edge-area.Top:area.Bottom-edge;
            bool edgeControl=above ? work.Bottom-anchor.Y<=112*dpi : anchor.Y-work.Top<=40*dpi;
            if(!edgeControl && space<Math.Min(units*dpi*.65,area.Height*.75)) {
                // A card, rather than a screen edge, can sit mid-monitor.
                // Fit inside this display even if the original card overlaps.
                space=area.Height;
            }
            float scale=Math.Min(dpi,Math.Min(area.Width/(float)WidthUnits,space/(float)units));
            if(!(scale>0))throw new InvalidOperationException("No room for desktop controls");
            int w=(int)Math.Floor(WidthUnits*scale),h=(int)Math.Floor(units*scale);
            int x=anchor.X-(above?w/2:(int)(24*scale)), y=above?edge-h:edge;
            x=Math.Max(area.Left,Math.Min(x,area.Right-w));
            y=Math.Max(area.Top,Math.Min(y,area.Bottom-h));
            return new Placement{Bounds=new Rectangle(x,y,w,h),Scale=scale};
        }

        readonly Rectangle work;
        readonly float dpi;
        readonly Point anchor;
        readonly bool above;
        readonly Func<string,bool,Page> build;
        readonly Action preferences;
        readonly PanelCanvas canvas;
        readonly ToolStripControlHost host;
        Page page;
        float scale;
        int focus=-1;
        internal DesktopMenuStyle(Rectangle work,float dpi,Point anchor,bool above,
            Func<string,bool,Page> build, Action preferences) {
            this.work=work;this.dpi=dpi;this.anchor=anchor;this.above=above;this.build=build;
            this.preferences=preferences;
            AutoSize=false; ShowImageMargin=false; ShowCheckMargin=false;
            Padding=Margin=Padding.Empty;
            LayoutStyle=ToolStripLayoutStyle.Flow;
            var flow=LayoutSettings as FlowLayoutSettings;
            if(flow!=null){flow.FlowDirection=FlowDirection.TopDown;flow.WrapContents=false;}
            canvas=new PanelCanvas(this);
            host=new ToolStripControlHost(canvas){AutoSize=false,Padding=Padding.Empty,Margin=Padding.Empty};
            Items.Add(host);
        }
        internal void OpenPage(string key) {
            Rectangle box=ChangePage(key,true);
            Show(box.Location,ToolStripDropDownDirection.BelowRight);
            if(Visible && Bounds!=box)Bounds=box;
        }
        Rectangle ChangePage(string key,bool back) {
            if(page!=null)page.Dispose();
            page=build(key,back);
            focus=-1;
            canvas.ResetPointer();
            var placement=Position(work,dpi,anchor,above,page.Height);
            var bounds=placement.Bounds;
            scale=placement.Scale;
            SuspendLayout();
            try {
                Size=host.Size=canvas.Size=bounds.Size;
                using(var path=Round(new RectangleF(0,0,Width,Height),19*scale))
                    Region=new Region(path);
                canvas.AccessibleName=page.Caption;
                if(Visible)Location=bounds.Location;
            } finally {ResumeLayout(true);}
            canvas.Invalidate();
            return bounds;
        }
        void Choose(int index) {
            if(page==null || index<0 || index>=page.Tiles.Count)return;
            Tile tile=page.Tiles[index];
            if(!tile.Enabled)return;
            if(page.Month.HasValue && tile.Run!=null) {
                tile.Run();
                canvas.AccessibleName=page.Caption;
                canvas.Invalidate();
                return;
            }
            if(tile.Link){ChangePage(tile.Key,true);return;}
            Close(ToolStripDropDownCloseReason.ItemClicked);
            if(tile.Key=="back"){preferences();return;}
            if(tile.Run!=null)tile.Run();
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData) {
            if(page!=null) {
                if(keyData==Keys.Escape){Close();return true;}
                if(page.Month.HasValue && (keyData==Keys.PageUp || keyData==Keys.PageDown || keyData==Keys.Home)) {
                    string key=keyData==Keys.PageUp?"previous":keyData==Keys.PageDown?"next":"today";
                    Choose(page.Tiles.FindIndex(tile=>tile.Key==key));
                    return true;
                }
                if(keyData==Keys.Back && page.Back){Close();preferences();return true;}
                if(keyData==Keys.Enter || keyData==Keys.Space){Choose(focus);return true;}
                int step=keyData==Keys.Left || keyData==Keys.Up || keyData==(Keys.Shift|Keys.Tab) ? -1 :
                    keyData==Keys.Right || keyData==Keys.Down || keyData==Keys.Tab ? 1 : 0;
                if(step!=0) {
                    int n=page.Tiles.Count;
                    if(focus<0)focus=step<0?0:page.Back?1:0;
                    do {focus=(focus+n+step)%n;} while(!page.Tiles[focus].Enabled);
                    canvas.Invalidate();return true;
                }
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void Dispose(bool disposing) {
            if(disposing && page!=null){page.Dispose();page=null;}
            base.Dispose(disposing);
        }
        sealed class PanelCanvas : Control {
            readonly DesktopMenuStyle panel;
            readonly DesktopGlass.Pane pane=new DesktopGlass.Pane();
            int down=-1;
            internal PanelCanvas(DesktopMenuStyle owner) {
                panel=owner; Margin=Padding.Empty;
                SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|
                    ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
                SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,false);
            }
            internal void ResetPointer(){down=-1;Cursor=Cursors.Default;}
            protected override void Dispose(bool disposing) {
                if(disposing)pane.Dispose();
                base.Dispose(disposing);
            }
            protected override void OnPaintBackground(PaintEventArgs e) { }
            protected override void OnPaint(PaintEventArgs e) {
                if(panel.page==null)return;
                pane.Get(new Rectangle(panel.Location,ClientSize),panel.scale,19,true,true)
                    .Paint(e.Graphics,ClientRectangle);
                DrawPanel(e.Graphics,panel.page,panel.scale,panel.focus,down);
            }
            int Hit(Point p) {
                if(panel.page==null || !(panel.scale>0))return -1;
                return panel.page.Hit(new Point((int)Math.Floor(p.X/panel.scale),(int)Math.Floor(p.Y/panel.scale)));
            }
            protected override void OnMouseMove(MouseEventArgs e) {
                int n=Hit(e.Location);
                if(panel.focus==n)return;
                panel.focus=n;Cursor=n<0?Cursors.Default:DesktopChrome.Pointer;Invalidate();
            }
            protected override void OnMouseDown(MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left)return;
                down=Hit(e.Location);Invalidate();
            }
            protected override void OnMouseUp(MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left)return;
                int i=down;down=-1;Invalidate();
                if(i>=0 && i==Hit(e.Location))panel.Choose(i);
            }
            protected override void OnMouseLeave(EventArgs e){down=panel.focus=-1;Invalidate();}
        }

        static GraphicsPath Round(RectangleF r,float radius) {
            var path=new GraphicsPath();
            float d=Math.Min(2*radius,Math.Min(r.Width,r.Height));
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        static void Label(Graphics g,string label,RectangleF rect,float size,Color color,
            bool bold=false,bool centered=false) {
            using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(color))
            using(var format=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,
                Alignment=centered?StringAlignment.Center:StringAlignment.Near,
                LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})
                g.DrawString(label,f,brush,rect,format);
        }
        static void DrawPanel(Graphics g,Page p,float scale,int hot,int pressed) {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale,scale);
            bool contrast=SystemInformation.HighContrast;
            Label(g,p.Caption,new RectangleF(p.Back?52:19,1,p.Month.HasValue?162:257,48),15.5f,Ink,true);
            if(p.Month.HasValue)DrawCalendar(g,p);
            foreach(var note in p.Notes)
                Label(g,note.Value,new RectangleF(18,note.Key,332,19),12,Soft);
            for(int i=0;i<p.Tiles.Count;++i) {
                Tile tile=p.Tiles[i];var r=tile.Bounds;
                bool control=tile.Key=="back"||tile.Key=="close"||tile.Key=="previous"||tile.Key=="next";
                bool card=tile.Detail!=null;
                bool active=tile.Enabled && (i==hot||i==pressed);
                bool filled=tile.Selected && !card;
                Color fg=!tile.Enabled?Color.FromArgb(124,124,133):filled?Color.White:
                    tile.Key=="quit"?Color.FromArgb(190,42,39):Ink;
                Color face=filled?Blue:tile.Selected?Color.FromArgb(224,238,255):
                    active?Color.FromArgb(214,221,232):control?Color.Transparent:
                    Color.FromArgb(!tile.Enabled?112:220,Color.White);
                if(contrast) {
                    fg=!tile.Enabled?SystemColors.GrayText:filled?SystemColors.HighlightText:Ink;
                    face=filled?Blue:SystemColors.Window;
                }
                using(var shape=Round(r,card?11:8))
                using(var fill=new SolidBrush(face))
                using(var edge=new Pen(active?Blue:Ink,1.4f)) {
                    g.FillPath(fill,shape);
                    if(i==pressed)using(var dim=new SolidBrush(Color.FromArgb(36,Blue)))g.FillPath(dim,shape);
                    if(contrast||active&&tile.Selected)g.DrawPath(edge,shape);
                }
                int cy=r.Top+r.Height/2;
                if(control) {
                    int x=r.Left+r.Width/2;
                    using(var pen=new Pen(Soft,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
                        if(tile.Key=="close") {
                            g.DrawLine(pen,x-4,cy-4,x+4,cy+4);g.DrawLine(pen,x-4,cy+4,x+4,cy-4);
                        } else {
                            int side=tile.Key=="next"?-1:1;
                            g.DrawLines(pen,new[]{new Point(x+2*side,cy-5),new Point(x-3*side,cy),new Point(x+2*side,cy+5)});
                        }
                    }
                } else if(card) {
                    Badge(g,tile.Key,r.Left+25,cy,tile.Enabled);
                    int labelWidth=r.Width-(tile.Link||tile.Selected?66:51);
                    Label(g,tile.Title,new RectangleF(r.Left+46,cy-19,labelWidth,21),13,fg,true);
                    Label(g,tile.Detail,new RectangleF(r.Left+46,cy+1,r.Width-52,18),11.5f,tile.Enabled?Soft:fg);
                    int x=r.Right-15;
                    using(var pen=new Pen(tile.Selected?Blue:Soft,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                        if(tile.Selected)g.DrawLines(pen,new[]{new Point(x-4,cy),new Point(x-1,cy+3),new Point(x+5,cy-4)});
                        else if(tile.Link)g.DrawLines(pen,new[]{new Point(x-2,cy-4),new Point(x+2,cy),new Point(x-2,cy+4)});
                    }
                } else Label(g,tile.Title,r,13,fg,filled,true);
            }
            g.Restore(state);
        }
        static void DrawCalendar(Graphics g,Page p) {
            DateTime first=p.Month.Value;
            int start=((int)first.DayOfWeek+6)%7;
            int days=DateTime.DaysInMonth(first.Year,first.Month);
            const int step=48;
            for(int i=0;i<7;i++)
                Label(g,"一二三四五六日"[i].ToString(),new RectangleF(16+i*step,50,step,19),12,Soft,false,true);
            for(int d=1;d<=days;d++) {
                int index=start+d-1;
                int x=16+(index%7)*step, y=77+index/7*35;
                bool today=first.AddDays(d-1)==p.Today;
                if(today)using(var fill=new SolidBrush(Blue))g.FillEllipse(fill,x+9,y+1,30,30);
                Color fg=today?(SystemInformation.HighContrast?SystemColors.HighlightText:Color.White):index%7>=5?Soft:Ink;
                Label(g,d.ToString(CultureInfo.InvariantCulture),new RectangleF(x,y,step,32),13.5f,fg,today,true);
            }
        }
        static void Badge(Graphics g,string key,int cx,int cy,bool enabled) {
            Color color=key=="history"?Color.FromArgb(18,166,121):
                key=="voice"?Color.FromArgb(222,68,104):
                key=="memory"?Color.FromArgb(124,86,202):
                key=="hover"?Color.FromArgb(209,125,36):
                key=="layout"?Color.FromArgb(11,147,192):
                key=="icons"?Color.FromArgb(71,98,219):
                key=="clear"?Color.FromArgb(112,124,144):Blue;
            if(!enabled)color=Color.FromArgb(132,150,169);
            var st=g.Save();
            g.TranslateTransform(cx,cy);
            using(var icon=Round(new RectangleF(-13,-13,26,26),6))
            using(var fill=new SolidBrush(color))g.FillPath(fill,icon);
            using(var pen=new Pen(Color.White,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
                switch(key) {
                    case "history":
                        using(var path=Round(new RectangleF(-7,-6,14,10),4))g.DrawPath(pen,path);
                        g.DrawLine(pen,-1,4,-5,7);g.DrawLine(pen,-5,7,-5,4);
                        for(int x=-3;x<=3;x+=3)g.FillEllipse(Brushes.White,x-.8f,-1.8f,1.6f,1.6f);
                        break;
                    case "voice":
                        int[] lengths={2,5,8,4,2};
                        for(int i=0;i<5;i++)g.DrawLine(pen,3*i-6,-lengths[i],3*i-6,lengths[i]);
                        break;
                    case "status":
                        for(int i=0;i<3;i++)g.DrawArc(pen,-10+i*3,-5+i*3,20-i*6,20-i*6,-135,90);
                        g.FillEllipse(Brushes.White,-1.35f,4,2.7f,2.7f);
                        break;
                    case "memory":
                        g.DrawEllipse(pen,-6,-7,12,5);g.DrawLine(pen,-6,-4,-6,4);g.DrawLine(pen,6,-4,6,4);
                        g.DrawArc(pen,-6,-2,12,5,0,180);g.DrawArc(pen,-6,2,12,5,0,180);
                        break;
                    case "icons":
                        for(int i=0;i<4;i++)using(var path=Round(new RectangleF(i%2*8-6.5f,i/2*8-6.5f,5,5),1))
                            g.DrawPath(pen,path);
                        break;
                    case "layout":
                        g.DrawEllipse(pen,-3.4f,-7,6.8f,6.8f);g.DrawArc(pen,-6,2,12,10,180,180);break;
                    case "hover":
                        g.DrawPolygon(pen,new[]{new Point(-5,-7),new Point(6,0),new Point(2,1),new Point(5,6),
                            new Point(2,7),new Point(-1,2),new Point(-4,5)});break;
                    case "clear":
                        g.DrawLine(pen,-6,-4,6,-4);g.DrawLine(pen,-2,-7,2,-7);
                        g.DrawLines(pen,new[]{new Point(-5,-1),new Point(-4,6),new Point(4,6),new Point(5,-1)});break;
                    default:
                        using(var path=Round(new RectangleF(-7,-6,14,10),2))g.DrawPath(pen,path);
                        g.DrawLine(pen,0,4,0,7);g.DrawLine(pen,-4,7,4,7);break;
                }
            }
            g.Restore(st);
        }

        internal static string Verify(string directory) {
            // No window, display query, input or live scene. Paint only fixtures.
            int positions=0,hits=0;
            foreach(bool small in new[]{false,true})
            using(var main=Dashboard(small,false,true,true,"离线规则","72% · 居中","A · 日语","关闭","3840 × 2160"))
            using(var sound=Voices(true,true,true,"ja-JP","上次播放 · 红莉栖（A） · 日语 · 48 kHz"))
            using(var calendar=Calendar(new DateTime(2024,2,29)))
            using(var layout=Composition(true,72,"center")) {
                foreach(var key in new[]{"voice","layout","icons","screens","memory"})main.Link(key,true);
                calendar.Tiles.Find(t=>t.Key=="previous").Run();
                if(calendar.Month!=new DateTime(2024,1,1))throw new InvalidOperationException("Calendar back");
                calendar.Tiles.Find(t=>t.Key=="next").Run();
                if(calendar.Month!=new DateTime(2024,2,1))throw new InvalidOperationException("Calendar forward");
                calendar.Tiles.Find(t=>t.Key=="next").Run();
                calendar.Tiles.Find(t=>t.Key=="today").Run();
                if(calendar.Month!=new DateTime(2024,2,1))throw new InvalidOperationException("Calendar today");
                foreach(Page p in new[]{main,sound,layout,calendar}) {
                    foreach(Tile t in p.Tiles) {
                        if(t.Key!="back"&&t.Key!="close"&&!t.Link&&t.Run==null)t.Run=()=>{};
                        var r=t.Bounds;
                        if(p.Hit(new Point(r.Left+r.Width/2,r.Top+r.Height/2))!=p.Tiles.IndexOf(t))
                            throw new InvalidOperationException("Panel hit mismatch");
                        hits++;
                    }
                    if(!p.Valid())throw new InvalidOperationException("Overlapping desktop menu buttons");
                    foreach(float dpi in new[]{1f,1.5f,2f})
                    foreach(Rectangle work in new[]{new Rectangle(-3840,-240,3840,2064),
                        new Rectangle(1920,44,1366,660),new Rectangle(-980,0,900,1320)})
                    foreach(bool above in new[]{false,true}) {
                        var pin=new Point(above?work.Left+12:work.Right-15,
                            above?work.Bottom-(int)(101*dpi):work.Top+(int)(30*dpi));
                        var result=Position(work,dpi,pin,above,p.Height);
                        if(!work.Contains(result.Bounds) || (above?result.Bounds.Bottom>pin.Y:result.Bounds.Top<pin.Y))
                            throw new InvalidOperationException("Desktop menu outside work area");
                        positions++;
                    }
                    if(directory==null||small)continue;
                    using(var image=new Bitmap(WidthUnits*2,p.Height*2,PixelFormat.Format32bppPArgb)) {
                        using(var g=Graphics.FromImage(image))
                        using(var pane=new DesktopGlass.Pane())
                        using(var path=Round(new RectangleF(0,0,image.Width,image.Height),38)) {
                            g.SetClip(path);
                            pane.Get(new Rectangle(new Point(-100000,-100000),image.Size),2,19,true,true)
                                .Paint(g,new Rectangle(Point.Empty,image.Size));
                            DrawPanel(g,p,2,-1,-1);
                        }
                        string name=p==main?"settings":p==sound?"voice":p==calendar?"calendar":"layout";
                        image.Save(Path.Combine(directory,"desktop-panel-"+name+".png"),ImageFormat.Png);
                    }
                }
            }
            return "Glass panels: "+positions+" anchored placements, "+hits+" hit tests, 100/150/200% DPI";
        }
    }
}
