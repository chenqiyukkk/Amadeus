using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Amadeus.OrbitV2
{
    internal static class Checks
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length==0) { Application.Run(new Preview()); return 0; }
                if (args.Length!=1 || (args[0]!="--verify" && args[0]!="--record")) return 2;
                CatalogChecks.Run();
                Console.WriteLine("PASS  synthetic PIDLs, Shell artwork, identity, revocation");
                LayoutChecks.Run();
                Console.WriteLine("PASS  orbit clearance, DPI, paging and continuity");
                LeaseChecks.Run();
                Console.WriteLine("PASS  offscreen child-window switch, restoration, destruction");
                InteractionChecks.Run();
                Console.WriteLine("PASS  native offscreen layered tiles, hit freeze, click gate, power saving and cleanup");
                Preview.CheckWindow();
                Console.WriteLine("PASS  38-item preview form, keyboard, scaled paging");
                Witness(args[0]=="--record");
                Console.WriteLine("PASS  preview frames (synthetic items only)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAILED "+ex.GetType().Name+" "+ex.Message);
                return 1;
            }
        }

        static void Witness(bool record)
        {
            using (var scene=new Example(14))
            using (var frame=new Bitmap(Example.Width,Example.Height))
            using (var g=Graphics.FromImage(frame))
            using (var clip=record ? File.Create(@"out\witness.mjpeg") : null)
            {
                var start=scene.State.Slots();
                var target=start.First(s=>s.Index==1);
                InteractionChecks.Require(start.Length==14,"visible default");
                Point? cursor=null;
                double atRest=0;
                bool exit=false;
                for (int i=0;i<240;++i)
                {
                    if (i==70)
                    {
                        var slot=scene.State.Slots().First(s=>s.Index==1);
                        InteractionChecks.Require(slot.Bounds!=target.Bounds,"preview movement");
                        cursor=new Point(slot.Bounds.Left+48,slot.Bounds.Top+45);
                        scene.Move(cursor.Value);
                        atRest=scene.State.Turns;
                    }
                    if (i==106) scene.Click(cursor.Value,true,()=>exit=true);
                    if (i==111) scene.Click(cursor.Value,false,()=>exit=true);
                    if (i==145) { cursor=null; scene.Move(new Point(-1,-1)); }
                    scene.Advance(i*1000/24);
                    if (i>=70 && i<145)
                        InteractionChecks.Require(scene.State.Turns==atRest && scene.State.Hover==1,"preview lock");
                    if (record || i==0 || i==100)
                    {
                        scene.Paint(g,cursor);
                        if (i==0 || i==100) frame.Save(i==0 ? @"proof\idle.png" : @"proof\hover.png",ImageFormat.Png);
                        if (record)
                        {
                            using(var jpeg=new MemoryStream())
                            {
                                frame.Save(jpeg,ImageFormat.Jpeg);
                                jpeg.WriteTo(clip);
                            }
                        }
                    }
                }
                InteractionChecks.Require(!exit && scene.Selected=="研究笔记" && scene.State.Turns>atRest &&
                    scene.State.Hover<0,"preview selection and leave");
                var bar=scene.State.Layout.Pager;
                var back=new Point(bar.Right-20,bar.Top+18);
                scene.Click(back,true,()=>exit=true);
                scene.Click(back,false,()=>exit=true);
                InteractionChecks.Require(exit,"original view affordance");
            }
        }
    }
}
