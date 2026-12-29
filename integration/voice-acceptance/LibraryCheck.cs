using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
namespace Amadeus {
 static class Program {
    internal static string Root;
    static int Main(string[] args) {
        Root=args[0];
        var type=typeof(JapaneseSource);
        var misses=new List<string>();
        int tested=0,active=0;
        foreach(var row in File.ReadAllLines(args[1]).Where(t=>t.StartsWith("Gesture\t"))){
            var pair=row.Split('\t');
            if(pair.Length!=3 || JapaneseSource.GestureCaption(pair[1])!=pair[2])
                throw new Exception("caption does not match the fixed recording");
        }
        if(JapaneseSource.GestureCaption(null)!=null ||
           JapaneseSource.GestureCaption("我的文件.txt")!=null)
            throw new Exception("unknown caption was accepted");
        foreach(var set in new[]{"Aside","Drop","Gesture"}){
            var fetch=type.GetMethod("Cached"+set,BindingFlags.NonPublic|BindingFlags.Static);
            var lines=File.ReadAllLines(args[1]).Where(t=>t.StartsWith(set+"\t")).Select(t=>t.Split('\t')[1]).Distinct().ToArray();
            if(lines.Length<(set=="Aside"?128:set=="Drop"?15:75))throw new Exception("missing test cases");
            foreach(var locale in new[]{"zh-CN","ja-JP"}){
                int found=0;
                foreach(var caption in lines){
                    ++tested;
                    var audio=fetch==null?null:fetch.Invoke(null,new object[]{caption,locale}) as JapaneseSource;
                    if(audio==null){misses.Add(set+":"+caption);continue;}
                    bool opened=false;
                    for(int i=20;i<audio.DurationMs;i+=20)if(audio.Opening(i)>.05){opened=true;break;}
                    if(!opened || audio.Rate!=48000 || audio.DurationMs<400 || audio.DurationMs>15000 ||
                            audio.Opening(audio.DurationMs)!=0)throw new Exception("invalid clip "+caption);
                    active++;found++;
                }
                Console.WriteLine("{0} {1}: {2}/{3}",set,locale,found,lines.Length);
                if(fetch!=null)foreach(var invalid in new[]{"我的文件.txt","",lines[0]+" ","未收录的话"})
                    if(fetch.Invoke(null,new object[]{invalid,locale})!=null)throw new Exception("unexpected playback");
                if(fetch!=null && fetch.Invoke(null,new object[]{lines[0],"en-US"})!=null)throw new Exception("wrong language");
            }
        }
        Console.WriteLine("48k mono lookups with active lip frames: "+active+"/"+tested+
            " (three shared phrases per language)");
        if(misses.Count>0)Console.WriteLine("First missing: "+misses[0]);
        return misses.Count>0?1:0;
    }
 }
}
