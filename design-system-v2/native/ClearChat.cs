using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Amadeus.ClearUI
{
    // This is a regular WinForms child. Its owner supplies the actual IME-aware
    // edit control and all command handlers. No service, desktop or audio access.
    public sealed class ClearChat : UserControl
    {
        public readonly Button SendButton, Source, Back, Forward, Clear, Retry, Shelf, Voice, Fold;
        public readonly TextBox Draft;
        public readonly Label Status;
        public readonly ClearTranscript Body;
        public float ScaleFactor {get;private set;}
        public bool HighContrast {get{return surface!=null&&surface.Style==GlassStyle.Contrast;}}
        public int SceneBuilds {get;private set;}
        public int ProtectedRuns {get{return surface==null?0:surface.ProtectedRuns;}}
        public double LowestRatio {get{return surface==null?0:surface.LowestRatio;}}
        internal GlassSurface Surface {get{return surface;}}
        readonly ToolTip hints=new ToolTip{InitialDelay=510,ReshowDelay=125,ShowAlways=false};
        readonly Label placeholder;
        GlassSurface surface;
        Rectangle screen, input;
        Font titleFace,small,editorFace;
        string meta="";
        int version;
        bool prepared,details;
        Color editColor,editInk;
        const TextFormatFlags Line=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
            TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform;

        public ClearChat(TextBox draft) {
            if(draft==null)throw new ArgumentNullException("draft");
            ScaleFactor=1;AutoScaleMode=AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            BackColor=SystemColors.Window;
            TabStop=false;
            Size=new Size(438,412);
            AccessibleName="与红莉栖对话";
            Draft=draft;
            Draft.Multiline=false;
            Draft.BorderStyle=BorderStyle.None;
            Draft.MaxLength=1000;
            Draft.TabIndex=0;
            if(String.IsNullOrWhiteSpace(Draft.AccessibleName))Draft.AccessibleName="输入消息，回车发送";
            Controls.Add(Draft);
            SendButton=Add("发送",1);
            Voice=Add("录音",2);
            Body=new ClearTranscript(this){TabIndex=3};
            Controls.Add(Body);
            Source=Add("连接状态",4);
            Back=Add("上一条",5);
            Forward=Add("下一条",6);
            Clear=Add("清空本次回看",7);
            Retry=Add("重连本机",8);
            Shelf=Add("设置",9);
            Fold=Add("收起对话",10);
            Retry.Visible=false;
            Status=new Hint(this){AccessibleName="对话状态",TabStop=false};
            Controls.Add(Status);
            placeholder=new Label{Text="说点什么…",AutoSize=false,UseMnemonic=false,TabStop=false,
                TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.IBeam};
            placeholder.Click+=(s,e)=>Draft.Focus();
            Controls.Add(placeholder);placeholder.BringToFront();
            Draft.TextChanged+=(s,e)=>UpdateHint();
            Draft.GotFocus+=(s,e)=>UpdateHint();
            Draft.LostFocus+=(s,e)=>UpdateHint();
            SendButton.TextChanged+=(s,e)=>{if(prepared)PlaceEditor();};
            Status.TextChanged+=(s,e)=>hints.SetToolTip(Status,Status.Text);
            Draft.MouseWheel+=(s,e)=>{if(Body.MaxScroll>0)Body.ScrollTo(Body.ScrollOffset-P(54)*e.Delta/120);};
        }
        void UpdateHint(){
            if(IsDisposed||Disposing||!prepared)return;
            placeholder.Visible=Draft.TextLength==0&&!Draft.Focused;
            Invalidate(Rectangle.Inflate(input,P(2),P(2)));
        }
        Button Add(string name,int tab) {
            var b=new ActionFace(this){Text=name,AccessibleName=name,TabIndex=tab};
            Controls.Add(b);
            hints.SetToolTip(b,name);
            b.TextChanged+=(s,e)=>{
                if(b==SendButton||b==Voice||b==Source||b==Retry||b==Shelf) {
                    b.AccessibleName=b.Text;
                    hints.SetToolTip(b,b.Text);
                }
            };
            return b;
        }
        int P(double dip){return (int)Math.Round(dip*ScaleFactor);}
        public void SetScene(Bitmap texture,Rectangle monitor,Rectangle card,float scale,int revision,GlassStyle style) {
            SetScene(texture,monitor,card,scale,revision,style,false);
        }
        public void SetScene(Bitmap texture,Rectangle monitor,Rectangle card,float scale,int revision,GlassStyle style,bool preblurred) {
            if(card.Size!=ClientSize || !(scale>=.5f&&scale<=4) || card.Width<Math.Round(370*scale) ||
                card.Height<Math.Round(238*scale))throw new ArgumentException("Size the native view before SetScene.");
            if(SystemInformation.HighContrast)style=GlassStyle.Contrast;
            if(prepared && version==revision && surface.Card==card && ScaleFactor==scale && monitor==screen &&
                surface.Style==style && surface.HasSource==(texture!=null)&&isPreblurred==preblurred)return;
            var next=new GlassSurface(texture,monitor,card,scale,style,preblurred);
            SuspendLayout();
            try {
                bool fonts=titleFace==null||scale!=ScaleFactor;
                ScaleFactor=scale;screen=monitor;version=revision;isPreblurred=preblurred;
                if(surface!=null)surface.Dispose();
                surface=next;SceneBuilds++;prepared=true;
                if(fonts){
                    var old=new[]{titleFace,small,editorFace};
                    titleFace=new Font("Microsoft YaHei UI",16*scale,FontStyle.Bold,GraphicsUnit.Pixel);
                    small=new Font("Microsoft YaHei UI",12*scale,FontStyle.Regular,GraphicsUnit.Pixel);
                    editorFace=new Font("Microsoft YaHei UI",14.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel);
                    placeholder.Font=Draft.Font=editorFace;Status.Font=small;
                    foreach(var b in new[]{Back,Forward,Clear,Source,Shelf,Fold,Voice,SendButton,Retry})b.Font=small;
                    foreach(var f in old)if(f!=null)f.Dispose();
                }
                using(var cut=GlassSurface.Rounded(ClientRectangle,GlassSurface.Corner*scale))Region=new Region(cut);
                LayoutCard();
            }finally{ResumeLayout(false);}
            Invalidate(true);
        }
        bool isPreblurred;
        bool Compact {get{return Height<P(303);}}
        void LayoutCard(){
            int d=P(33), y=P(Compact?8:13),right=Width-P(12);
            Fold.SetBounds(right-d,y,d,d);
            Shelf.SetBounds(right-P(68),y,d,d);
            Clear.SetBounds(right-P(114),y,d,d);
            Forward.SetBounds(right-P(149),y,d,d);
            Back.SetBounds(right-P(183),y,d,d);
            Retry.SetBounds(Back.Left,y,Clear.Right-Back.Left,d);
            Source.SetBounds(P(54),P(Compact?23:29),Math.Min(P(125),Back.Left-P(55)),P(23));
            input=new Rectangle(P(12),Height-P(Compact?53:59),Width-2*P(12),P(Compact?43:47));
            Status.SetBounds(P(21),input.Top-P(25),Width-P(42),P(22));
            int top=P(Compact?69:83);
            Body.SetBounds(P(12),top,Width-P(24),Status.Top-top-P(1));
            editColor=HighContrast?SystemColors.Window:surface.Average(input);
            if(!HighContrast){
                // This small, flat control fill matches the real native EDIT background.
                // No nested glass material and no see-through text or caret.
                bool light=GlassSurface.Luminance(editColor)>.185;
                editColor=GlassSurface.Mix(editColor,light?Color.White:Color.FromArgb(12,19,23),light?80:41);
            }
            editInk=HighContrast?SystemColors.WindowText:GlassSurface.Luminance(editColor)>.185?
                Color.FromArgb(16,27,35):Color.White;
            Draft.ForeColor=editInk;
            placeholder.BackColor=Draft.BackColor=editColor;
            var hint=GlassSurface.Mix(editInk,editColor,74);
            placeholder.ForeColor=GlassSurface.ContrastRatio(hint,editColor)>4.55?hint:editInk;
            PlaceEditor();
        }
        void PlaceEditor() {
            int h=P(34), w=SendButton.Text=="发送"?h:P(65);
            int mid=input.Top+input.Height/2;
            SendButton.SetBounds(input.Right-P(6)-w,mid-h/2,w,h);
            Voice.SetBounds(SendButton.Left-P(107),mid-h/2,P(104),h);
            int textHeight=Draft.PreferredHeight;
            Draft.SetBounds(input.Left+P(15),mid-textHeight/2,Voice.Left-input.Left-P(19),textHeight);
            placeholder.Bounds=Draft.Bounds;
            UpdateHint();
        }
        public void Present(string question,string answer,string japanese,string metadata,bool pending,bool info){
            meta=metadata??"";
            details=info;
            Back.Visible=Forward.Visible=Clear.Visible=!details;Retry.Visible=details;
            Body.Present(question,answer,japanese,pending,info);
            Invalidate();
        }
        internal void PaintSlice(Graphics g,Rectangle bounds) {
            if(surface==null||surface.Card.Size!=ClientSize){g.Clear(BackColor);return;}
            surface.Paint(g,bounds);
        }
        internal Color Ink(Rectangle area,bool secondary){
            return surface==null?SystemColors.WindowText:surface.ReadInk(null,Point.Empty,area,secondary);
        }
        internal Color ReadInk(Graphics g,Point origin,Rectangle box,bool secondary){
            return surface==null?SystemColors.WindowText:surface.ReadInk(g,origin,box,secondary);
        }
        internal void Write(Graphics g,Point origin,Rectangle box,string text,Font face,bool center,bool quiet){
            if(String.IsNullOrEmpty(text)||box.Width<1||box.Height<1)return;
            var size=TextRenderer.MeasureText(g,text,face,Size.Empty,Line & ~TextFormatFlags.EndEllipsis);
            int w=Math.Min(box.Width,size.Width),h=Math.Min(box.Height,size.Height);
            Rectangle run=new Rectangle(box.X+(center?(box.Width-w)/2:0),box.Y+(box.Height-h)/2,w,h);
            Color ink=ReadInk(g,origin,run,quiet);
            TextRenderer.DrawText(g,text,face,box,ink,Line|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }
        protected override void OnPaintBackground(PaintEventArgs e){PaintSlice(e.Graphics,ClientRectangle);}
        protected override void OnPaint(PaintEventArgs e){
            if(!prepared||surface.Card.Size!=ClientSize)return;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int edge=P(Compact?48:58);
            var title=new Rectangle(P(57),P(Compact?3:8),P(108),P(24));
            Write(g,Point.Empty,title,"红莉栖",titleFace,false,false);
            var mark=new Rectangle(P(19),P(Compact?10:14),P(30),P(30));
            var save=g.Save();g.TranslateTransform(mark.Left,mark.Top);g.ScaleTransform(ScaleFactor,ScaleFactor);
            Glyph.Ribbon(g,Ink(mark,false).GetBrightness()>.5,HighContrast);
            g.Restore(save);
            Color hair=Ink(new Rectangle(P(15),edge,Width-P(30),P(1)),false);
            using(var p=new Pen(Color.FromArgb(HighContrast?220:36,hair),Math.Max(1,.57f*ScaleFactor))){
                int split=Shelf.Left-P(7);
                g.DrawLine(p,split,Fold.Top+P(8),split,Fold.Bottom-P(8));
                g.DrawLine(p,P(20),edge,Width-P(20),edge);
            }
            Write(g,Point.Empty,new Rectangle(P(17),edge+P(2),Width-P(34),Body.Top-edge-P(1)),meta,small,true,true);
            using(var line=GlassSurface.Rounded(input,input.Height*.5f))
            using(var solid=new SolidBrush(editColor))
            using(var p=new Pen(HighContrast?SystemColors.WindowText:Draft.Focused?
                (editInk.GetBrightness()>.5?Color.FromArgb(200,194,225,255):Color.FromArgb(201,24,106,187)):
                Color.FromArgb(47,editInk),Math.Max(1,ScaleFactor*(Draft.Focused?1.25f:.6f)))){
                g.FillPath(solid,line);g.DrawPath(p,line);
            }
            base.OnPaint(e);
        }
        sealed class Hint : Label {
            readonly ClearChat owner;
            public Hint(ClearChat parent){owner=parent;AutoSize=false;UseMnemonic=false;SetStyle(ControlStyles.UserPaint,true);}
            protected override void OnPaintBackground(PaintEventArgs e){owner.PaintSlice(e.Graphics,Bounds);}
            protected override void OnPaint(PaintEventArgs e){owner.Write(e.Graphics,Location,ClientRectangle,Text,Font,false,true);}
        }
        internal sealed class ActionFace : Button {
            readonly ClearChat owner;
            bool over,down,entered;
            public ActionFace(ClearChat parent) {
                owner=parent;Cursor=Cursors.Hand;UseVisualStyleBackColor=false;UseMnemonic=false;
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){over=down=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
            protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
            protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)down=false;Invalidate();base.OnMouseCaptureChanged(e);}
            protected override void OnEnter(EventArgs e){entered=true;base.OnEnter(e);Invalidate();}
            protected override void OnLeave(EventArgs e){entered=down=false;base.OnLeave(e);Invalidate();}
            protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space){down=true;Invalidate();}base.OnKeyDown(e);}
            protected override void OnKeyUp(KeyEventArgs e){if(e.KeyCode==Keys.Space){down=false;Invalidate();}base.OnKeyUp(e);}
            protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
            protected override void OnLostFocus(EventArgs e){entered=down=false;base.OnLostFocus(e);Invalidate();}
            protected override void OnPaintBackground(PaintEventArgs e){
                if(this==owner.Voice||this==owner.SendButton)e.Graphics.Clear(owner.editColor);
                else owner.PaintSlice(e.Graphics,Bounds);
            }
            protected override void OnPaint(PaintEventArgs e){owner.DrawButton(this,e.Graphics,Enabled&&over,Enabled&&down,Enabled&&(entered||Focused));}
        }
        void DrawButton(Button b,Graphics g,bool hot,bool down,bool focus) {
            if(!prepared||b.Width<=2||b.Height<=2)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var box=Rectangle.Inflate(b.ClientRectangle,-1,-1);
            bool send=b==SendButton, recording=b==Voice, source=b==Source;
            Color ink=send||recording?editInk:Ink(b.Bounds,false);
            bool reverse=ink.GetBrightness()>.5;
            using(var path=GlassSurface.Rounded(box,box.Height*.5f)){
                if(send||hot||focus) {
                    Color fill=Color.FromArgb(down?54:hot?31:23,ink);
                    if(send){
                        fill=HighContrast?(b.Enabled?SystemColors.Highlight:SystemColors.Window):!b.Enabled?Color.FromArgb(66,ink):
                            b.Text=="发送"?(reverse?Color.FromArgb(239,247,252):Color.FromArgb(28,51,68)):
                            (reverse?Color.FromArgb(255,216,220):Color.FromArgb(150,37,59));
                        if(b.Enabled&&hot&&!HighContrast)fill=GlassSurface.Mix(fill,reverse?Color.White:Color.Black,down?78:34);
                        ink=HighContrast?SystemColors.HighlightText:!b.Enabled?ink:reverse?
                            Color.FromArgb(30,43,55):Color.White;
                    }
                    using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
                }
                if(send&&HighContrast&&!b.Enabled){
                    using(var disabled=new Pen(SystemColors.GrayText,Math.Max(1,ScaleFactor)))g.DrawPath(disabled,path);
                }
                if(focus){
                    using(var line=new Pen(HighContrast?SystemColors.WindowText:reverse?Color.White:Color.FromArgb(0,83,156),
                        Math.Max(1,1.4f*ScaleFactor)))g.DrawPath(line,path);
                }
            }
            if(!b.Enabled)ink=HighContrast?SystemColors.GrayText:Color.FromArgb(117,ink);
            string name=send?(b.Text=="发送"?"send":"stop"):b==Shelf?"prefs":b==Fold?"fold":b==Back?"prev":
                b==Forward?"next":b==Clear?"clear":recording?"mic":source?"source":"";
            if(source){
                string text=b.Text.TrimEnd(' ','›');
                var line=new Rectangle(P(15),0,b.Width-P(30),b.Height);
                Write(g,b.Location,line,text,b.Font,false,false);
                int width=Math.Min(line.Width,TextRenderer.MeasureText(g,text,b.Font,Size.Empty,Line & ~TextFormatFlags.EndEllipsis).Width);
                var c=HighContrast?ink:text.Contains("异常")||text.Contains("中断")?
                    (reverse?Color.LightPink:Color.Firebrick):text=="已联网"||text=="离线规则"?
                    (reverse?Color.FromArgb(120,239,191):Color.FromArgb(12,119,88)):ink;
                using(var dot=new SolidBrush(c))g.FillEllipse(dot,P(4),b.Height/2f-P(3),P(6),P(6));
                Glyph.Paint(g,"next",line.Left+width+P(7),b.Height/2f,ScaleFactor*.62f,ink);
            } else if(recording||name=="stop"){
                int width=Math.Min(TextRenderer.MeasureText(g,b.Text,b.Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width,b.Width-P(23));
                int left=(b.Width-width-P(19))/2;
                Glyph.Paint(g,name,left+P(7),b.Height/2f,ScaleFactor*.91f,ink);
                TextRenderer.DrawText(g,b.Text,b.Font,new Rectangle(left+P(19),0,b.Width-left-P(19),b.Height),
                    b.Enabled||HighContrast?ink:GlassSurface.Mix(editInk,editColor,95),Line & ~TextFormatFlags.EndEllipsis);
            } else if(b==Retry)Write(g,b.Location,b.ClientRectangle,b.Text,b.Font,true,false);
            else Glyph.Paint(g,name,b.Width/2f,b.Height/2f,ScaleFactor*(down?.92f:hot?1.08f:1f),ink);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                prepared=false;hints.Dispose();
                if(surface!=null)surface.Dispose();
                if(titleFace!=null)titleFace.Dispose();
                if(small!=null)small.Dispose();
                if(editorFace!=null)editorFace.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
