// Isolated acceptance program. Load the actual built desktop assembly without
// invoking its entry point, shell attachment, chat service, tray or startup.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed class PlayerCheck {
    static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static Assembly host;
    static object stage;
    static string proof,work,mode;
    static CoreWebView2 core;
    static bool failed;
    static bool legacy;
    static int result=1;
    static Type Class(string name){return host.GetType("Amadeus."+name,true);}
    static object New(string name,params object[] args){return Activator.CreateInstance(Class(name),Flags,null,args,null);}
    static object Get(object instance,string member){
        Type t=instance as Type??instance.GetType();
        var property=t.GetProperty(member,Flags);
        return property!=null?property.GetValue(instance,null):t.GetField(member,Flags).GetValue(instance);
    }
    static object Call(object instance,string member,params object[] args){
        Type t=instance as Type??instance.GetType();
        return t.GetMethod(member,Flags).Invoke(instance is Type?null:instance,args);
    }
    static void Launch(string key,bool value){Class("Program").GetField(key,Flags).SetValue(null,value);}
    static void Check(bool pass,string reason){if(!pass)throw new InvalidDataException(reason);}
    static Task<string> JS(string text){return core.ExecuteScriptAsync(text);}
    static readonly Stopwatch total=Stopwatch.StartNew();
    static void Log(string line){
        var text=(total.ElapsedMilliseconds+" "+line);
        Console.WriteLine(text);
        File.AppendAllText(Path.Combine(proof,"check.log"),text+Environment.NewLine);
    }
    static async Task Wait(string guard,int limit=13000) {
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<limit){
            if(await JS("(function(){const d=document.body.dataset;return !!("+guard+")})()")=="true")return;
            if(failed)throw new Exception("Renderer failed");
            await Task.Delay(23);
        }
        throw new TimeoutException(guard+" "+await JS("({...document.body.dataset})"));
    }
    static async Task Picture(string stem) {
        if(mode=="speed"||mode=="receipts")return;
        var shot=Stopwatch.StartNew();
        using(var f=File.Create(Path.Combine(proof,stem+".png")))
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
        Log("capture "+stem+" "+shot.ElapsedMilliseconds+"ms");
    }
    static void Update(string action="none",string text="",string ja=null,string phase=null){
        Call(stage,"Update",New("State",phase??(text.Length>0?"speaking":"idle"),action,text,ja,null),false,false);
    }
    static async Task Action(string name) {
        var timer=Stopwatch.StartNew();
        Update(name);
        await Wait("d.visibleAction==='"+name+"'");
        await Wait("d.action==='none'",21000);
        Log(name+" "+timer.ElapsedMilliseconds+"ms");
    }
    static async Task Walk(int d,bool follow) {
        var result=await (Task<string>)Call(stage,"Stroll",d,false,follow);
        Check(result=="started"||result=="returning","wrong walk condition: "+result);
        await Wait("d.walk==='true'");
        await Wait(d==0?"d.stroll==='home'":"d.stroll==='rest'",24000);
        Log("walk "+d+" "+await JS("[document.body.dataset.travel,document.body.dataset.pageWaits]"));
    }
    static void Sample(CoreWebView2Environment env,string tag){
        long cpu=0,page=0,rss=0;int count=0;
        var ids=new HashSet<int>{Process.GetCurrentProcess().Id};
        var kinds=new Dictionary<int,string>();var summary=new System.Text.StringBuilder();
        try{foreach(var info in env.GetProcessInfos()){ids.Add(info.ProcessId);kinds[info.ProcessId]=info.Kind.ToString();}}
        catch(Exception err){Log("Process summary unavailable: "+err.Message);}
        foreach(int id in ids)try{
            using(var proc=Process.GetProcessById(id)){
                cpu+=(long)proc.TotalProcessorTime.TotalMilliseconds;
                page+=proc.PrivateMemorySize64;rss+=proc.WorkingSet64;++count;
                summary.Append(" "+(kinds.ContainsKey(id)?kinds[id]:"Probe")+"="+(proc.PrivateMemorySize64/1048576)+"/"+(proc.WorkingSet64/1048576)+"/"+(long)proc.TotalProcessorTime.TotalMilliseconds);
            }
        }catch(InvalidOperationException){}catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}
        Log("split "+tag+summary.ToString());
        Log("sample "+tag+" "+count+" "+cpu+" "+(page/1048576)+" "+(rss/1048576)+" "+Environment.ProcessorCount);
    }
    static async Task DumpTrace(){
        File.WriteAllText(Path.Combine(proof,"trace.json"),await JS("trace"));
        string status=await JS("({...document.body.dataset})");
        File.WriteAllText(Path.Combine(proof,"last.json"),status);
        Log("complete "+await JS("[document.body.dataset.pagePeak,document.body.dataset.pageWaits,document.body.dataset.frames,document.body.dataset.ppu]"));
    }
    static async Task Benchmark(CoreWebView2Environment env){
        Sample(env,"warm");
        await Task.Delay(3200);
        Sample(env,"idle1");
        await Task.Delay(17500);
        Sample(env,"idle2");
        Log("passive "+await JS("[document.body.dataset.frames,document.body.dataset.pageWaits,document.body.dataset.pagePixels]"));
        if(legacy)return;
        if(mode=="sustain"){
            for(int i=1;i<=8;i++){
                await Task.Delay(8300);
                Sample(env,"steady"+i);
            }
        }
        await Action("wave");
        await Walk(-1,false);await Walk(1,true);await Walk(0,true);
        await Action("heart");await Action("dance");
        await Action("wave");await Action("heart");
        Sample(env,"actions");
        await DumpTrace();
    }
    static async Task ExerciseDisplay(int w,int h){
        var records=new List<string>();
        var choices=new[]{"left","center","right"};
        foreach(var side in choices)foreach(var percent in new[]{58,72,80}){
            string valid="(()=>{const a=window.amadeusLayout;return a.set("+percent+",'"+side+"',[18,14,18,52],false)})()";
            Check(await JS(valid)=="true","layout command refused "+side+" "+percent);
            await Wait("window.amadeusLayout.measure()?.safe");
            await Task.Delay(106);
            string data=await JS("window.amadeusLayout.measure()");
            var p=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(data);
            Check((string)p["position"]==side&&(bool)p["safe"],"offscreen "+data);
            var actual=Convert.ToDouble(p["actualPercent"]);
            Check(actual>23&&actual<=percent+1.2,"unsafe scale "+data);
            records.Add(data);
            if(side=="center"&&percent==72||side=="left"&&percent==58||side=="right"&&percent==80)
                await Picture(side+"-"+percent);
        }
        File.WriteAllText(Path.Combine(proof,"layouts.json"),"["+String.Join(",",records)+"]");
        Check(await JS("window.amadeusLayout.set(72,'center',[0,0,0,0],false)")=="true","restore center");
        await Wait("window.amadeusLayout.measure()?.safe");
        Log("nine placements safe on "+w+" x "+h+" at "+await JS("document.body.dataset.ppu"));
        string lang="这里是待机时说的话。";
        Update("none",lang,"待機中のメッセージよ。");
        core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":true,\"open\":0.94}");
        await Wait("d.lips==='3' && !document.querySelector('#caption').hidden && window.amadeusLayout.measure()?.safe");
        await Task.Delay(168);await Picture("bilingual");
        core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":false,\"open\":0}");
        Update();
        await Wait("d.clipType==='idle' && d.lips==='-1'");
        string eye=await JS("(()=>{const p=amadeusLayout.measure();return {type:'actor-tap',x:p.eyes.x/p.width,y:p.eyes.y/p.height}})()");
        core.PostWebMessageAsJson(eye);
        await Wait("d.reaction==='tap'||Number(d.taps)>0",2600);
        Log("placed eye tap "+await JS("[document.body.dataset.contact,document.body.dataset.clip]"));
        await Wait("d.clipType==='idle'");
        foreach(var view in new[]{"front","folded","front","full"}){
            Call(stage,"Portrait",view);
            await Wait("d.art==='"+view+"'");
            if(view=="front")await Wait("d.clipType==='idle'");
            if(view=="folded")await Wait("d.visibleClip==='cross_arms' && +d.frameIndex>=24");
            if(view!="full")await Wait("d.ppu==='1088'");
            await Task.Delay(360);
            await Picture("art-"+view);
        }
        await Wait("d.clipType==='idle'&&window.amadeusLayout.measure()?.safe");
        Update("wave");await Wait("d.visibleAction==='wave'&&+d.frameIndex>=6");
        var idle=New("State","idle","none","",null,null);
        Call(stage,"Update",idle,true,true);
        await Task.Delay(480);
        var start=await JS("document.body.dataset.frames");
        await Task.Delay(400);
        Check(start==await JS("document.body.dataset.frames"),"paused frame advanced");
        Call(stage,"Update",idle,false,false);
        await Wait("d.ready==='true'&&d.action==='none'&&d.clipType==='idle'&&window.amadeusLayout.measure()?.safe");
        Log("paused and resumed "+await JS("[document.body.dataset.transport,document.body.dataset.mapped]"));
        Call(stage,"Pickup","preview",true);
        await Wait("d.grasp==='true'&&d.visibleClip==='reach'");
        Call(stage,"Pickup","return",true);
        await Wait("d.visibleClip==='return_file' && +d.frameIndex>5");
        Call(stage,"Pickup","preview",false);
        await Wait("d.visibleClip==='reach'&&d.grasp==='true'&&+d.frameIndex>=19");
        await Picture("second-item");
        Call(stage,"Pickup","store",false);
        await Wait("d.visibleClip==='store'");
        await Wait("d.itemVisible==='false'&&d.clipType==='idle'");
        Call(stage,"Pickup","clear",false);
        Check(await JS("!document.body.dataset.offlineFault && !window.__amadeusStageFault")=="true","native page error");
        Log("two drops passed "+await JS("[document.body.dataset.transport,document.body.dataset.mapped]"));
        Check(await JS("document.body.dataset.transport==='mapped' && document.body.dataset.mapped>5")=="true","lost native transfer on resume");
        await DumpTrace();
    }
    // The presentation bridge is exercised with no selected path, shell,
    // actual system operations or foreground UI. A quick OS receipt can be
    // delivered while the wrist is still lifting the icon.
    static async Task ReceiptSequence(){
        var owner=Get(stage,"sent");
        Check(owner!=null,"missing state owner");
        var names=new[]{"nod","raise_hand","explain","shrug"};
        var badges=new[]{"open","elevate","locate","uncertain"};
        for(int k=0;k<names.Length;k++){
            string reply=names[k],id=badges[k];
            bool shortcut=k==1;
            Call(stage,"Pickup","preview",shortcut);
            Check((bool)Call(stage,"DropCaption",owner,"选一下吧。要怎么处理它？","none"),"receiving");
            if(k<2)await Task.Delay(85);
            else await Wait("d.grasp==='true'&&d.visibleClip==='reach'");
            Call(stage,"Pickup","clear",shortcut);
            Check((bool)Call(stage,"DropCaption",owner,null,"none"),"release caption");
            Check((bool)Call(stage,"DropCaption",owner,"准备响应。",reply),"request");
            await Task.Delay(66);
            Call(stage,"Pickup","clear",shortcut);
            Check((bool)Call(stage,"DropCaption",owner,null,"none"),"request finished");
            Check((bool)Call(stage,"DropCaption",owner,"这是接取反馈的离线演示。",reply),"receipt");
            await Wait("d.visibleClip==='offer'");
            await Wait("d.visibleClip==='"+reply+"'&&+d.frameIndex>=10");
            Check(await JS("document.body.dataset.itemVisible")== "\"false\"","hanging icon");
            await Picture("response-"+id);
            Check((bool)Call(stage,"DropCaption",owner,null,"none"),"close");
            await Wait("d.clipType==='idle'&&d.visibleClip.indexOf('idle')===0");
            Log("receipt "+id+" -> "+reply);
        }
        await DumpTrace();
    }
    static async Task Test(Form surface,int w,int h) {
        // Use only this staging copy. The project itself and user-specific
        // settings must never be a target of this program.
        var bin=AppDomain.CurrentDomain.BaseDirectory;
        var parent=new DirectoryInfo(bin).Parent;
        Check(parent.Parent.Name=="test-product"||parent.Parent.Name=="qa-product","Isolated host only");
        work=Path.Combine(parent.FullName,".cache","probe-data",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work,"companion-v1.json"),mode=="missing"?"{}":
            "{\"Version\":1,\"Classic\":true,\"Size\":72,\"Side\":\"center\",\"Pace\":2}");
        var program=Class("Program");
        program.GetProperty("Data",Flags).GetSetMethod(true).Invoke(null,new object[]{work});
        var options=new CoreWebView2EnvironmentOptions("--disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-features=CalculateNativeWinOcclusion --disable-background-networking --mute-audio");
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(parent.FullName,".cache","reader"),options);
        Log("runtime "+env.BrowserVersionString);
        if(legacy)Call(Class("OfflineMotion"),"Save",false);
        else if(mode=="branches")Call(Class("OfflineMotion"),"Save",true);
        else Check(!File.Exists(Path.Combine(work,"motion-v2.txt")),"Default test must not have a mode override");
        stage=New("Stage",surface,false,false,false);
        Log("selected "+Get(stage,"Url"));
        Check((bool)Get(stage,"SupportsEnsemble")!=legacy,"incorrect actor selection");
        await (Task)Call(stage,"OpenAsync",env,(Action)(()=>failed=true));
        core=(CoreWebView2)Get(stage,"Core");
        Check((bool)Get(stage,"Ready"),"Webview failed");
        Update();
        await Wait("d.ready==='true' && d.art==='full' && window.amadeusLayout.measure()?.safe");
        Log("first "+await JS("[document.body.dataset.version,document.body.dataset.wardrobe,document.body.dataset.outfit,document.body.dataset.frames]"));
        var size=surface.ClientSize;
        Log(await (Task<string>)Call(Class("WallpaperScaler"),"Verify",stage,size,null));
        await Picture("native");
        if(mode=="bench-old"){await Benchmark(env);return;}
        if(legacy){Log("compatibility passed");return;}
        if(mode=="missing"){await Wait("d.gestureCount==='48'");Log("damaged settings recovered");return;}
        await Wait("d.wardrobe==='classic' && d.gestureCount==='48'");
        await JS(@"window.trace=[];requestAnimationFrame(function step(t){
           const d=document.body.dataset;
           trace.push([Math.round(t),d.visibleClip||d.clip,+d.frameIndex,Math.round(+d.travel),+d.pageWaits||0,+d.pagePixels,d.action,d.facing,+d.look,d.itemVisible,d.state,d.pickup,d.stroll,d.lips,d.blink,d.eyeLayer]);
           requestAnimationFrame(step)
        })");
        if(mode=="responses"||mode=="receipts"){await ReceiptSequence();return;}
        if(mode=="display"){await ExerciseDisplay(w,h);return;}
        if(mode=="bench"||mode=="sustain"){await Benchmark(env);return;}
        if(mode=="clock"||mode=="all"){
            foreach(string id in new[]{"idle","walking"}){
                if(id=="walking"){
                    string moved=await (Task<string>)Call(stage,"Stroll",-1,false,false);
                    await Wait("d.walk==='true'");
                }
                int[] index={0,1,2,3};
                string[] power={"0.05","0.31","0.59","0.92"};
                for(int k=0;k<4;k++){
                   core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":true,\"open\":"+power[k]+"}");
                   await Wait("d.state==='idle' && d.audioClock==='true' && d.lips==='"+index[k]+"' && Math.abs(Number(d.audioOpening)-"+power[k]+")<.001",2200);
                }
                core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":false,\"open\":0}");
                await Wait("d.audioClock==='false' && d.lips==='-1'");
                Log("PCM lips "+id+" passed");
                if(id=="walking"){
                    await Wait("d.stroll==='rest'");
                    await Walk(0,true);
                }
            }
            if(mode=="clock")return;
        }
        await Task.Delay(680);
        await Action("wave");
        await Walk(-1,false);
        if(mode!="quick"){
            await Walk(1,true);
            await Walk(0,true);
            Update("wave","第一次见面。");await Wait("d.visibleAction==='wave' && +d.frameIndex>9");
            Update();Update("wave","再挥一次手。");
            await Wait("d.visibleAction==='none'");
            await Wait("d.visibleAction==='wave' && +d.frameIndex<8");
            await Task.Delay(240);Call(stage,"Motion","cancel-gesture");
            Update("none","好，先停一下。");await Wait("d.visibleAction==='none' && d.clipType==='idle'");
            Log("repeat and stop passed");
            Update();
            Update("wink","今天也一起加油吧。","今日も一緒に頑張りましょう。");
            core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":true,\"open\":0.94}");
            await Wait("d.audioOpening==='0.940' && d.lips==='3' && !document.querySelector('#caption').hidden");
            await Task.Delay(400);await Picture("voice");
            core.PostWebMessageAsJson("{\"type\":\"mouth\",\"active\":false,\"open\":0}");
            await Wait("d.action==='none'");Update();
            foreach(var phase in new[]{"store","return","clear"}){
                Call(stage,"Pickup","preview",true);
                await Wait("d.clip==='reach'&&d.grasp==='true'");
                await Task.Delay(190);await Picture("hand-"+phase);
                Call(stage,"Pickup",phase,true);
                string next=phase=="clear"?"offer":phase=="store"?"store":"return_file";
                await Wait("d.clip==='"+next+"'");
                await Task.Delay(500);await Picture("choice-"+phase);
                await Wait("d.itemVisible==='false'&&d.clipType==='idle'");
                Call(stage,"Pickup","clear",false);
                Log("pickup "+next+" passed");
            }
        }else await Wait("d.stroll==='home'",19000);
        if(mode=="full"||mode=="speed"||mode=="all"){
          Call(stage,"Outfit",false);
          await Wait("d.wardrobe==='lab'");
          await Action("heart");await Action("dance");await Action("fix_hair");
          if(mode=="speed"){foreach(string id in new[]{"wink","look_left","bow","listen","stretch","cross_arms","wave","nod","high_five","clap"})await Action(id);}
          if(mode=="all"){
             foreach(var classic in new[]{false,true}){
               Call(stage,"Outfit",classic);
               await Wait("d.wardrobe==='"+(classic?"classic":"lab")+"'");
               string meta=Path.Combine(parent.Parent.FullName,@"avatar\offline-stage\ensemble\actions.json");
               var entries=new JavaScriptSerializer().Deserialize<List<Dictionary<string,object>>>(File.ReadAllText(meta));
               foreach(var a in entries)await Action((string)a["id"]);
             }
          }
        }
        await Task.Delay(180);
        await DumpTrace();
        Check(!failed&&await JS("!window.__amadeusStageFault && !document.body.dataset.offlineFault")== "true","Scene reported an error");
    }
    [STAThread] static int Main(string[] argv) {
        proof=Path.GetFullPath(argv[0]);Directory.CreateDirectory(proof);
        mode=argv[1];legacy=mode=="legacy"||mode=="bench-old";
        int w=int.Parse(argv[2]),h=int.Parse(argv[3]);
        host=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Amadeus.Desktop.exe"));
        Launch("Native",true);Launch("Local",true);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var form=(Form)New("Surface",new Rectangle(-26500,-26500,w,h))){
          form.ShowInTaskbar=false;form.Opacity=0;
          var deadline=new Timer{Interval=mode=="all"?780000:165000};
          deadline.Tick+=(s,e)=>{Log("timeout");Environment.Exit(4);};
          form.Shown+=async(s,e)=>{
            try{
                deadline.Start();Log("isolated reader "+mode+" "+form.Bounds);
                Check(!SystemInformation.VirtualScreen.IntersectsWith(form.Bounds),"Unsafe window bounds");
                await Test(form,w,h);
                Log("PASS player");result=0;
            }catch(Exception ex){Log(ex.ToString());}
            finally{
                if(stage!=null)((IDisposable)stage).Dispose();
                Call(Class("Stage"),"ReleaseSession");
                deadline.Stop();form.Close();
            }
          };
          Application.Run(form);
        }
        return result;
    }
}
