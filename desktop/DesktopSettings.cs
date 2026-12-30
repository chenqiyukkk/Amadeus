using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus
{
    // A local, explicitly opened card. Never a web page, never a topmost
    // overlay. The only editable secret is a native masked edit control.
    internal sealed partial class DesktopSettings : Form
    {
        internal const int WidthUnits=772,HeightUnits=536;
        const int RailWidth=200;
        // This panel can float over arbitrary applications. Its appearance
        // never depends on what happened to be behind a just-created control.
        static readonly Color sidebar=Color.FromArgb(24,36,63);
        internal const string Release="20261230.1";
        internal static readonly string BuildLabel=RunningBuild();
        static string RunningBuild() {
            try {
                string path=typeof(DesktopSettings).Assembly.Location;
                using(var source=File.OpenRead(path))
                using(var algorithm=System.Security.Cryptography.SHA256.Create())
                    return "构建 "+Release+"   ·   SHA-256 "+BitConverter.ToString(
                        algorithm.ComputeHash(source),0,6).Replace("-","");
            } catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return "构建 "+Release+"   ·   无法读取程序摘要";
        }
        static readonly Color ink=Color.FromArgb(26,40,70),soft=Color.FromArgb(82,98,127);
        static readonly Color blue=Color.FromArgb(49,83,197),ruby=Color.FromArgb(173,46,67);
        static readonly Color paper=Color.White,canvas=Color.FromArgb(244,247,252);
        static readonly Color fieldFill=Color.FromArgb(246,249,253),edge=Color.FromArgb(218,226,240);
        static readonly Color pale=Color.FromArgb(200,213,238),mint=Color.FromArgb(124,234,215);
        static readonly Color good=Color.FromArgb(12,119,99);
        static readonly string[] sections={"AI 模型","人物与语音","桌面与屏幕","交互与性能","隐私与记忆","关于及退出"};
        static readonly string[] glyphs={"ai","voice","screen","speed","privacy","info"};
        static readonly string[] subheads={"","试试另一套衣服，调整人物位置、大小和回复语音。",
            "选择壁纸所在的显示器和背景。","设置她如何回应鼠标、多久主动打招呼。",
            "会话记录和长期记忆可以分开管理。","查看当前构建与常用快捷键。"};
        sealed class GlassAction : Button {
            internal DesktopSettings Panel;
            internal bool Primary,Plain;
            bool over,down;
            internal GlassAction() {
                FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;BackColor=canvas;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                    ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
                FlatAppearance.BorderSize=0;
            }
            sealed class SwitchAccessibility : ButtonBase.ButtonBaseAccessibleObject {
                readonly GlassAction toggle;
                internal SwitchAccessibility(GlassAction toggle):base(toggle){this.toggle=toggle;}
                public override AccessibleRole Role {get{return AccessibleRole.CheckButton;}}
                public override AccessibleStates State {
                    get{return toggle.Primary?base.State|AccessibleStates.Checked:base.State;}
                }
                public override string DefaultAction {get{return toggle.Text;}}
                public override void DoDefaultAction(){toggle.PerformClick();}
            }
            sealed class ChoiceAccessibility : ButtonBase.ButtonBaseAccessibleObject {
                readonly GlassAction option;
                readonly bool tab;
                internal ChoiceAccessibility(GlassAction option,bool tab):base(option){this.option=option;this.tab=tab;}
                public override AccessibleRole Role {get{return tab?AccessibleRole.PageTab:AccessibleRole.RadioButton;}}
                public override AccessibleStates State {
                    get {
                        var state=base.State|AccessibleStates.Selectable;
                        return !option.Primary?state:state|(tab?AccessibleStates.Selected:AccessibleStates.Checked);
                    }
                }
                public override string DefaultAction {get{return "选择";}}
                public override void DoDefaultAction(){option.PerformClick();}
            }
            protected override AccessibleObject CreateAccessibilityInstance() {
                string id=Tag as string;
                if(IsSwitch(id))return new SwitchAccessibility(this);
                if(id!=null && (id.StartsWith("tab") || IsSegment(id)))
                    return new ChoiceAccessibility(this,id.StartsWith("tab"));
                return base.CreateAccessibilityInstance();
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){down=over=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
            protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
            protected override void OnPaint(PaintEventArgs e) {
                // ButtonBase may suppress transparent background painting. Cover
                // the whole client area before drawing the rounded overlay.
                if(Panel!=null && Panel.ClientRectangle.Contains(Bounds))Panel.Backdrop(e.Graphics,Bounds);
                else e.Graphics.Clear(SystemColors.Window);
                if(Panel!=null)Panel.DrawAction(e.Graphics,this,over&&Enabled,over&&down&&Enabled,Focused&&ShowFocusCues);
            }
        }
        // Keep native check-box semantics for keyboard and screen readers,
        // and scale the glyph with its label instead of the primary monitor.
        sealed class AgreementChoice : CheckBox {
            readonly DesktopSettings owner;
            internal AgreementChoice(DesktopSettings panel) {
                owner=panel;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                    ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
            }
            protected override void OnPaint(PaintEventArgs e) {owner.DrawAgreement(e.Graphics,this,Focused&&ShowFocusCues);}
        }
        sealed class SecretEdit : TextBox {
            readonly Action paste;
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]
            static extern IntPtr SendMessage(IntPtr h,int message,IntPtr showWhileFocused,string text);
            string cue="";
            internal string Cue {
                set {cue=value;if(IsHandleCreated)ApplyCue();}
            }
            void ApplyCue(){SendMessage(Handle,0x1501,IntPtr.Zero,cue);}
            protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);ApplyCue();}
            internal SecretEdit(Action paste) {
                this.paste=paste;
                var menu=new ContextMenuStrip{ShowImageMargin=false};
                var insert=new ToolStripMenuItem("粘贴",null,(s,e)=>paste()){ShortcutKeyDisplayString="Ctrl+V"};
                var select=new ToolStripMenuItem("全选",null,(s,e)=>SelectAll()){ShortcutKeyDisplayString="Ctrl+A"};
                menu.Items.Add(insert);
                menu.Items.Add(select);
                menu.Opening+=(s,e)=>{insert.Enabled=!ReadOnly;select.Enabled=TextLength>0;};
                ContextMenuStrip=menu;
            }
            protected override bool ProcessCmdKey(ref Message m,Keys key) {
                // ShortcutsEnabled=false consumes these commands before KeyDown.
                if(key==(Keys.Control|Keys.V) || key==(Keys.Shift|Keys.Insert)){paste();return true;}
                if(key==(Keys.Control|Keys.A)){SelectAll();return true;}
                return base.ProcessCmdKey(ref m,key);
            }
            protected override void WndProc(ref Message m) {
                const int WM_CUT=0x300, WM_COPY=0x301, WM_PASTE=0x302;
                if(m.Msg==WM_PASTE){paste();return;}
                if(m.Msg==WM_COPY || m.Msg==WM_CUT)return;
                base.WndProc(ref m);
            }
            protected override void Dispose(bool disposing) {
                if(disposing && ContextMenuStrip!=null)ContextMenuStrip.Dispose();
                base.Dispose(disposing);
            }
        }
        readonly Dictionary<string,Font> fonts=new Dictionary<string,Font>();
        readonly Action<string> command;
        float scale;
        bool reflowing,portraitTried,fullTried,previewClassic;
        Bitmap portrait,fullPortrait;
        internal readonly TextBox KeyBox;
        Func<string> readKeyText=()=>Program.NativeTest?"":Clipboard.GetText(TextDataFormat.UnicodeText);
        string pasteIssue="";
        Rectangle KeyArea {get{return R(246,211,383,42);}}
        readonly List<Button> buttons=new List<Button>();
        internal bool Welcome, Invite, Paused, Memory, Saved, Saving, EnabledCloud, Dirty, Orbit;
        internal bool MemoryPaused {get;set;}
        internal bool Ambient,PlainBackdrop;
        internal bool VoiceAsides=true;
        internal int VoiceVolume=100;
        internal bool Classic,Stroll=true;
        internal int AmbientPace=2,ActorPercent=72;
        internal string ActorPosition="center",ChatStatus="正在准备";
        internal bool Ready, StorageFault, Warning, TestRunning;
        internal string Confirming="", Charge="", Limit="0.02", Remaining="—", Operation="";
        internal int KeyRevision, OutputTokens=256;
        internal LocalAiStatus ApprovalFor;
        CheckBox credits,charges,miniSpeech;
        internal bool MiniSpeechAllowed;
        internal bool IncludeSpeech {get{return miniSpeech!=null && miniSpeech.Checked && Confirming=="enable" && Target.provider=="minimax";}}
        Button submit;
        internal bool Agreed {
            get {return credits!=null && charges!=null && credits.Checked && charges.Checked;}
        }
        internal string Voice, ScreenText, Actor, Mode, Feedback="", Model="", Budget="", Provider="";
        internal int Page;
        ControlWindow.Presentation Bars {get{return Tag as ControlWindow.Presentation;}}
        internal DesktopSettings(Rectangle box,Action<string> command) {
            if(Program.NativeTest && box.IntersectsWith(SystemInformation.VirtualScreen))throw new InvalidOperationException();
            this.command=command;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;TopMost=false;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            // MaxWindowTrackSize reflects the current display. A second
            // monitor (or an offscreen fixture) can be substantially larger.
            DoubleBuffered=true;
            MaximumSize=box.Size;
            Location=box.Location;
            // Unlike setting Bounds, assigning ClientSize retains the full
            // requested dimensions until the first HWND is created.
            ClientSize=box.Size;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.Opaque,true);
            scale=Math.Min(box.Width/(float)WidthUnits,box.Height/(float)HeightUnits);
            BackColor=canvas;
            Text="Amadeus 设置";
            ClipPanel(box.Size);
            AccessibleDescription=BuildLabel;
            bool contrast=SystemInformation.HighContrast;
            KeyBox=new SecretEdit(()=>PasteKey(false)){BorderStyle=BorderStyle.None,UseSystemPasswordChar=true,
                MaxLength=1024,Multiline=false,AllowDrop=false,ShortcutsEnabled=false,AccessibleName="API Key",
                Font=Face(14),BackColor=contrast?SystemColors.Window:fieldFill,
                ForeColor=contrast?SystemColors.WindowText:ink,Visible=false};
            WatchFocus(KeyBox);
            KeyBox.TextChanged+=(s,e)=>{
                pasteIssue="";
                ++KeyRevision;
                KeyBox.ClearUndo();
                if(!Saving && KeyBox.Visible){Feedback="";Warning=false;}
                foreach(var b in buttons) {
                    var id=b.Tag as string;
                    if(!b.IsDisposed && (id=="test"||id=="enable"||id=="delete")) {
                        if(id=="enable")((GlassAction)b).Primary=Saved && !Dirty && KeyBox.TextLength==0;
                        b.Enabled=CanUseSaved(id);
                    }
                    if(!b.IsDisposed && id=="save") {
                        ((GlassAction)b).Primary=!Saved || Dirty || KeyBox.TextLength>0;
                        b.Enabled=CanSave;
                        b.Invalidate();
                    }
                }
                Invalidate();
            };
            Controls.Add(KeyBox);
            FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;command("close");}};
        }
        void WatchFocus(Control field) {
            field.GotFocus+=(s,e)=>Invalidate();
            field.LostFocus+=(s,e)=>Invalidate();
        }
        void ClipPanel(Size size) {
            using(var path=Round(new Rectangle(Point.Empty,size),P(18)))Region=new Region(path);
        }
        void PasteKey(bool replaceAll) {
            if(KeyBox.IsDisposed || !KeyBox.Visible || !KeyBox.Enabled || KeyBox.ReadOnly)return;
            string value;
            try {value=(readKeyText()??"").Trim();}
            catch(System.Runtime.InteropServices.ExternalException) {
                pasteIssue="剪贴板正忙，请稍后重试。";Invalidate();return;
            }
            int kept=replaceAll?0:KeyBox.TextLength-KeyBox.SelectionLength;
            if(value.Length==0)pasteIssue="剪贴板里没有文本，请先复制 API Key。";
            else if(kept+value.Length>KeyBox.MaxLength)pasteIssue="密钥过长，请检查是否重复粘贴。";
            else if(!System.Text.RegularExpressions.Regex.IsMatch(value,@"\A[!-~]+\z"))
                pasteIssue="请只复制一行 API Key，密钥中不能有空格或换行。";
            else {
                pasteIssue="";
                if(replaceAll)KeyBox.SelectAll();
                KeyBox.SelectedText=value;
                KeyBox.ClearUndo();
                if(!Program.NativeTest)KeyBox.Focus();
            }
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left && e.Button!=MouseButtons.Right)return;
            if(KeyBox.Visible && KeyArea.Contains(e.Location)) {
                KeyBox.Focus();
                if(e.Button==MouseButtons.Right)KeyBox.ContextMenuStrip.Show(this,e.Location);
                return;
            }
            foreach(var field in aiEdits)
                if(Rectangle.Inflate(field.Bounds,P(10),P(9)).Contains(e.Location)){field.Focus();return;}
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get {var p=base.CreateParams;
                // Composite the native EDIT and owner-drawn controls as a
                // single subtree during first exposure and page rebuilds.
                p.ExStyle=(p.ExStyle&~0x40088)|(ShowInTaskbar?0x40000:0x80)|0x02000000;
                if(Program.NativeTest)p.ExStyle|=0x08000000;
                return p;}
        }
        protected override void SetVisibleCore(bool value) {
            base.SetVisibleCore(value);
            if(value && Visible && !Disposing && IsHandleCreated)Refresh();
        }
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        protected override void OnLoad(EventArgs e) {
            // The tray can be on a different monitor from the wallpaper.
            // Use the newly created window's DPI before its first visible frame.
            if(!Program.NativeTest && ShowInTaskbar) {
                var area=Screen.FromHandle(Handle).WorkingArea;
                ChangeDpi(area,Location,Math.Max(1f,GetDpiForWindow(Handle)/96f),true);
            }
            base.OnLoad(e);
        }
        // Only the explicitly opened settings window is movable. Let Windows
        // handle dragging, including accessibility shortcuts. Do not turn the
        // onboarding card or an offscreen verification form into a drag target.
        protected override void WndProc(ref Message m) {
            const int WM_NCHITTEST=0x84, WM_DPICHANGED=0x2E0;
            if(!Program.NativeTest && ShowInTaskbar && KeyBox!=null) {
                if(m.Msg==WM_DPICHANGED && !reflowing && m.LParam!=IntPtr.Zero) {
                    int x=Marshal.ReadInt32(m.LParam),y=Marshal.ReadInt32(m.LParam,4);
                    var area=Screen.FromRectangle(Rectangle.FromLTRB(x,y,Marshal.ReadInt32(m.LParam,8),
                        Marshal.ReadInt32(m.LParam,12))).WorkingArea;
                    ChangeDpi(area,new Point(x,y),(m.WParam.ToInt64()&65535)/96f);
                    m.Result=IntPtr.Zero;return;
                }
                if(m.Msg==WM_NCHITTEST) {
                    base.WndProc(ref m);
                    var p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
                    if(m.Result==(IntPtr)1 && p.Y>=0 && p.Y<P(74) && GetChildAtPoint(p)==null)
                        m.Result=(IntPtr)2;
                    return;
                }
            }
            base.WndProc(ref m);
        }
        void ChangeDpi(Rectangle area,Point origin,float ratio,bool center=false) {
            float next=Math.Min(ratio,Math.Min((area.Width-20f)/WidthUnits,(area.Height-16f)/HeightUnits));
            if(reflowing || next<=0 || IsDisposed || Disposing)return;
            if(center && Math.Abs(next-scale)<.002f && area.Contains(Bounds))return;
            reflowing=true;
            try {
                // Do not lose an unsubmitted edit or silently grant consent
                // when a window crosses monitors.
                if(EditingTarget && !choosingService && aiEdits.Count>0)ReadEdits();
                bool credit=credits!=null && credits.Checked,charge=charges!=null && charges.Checked,
                    speech=miniSpeech!=null && miniSpeech.Checked;
                scale=next;
                int w=P(WidthUnits),h=P(HeightUnits);
                if(center)origin=new Point(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2);
                MaximumSize=new Size(w,h);
                Bounds=new Rectangle(Math.Max(area.Left,Math.Min(origin.X,area.Right-w)),
                    Math.Max(area.Top,Math.Min(origin.Y,area.Bottom-h)),w,h);
                scale=Math.Min(ClientSize.Width/(float)WidthUnits,ClientSize.Height/(float)HeightUnits);
                ClipPanel(ClientSize);
                var oldFonts=new List<Font>(fonts.Values);
                fonts.Clear();
                KeyBox.Font=Face(14);
                Build();
                if(credits!=null)credits.Checked=credit;
                if(charges!=null)charges.Checked=charge;
                if(miniSpeech!=null)miniSpeech.Checked=speech;
                foreach(var f in oldFonts)f.Dispose();
            } finally {reflowing=false;}
        }
        int P(float n){return (int)Math.Round(n*scale);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(x+w)-P(x),P(y+h)-P(y));}
        Font Face(int size,bool bold=false,bool symbol=false) {
            var id=size+"-"+bold+"-"+symbol;
            Font f;
            if(!fonts.TryGetValue(id,out f))fonts[id]=f=new Font(symbol?"Segoe MDL2 Assets":"Microsoft YaHei UI",
                Math.Max(9,P(size)),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            return f;
        }
        static GraphicsPath Round(Rectangle r,int radius) {
            var p=new GraphicsPath();int d=Math.Max(1,Math.Min(Math.Min(r.Width,r.Height),radius*2));
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            p.CloseFigure();return p;
        }
        static bool HighContrast {get{return SystemInformation.HighContrast;}}
        void Tile(Graphics g,Rectangle r,Color color,int radius=10,Color? outline=null) {
            using(var path=Round(r,P(radius)))
            using(var fill=new SolidBrush(HighContrast?SystemColors.Window:color)) {
                g.FillPath(fill,path);
                if(HighContrast)g.DrawPath(SystemPens.WindowText,path);
                else if(outline.HasValue)using(var pen=new Pen(outline.Value,Math.Max(1,scale*.8f)))
                    g.DrawPath(pen,path);
            }
        }
        void Rule(Graphics g,int y,int x=246,int end=726) {
            using(var line=new Pen(HighContrast?SystemColors.WindowText:edge,Math.Max(1,scale*.65f)))
                g.DrawLine(line,P(x),P(y),P(end),P(y));
        }
        void Group(Graphics g,int y,int height,params int[] separators) {
            var rect=R(226,y,520,height);
            if(!g.IsVisible(Rectangle.Inflate(rect,2,3)))return;
            if(!HighContrast)Tile(g,R(226,y+2,520,height),Color.FromArgb(13,28,43,83),14);
            Tile(g,rect,paper,14,edge);
            foreach(int split in separators)Rule(g,split);
        }
        // All HWNDs paint their own complete backing. Rounded corners and
        // unfilled buttons must not reveal the desktop or stale child pixels.
        void Backdrop(Graphics g,Rectangle area) {
            g.Clear(HighContrast?SystemColors.Window:area.Left>=P(RailWidth)?canvas:sidebar);
            if(area.Right<=P(RailWidth))return;
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(-area.Left,-area.Top);
            if(area.Left<P(RailWidth)) {
                using(var brush=new SolidBrush(HighContrast?SystemColors.Window:canvas))
                    g.FillRectangle(brush,P(RailWidth),0,Width-P(RailWidth),Height);
                if(HighContrast)g.DrawLine(SystemPens.WindowText,P(RailWidth),0,P(RailWidth),Height);
            }
            if(Welcome)Group(g,90,305,185,293);
            else switch(Page) {
                case 0:Group(g,90,350);break;
                case 1:Group(g,90,368,302);break;
                case 2:Group(g,90,94);Group(g,200,195);break;
                case 3:Group(g,90,78);Group(g,180,182,301);Group(g,374,76);break;
                case 4:Group(g,90,104);Group(g,210,181,300);break;
                case 5:Group(g,90,110);Group(g,216,209,258,300,342,384);break;
            }
            g.Restore(state);
        }
        const TextFormatFlags TextFlags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
            TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
        void Line(Graphics g,string text,int x,int y,int width,int h,int size=13,bool bold=false,Color? color=null,
                  TextFormatFlags align=TextFormatFlags.Left) {
            if(String.IsNullOrEmpty(text))return;
            TextRenderer.DrawText(g,text,Face(size,bold),R(x,y,width,h),
                HighContrast?SystemColors.WindowText:color??ink,TextFlags|align);
        }
        void DrawField(Graphics g,TextBox field,Rectangle area) {
            Tile(g,area,field.BackColor,9,field.ReadOnly?edge:Color.FromArgb(201,212,232));
            if(field.Focused && (field.TabStop || !field.ReadOnly))FocusRing(g,area,P(9));
        }
        static Bitmap PreviewImage(string relative,int maxHeight) {
            // Keep a small copy for this settings window and immediately
            // release the source. The controls still work without the art.
            try {
                using(var source=new Bitmap(Path.Combine(Program.Root,relative))) {
                    int h=Math.Min(source.Height,maxHeight);
                    return new Bitmap(source,new Size(Math.Max(1,h*source.Width/source.Height),h));
                }
            } catch(ArgumentException){}catch(IOException){}catch(UnauthorizedAccessException){}
              catch(OutOfMemoryException){} // GDI+ also reports corrupt images this way.
            return null;
        }
        void DrawPortrait(Graphics g,Rectangle r,bool screen=false) {
            if(previewClassic!=Classic) {
                if(portrait!=null)portrait.Dispose();
                if(fullPortrait!=null)fullPortrait.Dispose();
                portrait=fullPortrait=null;
                portraitTried=fullTried=false;
                previewClassic=Classic;
            }
            if(screen && !fullTried) {
                fullTried=true;
                fullPortrait=PreviewImage(Classic?@"avatar\kurisu2d\settings-classic.png":
                    @"avatar\kurisu2d\settings-full.png",770);
            }
            bool full=screen && fullPortrait!=null;
            if(!full && !portraitTried) {
                portraitTried=true;
                portrait=PreviewImage(Classic?@"avatar\kurisu2d\settings-classic-portrait.png":
                    @"art-review\Kurisu-2D\portrait\front.png",432);
            }
            Bitmap art=full?fullPortrait:portrait;
            var state=g.Save();
            using(var clip=Round(r,P(10))) {
                g.SetClip(clip,CombineMode.Intersect);
                if(PlainBackdrop) {
                    using(var plain=new SolidBrush(Color.FromArgb(60,85,105)))g.FillRectangle(plain,r);
                } else {
                    using(var bg=new LinearGradientBrush(r,Color.FromArgb(169,157,222),Color.FromArgb(114,191,213),12f))
                        g.FillRectangle(bg,r);
                    using(var wave=new Pen(Color.FromArgb(105,255,255,255),Math.Max(1,scale)))
                    using(var tint=new LinearGradientBrush(r,Color.FromArgb(70,191,232,255),Color.FromArgb(125,57,104,170),90f))
                    for(int i=0;i<3;i++)using(var path=new GraphicsPath()) {
                        path.AddBezier(r.Left,r.Top+r.Height*(.22f+.14f*i),r.Left+r.Width*.27f,r.Bottom+r.Height*.07f,
                            r.Left+r.Width*.65f,r.Top+r.Height*(.11f+i*.37f),r.Right,r.Top+r.Height*(.22f+.1f*i));
                        path.AddLine(r.Right,r.Bottom,r.Left,r.Bottom);
                        g.FillPath(tint,path);g.DrawPath(wave,path);
                    }
                }
                int height=(int)Math.Round(r.Height*(full?ActorPercent/100f:Math.Max(.53,Math.Min(.95,ActorPercent/82f))));
                int mid=r.Left+(int)Math.Round(r.Width*(ActorPosition=="left"?.25:ActorPosition=="right"?.75:.5));
                if(art!=null) {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    int w=(int)Math.Round((double)height*art.Width/art.Height);
                    int top=full?Math.Min(r.Top+(r.Height-height)/2,r.Bottom-height-P(22)):r.Bottom-height;
                    int left=Math.Max(r.Left,Math.Min(mid-w/2,r.Right-w));
                    g.DrawImage(art,new Rectangle(left,top,w,height));
                } else g.DrawImage(GlassArt.Get("brand"),new Rectangle(mid-height/4,r.Top+r.Height/4,height/2,height/2));
                if(screen) {
                    int width=P(60);
                    var badge=new Rectangle(r.Left+(r.Width-width)/2,r.Bottom-P(19),width,P(16));
                    Tile(g,badge,Color.FromArgb(218,19,28,52),8);
                    TextRenderer.DrawText(g,"字幕示意",Face(10),badge,HighContrast?SystemColors.WindowText:Color.White,
                        TextFlags|TextFormatFlags.HorizontalCenter|TextFormatFlags.PreserveGraphicsClipping);
                }
            }
            g.Restore(state);
        }
        void Sidebar(Graphics g) {
            g.DrawImage(GlassArt.Get("brand"),R(19,22,46,46));
            Line(g,"Amadeus",74,19,118,29,19,true,Color.White);
            Line(g,Welcome?"初次使用":"桌面设置",75,47,117,21,12,false,pale);
            using(var separator=new Pen(HighContrast?SystemColors.WindowText:Color.FromArgb(58,75,105),Math.Max(1,scale*.7f))) {
                g.DrawLine(separator,P(22),P(87),P(178),P(87));
                g.DrawLine(separator,P(22),P(419),P(178),P(419));
            }
            if(Welcome) {
                DrawPortrait(g,R(23,120,154,213));
                Line(g,"牧濑红莉栖",22,348,156,28,16,true,Color.White,TextFormatFlags.HorizontalCenter);
            }
            string state=StorageFault?"配置不可读":!Ready?(Saving?"正在载入":"本机服务未连接"):
                ResumePending?"已授权，暂时停用":budgetStopped?"预算不足":Mode=="回复异常"?"上次回复异常":
                EnabledCloud?(activeVerified?"连接已验证":"模型已启用"):
                Saved?"已保存，尚未启用":"离线模式";
            Color tone=StorageFault || ResumePending || budgetStopped || Mode=="回复异常" || !Ready && !Saving?Color.FromArgb(255,170,155):
                EnabledCloud?mint:Saved?Color.FromArgb(255,200,118):pale;
            using(var dot=new SolidBrush(HighContrast?SystemColors.WindowText:tone))
                g.FillEllipse(dot,R(25,448,9,9));
            Line(g,state,44,439,143,26,14,true,Color.White);
            Line(g,!Ready?(Saving?"正在核对模型配置":"请检查本机服务"):StorageFault?"请检查本机配置":
                HasGrant?activeModel:Saved?"启用后可自动恢复":"本机规则可用",25,468,155,22,12,false,pale);
            Line(g,ResumePending?"自动恢复授权已保留":EnabledCloud?"下次启动自动启用":"Alt + Shift + A  聊天",
                25,491,155,22,12,false,pale);
        }
        static bool IsSwitch(string id) {
            return id=="invite"||id=="ambient"||id=="pause"||id=="stroll"||id=="voice-asides";
        }
        static bool IsSegment(string id) {
            return id=="silent" || id=="ja" || id=="zh" || id=="mini-voice" || id.StartsWith("voice-volume-") ||
                id.StartsWith("size-") || id.StartsWith("pace-") || id.StartsWith("align-") ||
                id=="background-wave" || id=="background-plain" || id=="outfit-lab" || id=="outfit-classic";
        }
        static readonly string[][] segmentGroups={
            new[]{"outfit-lab","outfit-classic"},
            new[]{"align-left","align-center","align-right"},new[]{"size-58","size-72","size-80"},
            new[]{"pace-0","pace-1","pace-2"},new[]{"background-wave","background-plain"},
            new[]{"silent","ja","zh","mini-voice"},
            new[]{"voice-volume-25","voice-volume-50","voice-volume-75","voice-volume-100"}
        };
        void DrawSwitch(Graphics g,GlassAction button,bool hot,bool down,bool focus) {
            bool on=button.Primary;
            int h=P(24),w=P(43);
            var track=new Rectangle((button.Width-w)/2,(button.Height-h)/2,w,h);
            Color tone=on?(hot?Color.FromArgb(36,67,176):blue):hot?Color.FromArgb(124,141,170):Color.FromArgb(154,169,192);
            if(!button.Enabled)tone=Color.FromArgb(145,tone);
            if(HighContrast)tone=on?SystemColors.Highlight:SystemColors.Window;
            using(var channel=Round(track,h))
            using(var fill=new SolidBrush(tone)) {
                g.FillPath(fill,channel);
                if(HighContrast)g.DrawPath(SystemPens.WindowText,channel);
            }
            int inset=P(3),d=h-2*inset,sw=d+(down?P(2):0);
            var thumb=new Rectangle(on?track.Right-sw-inset:track.Left+inset,track.Top+inset,sw,d);
            using(var shadow=new SolidBrush(Color.FromArgb(40,0,0,0)))
                g.FillEllipse(shadow,thumb.X,thumb.Y+Math.Max(1,scale),sw,d);
            using(var path=Round(thumb,d))
            using(var fill=new SolidBrush(HighContrast?(on?SystemColors.HighlightText:SystemColors.WindowText):Color.White))
                g.FillPath(fill,path);
            if(focus)FocusRing(g,Rectangle.Inflate(track,P(3),P(3)),P(15));
        }
        void FocusRing(Graphics g,Rectangle rect,int radius) {
            using(var path=Round(rect,radius))
            using(var stroke=new Pen(HighContrast?SystemColors.Highlight:Color.FromArgb(70,144,243),Math.Max(1,P(2))))
                g.DrawPath(stroke,path);
        }
        void DrawAgreement(Graphics g,CheckBox checkbox,bool focused) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(checkbox.BackColor);
            int d=P(17);
            var square=new Rectangle(P(3),(checkbox.Height-d)/2,d,d);
            Color tone=HighContrast?SystemColors.Highlight:blue;
            using(var path=Round(square,P(4)))
            using(var fill=new SolidBrush(checkbox.Checked?tone:checkbox.BackColor))
            using(var border=new Pen(HighContrast?SystemColors.WindowText:
                checkbox.Checked?tone:Color.FromArgb(122,140,173),Math.Max(1,scale*1.15f))) {
                g.FillPath(fill,path);g.DrawPath(border,path);
            }
            if(checkbox.Checked)using(var mark=new Pen(HighContrast?SystemColors.HighlightText:paper,Math.Max(1,scale*1.9f))
                {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                g.DrawLines(mark,new[]{new Point(square.Left+P(4),square.Top+P(8)),
                    new Point(square.Left+P(7),square.Top+P(12)),new Point(square.Left+P(13),square.Top+P(5))});
            if(focused)FocusRing(g,Rectangle.Inflate(square,P(2),P(2)),P(5));
            TextRenderer.DrawText(g,checkbox.Text,checkbox.Font,new Rectangle(P(29),0,
                checkbox.Width-P(29),checkbox.Height),checkbox.ForeColor,TextFlags);
        }
        void DrawAction(Graphics g,GlassAction button,bool hot,bool down,bool focus) {
            string id=button.Tag as string;
            if(id==null || button.Width<8 || button.Height<8)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(IsSwitch(id)){DrawSwitch(g,button,hot,down,focus);return;}
            var box=Rectangle.Inflate(button.ClientRectangle,-P(2),-P(2));
            bool tab=id.StartsWith("tab",StringComparison.Ordinal);
            bool selected=button.Primary,disabled=!button.Enabled;
            bool danger=id=="delete" || id=="exit" || id=="confirm"&&Confirming=="delete";
            bool option=id=="model" || id=="budget" || id=="provider-picker";
            bool link=id=="layout" || id=="screens" || id=="review" || id=="memory" || id=="history";
            bool choice=IsSegment(id) || id.StartsWith("provider-") && id!="provider-back" && !option ||
                id.StartsWith("limit-") || id.StartsWith("select-");
            bool solid=selected && !choice && !tab && !disabled;
            Color fg=tab?(selected?Color.White:pale):disabled?Color.FromArgb(128,143,166):solid?paper:
                danger?ruby:link || selected || button.Plain?blue:ink;
            Color fill=tab?(selected?Color.FromArgb(47,67,105):Color.FromArgb(36,52,86)):
                disabled?Color.FromArgb(242,245,250):solid?danger?ruby:down?Color.FromArgb(31,56,152):
                hot?Color.FromArgb(42,72,177):blue:
                selected?Color.FromArgb(226,235,255):down?Color.FromArgb(219,229,251):
                hot?Color.FromArgb(233,240,253):option?fieldFill:paper;
            Color border=solid || tab?fill:disabled?Color.FromArgb(230,235,244):
                selected?Color.FromArgb(138,162,233):hot?Color.FromArgb(159,181,224):edge;
            if(HighContrast) {
                fg=disabled?SystemColors.GrayText:selected?SystemColors.HighlightText:SystemColors.WindowText;
                fill=selected?SystemColors.Highlight:SystemColors.Window;
                border=SystemColors.WindowText;
            }
            int radius=P(tab?11:9);
            if(selected || hot || focus || HighContrast || (!button.Plain&&!link&&!tab)) {
                using(var path=Round(box,radius))
                using(var brush=new SolidBrush(fill))
                using(var pen=new Pen(border,Math.Max(1,scale*.85f))) {
                    g.FillPath(brush,path);
                    if(HighContrast || (!solid && !tab && !button.Plain && !link))g.DrawPath(pen,path);
                }
            }
            if(focus)FocusRing(g,Rectangle.Inflate(box,1,1),radius+1);
            if(id=="close") {
                using(var pen=new Pen(HighContrast?fg:hot?ink:soft,Math.Max(1,scale*1.7f)){StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                    float cx=button.Width*.5f,cy=button.Height*.5f,d=5*scale;
                    g.DrawLine(pen,cx-d,cy-d,cx+d,cy+d);g.DrawLine(pen,cx-d,cy+d,cx+d,cy-d);
                }
                return;
            }
            if(tab) {
                int n=id[3]-'0';
                int d=P(21);
                var tile=new Rectangle(P(17),(button.Height-d)/2,d,d);
                if(selected&&!HighContrast)Tile(g,new Rectangle(P(3),(button.Height-P(20))/2,P(3),P(20)),mint,2);
                using(var attrs=new ImageAttributes()) {
                    Color tone=HighContrast?fg:selected?mint:pale;
                    var tint=new ColorMatrix();
                    tint.Matrix00=tone.R/255f;tint.Matrix11=tone.G/255f;tint.Matrix22=tone.B/255f;
                    attrs.SetColorMatrix(tint);
                    var icon=GlassArt.Get("white-"+glyphs[n]);
                    g.DrawImage(icon,tile,0,0,icon.Width,icon.Height,GraphicsUnit.Pixel,attrs);
                }
                box.X+=P(49);box.Width-=P(58);
            } else if(option || link) {
                int x=box.Right-P(16),y=box.Top+box.Height/2;
                using(var pen=new Pen(fg,Math.Max(1,1.4f*scale)){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                    if(option)g.DrawLines(pen,new[]{new Point(x-P(4),y-P(2)),new Point(x,y+P(2)),new Point(x+P(4),y-P(2))});
                    else g.DrawLines(pen,new[]{new Point(x-P(1.5f),y-P(4)),new Point(x+P(2.5f),y),new Point(x-P(1.5f),y+P(4))});
                }
                box.X+=P(11);box.Width-=P(41);
            } else if(id=="add-model") {
                int x=box.Left+P(19),y=box.Top+box.Height/2,d=P(5);
                using(var pen=new Pen(fg,Math.Max(1,scale*1.6f)){StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                    g.DrawLine(pen,x-d,y,x+d,y);g.DrawLine(pen,x,y-d,x,y+d);
                }
                box.X+=P(16);box.Width-=P(16);
            }
            TextRenderer.DrawText(g,button.Text,button.Font,box,fg,TextFlags|
                (tab||option?TextFormatFlags.Left:link?TextFormatFlags.Right:TextFormatFlags.HorizontalCenter));
        }
        void Add(string id,string label,int x,int y,int w,int h,bool primary=false,bool enabled=true,bool plain=false) {
            bool tab=id.StartsWith("tab",StringComparison.Ordinal);
            var b=new GlassAction{Panel=this,Primary=primary,Plain=plain,Bounds=R(x,y,w,h),
                Font=Face(tab?15:13,primary),Text=label,AccessibleName=label,Tag=id,
                Enabled=enabled && (!Saving || id=="close" || id=="abort" || id=="paste-key"),
                UseMnemonic=false,Cursor=DesktopChrome.Pointer};
            if(IsSwitch(id)) {
                b.AccessibleRole=AccessibleRole.CheckButton;
                b.AccessibleName=id=="invite"?"人物点击和视线跟随":id=="ambient"?"闲时互动":
                    id=="stroll"?"闲时走动":id=="voice-asides"?"闲时语音":"播放动画与声音";
                b.AccessibleDescription=primary?"已开启":"已关闭";
            } else if(tab || IsSegment(id)) {
                b.AccessibleDescription=primary?"当前选项":"未选中";
                if(tab)b.AccessibleDescription+="，Ctrl+"+(1+id[3]-'0');
            }
            b.Click+=(s,e)=> {
                if(id=="paste-key"){PasteKey(true);return;}
                if(Saving && id!="close" && id!="abort")return;
                if(tab){SwitchPage(id[3]-'0');return;}
                if(id=="background-wave" || id=="background-plain") {
                    if(PlainBackdrop!=(id=="background-plain"))command("backdrop");
                    return;
                }
                if(id=="budget" || id=="budget-back" || id.StartsWith("limit-")){
                    PickLimit(id);return;
                }
                if(id=="save" && !HasKeyForTarget && KeyBox.TextLength==0 && Target.provider!="local") {
                    pasteIssue="请先粘贴这个服务的 API Key。";
                    if(!Program.NativeTest)KeyBox.Focus();
                    Invalidate();return;
                }
                command(id);
            };
            Controls.Add(b); buttons.Add(b);
        }
        void SwitchPage(int target) {
            if(Welcome || Saving || target==Page)return;
            Page=target;Feedback="";Warning=false;ClearApproval();Erase();Build();
            FocusButton("tab"+Page);
        }
        void FocusButton(string id) {
            if(Program.NativeTest || !ContainsFocus && ActiveForm!=this)return;
            var b=buttons.Find(t=>(string)t.Tag==id);
            if(b!=null && b.CanFocus)b.Focus();
        }
        internal void Erase(){ pasteIssue="";KeyBox.Clear();KeyBox.ClearUndo(); }
        internal bool CanUseSaved(string id) {
            if(Saving || !Ready || KeyBox.TextLength!=0)return false;
            return id=="delete" ? !Dirty && Saved && !StorageFault : Saved && !Dirty && !HasGrant && !StorageFault;
        }
        internal void ClearApproval() {
            ApprovalFor=null;Confirming="";
            ClearChecks();
        }
        void ClearChecks() {
            if(credits!=null)credits.Dispose();
            if(charges!=null)charges.Dispose();
            if(miniSpeech!=null)miniSpeech.Dispose();
            credits=charges=miniSpeech=null;submit=null;
        }
        CheckBox Agreement(string caption,int y) {
            var c=new AgreementChoice(this){Text=caption,AccessibleName=caption,Checked=false,AutoCheck=true,
                AutoSize=false,FlatStyle=FlatStyle.Standard,ForeColor=HighContrast?SystemColors.WindowText:ink,
                BackColor=HighContrast?SystemColors.Window:paper,UseVisualStyleBackColor=false,
                Bounds=R(247,y,478,34),Font=Face(13),Cursor=DesktopChrome.Pointer,UseMnemonic=false};
            c.CheckedChanged+=(s,e)=>{
                if(submit==null || submit.IsDisposed)return;
                submit.Enabled=Agreed && !Saving;
                submit.Invalidate();
            };
            Controls.Add(c);
            return c;
        }
        internal void Build() {
            string focus=ContainsFocus && ActiveControl!=null?ActiveControl.Tag as string:null;
            SuspendLayout();
            try {
                BuildContents();
                AccessibleDescription=Welcome?"首次设置":sections[Page]+"。"+
                    (Page==0?AiSubtitle:subheads[Page])+" "+Feedback+" "+BuildLabel;
                // Tab through the same order as the layout, even when the
                // persistent password control predates every other field.
                var order=new List<Control>();
                foreach(Control item in Controls)order.Add(item);
                order.Sort((a,b)=>{
                    bool left=a.Left<P(RailWidth),right=b.Left<P(RailWidth);
                    if(left!=right)return left?-1:1;
                    return a.Top!=b.Top?a.Top.CompareTo(b.Top):a.Left.CompareTo(b.Left);
                });
                for(int i=0;i<order.Count;i++)order[i].TabIndex=i;
            } finally { ResumeLayout(true); }
            if(focus!=null)FocusButton(focus);
            if(Visible && IsHandleCreated && !Disposing)Refresh();
            else Invalidate(true);
        }
        void BuildContents() {
            ClearAi();
            foreach(var b in buttons)b.Dispose();
            buttons.Clear();
            ClearChecks();
            KeyBox.Visible=!Welcome&&Page==0&&Confirming==""&&!EditingTarget&&!ChoosingProfile&&!ChoosingBudget
                && !ActiveOverview && !ServiceNotice;
            KeyBox.ReadOnly=!Ready || (HasGrant && !Dirty) || (Saving && Operation!="status") || StorageFault;
            KeyBox.TabStop=!KeyBox.ReadOnly;
            ((SecretEdit)KeyBox).Cue=!Ready || StorageFault?"本机配置暂不可用":
                KeyBox.ReadOnly?"切回离线后可以更换密钥":
                HasKeyForTarget?"留空沿用已保存的密钥":Target.provider=="local"?"本机服务可留空":"在这里粘贴 API Key";
            KeyBox.Bounds=new Rectangle(P(258),KeyArea.Top+(KeyArea.Height-KeyBox.PreferredHeight)/2,
                P(358),KeyBox.PreferredHeight);
            Add("close","关闭",718,15,36,36,false,true,true);
            if(Welcome){
                Add("screens","选择屏幕",586,116,142,40);
                Add("center","标准居中",480,116,104,40);
                Languages(232);
                Add("later","设置 AI 模型",583,323,145,42);
                Add("done","先用离线模式",568,461,178,46,true);
                Add("skip","使用默认设置",226,463,128,42,false,true,true);
            } else {
                for(int i=0;i<sections.Length;i++)Add("tab"+i,sections[i],13,101+49*i,174,45,i==Page,true,i!=Page);
                switch(Page) {
                    case 0:BuildAi();break;
                    case 1:
                        Add("outfit-lab","白大褂",417,124,152,38,!Classic);
                        Add("outfit-classic","经典常服",575,124,152,38,Classic);
                        Add("align-left","靠左",417,191,99,38,ActorPosition=="left");
                        Add("align-center","居中",522,191,99,38,ActorPosition=="center");
                        Add("align-right","靠右",627,191,99,38,ActorPosition=="right");
                        Add("size-58","小  58%",417,258,99,38,ActorPercent==58);
                        Add("size-72","标准  72%",522,258,99,38,ActorPercent==72);
                        Add("size-80","大  80%",627,258,99,38,ActorPercent==80);
                        Languages(331,36);
#if AMADEUS_PORTABLE
                        if(!PortableSpeech.Installed) {
                            if(MiniSpeechAllowed)Add("mini-voice","MiniMax  ·  温柔学姐",244,372,223,35,Voice=="MiniMax");
                            Add("voice-install",PortableSpeech.InstallLabel,MiniSpeechAllowed?473:244,372,
                                MiniSpeechAllowed?255:484,35,false,!PortableSpeech.Installing);
                        } else
#endif
                        if(MiniSpeechAllowed)Add("mini-voice","MiniMax  ·  温柔学姐",244,372,484,35,Voice=="MiniMax");
                        foreach(int n in new[]{25,50,75,100})
                            Add("voice-volume-"+n,n+"%",294+(n/25-1)*70,414,65,36,VoiceVolume==n);
                        Add("voice-asides",VoiceAsides?"关闭闲时语音":"开启闲时语音",671,411,56,42,VoiceAsides);
                        break;
                    case 2:
                        Add("screens","切换屏幕",586,116,142,40);
                        Add("background-wave","水波",486,291,116,42,!PlainBackdrop);
                        Add("background-plain","纯色",609,291,117,42,PlainBackdrop);
                        break;
                    case 3:
                        Add("invite",Invite?"关闭点击和视线跟随":"开启点击和视线跟随",671,108,56,42,Invite);
                        Add("ambient",Ambient?"关闭闲时互动":"开启闲时互动",671,194,56,42,Ambient);
                        Add("pace-0","安静",244,246,156,41,AmbientPace==0,Ambient);
                        Add("pace-1","自然",408,246,156,41,AmbientPace==1,Ambient);
                        Add("pace-2","活泼",572,246,156,41,AmbientPace==2,Ambient);
                        Add("stroll",Stroll?"关闭闲时走动":"开启闲时走动",671,310,56,42,
                            Stroll && Ambient && AmbientPace>0,Ambient && AmbientPace>0);
                        Add("pause",Paused?"继续播放":"暂停播放",671,391,56,42,!Paused);
                        break;
                    case 4:
                        Add("history","管理会话",579,122,149,40);
                        Add("memory",Memory?"关闭记忆":"开启记忆",579,235,149,40);
                        Add("review","管理记忆",579,326,149,40);
                        break;
                    case 5:Add("exit","退出 Amadeus",583,449,163,43);break;
                }
            }
        }
        void Languages(int y,int h=42) {
            Add("silent","静音",244,y,156,h,Voice=="静音");
            Add("ja","日语",408,y,156,h,Voice=="日语");
            Add("zh","普通话",572,y,156,h,Voice=="普通话");
        }
        void Row(Graphics g,int y,string title,string note,int width=329) {
            Line(g,title,246,y+17,width,26,15,true);
            Line(g,note,246,y+45,width,25,13,false,soft);
        }
        void Hint(Graphics g,string text,bool danger=false,bool attention=false,int width=514) {
            if(String.IsNullOrEmpty(text))return;
            Color tone=HighContrast?SystemColors.WindowText:danger?ruby:attention?blue:soft;
            using(var pen=new Pen(tone,Math.Max(1,scale*1.3f)))
            using(var brush=new SolidBrush(tone)) {
                g.DrawEllipse(pen,R(229,465,15,15));
                g.DrawLine(pen,P(236.5f),P(danger?468:472),P(236.5f),P(danger?473:477));
                g.FillEllipse(brush,R(235,danger?475:468,3,3));
            }
            TextRenderer.DrawText(g,text,Face(13,danger||attention),R(254,462,width-27,51),tone,
                TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis);
        }
        void KeyLine(Graphics g,int y,string label,string keys) {
            Line(g,label,246,y,205,42,14);
            Line(g,keys,467,y,259,42,14,true,soft,TextFormatFlags.Right);
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Backdrop(g,ClientRectangle);
            Sidebar(g);
            if(Welcome) {
                Line(g,"欢迎使用 Amadeus",226,13,462,36,22,true);
                Line(g,"用 Alt + Shift + A 随时开始对话。",227,49,480,24,13,false,soft);
                Row(g,94,"人物与屏幕",ScreenText,225);
                Line(g,"回复语音",246,192,462,32,15,true);
                Row(g,298,"设置对话模型","可先试试本机问候和动作，稍后再配置。");
                return;
            }
            Line(g,Page==0?AiTitle:sections[Page],226,13,Page==0?230:461,36,22,true);
            Line(g,Page==0?AiSubtitle:subheads[Page],227,50,516,24,13,false,soft);
            string hint="";
            switch(Page) {
                case 0:hint=PaintAi(g);break;
                case 1:
                    DrawPortrait(g,R(246,107,148,188));
                    Line(g,"服装",419,99,295,24,14,true);
                    Line(g,"人物位置",419,166,295,24,14,true);
                    Line(g,"全身大小",419,233,295,24,14,true);
                    Line(g,"回复语音",246,302,111,26,15,true);
                    Line(g,Voice=="Windows"?"Windows 测试音仅本次生效":"自动保存选项，下次启动时恢复",364,302,362,26,12,false,soft,TextFormatFlags.Right);
#if AMADEUS_PORTABLE
                    if(!MiniSpeechAllowed && PortableSpeech.Installed)
                        Line(g,"红莉栖（A）自由朗读已安装。新句在本机合成，加载时仍可播放固定台词。",246,374,480,27,13,false,soft);
#else
                    if(!MiniSpeechAllowed)Line(g,"日语和普通话在本机播放，模型加载期间可播放固定台词。",246,374,480,27,13,false,soft);
#endif
                    Line(g,"音量",246,418,48,27,14,true);
                    Line(g,"闲时语音",589,418,80,27,14,true);
                    hint=MiniSpeechAllowed?"MiniMax 按字符计费。选择本机语音并开启闲时互动后，闲时语音生效。":
                        "音量从下一段生效。关闭闲时语音后，保留闲时动作和字幕。";break;
                case 2:
                    Row(g,94,"当前显示器",ScreenText);
                    DrawPortrait(g,R(246,228,221,139),true);
                    Line(g,"壁纸背景",488,228,238,27,15,true);
                    Line(g,PlainBackdrop?"纯色背景隐藏水波效果。":"静态渐变背景，保留水波纹理。",488,256,238,23,13,false,soft);
                    Line(g,"字幕在屏幕下方居中显示。",488,342,238,26,13,false,soft);
                    hint="Windows 继续管理桌面图标和任务栏。";break;
                case 3:
                    Row(g,85,"点击与视线跟随",Invite?"靠近人物时她会看向鼠标，点击她即可互动。":
                        "已关闭人物点击和视线跟随，仍可通过托盘或快捷键聊天。",418);
                    string interval=AmbientPace==0?"80–140":AmbientPace==1?"45–75":"24–42";
                    Row(g,172,"闲时互动",!Ambient?"已关闭闲时动作和台词。":
                        AmbientPace==0?"空闲时约每 "+interval+" 秒在原地打招呼。":
                        "约每 "+interval+" 秒"+(Stroll?"闲聊或散步":"闲聊")+"，间隙会做小动作。",414);
                    Line(g,"闲时走动",246,315,112,30,14,true);
                    Line(g,!Ambient?"需开启闲时互动。":AmbientPace==0?"安静模式下只在原地互动。":
                        Stroll?"全身模式下偶尔走几步，再回到原位。":"仍可对她说「走两步」。",352,315,308,30,13,false,soft);
                    Row(g,369,"播放动画与声音",Paused?"当前已手动暂停。":"切换到全屏应用时自动暂停。",410);
                    hint="在对话框发「动作列表」或「先点头，再挥手」。说「停下」可中断。";break;
                case 4:
                    Row(g,97,"会话记录",ChatStatus=="服务未连接" || ChatStatus=="尚未连接"?
                        "连接本机服务后可管理会话。":ChatStatus=="仅本次可用"?"仅本次可用，请检查本机存储。":
                        ChatStatus=="临时会话"?"临时会话，当前内容不会写入会话记录。":
                        ChatStatus+"  ·  可切换、删除或使用临时会话");
                    Row(g,211,"长期记忆",MemoryPaused?"记忆库暂不可用，当前未读写。":
                        Memory&&ChatStatus=="临时会话"?"已开启，临时会话期间不读写。":
                        Memory?"已开启，可从普通会话中回忆信息。":"已关闭，不再提取和召回长期记忆。");
                    Row(g,301,"已保存的记忆","查看、更正或删除这台电脑上的记忆。");
                    hint="删除会话不会清除已提取的长期记忆。需要时请分别管理。";break;
                case 5:
                    g.DrawImage(GlassArt.Get("brand"),R(245,110,69,69));
                    Line(g,"Amadeus",330,107,329,34,22,true);
                    Line(g,"Windows 桌面助手",331,140,394,21,13,false,soft);
                    Line(g,BuildLabel,331,161,394,23,12,false,soft);
                    KeyLine(g,216,"唤起聊天","Alt + Shift + A");
                    KeyLine(g,258,"聊天中切换会话","Ctrl + H");
                    KeyLine(g,300,"聊天中新建会话","Ctrl + N");
                    KeyLine(g,342,"收起聊天","Esc");
                    KeyLine(g,384,"切换设置页面","Ctrl + Tab  /  Ctrl + 1 至 6");
                    Hint(g,"退出后停止壁纸与本机服务。",false,false,342);return;
            }
            if(pasteIssue!="" && KeyBox.Visible)Hint(g,pasteIssue,true);
            else if(!String.IsNullOrEmpty(Feedback))Hint(g,Feedback,Warning,Saving);
            else Hint(g,hint);
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            if(ChoosingProfile && !Saving && e.Delta!=0) {
                if(e.Delta<0 && (profilePage+1)*ProfilesPerPage<profiles.Length)EditTarget("profiles-next");
                if(e.Delta>0 && profilePage>0)EditTarget("profiles-prev");
            } else base.OnMouseWheel(e);
        }
        bool StepChoice(string id,int delta) {
            if(String.IsNullOrEmpty(id) || Saving)return false;
            if(id.StartsWith("tab")) {
                SwitchPage((Page+delta+sections.Length)%sections.Length);return true;
            }
            foreach(string[] group in segmentGroups) {
                int start=Array.IndexOf(group,id);
                if(start<0)continue;
                for(int i=1;i<group.Length;i++) {
                    string next=group[(start+delta*i+group.Length)%group.Length];
                    var button=buttons.Find(b=>(string)b.Tag==next && b.Enabled);
                    if(button==null)continue;
                    button.PerformClick();
                    if(!IsDisposed)FocusButton(next);
                    return true;
                }
            }
            return false;
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key) {
            if(key==Keys.Escape) {
                if(ChoosingBudget){PickLimit("budget-back");return true;}
                command(Confirming!=""?"cancel":ChoosingProfile?"profiles-back":
                    EditingTarget?(choosingService?"provider-back":"target-cancel"):"close");
                return true;
            }
            if(!Saving && !Welcome) {
                if(ActiveControl is GlassAction &&
                    (key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down) &&
                    StepChoice(ActiveControl.Tag as string,key==Keys.Left || key==Keys.Up?-1:1))return true;
                if(key==(Keys.Control|Keys.S) && KeyBox.Visible) {
                    var save=buttons.Find(b=>(string)b.Tag=="save" && b.Enabled);
                    if(save!=null)save.PerformClick();
                    return true;
                }
                int digit=(int)(key&Keys.KeyCode)-(int)Keys.D1;
                if((key&Keys.Modifiers)==Keys.Control && digit>=0 && digit<sections.Length) {
                    SwitchPage(digit);return true;
                }
                if(key==(Keys.Control|Keys.Tab) || key==(Keys.Control|Keys.Shift|Keys.Tab)) {
                    SwitchPage((Page+((key&Keys.Shift)!=0?sections.Length-1:1))%sections.Length);return true;
                }
                if(ChoosingProfile && (key==Keys.PageUp || key==Keys.PageDown)) {
                    EditTarget(key==Keys.PageDown?"profiles-next":"profiles-prev");return true;
                }
                if(EditingTarget && !choosingService && key==Keys.Enter && ActiveControl is TextBox) {
                    EditTarget("target-apply");return true;
                }
            }
            return base.ProcessCmdKey(ref m,key);
        }
        internal void PressForTest(string id) {
            if(!Program.Experience || Bounds.IntersectsWith(SystemInformation.VirtualScreen))throw new InvalidOperationException();
            if(id=="credits" || id=="approved" || id=="speech") {
                var check=id=="credits"?credits:id=="speech"?miniSpeech:charges;
                if(check==null || !check.Enabled)throw new InvalidOperationException("Settings agreement unavailable");
                check.Checked=!check.Checked;return;
            }
            var button=buttons.Find(x=>(string)x.Tag==id);
            if(button==null || !button.Enabled)throw new InvalidOperationException("Settings button unavailable: "+id);
            button.PerformClick();
        }
        protected override void Dispose(bool disposing) {
            if(disposing && !KeyBox.IsDisposed){ClearAi();ClearApproval();Erase();}
            base.Dispose(disposing);
            if(disposing){
                if(portrait!=null)portrait.Dispose();
                if(fullPortrait!=null)fullPortrait.Dispose();
                foreach(var f in fonts.Values)f.Dispose();
                fonts.Clear();
            }
        }
    }
}
