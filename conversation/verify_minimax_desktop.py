"""Offline .NET client test for approved MiniMax turns and numbered PCM playback."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
HARNESS = r"""
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Amadeus {
    static class Program {
        internal static readonly bool Native=true, NativeTest=false, Experience=false, SimulatedOnline=false;
        const string SessionToken="synthetic-local-ticket";
        const string Zh="下雨了。带把伞吧。", Ja="雨だよ。傘を持って行って。";
        static readonly string[] Lines={"下雨了。","带把伞吧。"};
        static readonly CancellationToken None=CancellationToken.None;

        static void Check(bool ok, string name) {
            if(!ok)throw new Exception(name);
        }
        static async Task Reject<T>(Func<Task> f, string name) where T:Exception {
            try {await f();}
            catch(T){return;}
            throw new Exception("Accepted "+name);
        }

        // No HttpClientHandler, socket, user settings, model key, player or native desktop.
        sealed class Fake : HttpMessageHandler {
            readonly JavaScriptSerializer codec=new JavaScriptSerializer();
            internal readonly string Turn=Guid.NewGuid().ToString("N");
            internal readonly Dictionary<string,object> Data;
            internal readonly List<string> Requested=new List<string>();
            internal int Cancelled, Status=200, Bytes=16;
            internal string Media="application/octet-stream", Fault;
            internal Func<Task> DuringAudio;
            string session;

            internal Fake() {
                Data=new Dictionary<string,object> {
                    {"source","minimax"},{"route","cloud"},{"turn_id",Turn},{"state","speaking"},
                    {"action","nod"},{"language","zh"},{"emotion","neutral"},{"proposal",null},
                    {"speech_language","zh-CN"},{"subtitle_position","bottom"},{"playback_allowed",true},
                    {"text",Zh},{"speech_zh",Zh},{"speech_ja",Ja},{"speech_parts",Lines},
                    {"subtitles",new {zh=Zh,ja=Ja}}
                };
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
                const string Root="http://127.0.0.1:18765/v1/";
                string url=req.RequestUri.AbsoluteUri;
                Check(req.Method==HttpMethod.Post && url.StartsWith(Root,StringComparison.Ordinal),"destination");
                Check(req.Headers.Authorization==null && req.Headers.Count()==1 &&
                    req.Headers.GetValues("X-Amadeus-Session").Single()==SessionToken,"credential scope");
                Check(req.Content.Headers.ContentType.MediaType=="application/json","request media");
                var raw=await req.Content.ReadAsStringAsync();
                var body=codec.Deserialize<Dictionary<string,object>>(raw);
                Check(!raw.Contains(SessionToken) && !raw.Contains("api_key"),"ticket in payload");
                if(url==Root+"turn") {
                    session=(string)body["session_id"];
                    Check(session.StartsWith("desktop-") && (string)body["text"]=="xx" &&
                          body.Count==5 && body.ContainsKey("expires_at_ms") && body.ContainsKey("request_id") &&
                          body.ContainsKey("speech_language"),"turn payload");
                    return new HttpResponseMessage(HttpStatusCode.OK) {
                        Content=new StringContent(codec.Serialize(Data), Encoding.UTF8, "application/json")
                    };
                }
                // Only identifiers and an optional index may leave the desktop to redeem a part.
                Check((string)body["session_id"]==session && (string)body["turn_id"]==Turn &&
                      !raw.Contains(Zh) && !raw.Contains(Ja) && !raw.Contains("xx"),"reply binding");
                if(url==Root+"cancel") {
                    Check(body.Count==2,"cancel fields");
                    Cancelled++;
                    return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{}")};
                }
                Check(url==Root+"reply-audio" && body.Count==3 && body["part"] is string,"audio fields");
                Requested.Add((string)body["part"]);
                if(DuringAudio!=null)await DuringAudio();
                var data=new byte[Bytes];
                if(data.Length>0)data[0]=(byte)Requested.Count;
                var response=new HttpResponseMessage((HttpStatusCode)Status){Content=new ByteArrayContent(data)};
                response.Content.Headers.ContentType=new MediaTypeHeaderValue(Media);
                response.Content.Headers.ContentLength=Bytes;
                if(Fault!=null)response.Headers.Add("X-Amadeus-Speech-Error",Fault);
                return response;
            }
        }

        static Conversation New(Fake f) {
            return new Conversation(f,ticket:SessionToken) {
                CloudApproved=true, ApprovedProvider="minimax", SpeechApproved=true
            };
        }

        static async Task Playback() {
            var f=new Fake();
            using(var c=New(f)) {
                var s=await c.SendAsync("xx",None,"zh-CN");
                Check(c.LastSource=="minimax" && c.LastRoute=="cloud" && c.TurnId==f.Turn &&
                      s.text==Zh && s.Japanese==Ja && s.action=="nod" && c.SpeechJa==Ja &&
                      c.SpeechZh==Zh && c.SpeechParts.SequenceEqual(Lines),"turn decoding");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio("stale",0,None),"stale turn");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,-1,None),"negative part");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,1,None),"out of order");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,Lines.Length,None),"past end");
                Check(f.Requested.Count==0,"invalid part dispatched");
                var parts=SpeechPart.Mandarin(c.SpeechParts,c.SpeechZh,c.SpeechJa);
                int next=0, played=0;
                var firstDone=new TaskCompletionSource<bool>();
                var prefetched=new TaskCompletionSource<bool>();
                var run=GsvSequence.Run<byte[]>(parts,async line=>{
                        int index=next++;
                        var bytes=await c.ReplyAudio(f.Turn,index,None);
                        if(index==1)prefetched.SetResult(true);
                        return bytes;
                    },
                    (pcm,part,i)=>{
                        Check(i==played++ && pcm.Length==16 && pcm[0]==i+1 &&
                              part.Line==Lines[i] && part.Zh==Lines[i],"caption + PCM mismatch");
                        Task done=i==0 ? firstDone.Task : Task.FromResult(true);
                        return Task.FromResult(done);
                    }, Task.FromResult(true),None);
                // HttpClient can dispatch even a synthetic response asynchronously.
                // Observe the prefetch rather than relying on synchronous execution.
                if(await Task.WhenAny(run,prefetched.Task)==run)await run;
                Check(played==1 && !run.IsCompleted,"caption advanced before first audio finished");
                firstDone.SetResult(true);
                await run;
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,1,None),"successful replay");
                Check(played==2 && f.Requested.SequenceEqual(new[]{"0","1"}),"wrong redemption order");
            }
        }

        static async Task InvalidParts() {
            foreach(object invalid in new object[]{null, Zh, new string[0], new[]{" ",Zh},
                       new object[]{null,Zh}, new object[]{1,Zh}, new[]{Lines[1],Lines[0]},
                       new[]{Lines[0]}, new[]{Zh,"额外内容"}}) {
                var f=new Fake();
                f.Data["speech_parts"]=invalid;
                using(var c=New(f)) {
                    Check((await c.SendAsync("xx",None,"zh-CN")).text==Zh && c.SpeechParts==null,
                          "invalid parts lost captions or enabled speech");
                    await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"invalid parts");
                    Check(f.Requested.Count==0,"malformed part dispatched");
                }
            }
            var many=Enumerable.Repeat("你",33).ToArray();
            Check(Conversation.ValidatedParts(many,String.Concat(many))==null,"part count");
            var longer=Enumerable.Repeat(new string('你',27),9).ToArray();
            Check(Conversation.ValidatedParts(longer,String.Concat(longer))==null,"total chars");
            string emoji=Char.ConvertFromUtf32(0x1F340);
            string valid=String.Concat(Enumerable.Repeat(emoji,28));
            Check(Conversation.ValidatedParts(new[]{valid},valid)!=null,"Unicode scalar length");
            foreach(string invalid in new[]{valid+"字",new string('字',29),"你\n好","<说>","你\u200b好","你\ud800"})
                Check(Conversation.ValidatedParts(new[]{invalid},invalid)==null,"unsafe narration");
        }

        static async Task Denied() {
            var f=new Fake();
            using(var c=New(f)) {
                c.CloudApproved=false;
                await Reject<InvalidDataException>(()=>c.SendAsync("xx",None,"zh-CN"),"unapproved source");
                c.CloudApproved=true;c.SpeechApproved=false;
                await c.SendAsync("xx",None,"zh-CN");
                Check(c.SpeechParts==null,"speech active without consent");
                c.SpeechApproved=true;
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"retroactive consent");
                await c.SendAsync("xx",None,"zh-CN");
                c.SpeechApproved=false;
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"withdrawn consent");
                c.SpeechApproved=true;c.CloudApproved=false;
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"disabled cloud");
                c.CloudApproved=true;c.ApprovedProvider="openai";
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"changed provider");
                c.ApprovedProvider="minimax";
                f.Data["playback_allowed"]=false;
                await c.SendAsync("xx",None,"zh-CN");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"playback prohibited");
                Check(f.Requested.Count==0,"unauthorized part dispatched");
            }
        }

        static async Task InvalidAudio() {
            foreach(var f in new[]{new Fake{Bytes=0},new Fake{Bytes=1},new Fake{Bytes=720002},
                    new Fake{Media="audio/mpeg"},new Fake{Status=502,Fault="authentication"},
                    new Fake{Status=402,Fault="budget"},new Fake{Status=409,Fault="untrusted-value"}}) {
                using(var c=New(f)) {
                    await c.SendAsync("xx",None,"zh-CN");
                    await Reject<InvalidDataException>(()=>c.ReplyAudio(f.Turn,0,None),"bad audio");
                    await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"retry after failure");
                    Check(f.Requested.Count==1 && c.SpeechFault==(f.Fault=="untrusted-value"?null:f.Fault),
                          "error code or hidden retry");
                }
            }
        }

        static async Task Cancel() {
            var f=new Fake();
            using(var c=New(f)) {
                await c.SendAsync("xx",None,"zh-CN");
                await c.CancelReplyAudio("stale");
                Check(f.Cancelled==0 && c.SpeechParts!=null,"stale cancellation");
                await c.CancelReplyAudio(f.Turn);
                await c.CancelReplyAudio(f.Turn);
                Check(f.Cancelled==1 && c.SpeechParts==null,"cancel not idempotent");
                await Reject<InvalidOperationException>(()=>c.ReplyAudio(f.Turn,0,None),"cancelled part");
                Check(f.Requested.Count==0,"cancelled part dispatched");
            }
            f=new Fake();
            using(var c=New(f))
            using(var cancel=new CancellationTokenSource()) {
                await c.SendAsync("xx",None,"zh-CN");
                cancel.Cancel();
                await Reject<OperationCanceledException>(()=>c.ReplyAudio(f.Turn,0,cancel.Token),"cancelled token");
                Check(f.Requested.Count==0,"cancelled token dispatched");
            }
        }

        static async Task LateAudio(string reason) {
            var f=new Fake();
            using(var c=New(f)) {
                await c.SendAsync("xx",None,"zh-CN");
                f.DuringAudio=async ()=>{
                    if(reason=="cancel")await c.CancelReplyAudio(f.Turn);
                    if(reason=="permission")c.SpeechApproved=false;
                    if(reason=="provider")c.ApprovedProvider="openai";
                };
                await Reject<OperationCanceledException>(()=>c.ReplyAudio(f.Turn,0,None),"late "+reason);
            }
        }

        static async Task WrongLocale() {
            var f=new Fake();
            using(var c=New(f)) {
                await Reject<InvalidDataException>(()=>c.SendAsync("xx",None,"ja-JP"),"wrong language");
                Check(c.SpeechParts==null,"rejected locale retained redeemable parts");
            }
        }

        static int Main() {
            int failures=0;
            foreach(var test in new Func<Task>[]{Playback,InvalidParts,Denied,InvalidAudio,Cancel,WrongLocale,
                     ()=>LateAudio("cancel"),()=>LateAudio("permission"),()=>LateAudio("provider")}) {
                try {test().GetAwaiter().GetResult();}
                catch(Exception e) {
                    failures++;
                    Console.Error.WriteLine(test.Method.Name+" "+e.GetType().Name+" "+e.Message);
                }
            }
            return failures;
        }
    }
}
"""


@unittest.skipUnless(os.name == "nt", "Windows .NET Framework")
class MiniMaxDesktop(unittest.TestCase):
    def test_offline_conversation_and_audio(self):
        with tempfile.TemporaryDirectory() as tmp:
            work = Path(tmp)
            (work / "Harness.cs").write_text(HARNESS, encoding="utf-8-sig")
            compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
            env = {k: os.environ[k] for k in ("SYSTEMROOT", "WINDIR", "SYSTEMDRIVE", "PATH") if k in os.environ}
            env.update(TEMP=tmp, TMP=tmp)
            options = dict(cwd=work, env=env, capture_output=True, stdin=subprocess.DEVNULL,
                           timeout=45, creationflags=subprocess.CREATE_NO_WINDOW)
            compile_run = subprocess.run([
                compiler, "/nologo", "/platform:x64", "/codepage:65001", "/langversion:5",
                "/r:System.Net.Http.dll", "/r:System.Web.Extensions.dll", "/out:Harness.exe",
                "Harness.cs", ROOT / "desktop/Conversation.cs", ROOT / "desktop/GsvSequence.cs",
            ], **options)
            self.assertEqual(compile_run.returncode, 0, compile_run.stdout.decode(errors="replace")[-1200:])
            run = subprocess.run([work / "Harness.exe"], **options)
            self.assertEqual(run.returncode, 0, run.stderr.decode(errors="replace")[-1200:])


if __name__ == "__main__":
    unittest.main()
