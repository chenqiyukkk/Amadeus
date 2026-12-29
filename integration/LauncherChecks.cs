// Compile only via verify-launcher.ps1. No visible windows or launch side effects.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Amadeus.Orbit;

namespace Amadeus {
    static class GlassArt {internal static Bitmap Get(string key){throw new InvalidOperationException();}}
    static class NativeReport {internal static void Write(string msg){}}
    static class LauncherChecks {
        static void Check(bool value,string detail) {
            if(!value)throw new InvalidOperationException(detail);
        }
        static void StockIcons() {
            using(var source=new OrbitCatalog()) {
                var ids=source.Enumerate(false).Select(x=>x.id).ToArray();
                var items=source.Load(ids);
                Check(ids.Length==3 && items.Length==3 && String.IsNullOrEmpty(source.Warning),"stock artwork");
                foreach(var item in items)Check(item.icon.StartsWith("data:image/png;base64,"),"stock format");
                Console.WriteLine("PASS stock icons 3/3");
            }
        }
        static void Fixtures(string root) {
            var home=Directory.CreateDirectory(Path.Combine(root,"desktop")).FullName;
            File.WriteAllText(Path.Combine(home,"notes.txt"),"fixture");
            File.WriteAllText(Path.Combine(home,"desktop.ini"),"ignored");
            File.WriteAllText(Path.Combine(home,"Chrome.lnk"),"fixture");
            Directory.CreateDirectory(Path.Combine(home,"homework"));
            var index=new DockIndex();
            index.ReadDesktop(home);
            index.ReadLinks(new[]{Path.Combine(root,"Chrome.lnk")});
            index.AddPackage("OpenAI.Codex_example!App","ChatGPT");
            index.AddPackage("Microsoft.WindowsCalculator_example!App","计算器");
            index.AddPackage("My.Custom_example!App /args","refuse");
            index.AddPackage(@"..\bad_example!App","refuse");
            index.Finish();
            Check(index.Items.Count==5 && index.Search("",true).Count==3,"desktop and dedup");
            Check(index.Search("Calculator",false).Single().Name=="计算器","calculator alias");
            Check(index.Search("Chat GPT",false).Single().Name=="ChatGPT","chatgpt alias");
            Check(!index.Search("refuse",false).Any(),"malformed launch ids");
            Check(index.Search("homework",true).Single().Name=="homework","desktop folder");
            using(var cat=new DockCatalog(null,()=>{},root)) {
                cat.PublishIndex(index,true);
                var app=cat.Search("calc",false).Single();
                var doc=cat.Search("notes",true).Single();
                Check(cat.MayLaunch(app)&&cat.MayLaunch(doc)&&!DockCatalog.CanPin(doc),"launch identity");
                Check(!cat.MayLaunch(new DockItem{Id=app.Id,Launch=app.Launch}),"unissued item");
                File.AppendAllText(doc.Launch,"changed");
                Check(!cat.MayLaunch(doc),"changed document");
                cat.Pin(app,0);
                cat.Sync(new[]{new DockTask{Id=app.Id,Image=@"C:\Apps\Test.exe",Title="sample"}}.ToList());
                Check(cat.Items.Count==1&&cat.Items[0].Running&&cat.Pinned(app)&&cat.Items[0].Name=="计算器","package grouping");
                cat.Pin(app,-1);
                Check(!cat.Pinned(app),"unpin package");
                foreach(float s in new[]{1f,1.25f,1.5f,2f})using(var panel=new DockLauncher(Screen.PrimaryScreen,s,cat,
                    item=>{throw new InvalidOperationException("unexpected launch");})) {
                    panel.TopMost=false;
                    panel.Location=new Point(-16000,-16000);
                    var edit=panel.Controls.OfType<TextBox>().Single();
                    foreach(var value in new[]{"计算器","Chat GPT","notes","homework","not present",""}) {
                        edit.Text=value;
                        using(var frame=new Bitmap(panel.Width,panel.Height)) {
                            panel.DrawToBitmap(frame,panel.ClientRectangle);
                            Check(frame.GetPixel(panel.Width/2,panel.Height-3).ToArgb()==panel.BackColor.ToArgb(),"backing plane");
                        }
                    }
                    Check(!panel.Visible && panel.ClientRectangle.Contains(edit.Bounds),"offscreen text input");
                }
            }
            Console.WriteLine("PASS synthetic index, stale documents, pinning, aliases, malformed IDs and 24 offscreen form paints");
        }
        static void Installed(string root) {
            var timer=Stopwatch.StartNew();
            using(var owner=new Control())using(var cat=new DockCatalog(owner,()=>{},root)) {
                var handle=owner.Handle;
                cat.RefreshApps();
                while(!cat.Ready && timer.ElapsedMilliseconds<20000){Application.DoEvents();Thread.Sleep(10);}
                Check(cat.Ready,"background index");
                int desktop=cat.DesktopCount,packages=cat.Search("",false).Count(a=>DockIndex.Package(a.Id));
                Console.WriteLine("Index desktop={0}, packaged={1}, total={2}, ms={3}",desktop,packages,cat.Search("",false).Count,timer.ElapsedMilliseconds);
                foreach(var q in new[]{"ChatGPT","Calculator","计算器","Chrome","回收站","控制面板"}) {
                    var item=cat.Search(q,false).FirstOrDefault();
                    if(item==null){Console.WriteLine("MISSING "+q);continue;}
                    Check(cat.MayLaunch(item),"target eligibility");
                    if(DockIndex.Package(item.Launch) || DockIndex.Special(item.Launch))
                        using(var art=DockShellItems.Artwork(item.Launch))Check(art!=null,"shell app artwork");
                    Console.WriteLine("FOUND {0} (launch not invoked)",q);
                }
                timer.Restart();
                for(int i=0;i<500;i++) cat.Search(i%2==0?"计算器":"chat gpt",false);
                Console.WriteLine("500 queries ms="+timer.ElapsedMilliseconds);
            }
        }
        [STAThread] static int Main(string[] args) {
            try {
                string root=AppDomain.CurrentDomain.BaseDirectory;
                Application.EnableVisualStyles();
                Fixtures(root);
                StockIcons();
                if(args.Contains("--installed"))Installed(root);
                return 0;
            }catch(Exception ex) {
                Console.WriteLine("FAIL "+ex.GetType().Name+" "+(ex is InvalidOperationException?ex.Message:""));return 1;
            }
        }
    }
}
