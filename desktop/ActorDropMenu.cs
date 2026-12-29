using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed class ActorDropMenu : Form
    {
        readonly ActorDrop item;
        readonly Point origin;
        DropChoice choice;
        bool confirmed;
        Action<DropStage> feedback;
        readonly Color ground=SystemInformation.HighContrast?SystemColors.Window:Color.FromArgb(250,251,253);
        readonly Color ink=SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(29,46,71);
        readonly Color detail=SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(77,91,111);
        readonly Color hairline=SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(218,225,234);
        readonly Font labelFont,titleFont,noteFont;
        readonly Panel list;
        readonly Timer life;

        // The menu displays a name, never an icon loaded from untrusted files.
        // The full paths are local, selectable text. Only the stage enum goes
        // to the character, for a matched gesture and fixed speech.
        ActorDropMenu(ActorDrop item, Point point)
        {
            this.item=item;
            origin=point;
            Text="Amadeus · 文件操作";
            FormBorderStyle=FormBorderStyle.FixedDialog;
            ShowIcon=MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            KeyPreview=true;
            BackColor=ground;
            var family=SystemFonts.MessageBoxFont.FontFamily;
            float size=Math.Max(10f,SystemFonts.MessageBoxFont.SizeInPoints);
            labelFont=new Font(family,size);
            titleFont=new Font(family,size+1.5f,FontStyle.Bold);
            noteFont=new Font(family,Math.Max(9f,size-1f));
            Font=labelFont;
            list=new Panel {Dock=DockStyle.Fill,AutoScroll=true,BackColor=ground,TabStop=false};
            Controls.Add(list);
            life=new Timer{Interval=500};
            life.Tick+=(s,e)=>{if(!item.Fresh&&Enabled){choice=DropChoice.Cancel;DialogResult=DialogResult.Cancel;life.Stop();}};
            Location=point;
            Load+=(s,e)=>{
                using(var canvas=CreateGraphics())Arrange(Screen.FromPoint(point).WorkingArea,canvas.DpiX/96f);
                ActiveControl=(Control)CancelButton;
            };
            Shown+=(s,e)=>{((Button)CancelButton).Focus();life.Start();};
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && life!=null){life.Stop();life.Dispose();}
            base.Dispose(disposing);
            if(disposing&&labelFont!=null){labelFont.Dispose();titleFont.Dispose();noteFont.Dispose();}
        }
        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            if(key==Keys.Down||key==Keys.Up){
                var focused=ActiveControl;
                if(focused is Button && list.SelectNextControl(focused,key==Keys.Down,true,false,true))return true;
            }
            return base.ProcessCmdKey(ref message,key);
        }

        // The desktop uses physical screen coordinates. A path or target may
        // wrap. Reserve a scrollable area on short monitors instead of silently
        // clipping the file identity, cancel button or confirmation hint.
        void Arrange(Rectangle area,float scale)
        {
            SuspendLayout();list.SuspendLayout();
            try {
                Func<int,int> px=i=>Math.Max(1,(int)Math.Round(i*scale));
                int border=Width-ClientSize.Width,caption=Height-ClientSize.Height;
                int width=Math.Min(px(354),area.Width-border-px(20));
                int limit=area.Height-caption-px(24);
                int pad=px(17),x=pad,y=px(14),inner=width-pad*2;
                var header=new Label{
                    UseMnemonic=false,AutoEllipsis=true,Text=item.Packaged?"Windows 应用":System.IO.Path.GetFileName(item.PathName),
                    ForeColor=ink,Font=titleFont,TextAlign=ContentAlignment.MiddleLeft,
                    AccessibleName="拖入的项目",Bounds=new Rectangle(x,y,inner,Math.Max(px(26),titleFont.Height+px(3)))
                };
                list.Controls.Add(header);
                y=header.Bottom+px(4);
                string locations=item.Packaged?item.PathName.Substring(ActorDropShell.Apps.Length):item.PathName;
                if(item.Shortcut&&item.Application!=null)locations+="\r\n启动目标（不带参数）\r\n"+item.Application;
                int measured=TextRenderer.MeasureText(locations,noteFont,new Size(inner-px(6),Int32.MaxValue),
                    TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl).Height;
                int lines=Math.Min(item.Shortcut?8:5,Math.Max(item.Shortcut&&item.Application!=null?3:1,
                    (int)Math.Ceiling(measured/(double)noteFont.Height)));
                // Measure uninterrupted paths too. TextRenderer sometimes
                // treats a long path with no spaces as a single unbreakable word.
                int rough=0;
                foreach(string part in locations.Split('\n'))
                    rough+=Math.Max(1,(int)Math.Ceiling(TextRenderer.MeasureText(part,noteFont).Width/(double)(inner-px(24))));
                int need=Math.Max(rough,lines);
                lines=Math.Min(need,item.Shortcut?8:5);
                var file=new TextBox{
                    Text=locations,ReadOnly=true,WordWrap=true,Multiline=true,Font=noteFont,
                    BorderStyle=BorderStyle.None,ForeColor=detail,BackColor=ground,
                    AccessibleName="文件及目标完整路径",TabStop=true,ShortcutsEnabled=true,
                    ScrollBars=need>=lines&&lines>=5?ScrollBars.Vertical:ScrollBars.None,
                    Bounds=new Rectangle(x,y,inner,lines*(noteFont.Height+px(2))+px(3))
                };
                file.SelectionStart=file.SelectionLength=0;
                list.Controls.Add(file);
                y=file.Bottom+px(11);
                var line=new Panel{Bounds=new Rectangle(x,y,inner,px(1)),BackColor=hairline};
                list.Controls.Add(line);y+=px(7);
                int rowHeight=Math.Max(px(43),labelFont.Height+px(17));
                int rowPad=px(7);
                Action<DropChoice,string> add=(action,title)=>{
                    var button=Add(list,item,action,title);
                    button.Bounds=new Rectangle(rowPad,y,width-2*rowPad,rowHeight);
                    y=button.Bottom+px(1);
                    if(action==DropChoice.Cancel)CancelButton=button;
                };
                add(DropChoice.Open,item.Packaged?"打开应用":item.Shortcut?"打开目标程序":"打开");
                if(!item.Packaged)add(DropChoice.Locate,"在文件夹中定位");
                if(item.Allows(DropChoice.Admin))add(DropChoice.Admin,"以管理员身份运行…");
                if(!item.Packaged)add(DropChoice.Recycle,item.Shortcut?"将快捷方式移入回收站…":"移入回收站…");
                var divider=new Panel{Bounds=new Rectangle(x,y+px(5),inner,px(1)),BackColor=hairline};
                list.Controls.Add(divider);y=divider.Bottom+px(8);
                var notes=new System.Collections.Generic.List<string>();
                if(item.Allows(DropChoice.Admin))notes.Add("需要管理员权限时，请在系统弹窗中核对程序和发布者。");
                if(!item.Allows(DropChoice.Open))notes.Add(item.Shortcut?"无法核实启动目标。":"暂不支持直接打开此类文件。");
                if(item.Packaged)notes.Add("已注册应用只提供打开操作。");
                else if(!item.Allows(DropChoice.Recycle))notes.Add("无法核实回收条件，已停用回收选项。");
                else if(item.Shortcut)notes.Add("回收快捷方式会保留目标程序。");
                if(notes.Count>0){
                    var help=new Label{UseMnemonic=false,AutoSize=true,Font=noteFont,ForeColor=detail,
                        MaximumSize=new Size(inner,0),Location=new Point(x,y),Text=String.Join("\r\n",notes.ToArray())};
                    list.Controls.Add(help);help.Size=help.GetPreferredSize(new Size(inner,0));
                    y=help.Bottom+px(6);
                }
                add(DropChoice.Cancel,"取消");
                int content=y+px(8);
                int extra=content>limit?SystemInformation.VerticalScrollBarWidth+px(3):0;
                ClientSize=new Size(width+extra,Math.Min(content,limit));
                list.AutoScrollMinSize=new Size(0,content);
                int space=px(76);
                int near=origin.X+space,far=origin.X-space-Width;
                int left=near+Width<=area.Right?near:far>=area.Left?far:origin.X;
                Location=new Point(Math.Max(area.Left,Math.Min(left,area.Right-Width)),
                    Math.Max(area.Top,Math.Min(origin.Y-Height/3,area.Bottom-Height)));
            } finally {list.ResumeLayout(true);ResumeLayout(true);}
        }

        sealed class Row : Button
        {
            readonly DropChoice action;
            bool hot,down;
            internal Row(DropChoice action,string text)
            {
                this.action=action;Text=AccessibleName=text;UseMnemonic=false;
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=down=false;Invalidate();}
            protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
            protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
            protected override void OnPaint(PaintEventArgs e)
            {
                if(SystemInformation.HighContrast){base.OnPaint(e);return;}
                var g=e.Graphics;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                bool red=action==DropChoice.Recycle,chosen=Enabled&&(hot||Focused&&ShowFocusCues);
                Color ink=!Enabled?Color.FromArgb(144,156,170):red?Color.FromArgb(163,50,61):Color.FromArgb(29,46,71);
                g.Clear(Parent.BackColor);
                float s=g.DpiX/96f;
                if(chosen){
                    using(var b=new SolidBrush(red?Color.FromArgb(255,235,235):
                        down?Color.FromArgb(211,227,246):Color.FromArgb(226,237,249))){
                        using(var bg=new GraphicsPath()){
                            float r=12*s;bg.AddArc(1,1,r,r,180,90);bg.AddArc(Width-2-r,1,r,r,270,90);
                            bg.AddArc(Width-2-r,Height-r-2,r,r,0,90);bg.AddArc(1,Height-2-r,r,r,90,90);
                            bg.CloseFigure();g.FillPath(b,bg);
                        }
                    }
                }
                var state=g.Save();
                g.TranslateTransform(21*s,Height*.5f);g.ScaleTransform(s,s);
                using(var p=new Pen(ink,1.55f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    switch(action){
                      case DropChoice.Open:
                        g.DrawLines(p,new[]{new Point(0,-7),new Point(7,-7),new Point(7,0)});
                        g.DrawLine(p,7,-7,-1,1);
                        g.DrawLines(p,new[]{new Point(-3,-5),new Point(-7,-5),new Point(-7,7),new Point(5,7),new Point(5,3)});break;
                      case DropChoice.Admin:
                        g.DrawPolygon(p,new[]{new Point(0,-8),new Point(7,-5),new Point(6,3),new Point(0,8),new Point(-6,3),new Point(-7,-5)});
                        g.DrawLine(p,0,-7,0,7);g.DrawLine(p,-6,0,6,0);break;
                      case DropChoice.Locate:
                        g.DrawPolygon(p,new[]{new Point(-8,-6),new Point(-2,-6),new Point(0,-4),new Point(8,-4),new Point(8,6),new Point(-8,6)});
                        g.DrawLine(p,-8,-1,8,-1);break;
                      case DropChoice.Recycle:
                        g.DrawLine(p,-8,-5,8,-5);g.DrawLine(p,-3,-8,3,-8);
                        g.DrawLines(p,new[]{new Point(-6,-4),new Point(-5,7),new Point(5,7),new Point(6,-4)});
                        g.DrawLine(p,-2,-1,-2,4);g.DrawLine(p,2,-1,2,4);break;
                      default:g.DrawLine(p,-5,-5,5,5);g.DrawLine(p,-5,5,5,-5);break;
                    }
                }
                g.Restore(state);
                int textX=(int)(39*s);
                TextRenderer.DrawText(g,Text,Font,new Rectangle(textX,0,Width-textX-8,Height),ink,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-3,-3));
            }
        }

        Button Add(Control list,ActorDrop item,DropChoice action,string label)
        {
            var button=new Row(action,label){
                Enabled=action==DropChoice.Cancel||item.Allows(action),
                TabIndex=list.Controls.Count+1,
                Tag=action
            };
            button.Click+=(s,e)=>{
                if(!item.Fresh){choice=DropChoice.Cancel;DialogResult=DialogResult.Cancel;return;}
                if(action==DropChoice.Admin) {
                    if(feedback!=null)feedback(DropStage.RequestingAdmin);
                    if(MessageBox.Show(this,"要向 Windows 申请管理员权限吗？\r\n\r\n"+item.Application+
                        "\r\n\r\n请在系统弹窗中核对程序和发布者。","确认申请管理员权限",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                        choice=DropChoice.Cancel;DialogResult=DialogResult.Cancel;return;
                    }
                }
                if(action==DropChoice.Recycle)confirmed=MessageBox.Show(this,
                    (item.Shortcut?"只回收快捷方式，保留目标程序。":"将此文件移入回收站。")+
                    "\r\n\r\n"+item.PathName+"\r\n\r\n确定继续？",
                    "确认移入回收站",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                choice=action;
                DialogResult=action==DropChoice.Cancel?DialogResult.Cancel:DialogResult.OK;
            };
            list.Controls.Add(button);
            return button;
        }
        internal static async System.Threading.Tasks.Task PresentAsync(string path,Point point,Func<bool> live,Action<DropStage> feedback)
        {
            DropStage result=DropStage.Failed;
            DropChoice selected=DropChoice.Cancel;
            try {
                var item=await ActorDropShell.PreflightAsync(()=>ActorDropShell.Inspect(path),5000);
                if(!live())return;
                if(item!=null&&item.Fresh) {
                    feedback(DropStage.Received);
                    using(var menu=new ActorDropMenu(item,point)) {
                        menu.feedback=feedback;
                        result=DropStage.Cancelled;
                        if(menu.ShowDialog()==DialogResult.OK&&live()) {
                            selected=menu.choice;
                            result=item.Run(selected,menu.confirmed,
                                (i,c)=>ActorDropShell.Execute(i,c,live,menu.confirmed),
                                stage=>{ if(selected!=DropChoice.Admin || stage!=DropStage.Running)
                                    feedback(ActorDrop.Feedback(selected,stage)); });
                        }
                    }
                }
            } catch(Exception){result=DropStage.Failed;}
            if(!live())return;
            feedback(ActorDrop.Feedback(selected,result));
            if(result==DropStage.Failed)MessageBox.Show(
                selected==DropChoice.Locate?"无法确认定位结果，请查看文件资源管理器。":
                selected==DropChoice.Admin?"无法确认管理员运行结果，请查看系统提示。":
                selected==DropChoice.Open?"无法确认是否打开，请查看应用窗口。":
                selected==DropChoice.Recycle?"无法核实回收结果，请检查原位置和回收站。":"无法核实拖入的项目。","Amadeus",
                MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
    }
}
