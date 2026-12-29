using System;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using Amadeus.Orbit;

static class BridgeChecks
{
    static int assertions;
    static void Check(bool result)
    {
        if (!result) throw new InvalidOperationException("Orbit bridge check " + (assertions + 1));
        assertions++;
    }

    [STAThread]
    public static void Main()
    {
        const string url="https://amadeus.invalid/wallpaper.html?view=front&preview=1";
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        int calls=0;
        try
        {
            var mock = new OrbitCatalog(path, mode=>{++calls;return mode=="system";},()=>0L);
            using(var host=new OrbitHost(url,mock))
            {
                var offer=host.Choose();
                Check(offer.Length>=2 && offer[0].icon==null);
                var client = new Rectangle(-2560, 72, 2560, 1440);
                var work = new Rectangle(-2496, 72, 2496, 1440);
                var json = new JavaScriptSerializer();
                var state = json.Deserialize<Dictionary<string,object>>(
                    host.Present(new[]{offer[0].id},client,work,null,2));
                Check(host.Enabled && (int)((Dictionary<string,object>)state["insets"])["left"]==32);
                string prefix = "orbit."+state["session"]+".";
                string message = prefix+offer[0].id;
                foreach(string wrong in new[]{prefix+offer[1].id, message+" ", message+"\n", "confirm", "orbit.exit", ""})
                    Check(host.Review(url,url,wrong,true).Status=="refused");
                Check(host.Review(url+"x",url,message,true).Status=="refused");
                Check(host.Review(url,url+"x",message,true).Status=="refused");
                Check(host.Review(url,url,message,false).Status=="refused");
                var plan=host.Review(url,url,message,true);
                Check(plan.Status=="confirm" && calls==0);
                Check(host.Review(url,url,message,true).Status=="refused");
                Check(host.Decide(plan,true,url,false).Status=="cancelled" && calls==0);
                plan=host.Review(url,url,message,true);
                Check(host.Decide(plan,true,url,true).Status=="requested" && calls==1);
                Check(host.Decide(plan,true,url,true).Status=="refused" && calls==1);
                plan=host.Review(url,url,message,true);
                host.Present(new[]{offer[1].id},client,work,null,2);
                Check(host.Decide(plan,true,url,true).Status=="refused" && calls==1);
                Check(host.Review(url,url,message,true).Status=="refused");
                host.Hide();
                Check(!host.Enabled && calls==1);
            }
            Console.WriteLine("PASS native WebView gate: "+assertions+" checks (synthetic directory, stub launch)");
        }
        finally { Directory.Delete(path,false); }
    }
}
