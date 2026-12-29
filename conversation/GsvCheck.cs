// Compiled only by verify_gsv.ps1. Never opens an audio device or window.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
namespace Amadeus
{
    internal static class Program
    {
        internal static readonly string Root=Directory.GetCurrentDirectory();
        static void Require(bool condition) { if (!condition) throw new InvalidDataException(); }
        static int Main(string[] args)
        {
            try {
                Check(Array.IndexOf(args,"--model")>=0, Array.IndexOf(args,"--idle")>=0).GetAwaiter().GetResult();
                if(Array.IndexOf(args,"--installed")>=0)CheckInstalled();
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine("Failed: "+ex.GetBaseException().GetType().Name); return 1; }
        }

        // Keep the reflection check in the same .NET Framework runtime as
        // the host. PowerShell 7 runs on a different System.Web implementation.
        static void CheckInstalled()
        {
            var app=Assembly.Load(File.ReadAllBytes(Path.Combine(Root,@"desktop\bin\Amadeus.Desktop.exe")));
            const BindingFlags shared=BindingFlags.Static|BindingFlags.NonPublic;
            const BindingFlags instance=BindingFlags.Instance|BindingFlags.NonPublic;
            var warm=app.GetType("Amadeus.GsvPipe",true).GetMethod("Warm",instance);
            Require(warm!=null && warm.GetParameters().Length==2 &&
                warm.GetParameters()[0].ParameterType==typeof(bool) &&
                warm.GetParameters()[1].ParameterType==typeof(bool) &&
                warm.GetParameters()[1].IsOptional && (bool)warm.GetParameters()[1].DefaultValue==false);
            var lookup=app.GetType("Amadeus.JapaneseSource",true).GetMethod("CachedReply",shared);
            Require(lookup!=null && lookup.Invoke(null,new object[]{
                "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？","ja-JP"})!=null);
            Require(lookup.Invoke(null,new object[]{"知らない返事。","ja-JP"})==null);
            Require(app.GetType("Amadeus.ControlWindow",true).GetMethod("BeginGsv",instance)!=null);
            app.GetType("Amadeus.JapaneseSource",true).GetMethod("Verify",shared)
                .Invoke(null,new object[]{new Action<string>(Console.WriteLine)});
            var device=app.GetType("Amadeus.LocalJapaneseAudio",true).GetMethod("VerifySilent",shared);
            ((Task)device.Invoke(null,null)).GetAwaiter().GetResult();
            var plan=app.GetType("Amadeus.SpeechPart",true).GetMethod("Build",shared);
            string zh="你好今天好吗。", ja="こんにちはね。";
            Require(((Array)plan.Invoke(null,new object[]{zh+zh,ja+ja,"ja-JP",false})).Length==2);
            Console.WriteLine("PASS installed desktop assembly, simulated output and bilingual split");
        }

        static async Task Check(bool model,bool checkIdle)
        {
            JapaneseSource.Verify(Console.WriteLine);
            await LocalJapaneseAudio.VerifySilent();
            var zh="先休息一会儿吧。实验明天再继续就好。";
            var ja="少し休みましょう。実験は明日また続ければいいわ。";
            var pair=SpeechPart.Build(zh,ja,"zh-CN",false);
            Require(pair.Length==2 && pair[0].Zh+pair[1].Zh==zh && pair[0].Ja+pair[1].Ja==ja);
            Require(SpeechPart.Build(zh,ja,"ja-JP",true).Length==1);
            var unequal=SpeechPart.Build(zh,"休みましょう。","zh-CN",false);
            Require(unequal.Length==2 && unequal[0].Zh==zh && unequal[1].Ja=="休みましょう。");
            var release=new TaskCompletionSource<bool>();
            int submitted=0,rendered=0;
            using(var token=new CancellationTokenSource())
            {
                var test=GsvSequence.Run<int>(pair,
                    s=>Task.FromResult(++rendered),
                    (clip,part,i)=>{submitted++;return Task.FromResult<Task>(release.Task);},
                    Task.FromResult(0),token.Token);
                Require(rendered==2 && submitted==1 && !test.IsCompleted);
                token.Cancel();
                release.SetResult(true);
                try {await test;throw new InvalidDataException();}
                catch(OperationCanceledException) {Require(submitted==1);}
            }
            Console.WriteLine("PASS prefetch, pairing, interruption, no devices");
            using(var pipe=new GsvPipe())
            {
                var timer=Stopwatch.StartNew();
                var none=CancellationToken.None;
                foreach(string locale in new[]{"zh-CN","ja-JP"})
                {
                    foreach(string aside in new[]{"嗨，我在这儿。","我有一个假设。先听我说完，再反驳也不迟。",
                        "嗯，推理到这里还说得通。然后呢？","早。今天打算从哪个问题开始？",
                        "我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？",
                        "晚安。剩下的实验明天再做，别熬夜。","先别急着下结论。实验条件和上次一样吗？",
                        "已经中午了？等我把这一行写完就一起去。","先休息一下。实验可以重来，睡眠可不能一直欠着。"}) {
                        var cached=JapaneseSource.CachedAside(aside,locale);
                        Require(cached!=null && cached.Rate==48000 && cached.DurationMs>400 &&
                            cached.DurationMs<=Math.Max(3500,aside.Length*300+500));
                    }
                    Require(JapaneseSource.CachedAside("没有缓存的短句",locale)==null);
                    Console.WriteLine("PASS 9 idle phrases + cache miss {0}, silent",locale);
                    string line=locale=="ja-JP" ? "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？" : "你好，我是牧濑红莉栖。今天又冒出什么新假设了？";
                    timer.Restart();
                    var a=await pipe.Next(line,locale,none);
                    Require(a.Rate==48000 && a.DurationMs>400);
                    Console.WriteLine("cache {0} first buffer {1} ms, duration {2} ms",locale,timer.ElapsedMilliseconds,a.DurationMs);
                }
                if (!model) return;
                // Upgrade an existing cache-only reader, just like enabling a
                // dynamic model after an offline greeting.
                pipe.Warm(true);
                timer.Restart();
                var launch=await pipe.Next("那就回头见。","zh-CN",none);
                Console.WriteLine("cache during warm-up {0} ms",timer.ElapsedMilliseconds);
                using(var skip=new CancellationTokenSource()) {
                    var first=pipe.Next("此句不应送给仍在加载的模型。","zh-CN",skip.Token,true);
                    await Task.Delay(1450);
                    if(pipe.WaitingForModel) {
                        var elapsed=Stopwatch.StartNew();
                        skip.Cancel();
                        try {await first;throw new InvalidDataException();}
                        catch(OperationCanceledException) {
                            Console.WriteLine("PASS skip cold request in {0} ms",elapsed.ElapsedMilliseconds);
                        }
                        var cached=await pipe.Next("那就回头见。","zh-CN",none);
                        Require(cached.DurationMs==launch.DurationMs);
                    } else await first;
                }
                var cold=await pipe.Next("今天也一起做实验吧。","zh-CN",none,true);
                Console.WriteLine("cold to first dynamic buffer {0} ms",timer.ElapsedMilliseconds);
                Require(cold.DurationMs>400);
                foreach(var locale in new[]{"zh-CN","ja-JP"})
                {
                    var parts=SpeechPart.Build(zh,ja,locale,false);
                    int played=0;
                    timer.Restart();
                    await GsvSequence.Run<JapaneseSource>(parts,async line=>{
                        var clip=await pipe.Next(line,locale,none,true);
                        Console.WriteLine("{0} ready {1} ms",locale,timer.ElapsedMilliseconds);
                        return clip;
                    },(clip,part,index)=>{
                        Require(played++==index && clip.Rate==48000 && clip.DurationMs>300);
                        Console.WriteLine("{0} submit #{1} at {2} ms, duration {3} ms",locale,index+1,timer.ElapsedMilliseconds,clip.DurationMs);
                        return Task.FromResult(Task.Delay(clip.DurationMs));
                    },Task.FromResult(0),none);
                    Require(played==2);
                }
                if(checkIdle) {
                    var idle=typeof(GsvPipe).GetField("idle",System.Reflection.BindingFlags.Instance|
                        System.Reflection.BindingFlags.NonPublic);
                    var previous=idle.GetValue(pipe);
                    Require(previous!=null);
                    await Task.Delay(50000);
                    timer.Restart();
                    var resumed=await pipe.Next("过了一会儿，我们再试试。","zh-CN",none,true);
                    Require(ReferenceEquals(previous,idle.GetValue(pipe)) && resumed.DurationMs>400);
                    Console.WriteLine("PASS same worker after 50s idle, new buffer {0} ms",timer.ElapsedMilliseconds);
                }
                using(var cancel=new CancellationTokenSource())
                {
                    var old=pipe.Next("这句话应该在合成过程中被打断。","zh-CN",cancel.Token);
                    await Task.Delay(80);
                    timer.Restart();
                    cancel.Cancel();
                    try {await old;throw new InvalidDataException();}
                    catch(OperationCanceledException) {Console.WriteLine("cancel {0} ms",timer.ElapsedMilliseconds);}
                }
                var restarted=await pipe.Next("那就回头见。","zh-CN",none);
                Require(restarted.DurationMs==launch.DurationMs);
                Console.WriteLine("PASS real cancellation and cache restart");
            }
        }
    }
}
