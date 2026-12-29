using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Amadeus.ClearUI;

namespace Amadeus {
    // Tests only our own offscreen HWNDs. No focus transfer or synthetic
    // system-wide input. IME boundaries here are messages, not an actual IME.
    internal static class ChatWindowChecks {
        static void Check(bool ok,string message) {
            if(!ok)throw new InvalidOperationException(message);
        }
        static void Log(string message) {
            File.AppendAllText("check.log",message+Environment.NewLine);
        }
        static void DirectMessage(QuickPrompt.DraftBox draft,int id,char c=(char)0) {
            var form=draft.FindForm();
            Check(Program.NativeTest && form!=null && form.Visible && !form.ContainsFocus &&
                !form.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"Window is not isolated");
            var message=Message.Create(draft.Handle,id,(IntPtr)c,IntPtr.Zero);
            typeof(QuickPrompt.DraftBox).GetMethod("WndProc",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(draft,new object[]{message});
        }
        static void Press(NativeChat chat,Keys key) {
            Check(Program.NativeTest && !chat.ContainsFocus && chat.Visible &&
                !chat.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"Keys outside test window");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var method=typeof(NativeChat).GetMethod(key==Keys.Enter?"ProcessDialogKey":"ProcessCmdKey",flags);
            Check((bool)method.Invoke(chat,key==Keys.Enter ? new object[]{key} :
                new object[]{Message.Create(chat.Draft.Handle,0x100,(IntPtr)key,IntPtr.Zero),key}),"Key "+key);
        }
        static void Input(Rectangle area) {
            var book=new ChatBook();
            string sent=null;
            int cancellations=0;
            using(var chat=new NativeChat(book,x=>sent=x,()=>cancellations++,()=>{},()=>{},()=>{})) {
                var draft=chat.Draft;
                var box=new Rectangle(area.X+60,area.Y+62,876,824);
                chat.ExplicitSession=true;
                chat.State("本机规则","本机模拟","静音",false,false,"");
                var work=new Rectangle(area.X,area.Y,3200,1904);
                var actor=new Rectangle(work.X+1357,work.Y+163,486,1439);
                var slot=ControlWindow.ChatSpace(work,actor,2,r=>true);
                foreach(var anchor in new[]{slot,Rectangle.Empty}) {
                    chat.Reveal(work,actor,2,false,anchor,false);
                    Check(!slot.IsEmpty && work.Contains(chat.Bounds) && chat.Left>actor.Right &&
                        work.Right-chat.Right==40 && work.Bottom-chat.Bottom>=Math.Ceiling(.14*work.Height) &&
                        work.Bottom-chat.Bottom<work.Height*.30 &&
                        chat.Top>work.Top+work.Height/3,"Lower right desktop and direct chat on a 200% monitor");
                    chat.Park();
                }
                chat.Reveal(area,Rectangle.Empty,2,false,box,false);
                Check(!chat.ContainsFocus && chat.ExplicitSession && !chat.TopMost && !chat.ShowInTaskbar,"Explicit tool window");
                foreach(char c in "Amadeus 你好")DirectMessage(draft,0x102,c);
                Check(draft.Text=="Amadeus 你好" && chat.SendButton.Enabled && chat.InputGrace,"Typing");
                DirectMessage(draft,0x10d);
                chat.TestDismiss(true);
                chat.SendButton.PerformClick();
                Check(chat.Visible && sent==null && draft.UsingIme && chat.EditingOrComposing,"IME start");
                DirectMessage(draft,0x10e);
                chat.TestDismiss(true);
                chat.SendButton.PerformClick();
                Check(chat.Visible && draft.UsingIme && sent==null,"IME candidate finish");
                Application.DoEvents();
                Check(!draft.UsingIme,"IME completion");
                DirectMessage(draft,0x10d);
                DirectMessage(draft,0x0008);
                Check(!draft.UsingIme && chat.InputGrace && draft.Text=="Amadeus 你好","IME focus interruption");
                chat.TestDismiss(false);
                var time=Stopwatch.StartNew();
                while(chat.Visible && time.ElapsedMilliseconds<1400) {
                    System.Threading.Thread.Sleep(10);Application.DoEvents();
                }
                Check(!chat.Visible && draft.Text=="Amadeus 你好","Preserve draft on explicit editor blur");
                chat.ExplicitSession=false;
                chat.Reveal(area,Rectangle.Empty,2,false,box,false);
                chat.TestDismiss(false);
                Check(chat.Visible && draft.Text=="Amadeus 你好","Preserve draft on desktop blur");
                Press(chat,Keys.Enter);
                Check(sent=="Amadeus 你好" && draft.TextLength==0,"Send after IME");
                book.Ask(sent,"本机");chat.Latest();
                DirectMessage(draft,0x10d);
                chat.SendButton.PerformClick();
                Check(cancellations==0,"Candidate key must not interrupt a pending request");
                DirectMessage(draft,0x10e);Application.DoEvents();
                chat.SendButton.PerformClick();
                Check(cancellations==1 && !chat.IsDisposed && chat.Visible,"Cancel");
                book.Finish("取消","本机");book.Ask("下一条","本机");book.Finish("好","本机");
                chat.Latest();Press(chat,Keys.Alt|Keys.Left);Check(chat.Index==0,"History");
                Press(chat,Keys.Alt|Keys.Right);Check(chat.Index==1,"Forward");
                Check(chat.Body.Text.Contains("Amadeus 你好") && chat.Body.Text.Contains("下一条"),
                    "The live transcript must show several turns, not only the most recent one");
                book.Ask("测试朗读","MiniMax");chat.Latest();
                chat.State("MiniMax","","普通话",true,true,"");
                Check(book.Pending && chat.Status.Text=="正在准备语音…","Wait for PCM");
                int skips=0;
                chat.SkipVoice=()=>skips++;
                chat.State("本机","","日语",true,true,"","本机语音加载中 · 7 秒");
                Check(chat.SendButton.Text=="先看文字" && chat.Status.Text.Contains("7 秒") &&
                    chat.SendButton.Enabled,"Cold wait status");
                chat.SendButton.PerformClick();
                Check(skips==1 && cancellations==1 && book.Pending,"Skip voice must retain the answer");
                chat.State("MiniMax","","普通话",true,true,"");
                Check(chat.SendButton.Text=="取消","Local wait left stale action on cloud reply");
                book.Finish("第一句。第二句。","MiniMax","一つ目。二つ目。");
                var utterance=book.Items[2];
                Check(utterance.Advance(0,4,0,1000),"First sample starts text");
                chat.Latest();chat.State("MiniMax","","普通话",false,true,"");
                Check(utterance.VisibleAnswer=="第" && utterance.VisibleJapanese==null &&
                    chat.SendButton.Text=="打断" && !chat.Body.Text.Contains("第二句"),"Future audio was shown early");
                Check(utterance.Advance(0,4,1000,1000) && utterance.VisibleAnswer=="第一句。","First part boundary");
                chat.ShowSpoken(utterance);
                Check(!utterance.Advance(0,4,10,1000),"Stale playback clock moved text backwards");
                Press(chat,Keys.Alt|Keys.Left);
                Check(utterance.Advance(4,8,250,1000),"Second part advance");
                chat.ShowSpoken(utterance);
                Check(chat.Index==1 && !chat.Body.Text.Contains("第一句"),"Playback interrupted history");
                utterance.Spoken=-1;
                chat.ShowSpoken(utterance);Press(chat,Keys.Alt|Keys.Right);
                chat.State("MiniMax","","普通话",false,false,"");
                Check(chat.Body.Text.Contains(utterance.Answer) && chat.Body.Text.Contains(utterance.Japanese),
                    "Bilingual answer lost at playback end");
                Log("PASS delayed PCM, per-part text, no lookahead, interruption and bilingual history");
                for(int i=0;i<1000;i++)DirectMessage(draft,0x102,'文');
                Check(draft.TextLength==1000 && chat.Visible,"Long input");
                chat.TestDismiss(true);
                Check(!chat.Visible && !chat.Expanded && draft.TextLength==0,"Dismiss");
                Log("PASS isolated direct WM_CHAR, IME boundaries and dismissal, blur and re-open, Enter, cancel, Alt+Left/Right, 1000 chars");
            }
        }
        [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
        [DllImport("gdi32.dll")]static extern bool PtInRegion(IntPtr mask,int x,int y);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr hwnd,IntPtr mask);
        static int Coverage(NativeChat chat,bool shortText) {
            Check(Program.NativeTest && !chat.ContainsFocus && chat.Visible &&
                !chat.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"Region outside test window");
            var mask=CreateRectRgn(0,0,0,0);
            try {
                Check(mask!=IntPtr.Zero && GetWindowRgn(chat.Handle,mask)>1,"Missing HWND cutouts");
                foreach(Point target in chat.Targets)
                    Check(PtInRegion(mask,target.X-chat.Left,target.Y-chat.Top),"Missing native edit or button");
                int n=0,covered=0;
                for(int y=3;y<chat.Height;y+=7)for(int x=4;x<chat.Width;x+=7) {
                    if(PtInRegion(mask,x,y))++covered;
                    ++n;
                }
                int percent=100*covered/n;
                if(shortText)Check(!PtInRegion(mask,chat.Width/2,chat.Height/3) && percent<40,
                    "Short transcript obscures desktop: "+percent+"%");
                return percent;
            } finally {if(mask!=IntPtr.Zero)DeleteObject(mask);}
        }
        static void SnapshotChat(NativeChat chat,Bitmap scene,Rectangle monitor,string name) {
            Coverage(chat,false);
            chat.Refresh();
            using(var print=new Bitmap(chat.Width,chat.Height))
            using(var image=new Bitmap(chat.Width+100,chat.Height+80))
            using(var g=Graphics.FromImage(image)){
                chat.DrawToBitmap(print,chat.ClientRectangle);
                g.DrawImage(scene,new Rectangle(0,0,image.Width,image.Height),
                    new Rectangle(chat.Left-monitor.Left-50,chat.Top-monitor.Top-40,image.Width,image.Height),GraphicsUnit.Pixel);
                g.TranslateTransform(50,40);
                g.SetClip(chat.Region,CombineMode.Intersect);
                g.DrawImageUnscaled(print,0,0);
                image.Save(name+".png",ImageFormat.Png);
            }
        }
        static void Hover(ClearChat view,bool inside) {
            var method=typeof(ClearChat).GetMethod("UpdateTools",BindingFlags.Instance|BindingFlags.NonPublic);
            for(int i=0;i<5;i++)method.Invoke(view,new object[]{inside,false});
        }
        static void Embedded(Rectangle area) {
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            foreach(float k in new[]{1f,1.5f,2f,2.5f}) {
                var monitor=new Rectangle(area.X,area.Y,(int)(630*k),(int)(540*k));
                var box=new Rectangle(monitor.X+(int)(77*k),monitor.Y+(int)(65*k),
                    (int)((k==1?370:438)*k),(int)((k==1?238:k==2?412:304)*k));
                var scene=new Bitmap(monitor.Width,monitor.Height);
                var file=k==1?"compact":k==1.5f?"dark":k==2?"light":"mixed";
                using(var g=Graphics.FromImage(scene))
                using(var field=new LinearGradientBrush(new Rectangle(Point.Empty,monitor.Size),
                    k==1.5f?Color.FromArgb(23,37,76):Color.FromArgb(206,192,224),
                    k==2.5f?Color.FromArgb(8,24,43):k==1.5f?Color.FromArgb(53,91,125):Color.FromArgb(110,185,217),25f))
                using(var sweep=new Pen(Color.FromArgb(125,240,250,255),1.6f*k)){
                    g.FillRectangle(field,0,0,scene.Width,scene.Height);
                    g.ScaleTransform(k,k);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.DrawBezier(sweep,0,328,330,380,350,130,630,165);
                    g.DrawBezier(sweep,0,334,330,386,350,136,630,171);
                }
                typeof(DesktopGlass).GetField("field",flags).SetValue(null,scene);
                typeof(DesktopGlass).GetField("screen",flags).SetValue(null,monitor);
                var book=new ChatBook();
                using(var chat=new NativeChat(book,x=>{},()=>{},()=>{},()=>{},()=>{})) {
                    chat.State("离线规则","本机模拟","静音",false,false,"");
                    chat.Reveal(area,Rectangle.Empty,k,false,box,false);
                    int percent=Coverage(chat,true);
                    var view=(ClearChat)chat.Draft.Parent;
                    SnapshotChat(chat,scene,monitor,file+"-idle");
                    book.Ask("今天打算做什么？","离线规则");
                    book.Finish("一起把昨天没解完的题做完吧。","离线规则","昨日の続き、一緒にやってみましょう。");
                    chat.Latest();chat.Draft.Text="好，先看看昨天的笔记。";
                    SnapshotChat(chat,scene,monitor,file+"-reply");
                    Hover(view,true);
                    Check(chat.Region.IsVisible(chat.Shelf.Left+chat.Shelf.Width/2,chat.Shelf.Top+chat.Shelf.Height/2),"Missing toolbar");
                    Check(chat.Body.Top>chat.Shelf.Bottom && chat.Body.Top>chat.Source.Bottom,
                        "Toolbar overlaps the transcript during WM_PRINT");
                    SnapshotChat(chat,scene,monitor,file+"-tools");
                    Hover(view,false);
                    if(!view.HighContrast)
                        Check(!chat.Region.IsVisible(chat.Shelf.Left+chat.Shelf.Width/2,chat.Shelf.Top+chat.Shelf.Height/2),
                            "Hidden toolbar still intercepts pointer input");
                    chat.State("已联网","模拟状态","静音",false,false,"");
                    Check(chat.Region.IsVisible(chat.Source.Left+chat.Source.Width/2,chat.Source.Top+chat.Source.Height/2),
                        "Connection indicator hidden outside hover");
                    chat.State("离线规则","本机模拟","静音",false,false,"");
                    chat.Source.PerformClick();
                    Check(chat.ShowingInfo && chat.Body.Text.Contains("本机模拟"),"Info");
                    chat.Park();chat.Reveal(area,Rectangle.Empty,k,false,box,true);
                    Check(!chat.ShowingInfo && chat.Draft.Text=="好，先看看昨天的笔记。","Reopen with draft");
                    book.Ask("再说一遍","离线规则");chat.Latest();
                    Check(chat.Status.Text.Length>0 && chat.Region.IsVisible(chat.Status.Left+8,chat.Status.Top+8),"Pending status");
                    book.Finish(new string('文',1300),"离线规则");chat.Latest();
                    Check(chat.Body.MaxScroll>0,"Overflow");
                    chat.Body.ScrollTo(chat.Body.MaxScroll);
                    Check(chat.Body.ScrollOffset>0,"Scroll");
                    chat.Refresh();
                    Coverage(chat,false);
                    Check(view.SceneBuilds==1,"Text or scrolling rebuilt backdrop");
                    Check(!Double.IsInfinity(view.LowestRatio) && view.LowestRatio>=4.5,"Unreadable text "+view.LowestRatio);
                    Log("PASS "+file+" "+k+"x, short native HWND coverage="+percent+"%, minimum text contrast="+
                        view.LowestRatio.ToString("F2")+", toolbar hover, status, draft, scroll, cached field");
                }
                DesktopGlass.Clear();
            }
        }
        static Button FindAction(NativeChat chat,string id) {
            var library=chat.Controls.OfType<SessionLibrary>().Single();
            var action=library.Controls.OfType<Button>().Single(b=>(string)b.Tag==id);
            Check(action.Visible && action.Enabled && library.ClientRectangle.Contains(action.Bounds),id+" unreachable");
            return action;
        }
        static void LibraryImage(NativeChat chat,string name) {
            Check(chat.Visible && !chat.ContainsFocus && !chat.Bounds.IntersectsWith(SystemInformation.VirtualScreen) &&
                chat.ShowingHistory && !chat.Draft.Visible && chat.AcceptButton==null,"Library over editor");
            var library=chat.Controls.OfType<SessionLibrary>().Single();
            foreach(Button button in library.Controls.OfType<Button>()) {
                Check(library.ClientRectangle.Contains(button.Bounds),"Library bounds");
                foreach(Button other in library.Controls.OfType<Button>())
                    Check(other==button || !button.Bounds.IntersectsWith(other.Bounds),"Library button overlap");
            }
            chat.Refresh();
            using(var image=new Bitmap(chat.Width,chat.Height)) {
                chat.DrawToBitmap(image,chat.ClientRectangle);
                image.Save(name+".png",ImageFormat.Png);
            }
        }
        static void Sessions(Rectangle area) {
            foreach(float k in new[]{1f,1.5f,2f,2.5f}) {
                var book=new ChatBook();
                var box=new Rectangle(area.X+72,area.Y+72,(int)((k==1?370:438)*k),(int)((k==1?238:k==2?412:304)*k));
                string file="history-"+(int)(100*k);
                var titles=new[]{"下周的实验计划","今天读到的有趣论文","一杯咖啡的时间","周末去看星星吧","用日语打招呼",
                    "报告待办 & 整理参考文献与实验笔记","如何设计更自然的人物交互？","无法读取的会话"};
                var entries=titles.Select((s,i)=>new ChatSnapshot.Summary {
                    id=Guid.NewGuid().ToString("N"),title=s,count=i==titles.Length-1?0:2,
                    updated_at=DateTimeOffset.Now.AddDays(-i).ToString("o")}).ToArray();
                var active=entries[0].id;
                var first=active;var second=entries[1].id;
                bool temporary=false;
                Func<ChatSnapshot> snapshot=()=>{
                    var row=entries.SingleOrDefault(t=>t.id==active);
                    var now=DateTimeOffset.Now.ToString("o");
                    return new ChatSnapshot {stored=true,thread_id=active,temporary=temporary,threads=entries,
                        turns=row==null?new ChatSnapshot.Pair[0]:new[]{
                            new ChatSnapshot.Pair {user=row.title,assistant="嗯，接着说。",japanese="そう、続けて。",source="mock",created_at=now},
                            new ChatSnapshot.Pair {user="我有个新想法。",assistant="先写下来吧。",japanese="",source="mock",created_at=now}}};
                };
                using(var chat=new NativeChat(book,x=>{},()=>{},()=>{},()=>{},()=>{})) {
                    int lists=0,changes=0;
                    chat.ManageHistory=(op,id)=>{
                        if(op=="list")lists++;
                        else {
                            ++changes;
                            if(op=="clear" || op=="delete")entries=entries.Where(t=>t.id!=(id??active)).ToArray();
                            if(op!="delete" || id==active) {
                                temporary=op=="temporary";
                                active=op=="select"?id:Guid.NewGuid().ToString("N");
                            }
                        }
                        Check(chat.ApplyHistory(snapshot(),op),"Apply "+op);
                    };
                    chat.State("离线规则","模拟","静音",false,false,"");
                    chat.Reveal(area,Rectangle.Empty,k,false,box,false);
                    chat.Draft.Text="启动时已经输入";
                    Check(chat.ApplyHistory(snapshot(),"restore") && book.Items.Count==2 && chat.Index==1 &&
                        chat.Body.Text.Contains(titles[0]) && chat.Body.Text.Contains("そう、続けて。"),"Restore turns");
                    Check(chat.Draft.Text=="启动时已经输入","Startup erased input");
                    var bad=snapshot();bad.thread_id="not-an-id";
                    Check(!chat.ApplyHistory(bad,"restore") && book.ActiveId==first && chat.Index==1,"Malformed restore changed the editor");
                    chat.Draft.Text="第一段未发的草稿";
                    chat.Clear.PerformClick();
                    Check(chat.ShowingHistory && lists==1,"History toolbar entry");
                    LibraryImage(chat,file);
                    Press(chat,Keys.PageDown);
                    FindAction(chat,"prev").PerformClick();
                    FindAction(chat,"delete-"+second).PerformClick();
                    LibraryImage(chat,file+"-confirm");
                    Press(chat,Keys.Control|Keys.N);
                    Check(changes==0 && chat.ShowingHistory,"Keyboard bypassed the confirmation dialog");
                    Press(chat,Keys.Escape);
                    Check(changes==0 && chat.ShowingHistory,"Esc must cancel, not delete");
                    FindAction(chat,"select-"+second).PerformClick();
                    Check(!chat.ShowingHistory && chat.Draft.Visible && chat.AcceptButton==chat.SendButton &&
                        book.ActiveId==second && !chat.Body.Text.Contains(titles[0]) &&
                        chat.Body.Text.Contains(titles[1]) && chat.Draft.Text=="","Cross-thread leakage");
                    chat.Draft.Text="另一份草稿";
                    Press(chat,Keys.Control|Keys.H);
                    FindAction(chat,"select-"+first).PerformClick();
                    Check(chat.Draft.Text=="第一段未发的草稿" && !chat.Body.Text.Contains(titles[1]),"Draft restore");
                    Press(chat,Keys.Control|Keys.H);
                    FindAction(chat,"delete-"+second).PerformClick();
                    FindAction(chat,"confirm").PerformClick();
                    Check(!book.Saved(second) && book.ActiveId==first && chat.ShowingHistory,"Delete another session");
                    FindAction(chat,"temporary").PerformClick();
                    Check(book.Temporary && book.Items.Count==0 && chat.Draft.Text=="" && !chat.ShowingHistory &&
                        chat.Status.Text.Contains("不保存") && chat.Status.Text.Contains("长期记忆"),"Temporary badge");
                    chat.Draft.Text="临时的内容";
                    active=Guid.NewGuid().ToString("N");
                    Check(chat.ApplyHistory(snapshot(),"restore") && book.Temporary &&
                        chat.Draft.Text=="临时的内容","In-memory temporary draft discarded at reconnect");
                    Press(chat,Keys.Control|Keys.N);
                    FindAction(chat,"cancel").PerformClick();
                    Press(chat,Keys.Escape);
                    Check(book.Temporary && chat.Draft.Text=="临时的内容" && !chat.ShowingHistory,"Cancel leaving temporary");
                    Press(chat,Keys.Control|Keys.N);
                    FindAction(chat,"confirm").PerformClick();
                    Check(!book.Temporary && !chat.ShowingHistory && chat.Draft.Text=="" && book.Items.Count==0,"New session");
                    chat.Draft.Text="尚未发送";
                    Press(chat,Keys.Control|Keys.N);
                    Check(chat.Draft.Text=="尚未发送" && chat.Status.Text.Contains("草稿"),"Orphaned draft lost");
                    book.Ask("眨个眼","本机");book.Finish("就这一次。","本机动作");chat.Latest();
                    int previousChanges=changes;
                    Press(chat,Keys.Control|Keys.N);
                    Check(chat.Draft.Text=="尚未发送" && changes==previousChanges,
                        "A local animation did not create a saved chat, preserve the draft");
                    chat.Draft.Clear();
                    Press(chat,Keys.Control|Keys.H);
                    FindAction(chat,"select-"+first).PerformClick();
                    Check(chat.Draft.Text=="第一段未发的草稿","Temporary lost previous draft");
                    Press(chat,Keys.Control|Keys.H);
                    FindAction(chat,"clear").PerformClick();
                    FindAction(chat,"confirm").PerformClick();
                    Check(!chat.ShowingHistory && !book.Saved(first) && chat.Index==-1 && !book.Temporary &&
                        !chat.Body.Text.Contains(titles[0]) && chat.Draft.Text=="","Clear context and draft");
                    string recent=active;
                    entries=new[]{new ChatSnapshot.Summary{id=recent,title="新实验",count=1,
                        updated_at=DateTimeOffset.Now.ToString("o")}}.Concat(entries).ToArray();
                    book.Ask("新实验","本机");book.Finish("一起做吧。","本机");book.Disposition("saved");chat.Latest();
                    chat.Draft.Text="刚刚保存后立刻新建";
                    Press(chat,Keys.Control|Keys.N);
                    Check(book.ActiveId!=recent && chat.Draft.Text=="","Hotkey failed after first saved answer");
                    Press(chat,Keys.Control|Keys.H);
                    FindAction(chat,"select-"+recent).PerformClick();
                    Check(chat.Draft.Text=="刚刚保存后立刻新建","Saved draft lost before opening history list");
                    chat.State("离线规则","模拟","静音",true,false,"");
                    Press(chat,Keys.Control|Keys.H);
                    Check(!chat.ShowingHistory && !chat.Clear.Enabled,"Busy history mutation");
                    chat.State("离线规则","模拟","静音",false,false,"");
                    Press(chat,Keys.Control|Keys.H);chat.Park();
                    Check(!chat.Visible && !chat.ShowingHistory,"Parking retained library");
                }
                Log("PASS "+k+"x history, startup typing, 2 restored turns, pagination, delete, draft isolation, temporary, clear, shortcuts");
            }
        }
        static void Options() {
            var book=new ChatBook();
            foreach(string code in new[]{"input_limit","network","budget","budget_busy","access_denied","quota","rate_limit","model_or_endpoint"}) {
                book.Disposition("skipped",code);
                Check(book.HistoryNote.StartsWith("本机回复") && !book.HistoryNote.Contains(code),"Fallback "+code);
            }
            book.Disposition("saved",null);
            Check(book.HistoryNote=="","Stale fallback warning");
            book.Disposition("skipped","not-a-provider-diagnostic");
            Check(!book.HistoryNote.Contains("diagnostic"),"Raw diagnostic exposed");
            string root=Path.Combine(Environment.CurrentDirectory,"options-"+Guid.NewGuid().ToString("N"));
            string file=Path.Combine(root,"companion-v1.json");
            try {
                Check(CompanionOptions.Load(root)==null,"Startup with no preferences");
                File.WriteAllText(file,"{\"Version\":1,\"Side\":\"center\",\"Size\":72,\"Ambient\":true,\"Click\":true,\"Pace\":2}");
                var legacy=CompanionOptions.Load(root);
                Check(legacy!=null && !legacy.Classic && !legacy.StayPut && legacy.Click && legacy.Pace==2,
                    "Original v1 appearance still loads");
                var data=new CompanionOptions {Version=1,Side="left",Size=58,Ambient=true,Pace=1,Click=false};
                Check(data.Save(root),"First appearance save");
                var read=CompanionOptions.Load(root);
                Check(read!=null && read.Side=="left" && read.Size==58 && read.Ambient && read.Pace==1 && !read.Click,
                    "Restoring appearance preferences");
                data.Size=80;data.Pace=0;data.Side="right";data.Ambient=false;data.Click=true;
                data.Classic=true;data.StayPut=true;
                Check(data.Save(root),"Safe preference replacement");
                read=CompanionOptions.Load(root);
                Check(read.Side=="right" && read.Size==80 && !read.Ambient && read.Pace==0 && read.Click &&
                    read.Classic && read.StayPut && Directory.GetFiles(root).Length==1,"Restore replaced preferences");
                data.Size=100;
                Check(!data.Save(root) && CompanionOptions.Load(root).Size==80,"Invalid size");
                foreach(string text in new[]{"{","[]","null",new string('x',1500),"{\"Version\":2}","{\"Version\":{}}"}){
                    File.WriteAllText(file,text);Check(CompanionOptions.Load(root)==null,"Invalid saved options");
                }
                Log("PASS appearance preferences, replacement, invalid and damaged files");
            } finally {
                if(File.Exists(file))File.Delete(file);
                if(Directory.Exists(root))Directory.Delete(root);
            }
        }
        sealed class PaintProbe : NativeWindow,IDisposable {
            internal int Frames;
            protected override void WndProc(ref Message message) {
                if(message.Msg==0x000f)Frames++;
                base.WndProc(ref message);
            }
            public void Dispose(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
        }
        static void Paint(Rectangle area) {
            var source=new Bitmap(640,400);
            using(var g=Graphics.FromImage(source))g.Clear(Color.Magenta);
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            typeof(DesktopGlass).GetField("texture",flags).SetValue(null,source);
            typeof(DesktopGlass).GetField("screen",flags).SetValue(null,area);
            foreach(float k in new[]{1f,1.5f,2f,2.5f}) {
                var box=new Rectangle(area.X+30,area.Top+20,(int)(DesktopSettings.WidthUnits*k),(int)(DesktopSettings.HeightUnits*k));
                using(var panel=new DesktopSettings(box,id=>{}))
                using(var probe=new PaintProbe()) {
                    panel.HandleCreated+=(s,e)=>probe.AssignHandle(panel.Handle);
                    panel.Page=0;panel.Build();panel.Show();
                    Check(probe.Frames!=0,"No synchronous first WM_PAINT");
                    Check(panel.Visible && !panel.ContainsFocus && !panel.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"Isolated settings");
                    for(int i=0;i<6;i++) {
                        int old=probe.Frames;
                        if(i!=0)panel.PressForTest("tab"+i);
                        Check(panel.Page==i && (i==0 || probe.Frames>old),"Synchronous tab WM_PAINT");
                        Check(panel.KeyBox.Visible==(i==0),"Stale native edit control");
                        using(var image=new Bitmap(panel.Width,panel.Height)) {
                            panel.DrawToBitmap(image,panel.ClientRectangle);
                            if(!SystemInformation.HighContrast) {
                                for(int y=6;y<image.Height;y+=17)for(int x=7;x<image.Width;x+=17)
                                    Check(image.GetPixel(x,y).ToArgb()!=Color.Magenta.ToArgb(),"Wallpaper leak");
                                var edge=image.GetPixel((int)(10*k),(int)(410*k));
                                Check(edge.ToArgb()==Color.FromArgb(24,36,63).ToArgb(),"Sidebar color");
                                var body=image.GetPixel((int)(762*k),(int)(309*k));
                                Check(body.ToArgb()==Color.FromArgb(244,247,252).ToArgb(),"Panel color");
                            }
                            if(i==5 && k==2)image.Save("about.png",ImageFormat.Png);
                        }
                    }
                }
            }
            using(var file=File.OpenRead(typeof(DesktopSettings).Assembly.Location)) {
                string fingerprint=NativeReport.Digest(file).Substring(0,12);
                Check(DesktopSettings.BuildLabel.EndsWith(fingerprint),"Build fingerprint");
            }
            Log("PASS 24 isolated settings WM_PAINT dispatches, no marker bleed, background colors, running build fingerprint");
        }
        [STAThread] static int Main() {
            File.WriteAllText("check.log","");
            try {
                Program.NativeTest=Program.Native=Program.Verify=Program.Local=Program.Experience=true;
                Program.Args=new string[0];
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var screen=SystemInformation.VirtualScreen;
                var area=new Rectangle(screen.Left-5200,screen.Top,5000,3500);
                Options();Input(area);Embedded(area);Sessions(area);Paint(area);
                return 0;
            }catch(Exception ex){Log(ex.ToString());return 1;}
            finally{DesktopGlass.Clear();}
        }
    }
}
