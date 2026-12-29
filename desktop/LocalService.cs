using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Amadeus
{
    internal sealed class MemoryItem
    {
        public string kind { get; set; }
        public long id { get; set; }
        public string text { get; set; }
        public string label { get; set; }
        public override string ToString()
        {
            var sample = (text ?? "").Replace('\r',' ').Replace('\n',' ');
            return label + "   " + (sample.Length > 62 ? sample.Substring(0,62) + "…" : sample);
        }
    }

    internal sealed class MemorySource
    {
        public long id { get; set; }
        public string role { get; set; }
        public string text { get; set; }
        public string occurred_at { get; set; }
        public string linked_at { get; set; }
    }

    internal sealed class MemoryDetail
    {
        public long id { get; set; }
        public string text { get; set; }
        public string status { get; set; }
        public string origin { get; set; }
        public string confidence { get; set; }
        public string scope { get; set; }
        public string valid_from { get; set; }
        public string valid_until { get; set; }
        public string recorded_at { get; set; }
        public int evidence_count { get; set; }
        public long? supersedes_id { get; set; }
        public MemorySource[] sources { get; set; }
        internal bool Editable
        {
            get { return (origin == "user" || origin == "legacy") &&
                (status == "active" || status == "scheduled" || status == "expired" || status == "overridden"); }
        }
    }

    // Only the authenticated local pipe can enumerate or change a transcript.
    // Do not put saved messages or a provider credential into the HTTP client.
    internal sealed class ChatSnapshot
    {
        public sealed class Summary {
            public string id {get;set;}
            public string title {get;set;}
            public string updated_at {get;set;}
            public int count {get;set;}
        }
        public sealed class Pair {
            public string user {get;set;}
            public string assistant {get;set;}
            public string japanese {get;set;}
            public string source {get;set;}
            public string created_at {get;set;}
        }
        public string thread_id {get;set;}
        public bool temporary {get;set;}
        public bool stored {get;set;}
        public Summary[] threads {get;set;}
        public Pair[] turns {get;set;}
        internal bool Valid() {
            if(!LocalAiStatus.ValidId(thread_id) || (!stored && !temporary) ||
                threads==null || turns==null || threads.Length>64 || turns.Length>200)return false;
            var ids=new System.Collections.Generic.HashSet<string>();
            DateTimeOffset stamp;
            foreach(var item in threads)
                if(item==null || !LocalAiStatus.ValidId(item.id) || !ids.Add(item.id) ||
                    String.IsNullOrWhiteSpace(item.title) || item.title.Length>128 ||
                    item.count<0 || item.count>200 || !DateTimeOffset.TryParse(item.updated_at,out stamp))return false;
            foreach(var pair in turns)
                if(pair==null || String.IsNullOrEmpty(pair.user) || pair.user.Length>4000 ||
                    String.IsNullOrWhiteSpace(pair.assistant) || pair.assistant.Length>8192 ||
                    pair.japanese==null || pair.japanese.Length>480 ||
                    !(pair.source=="mock" || Conversation.IsModelSource(pair.source)) ||
                    !DateTimeOffset.TryParse(pair.created_at,out stamp))return false;
            return true;
        }
    }

    internal sealed class ServiceMessage
    {
        public ChatSnapshot chat {get;set;}
        public LocalAiStatus ai { get; set; }
        public bool ok { get; set; }
        public string error { get; set; }
        public int port { get; set; }
        public string token { get; set; }
        public string memory { get; set; }
        public MemoryItem[] items { get; set; }
        public string mode { get; set; }
        public bool more { get; set; }
        public long id { get; set; }
        public MemoryDetail detail { get; set; }
    }

    internal sealed class LocalService : IDisposable
    {
        readonly Process child;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 67108864, RecursionLimit = 10 };
        readonly SemaphoreSlim commands = new SemaphoreSlim(1, 1);
        bool disposed, initialized;
        readonly bool reviewOnly;
        readonly bool privateFixture;
        internal int Port { get; private set; }
        internal bool Memory { get; private set; }
        internal int Id { get { return child.Id; } }
        internal bool Running { get { return !disposed && !child.HasExited; } }
        internal bool CleanShutdown { get; private set; }
        string ticket;

        static string Interpreter(string project) {
            if(File.Exists(project))return project;
#if AMADEUS_PORTABLE
            throw new System.ComponentModel.Win32Exception(2);
#else
            if(Program.Native) {
                // Resolve only explicit local interpreter installations for the
                // credential-capable worker, never a binary from the launch cwd.
                foreach(string root in new[]{
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Python"),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)})
                    for(int minor=15;minor>=11;--minor) {
                        string candidate=Path.Combine(root,"Python3"+minor,"python.exe");
                        if(File.Exists(candidate))return candidate;
                    }
                foreach(string part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
                    string dir=part.Trim().Trim('"');
                    if(dir.Length<4 || dir[1]!=':' || dir[2]!='\\' || dir.Contains("..") ||
                        dir.IndexOf("WindowsApps",StringComparison.OrdinalIgnoreCase)>=0 ||
                        dir.IndexOf("python",StringComparison.OrdinalIgnoreCase)<0 ||
                        dir.IndexOfAny(Path.GetInvalidPathChars())>=0)continue;
                    string candidate=Path.Combine(dir,"python.exe");
                    if(File.Exists(candidate))return candidate;
                }
                throw new System.ComponentModel.Win32Exception(2);
            }
            return "python.exe";
#endif
        }

        internal LocalService(int port, string database, bool reviewOnly = false,bool privateFixture=false)
        {
            if(privateFixture && (!Program.Experience || !Program.NativeTest || port!=0 || reviewOnly ||
                database!=null || Program.SimulatedOnline))throw new InvalidOperationException();
            this.privateFixture=privateFixture;
            if (reviewOnly && (port != 0 || String.IsNullOrEmpty(database))) throw new ArgumentException();
            this.reviewOnly = reviewOnly;
            var script = Path.Combine(Program.Root, privateFixture?@"integration\verify-private-child.py":@"integration\service.py");
            string env = Path.Combine(Program.Root, @".venv\Scripts\python.exe");
            var info = new ProcessStartInfo {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Program.Root,
                FileName = Interpreter(env),
                Arguments = "-B -X utf8 -u \"" + script + "\" --port " + port +
                    (privateFixture || (Program.Native && !Program.NativeTest && !reviewOnly) ? " --private-ai" : "") +
                    (Program.Experience && Program.SimulatedOnline && !reviewOnly && database == null && port==0
                        ? " --simulate-online" : "") +
                    (reviewOnly ? " --review-only" : "") +
                    (database == null ? "" : " --memory-db \"" + database + "\""),
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables.Remove("OPENAI_API_KEY");
            info.EnvironmentVariables.Remove("PYTHONPATH");
            info.EnvironmentVariables.Remove("PYTHONHOME");
            child = new Process { StartInfo = info };
            try
            {
                child.Start();
                child.BeginErrorReadLine(); // Drain without logging environment, secrets or user data.
            }
            catch { child.Dispose(); throw; }
            Memory = database != null;
        }

        async Task<ServiceMessage> Receive()
        {
            var read = child.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(12000)) != read) throw new TimeoutException();
            var line = await read;
            if (line == null) throw new EndOfStreamException();
            var result = json.Deserialize<ServiceMessage>(line);
            if (result == null) throw new InvalidDataException();
            return result;
        }

        internal async Task<string> Ready()
        {
            var hello = await Receive();
            if (!hello.ok) return hello.error ?? "startup";
            if (hello.memory != (Memory ? "ready" : "off") || !Running) throw new InvalidDataException();
            if (reviewOnly)
            {
                if (hello.mode != "review" || hello.port != 0 || hello.token != null) throw new InvalidDataException();
            }
            else if (hello.port < 1 || hello.port > 65535 || String.IsNullOrEmpty(hello.token) || hello.token.Length != 64)
                throw new InvalidDataException();
            ticket = hello.token;
            Port = hello.port;
            initialized = true;
            return null;
        }

        internal Conversation Connect()
        {
            if (ticket == null || !Running) throw new InvalidOperationException();
            return new Conversation(null, Port, ticket);
        }

        internal Task<ServiceMessage> Review(string view, string query, int offset)
        {
            return Exchange(new { op = "review", view, query, offset });
        }

        internal Task<ServiceMessage> Chat(string op,string id=null)
        {
            if(!Program.Native || (Program.NativeTest && !privateFixture) || reviewOnly || ticket==null)
                throw new InvalidOperationException("Private child required");
            switch(op) {
                case "list": case "new": case "temporary": case "clear":
                    if(id!=null)throw new ArgumentException("Unexpected thread");
                    return Exchange(new {op="chat."+op,session=ticket});
                case "select": case "delete":
                    if(!LocalAiStatus.ValidId(id))throw new ArgumentException("Invalid thread");
                    return Exchange(new {op="chat."+op,session=ticket,thread_id=id});
                default:throw new ArgumentOutOfRangeException("op");
            }
        }

        internal Task<ServiceMessage> Command(string op, MemoryItem item = null, string text = null)
        {
            if (item == null) return Exchange(new { op });
            if (text != null) return Exchange(new { op, item.kind, item.id, text });
            return Exchange(new { op, item.kind, item.id });
        }

        internal Task<ServiceMessage> AI(string op,string model=null,string limit=null,string key=null,string approval=null,
            LocalAiStatus target=null,bool speech=false,string profileId=null) {
            if(!Program.Native || (Program.NativeTest && !privateFixture) || reviewOnly || ticket==null)
                throw new InvalidOperationException("Private child required");
            switch(op) {
                case "status":case "disable":case "delete":case "resume":case "cancel_test":
                    return Exchange(new{op="ai."+op,session=ticket});
                case "select":
                    if(!LocalAiStatus.ValidId(profileId))throw new ArgumentException("Invalid model profile");
                    return Exchange(new{op="ai.select",session=ticket,profile_id=profileId});
                case "save":
                    if(target!=null) {
                        // Only the editable fields go on the authenticated pipe. Never round-trip
                        // a status, its approval token or a previous provider's saved credential.
                        var request=new System.Collections.Generic.Dictionary<string,object> {
                            {"op","ai.save"},{"session",ticket},{"model",model},{"budget_usd",limit},
                            {"provider",target.provider},{"base_url",target.base_url},
                            {"input_usd_m",target.input_usd_m},{"output_usd_m",target.output_usd_m},
                            {"max_output_tokens",target.max_output_tokens}
                        };
                        if(!String.IsNullOrWhiteSpace(key))request.Add("api_key",key);
                        return Exchange(request);
                    }
                    if(String.IsNullOrWhiteSpace(key))return Exchange(new{op="ai.save",session=ticket,
                        model,budget_usd=limit,max_output_tokens=256});
                    return Exchange(new{op="ai.save",session=ticket,model,budget_usd=limit,max_output_tokens=256,api_key=key});
                case "test":case "enable":
                    if(Program.NativeTest || approval==null||approval.Length!=32)throw new InvalidOperationException();
                    if(op=="enable" && speech)
                        return Exchange(new{op="ai.enable",session=ticket,approval,credits_confirmed=true,approved=true,speech=true});
                    return Exchange(new{op="ai."+op,session=ticket,approval,credits_confirmed=true,approved=true});
                default: throw new ArgumentOutOfRangeException();
            }
        }

        async Task<ServiceMessage> Exchange(object request)
        {
            await commands.WaitAsync();
            try
            {
                if (!Running || !initialized) throw new InvalidOperationException();
                // Never encode corrections through the console's Windows code page.
                var bytes = Encoding.UTF8.GetBytes(json.Serialize(request) + "\n");
                var pipe = child.StandardInput.BaseStream;
                try {await pipe.WriteAsync(bytes, 0, bytes.Length);await pipe.FlushAsync();}
                finally {Array.Clear(bytes,0,bytes.Length);request=null;}
                return await Receive();
            }
            catch { Dispose(); throw; } // A lost reply must never be matched to a subsequent command.
            finally { commands.Release(); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ticket = null;
            try
            {
                // EOF is also delivered if the host terminates unexpectedly.
                try { child.StandardInput.Close(); } catch (IOException) { }
                if (!child.WaitForExit(4500))
                {
                    // This Process holds the original child handle. Never use a port, PID scan or name.
                    child.Kill();
                    child.WaitForExit(1500);
                }
                CleanShutdown = child.HasExited && child.ExitCode == 0;
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            finally { child.Dispose(); }
        }
    }
}
