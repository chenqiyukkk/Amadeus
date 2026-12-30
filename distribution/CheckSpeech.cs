// Run in an isolated extraction, never in a live installation. No playback or microphone.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

static class CheckSpeech {
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic;
    static int Main(string[] args) {
        try {return Run(args);} catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
    static void RequireCanceled(Task task) {
        if(Task.WhenAny(task,Task.Delay(5000)).GetAwaiter().GetResult()!=task)
            throw new TimeoutException("Voice cancellation stalled");
        try {task.GetAwaiter().GetResult();}
        catch(OperationCanceledException) {return;}
        throw new InvalidDataException("Cancelled speech returned audio");
    }
    static object Result(Task task) {
        task.GetAwaiter().GetResult();
        return task.GetType().GetProperty("Result").GetValue(task,null);
    }
    static int Run(string[] args) {
        string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\.."));
        var host=Assembly.LoadFrom(Path.Combine(root,@"desktop\bin\Amadeus.Desktop.exe"));
        var source=host.GetType("Amadeus.JapaneseSource",true);
        var pipe=host.GetType("Amadeus.GsvPipe",true);
        var portable=host.GetType("Amadeus.PortableSpeech",true);
        bool installed=(bool)portable.GetProperty("Installed",Static).GetValue(null,null);
        if(args.Length>1 || args.Length==1 && args[0]!=(installed?"--with-voice":"--without-voice"))
            throw new InvalidDataException("Unexpected speech installation state");
        if(source.GetMethod("WindowsVoice",Static)!=null)
            throw new InvalidDataException("Unexpected Windows speech route");
        var lines=new Dictionary<string,string>();
        foreach (string row in File.ReadAllLines(Path.Combine(root,@"conversation\companion_lines.tsv"))) {
            var parts=row.Split('\t');
            lines[parts[1]]=parts[0];
        }
        int fixedCount=0, dynamicCount=0;
        var json=new JavaScriptSerializer();
        var constructor=pipe.GetConstructor(Instance,null,new[]{typeof(int),typeof(int)},null);
        using (var owner=(IDisposable)constructor.Invoke(new object[]{300000,0})) {
            var next=pipe.GetMethod("Next",Instance);
            foreach (var locale in new[]{"ja-JP","zh-CN"}) {
                string greeting=null;
                foreach (string path in Directory.GetFiles(Path.Combine(root,@"conversation\.voice_cache\gsv-v5turbo-v1"),"*."+locale+".wav")) {
                    byte[] wav=File.ReadAllBytes(path);
                    int offset=44+BitConverter.ToInt32(wav,40);
                    var meta=json.Deserialize<Dictionary<string,string>>(
                        System.Text.Encoding.UTF8.GetString(wav,offset+8,BitConverter.ToInt32(wav,offset+4)));
                    string id=meta["id"],text=meta["text"];
                    if(id=="greeting")greeting=text;
                    string method="CachedReply";
                    if (lines.ContainsKey(id)) {
                        method="Cached"+lines[id];
                        // Aside, gesture and drop selectors take the Mandarin UI string in both languages.
                        if (locale=="ja-JP") {
                            foreach (string row in File.ReadAllLines(Path.Combine(root,@"conversation\companion_lines.tsv"))) {
                                var parts=row.Split('\t');
                                if (parts[1]==id) {text=parts[2];break;}
                            }
                        }
                    }
                    var clip=source.GetMethod(method,Static).Invoke(null,new object[]{text,locale});
                    if (clip==null || (int)source.GetProperty("Rate",Instance).GetValue(clip,null)!=48000 ||
                        ((byte[])source.GetProperty("Pcm",Instance).GetValue(clip,null)).Length!=offset-44)
                        throw new InvalidDataException("Not an approved recorded clip: "+id+" "+locale+" "+method);
                    fixedCount++;
                }
                string sample=locale=="ja-JP"?"朝の空は青いですね。":"早晨的天空真蓝啊。";
                var recorded=Result((Task)next.Invoke(owner,new object[]{greeting,locale,CancellationToken.None,false}));
                if(recorded==null || (int)source.GetProperty("Rate",Instance).GetValue(recorded,null)!=48000)
                    throw new InvalidDataException("Greeting via speech queue");
                foreach(bool dynamicLine in new[]{false,true})
                    RequireCanceled((Task)next.Invoke(owner,new object[]{dynamicLine?sample:greeting,locale,
                        new CancellationToken(true),dynamicLine}));
                var synth=(Task)next.Invoke(owner,new object[]{sample,locale,CancellationToken.None,true});
                if(!installed) {
                    try {Result(synth);}
                    catch(FileNotFoundException e) {
                        if(e.Message!="Install-Voice.cmd")throw;
                        Console.WriteLine("PASS "+locale+" missing optional voice, captions only");
                        continue;
                    }
                    throw new InvalidDataException("Unexpected speech without optional voice");
                }
                var voice=Result(synth);
                byte[] pcm=(byte[])source.GetProperty("Pcm",Instance).GetValue(voice,null);
                if ((int)source.GetProperty("Rate",Instance).GetValue(voice,null)!=48000 ||
                    pcm.Length<1600 || !Array.Exists(pcm,b=>b!=0))
                    throw new InvalidDataException("No 48 kHz role speech");
                Console.WriteLine("PASS role A "+locale+" dynamic PCM 48000 Hz "+pcm.Length+" bytes");
                dynamicCount++;
            }
            if(installed)using(var stop=new CancellationTokenSource()) {
                var running=pipe.GetField("running",Instance);
                var gate=pipe.GetField("gate",Instance).GetValue(owner);
                var active=(Task)next.Invoke(owner,new object[]{"这是一条需要中途取消的本机朗读测试。","zh-CN",stop.Token,true});
                if(!SpinWait.SpinUntil(()=>{lock(gate)return running.GetValue(owner)!=null;},5000))
                    throw new TimeoutException("No in-flight voice to interrupt");
                stop.Cancel();
                RequireCanceled(active);
                Console.WriteLine("PASS interrupted active role synthesis");
            }
        }
        if (fixedCount!=474 || dynamicCount!=(installed?2:0)) throw new InvalidDataException("Speech inventory");
        Console.WriteLine("PASS "+fixedCount+" recorded clips, "+dynamicCount+" dynamic role voices, cancellation, no playback");
        return 0;
    }
}
