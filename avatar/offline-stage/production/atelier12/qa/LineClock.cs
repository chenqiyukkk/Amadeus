using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Amadeus {
    // Link this small, offline fixture only with desktop/JapaneseSource.cs.
    // No audio device, driver, inference, personal profile or desktop is opened.
    internal static class Program {
        internal static string Root;
        static string Hash(byte[] data) {
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
        }
        static int Main(string[] args) {
            bool measure=args.Length==3 && args[2]=="--timing";
            if(args.Length!=2 && !measure)throw new Exception("expected the project root and a new test folder");
            Root=Path.GetFullPath(args[0]);
            var folder=Path.GetFullPath(args[1]);
            if(File.Exists(Path.Combine(folder,"timing.json")))throw new Exception("Use a new output folder");
            Directory.CreateDirectory(folder);
            var entries=new List<object>();
            int n=0,asides=0;
            foreach(string row in File.ReadAllLines(Path.Combine(Root,@"conversation\companion_lines.tsv"),Encoding.UTF8)) {
                if(String.IsNullOrWhiteSpace(row))continue;
                string[] cell=row.Split('\t');
                if(cell.Length!=4 || !System.Text.RegularExpressions.Regex.IsMatch(cell[1],@"^[a-z0-9._-]+$"))throw new InvalidDataException();
                var tag=cell[0];var key=cell[1];var zh=cell[2];var ja=cell[3];
                if(tag=="Aside")asides++;
                else if(tag!="Gesture" && tag!="Drop")throw new InvalidDataException(tag);
                foreach(var lang in new[]{"ja-JP","zh-CN"}) {
                    var line=tag=="Aside"?JapaneseSource.CachedAside(zh,lang):
                             tag=="Drop"?JapaneseSource.CachedDrop(zh,lang):JapaneseSource.CachedGesture(zh,lang);
                    if(line==null || line.Rate!=48000 || line.DurationMs<400)throw new Exception("Missing fixed clip "+key+" "+lang);
                    var p=line.Pcm;var levels=new List<int>();var visemes=new List<int>();double peak=0;
                    // The video and the audio share an integral 1,600 samples per frame.
                    for(int frame=0;frame*3200<p.Length;frame++) {
                        var position=frame*1000/30;
                        double open=line.Opening(position);
                        peak=Math.Max(peak,open);levels.Add((int)Math.Round(open*10000));
                        visemes.Add(open>.79?3:open>.45?2:open>.094?1:0);
                    }
                    if(line.Opening(0)!=0||line.Opening(line.DurationMs)!=0||peak<.15)throw new Exception("Opening "+key);
                    string target=key+"."+lang+".pcm";
                    entries.Add(new {tag,key,lang,zh,ja,sha256=Hash(p),samples=p.Length/2,ms=line.DurationMs,levels,visemes});
                    if(!measure)File.WriteAllBytes(Path.Combine(folder,target),p);
                    n++;
                }
            }
            if(asides!=128 || n!=430)throw new Exception("Missing dialogue");
            File.WriteAllText(Path.Combine(folder,"timing.json"),new JavaScriptSerializer{MaxJsonLength=10000000}.Serialize(entries),new UTF8Encoding(false));
            Console.WriteLine("PCM clocks {0}, including {1} scheduled lines per language. 48000 Hz, gate off at rest.",n,asides);
            return 0;
        }
    }
}
