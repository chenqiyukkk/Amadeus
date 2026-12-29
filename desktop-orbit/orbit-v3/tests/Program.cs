using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Amadeus.OrbitV3
{
    internal static class Program
    {
        [STAThread] static int Main(string[] args)
        {
            try
            {
                Directory.SetCurrentDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
                if (args.Length==0)
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using(var scene=new Preview()) Application.Run(scene);
                    return 0;
                }
                if (args.Length==1 && args[0]=="--verify")
                {
                    GuardChecks.Run();
                    Console.WriteLine("PASS  host contract, expiry, revoke and failed recovery");
                    FlowChecks.Run();
                    foreach(CurrentStyle kind in Enum.GetValues(typeof(CurrentStyle)))
                        Console.WriteLine(FlowChecks.Metrics(kind));
                    Labels();
                    ArtChecks.Run();
                    Console.WriteLine("PASS  synthetic geometry, artwork and label clearance");
                    InteractionChecks.Run();
                    Console.WriteLine("PASS  interaction, pause, click gating and offscreen HWND geometry");
                    Preview.Verify();
                    Console.WriteLine("PASS  preview controller, timer, key commands and coordinate mapping");
                    return 0;
                }
                if(args.Length==1 && args[0]=="--record")
                {
                    Record.Interaction();
                    return 0;
                }
                return Render.Compare(args);
            }
            catch(Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        static void Labels()
        {
            foreach(CurrentStyle kind in Enum.GetValues(typeof(CurrentStyle)))
            {
                var layout=DriftLayout.Create(Studio.Work,Studio.Actor,Studio.Chat,1,68,Studio.Ids(49),kind);
                for(int p=0;p<layout.PageCount;p++)
                    for(int i=0;i<12;i++)
                    {
                        var slots=layout.Sample(p,i*11.25);
                        foreach(var slot in slots)
                        {
                            string name=i%2==0?"合成文档与图标 · 2026 年冬季的设计演示文件夹":ExampleIcons.Label(slot.Index);
                            var b=DriftLabels.Place(Studio.Work,Studio.Actor,Studio.Chat,layout.Pager,slots,slot.Index,1,name);
                            InteractionChecks.Require(!b.IsEmpty && Studio.Work.Contains(b) &&
                                !Studio.Actor.IntersectsWith(b) && !Studio.Chat.IntersectsWith(b) &&
                                !layout.Pager.IntersectsWith(b) && !slots.Any(x=>b.IntersectsWith(x.Bounds)),"label collision");
                        }
                    }
            }
        }
    }
}
