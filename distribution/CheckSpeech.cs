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
    static int Main() {
        try {return Run();} catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
    static int Run() {
        string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\.."));
        var host=Assembly.LoadFrom(Path.Combine(root,@"desktop\bin\Amadeus.Desktop.exe"));
        var source=host.GetType("Amadeus.JapaneseSource",true);
        var pipe=host.GetType("Amadeus.GsvPipe",true);
        var lines=new Dictionary<string,string>();
        foreach (string row in File.ReadAllLines(Path.Combine(root,@"conversation\companion_lines.tsv"))) {
            var parts=row.Split('\t');
            lines[parts[1]]=parts[0];
        }
        int fixedCount=0, systemCount=0;
        var json=new JavaScriptSerializer();
        using (var owner=(IDisposable)Activator.CreateInstance(pipe,true)) {
            foreach (var locale in new[]{"ja-JP","zh-CN"}) {
                foreach (string path in Directory.GetFiles(Path.Combine(root,@"conversation\.voice_cache\gsv-v5turbo-v1"),"*."+locale+".wav")) {
                    byte[] wav=File.ReadAllBytes(path);
                    int offset=44+BitConverter.ToInt32(wav,40);
                    var meta=json.Deserialize<Dictionary<string,string>>(
                        System.Text.Encoding.UTF8.GetString(wav,offset+8,BitConverter.ToInt32(wav,offset+4)));
                    string id=meta["id"],text=meta["text"];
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
                        ((byte[])source.GetProperty("Pcm",Instance).GetValue(clip,null)).Length!=offset-44 ||
                        (bool)source.GetProperty("SystemVoice",Instance).GetValue(clip,null))
                        throw new InvalidDataException("Not an approved recorded clip: "+id+" "+locale+" "+method);
                    fixedCount++;
                }
                string sample=locale=="ja-JP"?"朝の空は青いですね。":"早晨的天空真蓝啊。";
                var next=pipe.GetMethod("Next",Instance);
                var synth=(Task)next.Invoke(owner,new object[]{sample,locale,CancellationToken.None,true});
                try {
                    synth.GetAwaiter().GetResult();
                } catch(InvalidOperationException e) {
                    if (e.Message!="No matching Windows voice") throw;
                    Console.WriteLine("No installed matching voice for "+locale+" (captions only for dynamic text)");
                    continue;
                }
                var voice=synth.GetType().GetProperty("Result").GetValue(synth,null);
                if (!(bool)source.GetProperty("SystemVoice",Instance).GetValue(voice,null) ||
                    ((byte[])source.GetProperty("Pcm",Instance).GetValue(voice,null)).Length<1600)
                    throw new InvalidDataException("Windows voice");
                Console.WriteLine("PASS Windows "+locale+" dynamic PCM "+source.GetProperty("Rate",Instance).GetValue(voice,null)+" Hz");
                systemCount++;
            }
        }
        if (fixedCount!=474) throw new InvalidDataException("Expected 474 clips");
        Console.WriteLine("PASS "+fixedCount+" recorded clips via host selectors, "+systemCount+" system voices, no playback");
        return 0;
    }
}
