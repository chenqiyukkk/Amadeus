using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    // A single owner writes a line and reads its complete reply. Reset invalidates
    // queued calls too, so a previous turn can never start a new worker later.
    internal sealed class GsvPipe : IDisposable
    {
#if AMADEUS_PORTABLE
        // CPU inference may need longer per segment. Skip and mute stay active.
        const int StartupMs = 240000, ResponseMs = 120000;
#else
        const int StartupMs = 240000, ResponseMs = 45000;
#endif
        readonly int idleMs, standbyMs;
        internal GsvPipe(int idleMs=300000,int standbyMs=2700000)
        {
            this.idleMs=idleMs;
            this.standbyMs=standbyMs;
        }
        readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
        readonly object gate = new object();
        int generation;
        bool disposed, warming;
        volatile bool waitingForModel;
        internal bool WaitingForModel { get { return waitingForModel; } }
        const string Loading="加载中", ReadyLabel="模型就绪", NotReady="按需加载", Failed="模型不可用";
        volatile string modelLabel=NotReady;
        int nextProbe;
        // The worker's first @warm response often precedes GPU initialization.
        // On demand, ask that same child for its current state. Never launch a
        // worker, wait for speech or block the tray UI just to display a label.
        internal string ModelLabel {
            get {
#if AMADEUS_PORTABLE
                if(!PortableSpeech.Installed)return PortableSpeech.Installing?"安装中":"仅固定台词";
#endif
                if(modelLabel==Loading)TryProbe();
                return modelLabel;
            }
        }
        void TryProbe()
        {
            if(!Monitor.TryEnter(gate))return;
            int version;
            try {
                int now=Environment.TickCount;
                if(disposed || warming || idle==null || !idle.ModelRequested || idle.Ready || idle.Parked ||
                    (nextProbe!=0 && unchecked(now-nextProbe)<0) || !serial.Wait(0))return;
                nextProbe=unchecked(now+650);
                version=generation;
            } finally {Monitor.Exit(gate);}
            Task.Run(()=>{
                try {Run(version,null,CancellationToken.None,true,true);}
                catch(Exception){} // A subsequent dynamic line can retry from cold.
                finally {serial.Release();}
            });
        }
        Worker idle;
        Timer expiry;
        CancellationTokenSource running;

        internal void Warm(bool preloadModel,bool chinese=false)
        {
            int version;
#if AMADEUS_PORTABLE
            if(!PortableSpeech.Installed)return;
#endif
            Task turn;
            lock (gate)
            {
                if (disposed || warming)return;
                if (idle!=null && (!preloadModel || (idle.Requested(chinese) && idle.CanReuse))) {
                    // The first readiness word acknowledges *loading*. A later
                    // editor or typing event should observe a failed pre-load
                    // even if the tray menu was never opened. A status probe
                    // never sends text, starts speech or retries in a loop.
                    if(preloadModel && !idle.Ready)TryProbe();
                    return;
                }
                version = generation;
                warming = true;
                if(preloadModel && modelLabel!=ReadyLabel)modelLabel=Loading;
                // A reset may still be draining the previous request. Reserve
                // the next slot without blocking the caller or losing this warm-up.
                turn = serial.WaitAsync();
            }
            Task.Run(async () => {
                await turn.ConfigureAwait(false);
                try
                {
                    lock (gate)
                        if (version != generation || (idle!=null && (!preloadModel || (idle.Requested(chinese) && idle.CanReuse)))) return;
                    Run(version, null, CancellationToken.None, preloadModel,false,chinese);
                }
                catch (Exception) { } // Optional warm-up. Next can retry from cold.
                finally
                {
                    lock (gate)
                        if (version == generation) warming = false;
                    serial.Release();
                }
            });
        }

        internal async Task<JapaneseSource> Next(string line, string locale, CancellationToken token, bool dynamicLine=false)
        {
            token.ThrowIfCancellationRequested();
            int version;
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("GsvPipe");
                version = generation;
            }
            byte[] request = JapaneseSource.Request(line, locale);
            if(!dynamicLine) {
                var fixedAudio=await Task.Run(()=>JapaneseSource.CachedReply(line,locale),token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                lock(gate) {
                    if(disposed || generation!=version)throw new OperationCanceledException();
                    if(fixedAudio!=null)return fixedAudio;
                }
#if AMADEUS_PORTABLE
                // A missing/corrupt recording must not launch the optional worker.
                throw new InvalidDataException("Missing fixed recording.");
#endif
            }
#if AMADEUS_PORTABLE
            PortableSpeech.RequireInstalled();
#endif
            await serial.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => {
                    JapaneseSource raw;
                    try { raw=Run(version, request, token, dynamicLine,false,locale=="zh-CN"); }
                    catch (FailedPreload) {
                        // The old child explicitly failed before receiving any
                        // text. It has now been disposed. Retry once under the
                        // same serial lease, generation and cancellation checks.
                        raw=Run(version, request, token, dynamicLine,false,locale=="zh-CN");
                    }
                    token.ThrowIfCancellationRequested();
                    return raw.AtAuditionLevel(locale);
                }, token).ConfigureAwait(false);
            }
            finally { serial.Release(); }
        }

        JapaneseSource Run(int version, byte[] request, CancellationToken token, bool preloadModel=false,bool probeOnly=false,bool chinese=false)
        {
            using (var deadline = new CancellationTokenSource())
            {
                Worker worker;
                lock (gate)
                {
                    if (version != generation) throw new OperationCanceledException();
                    token.ThrowIfCancellationRequested();
                    if(probeOnly && (idle==null || !idle.ModelRequested || idle.Ready))return null;
                    worker = TakeIdle();
                    running = deadline;
                }
                try
                {
                    if (worker != null && !worker.CanReuse)
                    {
                        worker.Dispose();
                        worker = null;
                    }
                    if(probeOnly && worker==null)throw new IOException("Local voice worker exited.");
                    if (worker == null) worker = new Worker();
                    deadline.CancelAfter(probeOnly ? 5000 : worker.Ready ? ResponseMs : StartupMs);
                    JapaneseSource result = null;
                    // Closing the job kills all writers, unblocking synchronous
                    // pipe reads. Only this background owner disposes the streams.
                    using (deadline.Token.Register(worker.Job.Dispose))
#if AMADEUS_PORTABLE
                    // A CPU child can block on its first status word, before
                    // the polling loop can observe a skipped or replaced turn.
                    using (token.Register(deadline.Cancel))
#endif
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        worker.Start(preloadModel);
                        deadline.Token.ThrowIfCancellationRequested();
                        if(preloadModel && (!worker.Ready || !worker.Requested(chinese)))
                        {
                            // Ask only about readiness during startup. No user text
                            // enters the pipe until the model can accept this turn.
                            lock(gate)if(version==generation)modelLabel=Loading;
                            waitingForModel=request!=null;
                            bool reusedPreload=request!=null && worker.ModelRequested;
                            while(!worker.PollModel(reusedPreload,chinese)) {
                                if(request==null || token.WaitHandle.WaitOne(90))break;
                                deadline.Token.ThrowIfCancellationRequested();
                            }
                            waitingForModel=false;
                        }
                        if(request!=null && !token.IsCancellationRequested)
                        {
                            if(worker.Ready)deadline.CancelAfter(ResponseMs);
#if !AMADEUS_PORTABLE
                            // GPU mode keeps a cancelled preload for the next turn.
                            using(token.Register(deadline.Cancel))
#endif
                            {
                                deadline.Token.ThrowIfCancellationRequested();
                                result=worker.Exchange(request);
                            }
                        }
                    }
                    lock (gate)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        if(worker.ModelRequested)modelLabel=worker.Parked?"待机":worker.Ready?ReadyLabel:Loading;
                        KeepIdle(worker);
                        worker = null;
                        running = null;
                    }
                    return result;
                }
                catch (Exception)
                {
                    lock(gate)if(version==generation)modelLabel=token.IsCancellationRequested?NotReady:Failed;
                    token.ThrowIfCancellationRequested();
                    lock (gate)
                        if (version != generation) throw new OperationCanceledException();
                    if (deadline.IsCancellationRequested) throw new TimeoutException("Local voice timed out.");
                    throw;
                }
                finally
                {
                    waitingForModel=false;
                    lock (gate) running = null;
                    if (worker != null) worker.Dispose();
                }
            }
        }

        // Hard release on memory pressure or after the standby window.
        // Both thresholds reserve headroom for other applications.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct MemoryStatus {
            internal uint Size, Load;
            internal ulong Total, Free, Commit, CommitFree, Virtual, VirtualFree, Extended;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus value);
        static bool EnoughRoom(bool parking)
        {
            var status=new MemoryStatus {Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MemoryStatus))};
            return GlobalMemoryStatusEx(ref status) &&
                status.Free>(parking?1536UL:768UL)*1048576 && status.CommitFree>(parking?3072UL:1536UL)*1048576;
        }

        // Use exactly one timer per lease. A late callback from before a
        // reset must never park, dispose or rearm the next turn's worker.
        void KeepIdle(Worker worker)
        {
            Timer timer=null;
            int timeout=worker.Parked ? Math.Min(60000,standbyMs) : worker.ModelRequested ? idleMs : 45000;
            timer=new Timer(delegate { Retire(timer); }, null, timeout, Timeout.Infinite);
            expiry = timer;
            idle = worker;
        }

        void Retire(Timer timer)
        {
            Worker worker;
            int version;
            CancellationTokenSource deadline=null;
            lock(gate) {
                if(timer!=expiry || idle==null || disposed)return;
                if(!serial.Wait(0)){timer.Change(1000,Timeout.Infinite);return;}
                version=generation;
                worker=TakeIdle();
#if !AMADEUS_PORTABLE
                // CPU inference already uses host RAM. Release the entire
                // portable worker on idle instead of parking weights in RAM.
                if(!worker.Parked && worker.ModelRequested) {
                    running=deadline=new CancellationTokenSource(10000);
                }
#endif
            }
            try {
                if(deadline!=null) {
                    // Never block the UI, a fixed clip, or a concurrent Reset.
                    using(deadline.Token.Register(worker.Job.Dispose)) {
                        if(!worker.CanReuse || !worker.Park(!EnoughRoom(true)))return;
                    }
                }
                lock(gate) {
                    if(version!=generation || disposed || (deadline!=null && deadline.IsCancellationRequested))return;
                    if(worker.Parked && EnoughRoom(false) &&
                       unchecked((uint)(Environment.TickCount-worker.ParkedAt))<(uint)standbyMs) {
                        modelLabel="待机";
                        KeepIdle(worker);
                        worker=null;
                    }
                }
            } catch(Exception) { /* A cold request can retry. */ }
            finally {
                lock(gate) {
                    if(version==generation && worker!=null)modelLabel=NotReady;
                    if(deadline!=null && running==deadline)running=null;
                }
                if(deadline!=null)deadline.Dispose();
                if(worker!=null)worker.Dispose();
                serial.Release();
            }
        }

        Worker TakeIdle()
        {
            Worker previous = idle;
            idle = null;
            if (expiry != null) { expiry.Dispose(); expiry = null; }
            return previous;
        }

        internal void Reset() { Close(false); }
        public void Dispose() { Close(true); }

        void Close(bool permanently)
        {
            Worker old;
            lock (gate)
            {
                if (disposed) return;
                disposed = permanently;
                warming = false;
                generation++;
                modelLabel=NotReady;
                nextProbe=0;
                old = TakeIdle();
                if (running != null) running.Cancel();
            }
            if (old != null) old.Dispose();
        }

        sealed class FailedPreload : IOException { }

        sealed class Worker : IDisposable
        {
            internal readonly SafeFileHandle Job = JapaneseSource.VoiceJob();
            SafeFileHandle process;
            AnonymousPipeServerStream send, receive;
            internal bool Ready { get; private set; }
            internal bool ModelRequested { get; private set; }
            internal bool CanReuse { get { return JapaneseSource.CanReuse(process, receive.SafePipeHandle); } }

            internal void Start(bool warm)
            {
                if (process != null) return;
                send = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable, 4096);
                receive = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                process = JapaneseSource.LaunchGsv(Job, send, receive, warm);
                send.DisposeLocalCopyOfClientHandle();
                receive.DisposeLocalCopyOfClientHandle();
            }

            static readonly byte[] warm=System.Text.Encoding.ASCII.GetBytes("@warm\n");
            static readonly byte[] warmChinese=System.Text.Encoding.ASCII.GetBytes("@warm-zh\n");
            static readonly byte[] park=System.Text.Encoding.ASCII.GetBytes("@park\n");
            internal bool Parked { get; private set; }
            internal int ParkedAt { get; private set; }
            bool chineseRequested;
            internal bool Requested(bool chinese)
            {
                return ModelRequested && !Parked && (!chinese || chineseRequested);
            }
            static readonly byte[] lightPark=System.Text.Encoding.ASCII.GetBytes("@park-light\n");
            internal bool Park(bool light)
            {
                var command=light?lightPark:park;
                send.Write(command,0,command.Length);
                using(var reader=new BinaryReader(receive,System.Text.Encoding.ASCII,true))
                    if(reader.ReadUInt32()!=0x20000000u)return false;
                Parked=true;
                Ready=false;
                ParkedAt=Environment.TickCount;
                return true;
            }
            internal bool PollModel(bool reusedPreload,bool chinese)
            {
                chineseRequested |= chinese;
                var command=chineseRequested?warmChinese:warm;
                send.Write(command,0,command.Length);
                uint state;
                using(var reader=new BinaryReader(receive,System.Text.Encoding.ASCII,true))
                    state=reader.ReadUInt32();
                if(state==0 && reusedPreload)throw new FailedPreload();
                if(state!=0x40000000u && state!=0x80000000u)
                    throw new InvalidDataException("Local model initialization failed.");
                Parked=false;
                ModelRequested=true;
                Ready=state==0x80000000u;
                return Ready;
            }

            internal JapaneseSource Exchange(byte[] request)
            {
                send.Write(request, 0, request.Length);
                send.WriteByte(10);
                bool ready;
                var source = JapaneseSource.ReadFrame(receive, out ready);
                Ready = ready;
                if(ready){ ModelRequested=true;Parked=false; }
                return source;
            }

            public void Dispose()
            {
                Job.Dispose();
                if (process != null) process.Dispose();
                if (send != null) send.Dispose();
                if (receive != null) receive.Dispose();
            }
        }
    }
}
