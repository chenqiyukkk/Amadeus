using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Amadeus.ClearUI;

namespace Amadeus
{
    // The library replaces the view inside the existing tool window. It never
    // creates an extra foreground window or acquires its own desktop region.
    internal sealed class SessionLibrary : UserControl
    {
        readonly ChatBook book;
        readonly Action<string,string> request;
        readonly Action back;
        float scale;
        int page,pages,rows;
        Font normal,small,title,heading;
        string warning="",question,detail,approve,operation,target;
        internal bool Confirmed {get;private set;}
        internal bool Confirming {get{return question!=null;}}
        static bool Contrast {get{return SystemInformation.HighContrast;}}
        static Color Canvas {get{return Contrast?SystemColors.Window:Color.FromArgb(246,249,254);}}
        static Color Ink {get{return Contrast?SystemColors.WindowText:Color.FromArgb(26,40,70);}}
        static Color Secondary {get{return Contrast?SystemColors.WindowText:Color.FromArgb(80,98,127);}}
        static Color Blue {get{return Contrast?SystemColors.Highlight:Color.FromArgb(49,83,197);}}
        static Color Red {get{return Contrast?SystemColors.WindowText:Color.FromArgb(169,46,69);}}
        static Color Light {get{return Contrast?SystemColors.Window:Color.FromArgb(226,235,255);}}
        static Color Rule {get{return Contrast?SystemColors.WindowText:Color.FromArgb(215,225,240);}}
        int P(double number){return (int)Math.Round(scale*number);}
        static readonly TextFormatFlags Options=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
        static void Label(Graphics g,string text,Rectangle area,Font face,Color color,bool center=false) {
            TextRenderer.DrawText(g,text,face,area,color,Options|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }

        internal SessionLibrary(ChatBook book,Action<string,string> request,Action back) {
            this.book=book;this.request=request;this.back=back;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            AutoScaleMode=AutoScaleMode.None;
            AccessibleName="会话记录";
            TabStop=false;BackColor=Canvas;
        }

        sealed class Item : Button {
            internal SessionLibrary Owner;
            internal string Subtitle,Symbol;
            internal bool Primary,Danger,Selected;
            bool over;
            internal Item() {
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                UseMnemonic=false;Cursor=DesktopChrome.Pointer;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnPaint(PaintEventArgs e) {
                var g=e.Graphics;
                g.Clear(Canvas);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Color text=Danger?Red:Ink;
                Color background=Selected?Light:Canvas;
                if(Selected && !Contrast)text=Blue;
                if(Enabled && over)background=Danger&&!Contrast?Color.FromArgb(255,232,238):Light;
                if(Primary && Enabled) {
                    background=Danger&&!Contrast?Red:Blue;
                    text=Contrast?SystemColors.HighlightText:Color.White;
                }
                if(!Enabled)text=Contrast?SystemColors.GrayText:Color.FromArgb(127,142,166);
                using(var path=GlassSurface.Rounded(Rectangle.Inflate(ClientRectangle,-1,-1),Owner.P(10)))
                using(var fill=new SolidBrush(background))
                using(var line=new Pen(Contrast?SystemColors.WindowText:Blue,Math.Max(1,Owner.scale))) {
                    g.FillPath(fill,path);
                    if(Contrast || (Focused && ShowFocusCues))g.DrawPath(line,path);
                }
                if(Symbol!=null) {
                    Glyph.Paint(g,Symbol,Width/2f,Height/2f,Owner.scale*.87f,text);
                } else if(Subtitle==null) {
                    Label(g,Text,ClientRectangle,Primary?Owner.title:Owner.normal,text,true);
                } else {
                    int x=Owner.P(14), y=Height/2;
                    if(Selected){
                        using(var bar=new SolidBrush(Blue))g.FillEllipse(bar,Owner.P(11),y-Owner.P(3),Owner.P(6),Owner.P(6));
                        x=Owner.P(25);
                    }
                    Label(g,Text,new Rectangle(x,y-Owner.P(21),Width-x-Owner.P(9),Owner.P(23)),Owner.title,text);
                    Label(g,Subtitle,new Rectangle(x,y+Owner.P(1),Width-x-Owner.P(9),Owner.P(21)),Owner.small,Secondary);
                }
            }
        }

        Item Add(string id,string label,int left,int top,int width,int height,Action click) {
            var item=new Item {Owner=this,Tag=id,Text=label,AccessibleName=label,TabIndex=Controls.Count,
                Bounds=new Rectangle(left,top,width,height),Font=normal,BackColor=Canvas};
            item.Click+=(s,e)=>click();
            Controls.Add(item);
            return item;
        }
        void ReleaseFonts() {
            foreach(var face in new[]{normal,small,title,heading})if(face!=null)face.Dispose();
        }
        Font Face(float size,bool bold=false) {
            return new Font("Microsoft YaHei UI",size*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        internal void Arrange(float ratio) {
            SuspendLayout();
            try {
                while(Controls.Count>0) {
                    var old=Controls[Controls.Count-1];Controls.Remove(old);old.Dispose();
                }
                if(scale!=ratio) {
                    ReleaseFonts();
                    scale=ratio;
                    normal=Face(13);small=Face(11.5f);title=Face(13.5f,true);heading=Face(17,true);
                }
                if(question!=null) {
                    Add("cancel","取消",Width/2-P(104),Height/2+P(36),P(96),P(37),()=>CancelPrompt());
                    var yes=Add("confirm",approve,Width/2+P(8),Height/2+P(36),P(96),P(37),()=>{
                        string op=operation,id=target;
                        question=null;
                        Confirmed=true;
                        try {request(op,id);} finally {Confirmed=false;}
                        if(!IsDisposed && !Disposing)Arrange(scale);
                    });
                    yes.Primary=yes.Danger=true;
                    return;
                }
                var close=Add("back","返回对话",P(10),P(12),P(34),P(34),back);
                close.Symbol="prev";
                var temporary=Add("temporary",book.Temporary?"临时中":"临时会话",Width-P(194),P(11),P(86),P(36),()=>request("temporary",null));
                temporary.Selected=book.Temporary;
                temporary.Enabled=book.Stored && !book.Temporary;
                var create=Add("new","＋ 新对话",Width-P(105),P(11),P(92),P(36),()=>request("new",null));
                create.Primary=true;create.Enabled=book.Stored;
                var all=book.Threads??new ChatSnapshot.Summary[0];
                int available=Height-P(112);
                rows=Math.Max(1,available/P(55));
                pages=Math.Max(1,(all.Length+rows-1)/rows);
                page=Math.Max(0,Math.Min(page,pages-1));
                int rowHeight=Math.Min(P(64),available/rows);
                for(int i=0;i<rows && page*rows+i<all.Length;++i) {
                    var entry=all[page*rows+i];
                    int y=P(61)+i*rowHeight;
                    bool selected=entry.id==book.ActiveId;
                    var row=Add("select-"+entry.id,entry.title,P(11),y,Width-P(66),rowHeight-P(2),()=>request("select",entry.id));
                    var date=DateTimeOffset.Parse(entry.updated_at).LocalDateTime;
                    string when=date.ToString(date.Date==DateTime.Today?"今天 HH:mm":date.Year==DateTime.Today.Year?"MM月dd日  HH:mm":"yyyy年MM月dd日",CultureInfo.InvariantCulture);
                    row.Subtitle=(selected?"当前会话  ·  ":"")+when+"  ·  "+(entry.count>0?entry.count+" 轮":"无法读取");
                    row.Selected=selected;row.AccessibleDescription=row.Subtitle;
                    var delete=Add("delete-"+entry.id,"删除会话 "+entry.title,Width-P(50),y+(rowHeight-P(36))/2,
                        P(36),P(36),()=>Confirm("delete",entry.id,"确定删除这段会话？","删除后无法恢复，已提取的长期记忆仍保留。","删除"));
                    delete.Danger=true;delete.Symbol="clear";
                }
                var clear=Add("clear","清空当前",P(9),Height-P(42),P(79),P(34),
                    ()=>Confirm("clear",null,"清空当前会话？","上下文会一起清除，长期记忆仍保留。","清空"));
                clear.Enabled=book.Items.Count>0;clear.Danger=true;
                if(pages>1) {
                    var prev=Add("prev","上一页",Width-P(115),Height-P(41),P(32),P(32),()=>Page(-1));
                    var next=Add("next","下一页",Width-P(43),Height-P(41),P(32),P(32),()=>Page(1));
                    prev.Symbol="prev";next.Symbol="next";
                    prev.Enabled=page>0;next.Enabled=page+1<pages;
                }
            } finally { ResumeLayout(false);Invalidate(true); }
        }
        internal void Page(int delta) {
            if(!Enabled || question!=null || page+delta<0 || page+delta>=pages)return;
            page+=delta;warning="";Arrange(scale);
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            if(e.Delta!=0)Page(e.Delta<0?1:-1);
            base.OnMouseWheel(e);
        }
        internal void Error(string message){warning=message;question=null;Arrange(scale);}
        internal bool CancelPrompt() {
            if(question==null)return false;
            question=null;Arrange(scale);return true;
        }
        internal void Confirm(string op,string id,string headline,string description,string action) {
            question=headline;detail=description;approve=action;operation=op;target=id;
            Arrange(scale);
            if(!Program.NativeTest)Controls[0].Focus();
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if(normal==null)return;
            var g=e.Graphics;
            g.Clear(Canvas);
            if(question!=null) {
                Label(g,question,new Rectangle(0,Height/2-P(60),Width,P(35)),heading,Ink,true);
                Label(g,detail,new Rectangle(P(10),Height/2-P(18),Width-P(20),P(27)),normal,Secondary,true);
                return;
            }
            using(var pen=new Pen(Rule,Math.Max(1,scale*.7f))) {
                g.DrawLine(pen,P(16),P(55),Width-P(16),P(55));
                g.DrawLine(pen,P(16),Height-P(49),Width-P(16),Height-P(49));
            }
            Label(g,"会话记录",new Rectangle(P(49),P(7),P(115),P(43)),heading,Ink);
            if(book.Threads==null || book.Threads.Length==0) {
                Label(g,book.Stored?"还没有保存的会话":"暂无可用记录",new Rectangle(0,Height/2-P(26),Width,P(25)),title,Ink,true);
                Label(g,book.Stored?"发出第一句后，就能在这里继续聊天。":"重新连接本机服务后，再查看历史。",new Rectangle(0,Height/2+P(3),Width,P(25)),normal,Secondary,true);
            }
            string note=warning!=""?warning:!book.Stored?"仅本次可用":book.Temporary?"未保存临时对话":"在本机加密保存";
            if(pages>1)Label(g,(page+1)+"/"+pages,new Rectangle(Width-P(86),Height-P(41),P(46),P(32)),small,Secondary,true);
            Label(g,note,new Rectangle(P(97),Height-P(42),Width-P(pages>1?213:112),P(34)),small,warning==""?Secondary:Red);
        }
        protected override void Dispose(bool disposing) {
            if(disposing)ReleaseFonts();
            base.Dispose(disposing);
        }
    }
}
