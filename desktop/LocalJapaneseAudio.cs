using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Amadeus
{
    // One explicitly enabled utterance. No device is opened by the constructor.
    internal sealed class LocalJapaneseAudio : IDisposable
    {
        // Captured once for each submitted clip. Never change the Windows
        // mixer, the source/cache buffer or the lip envelope.
        static volatile int volume=100;
        internal static int Volume {
            get{return volume;}
            set{if(value>=25 && value<=100 && value%25==0)volume=value;}
        }
        readonly object gate = new object();
        readonly TaskCompletionSource<bool> started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        readonly TaskCompletionSource<bool> finished = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        readonly IOutput output;
        readonly int rate;
        byte[] samples;
        bool requested, disposed;
        volatile bool completed, stopped, failed;
        volatile int position;
        // A driver can block *inside* Prepare, Position or Release, before
        // the normal polling deadline can fire. Retire the logical output on
        // a separate timer. The native thread alone owns its pinned buffers.
        static int stalledDrivers;
        bool retired;
        Timer watchdog;
        int expiresAt;

        internal int DurationMs { get; private set; }
        internal int PositionMs { get { return position; } }
        internal bool Completed { get { return completed; } }
        internal bool Stopped { get { return stopped; } }
        internal bool Failed { get { return failed; } }
        internal Task Completion { get { return finished.Task; } }

        internal LocalJapaneseAudio(byte[] monoPcm16Le, int sampleRate)
            : this(monoPcm16Le, sampleRate, new WaveOutput()) { }

        LocalJapaneseAudio(byte[] pcm, int sampleRate, IOutput device)
        {
            if (sampleRate < 16000 || sampleRate > 48000)
                throw new ArgumentOutOfRangeException("sampleRate");
            if (pcm == null) throw new ArgumentNullException("pcm");
            if (pcm.Length == 0 || (pcm.Length & 1) != 0 || pcm.Length > 2 * sampleRate * 15)
                throw new ArgumentException("Expected 1 sample to 15 seconds of mono PCM16LE.", "pcm");
            output = device;
            rate = sampleRate;
            samples = (byte[])pcm.Clone();
            int level=Volume;
            if(level<100) {
                for(int i=0;i<samples.Length;i+=2) {
                    int input=unchecked((short)(samples[i]|(samples[i+1]<<8)));
                    int scaled=input*level/100;
                    samples[i]=unchecked((byte)scaled);
                    samples[i+1]=unchecked((byte)(scaled>>8));
                }
            }
            DurationMs = (samples.Length / 2 * 1000 + rate - 1) / rate;
        }

        // Await means submitted, not finished. Device calls never run on the UI thread.
        internal Task Start()
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("LocalJapaneseAudio");
                if (requested || stopped) throw new InvalidOperationException("Audio instances are single use.");
                requested = true;
                try
                {
                    if (Volatile.Read(ref stalledDrivers)!=0)
                        throw new InvalidOperationException("Previous audio driver call is still pending.");
                    ArmWatchdog(3500);
                    new Thread(Run) { Name = "Amadeus PCM output", IsBackground = true }.Start();
                }
                catch (Exception ex)
                {
                    failed = true;
                    if(watchdog!=null)watchdog.Dispose();
                    Forget();
                    started.TrySetException(ex);
                    finished.TrySetResult(true);
                }
                return started.Task;
            }
        }

        // Called under gate. A queued callback may belong to an earlier phase.
        void ArmWatchdog(int delay)
        {
            if(retired || finished.Task.IsCompleted)return;
            expiresAt=unchecked(Environment.TickCount+delay);
            if(watchdog==null)watchdog=new Timer(Watchdog,null,delay,Timeout.Infinite);
            else watchdog.Change(delay,Timeout.Infinite);
        }
        void Watchdog(object ignored)
        {
            lock(gate) {
                if(retired || finished.Task.IsCompleted)return;
                int remaining=unchecked(expiresAt-Environment.TickCount);
                if(remaining>0){watchdog.Change(remaining,Timeout.Infinite);return;}
                retired=true;
                Interlocked.Increment(ref stalledDrivers);
                if(!stopped)failed=true;
                stopped=true;
                started.TrySetException(new TimeoutException("Audio device did not respond."));
                finished.TrySetResult(true);
                Monitor.PulseAll(gate);
            }
        }

        void Run()
        {
            try
            {
                if (stopped) return;
                output.Prepare(samples, rate);
                if (stopped) return;
                output.Submit();
                var clock = Stopwatch.StartNew();
                lock (gate)
                {
                    if (stopped) return;
                    ArmWatchdog(DurationMs+4500);
                    started.TrySetResult(true);
                }
                while (!stopped)
                {
                    bool done = output.Done;
                    int elapsed = done ? DurationMs : output.Position(rate);
                    lock (gate)
                    {
                        if (stopped) return;
                        position = Math.Max(position, Math.Min(elapsed, DurationMs));
                        if (done) { completed = true; return; }
                        // The clock bounds a stalled driver. It never advances captions.
                        if (clock.ElapsedMilliseconds > DurationMs + 3000)
                            throw new TimeoutException("Audio driver did not return its buffer.");
                        Monitor.Wait(gate, 12);
                    }
                }
            }
            catch (Exception ex)
            {
                failed = true;
                started.TrySetException(ex);
            }
            finally
            {
                lock(gate) ArmWatchdog(1800);
                try { output.Release(!completed); }
                catch (Exception) { failed = true; }
                lock (gate)
                {
                    if(watchdog!=null)watchdog.Dispose();
                    if (output.Returned) Forget();
                    if(retired)Interlocked.Decrement(ref stalledDrivers);
                    started.TrySetCanceled();
                    finished.TrySetResult(true);
                }
            }
        }

        void Forget()
        {
            Array.Clear(samples, 0, samples.Length);
            samples = null;
        }

        internal void Stop()
        {
            lock (gate)
            {
                if (stopped || completed || failed) return;
                stopped = true;
                started.TrySetCanceled();
                if (!requested)
                {
                    Forget();
                    finished.TrySetResult(true);
                }
                else ArmWatchdog(1900);
                Monitor.PulseAll(gate);
            }
        }

        public void Dispose()
        {
            lock (gate) { disposed = true; Stop(); }
        }

        interface IOutput
        {
            void Prepare(byte[] pcm, int sampleRate);
            void Submit();
            int Position(int sampleRate);
            bool Done { get; }
            void Release(bool interrupt);
            bool Returned { get; }
        }

        // MMTIME may return a different unit from the one requested.
        static int Milliseconds(uint type, uint count, int sampleRate)
        {
            switch (type)
            {
                case 1: return (int)Math.Min(count, (uint)Int32.MaxValue); // TIME_MS
                case 2: return (int)((long)count * 1000 / sampleRate);     // TIME_SAMPLES
                case 4: return (int)((long)(count / 2) * 1000 / sampleRate); // TIME_BYTES
                default: throw new NotSupportedException("Unsupported audio position unit.");
            }
        }

        sealed class WaveOutput : IOutput
        {
            [StructLayout(LayoutKind.Sequential, Pack = 2)]
            struct Format
            {
                internal ushort Tag, Channels;
                internal uint Rate, BytesPerSecond;
                internal ushort BlockAlign, Bits, Extra;
            }
            [StructLayout(LayoutKind.Sequential)]
            struct Header
            {
                internal IntPtr Data;
                internal uint Length, Recorded;
                internal IntPtr User;
                internal uint Flags, Loops;
                internal IntPtr Next, Reserved;
            }
            [StructLayout(LayoutKind.Sequential, Size = 12)]
            struct Time { internal uint Type, Value; }

            static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
            static readonly int FlagOffset = Marshal.OffsetOf(typeof(Header), "Flags").ToInt32();
            static readonly int TimeSize = Marshal.SizeOf(typeof(Time));
            IntPtr device;
            GCHandle data, header;
            bool prepared, queued;
            IntPtr Buffer { get { return header.AddrOfPinnedObject(); } }
            public bool Returned { get { return !prepared; } }
            public bool Done { get { return (Marshal.ReadInt32(Buffer, FlagOffset) & 1) != 0; } }

            static void Check(uint result)
            {
                if (result != 0) throw new InvalidOperationException("WinMM output error " + result);
            }

            public void Prepare(byte[] pcm, int sampleRate)
            {
                var format = new Format { Tag = 1, Channels = 1, Bits = 16, BlockAlign = 2,
                    Rate = (uint)sampleRate, BytesPerSecond = (uint)sampleRate * 2 };
                IntPtr handle;
                Check(waveOutOpen(out handle, UInt32.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
                device = handle;
                // Both addresses must stay stable after waveOutWrite returns.
                data = GCHandle.Alloc(pcm, GCHandleType.Pinned);
                header = GCHandle.Alloc(new[] { new Header {
                    Data = data.AddrOfPinnedObject(), Length = (uint)pcm.Length } }, GCHandleType.Pinned);
                Check(waveOutPrepareHeader(device, Buffer, HeaderSize));
                prepared = true;
            }

            public void Submit()
            {
                Check(waveOutWrite(device, Buffer, HeaderSize));
                queued = true;
            }

            public int Position(int sampleRate)
            {
                var time = new Time { Type = 2 };
                Check(waveOutGetPosition(device, ref time, TimeSize));
                return Milliseconds(time.Type, time.Value, sampleRate);
            }

            public void Release(bool interrupt)
            {
                if (device == IntPtr.Zero) return;
                uint reset = interrupt && queued ? waveOutReset(device) : 0;
                if (prepared)
                {
                    uint result = waveOutUnprepareHeader(device, Buffer, HeaderSize);
                    // WAVERR_STILLPLAYING. Leave a failing driver time to return the buffer.
                    for (int i = 0; result == 33 && i < 100; ++i)
                    {
                        Thread.Sleep(10);
                        result = waveOutUnprepareHeader(device, Buffer, HeaderSize);
                    }
                    // Never unpin storage still owned by a broken driver.
                    Check(result);
                    prepared = false;
                }
                if (header.IsAllocated) header.Free();
                if (data.IsAllocated) data.Free();
                Check(waveOutClose(device));
                device = IntPtr.Zero;
                Check(reset);
            }

            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle, uint id,
                ref Format format, IntPtr callback, IntPtr instance, uint flags);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle, IntPtr header, int size);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutGetPosition(IntPtr handle, ref Time time, int size);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);
        }

        // Deterministic input to the same lifecycle, with no WinMM calls or sound device.
        sealed class SilentClock : IOutput
        {
            internal volatile int Frames;
            internal volatile bool End;
            internal bool Submitted, Reset, Reject;
            internal Action WhenPrepared, WhenPosition, WhenReleasing;
            internal byte[] Copy;
            public bool Returned { get; private set; }
            public bool Done { get { return End; } }
            public void Prepare(byte[] pcm, int sampleRate)
            {
                Copy = pcm;
                if (WhenPrepared != null) WhenPrepared();
            }
            public void Submit()
            {
                if (Reject) throw new InvalidOperationException("Synthetic device failure");
                Submitted = true;
            }
            public int Position(int sampleRate)
            {
                if (WhenPosition != null) WhenPosition();
                int frames = Frames;
                if (frames < 0) throw new InvalidOperationException("Synthetic position failure");
                return Milliseconds(2, (uint)frames, sampleRate);
            }
            public void Release(bool interrupt)
            {
                if (WhenReleasing != null) WhenReleasing();
                Reset = interrupt && Submitted;
                Returned = true;
            }
        }

        static void Assert(bool value)
        {
            if (!value) throw new InvalidOperationException("Silent PCM lifecycle check failed.");
        }

        static async Task WaitFor(Func<bool> observed)
        {
            var watch = Stopwatch.StartNew();
            while (!observed())
            {
                if (watch.ElapsedMilliseconds > 2000) throw new TimeoutException("Silent PCM check timed out.");
                await Task.Delay(5).ConfigureAwait(false);
            }
        }

        static async Task VerifyBlockedDriver(byte[] pcm,int hz,bool duringRelease,bool cancel)
        {
            using(var holding=new ManualResetEventSlim())
            using(var unblock=new ManualResetEventSlim()) {
                Action block=()=>{holding.Set();unblock.Wait(9000);};
                var slow=new SilentClock {End=duringRelease};
                if(duringRelease)slow.WhenReleasing=block;
                else slow.WhenPosition=block;
                using(var audio=new LocalJapaneseAudio(pcm,hz,slow)) {
                    try {
                        await audio.Start().ConfigureAwait(false);
                        await WaitFor(()=>holding.IsSet).ConfigureAwait(false);
                        if(cancel)audio.Stop();
                        lock(audio.gate)audio.ArmWatchdog(30);
                        await WaitFor(()=>audio.Completion.IsCompleted).ConfigureAwait(false);
                        Assert(audio.Stopped && audio.Failed==!cancel && slow.Submitted && !slow.Returned);
                        // Only the thread that owns the simulated driver may clear these bytes.
                        Assert(slow.Copy[0]>0 && Volatile.Read(ref stalledDrivers)==1);
                    } finally {unblock.Set();}
                    await WaitFor(()=>Volatile.Read(ref stalledDrivers)==0).ConfigureAwait(false);
                    Assert(slow.Reset==!duringRelease && slow.Returned && slow.Copy[0]==0);
                }
            }
        }

        internal static async Task VerifySilent()
        {
            const int hz = 24000;
            Assert(Milliseconds(1, 250, hz) == 250 && Milliseconds(4, 12000, hz) == 250);
            int originalLevel=Volume;
            try {
                foreach(int level in new[]{25,50,75,100}) {
                    Volume=level;
                    foreach(int bad in new[]{0,26,101})Volume=bad;
                    Assert(Volume==level);
                    var source=new byte[]{0x00,0x80,0xff,0x7f,0x02,0x00};
                    var testDevice=new SilentClock();
                    using(var clip=new LocalJapaneseAudio(source,hz,testDevice)){
                        Volume=25; // affects the next buffer only
                        await clip.Start().ConfigureAwait(false);
                        Assert(BitConverter.ToInt16(testDevice.Copy,0)==-32768*level/100);
                        Assert(BitConverter.ToInt16(testDevice.Copy,2)==32767*level/100);
                        Assert(BitConverter.ToInt16(source,0)==-32768 && BitConverter.ToInt16(source,2)==32767);
                        clip.Stop();await clip.Completion.ConfigureAwait(false);
                        Assert(BitConverter.ToInt16(testDevice.Copy,0)==0 && BitConverter.ToInt16(source,0)==-32768);
                    }
                }
            } finally {Volume=originalLevel;}
            foreach (int badRate in new[] { 15999, 48001 })
            {
                try { using (new LocalJapaneseAudio(new byte[2], badRate, new SilentClock())) { } }
                catch (ArgumentOutOfRangeException) { continue; }
                Assert(false);
            }
            foreach (int bytes in new[] { 0, 3, 30 * hz + 2 })
            {
                try { using (new LocalJapaneseAudio(new byte[bytes], hz, new SilentClock())) { } }
                catch (ArgumentException) { continue; }
                Assert(false);
            }
            byte[] pcm = new byte[hz * 2];
            pcm[0] = 17;
            var clock = new SilentClock();
            using (var audio = new LocalJapaneseAudio(new byte[30 * 48000], 48000, clock))
            {
                Assert(audio.DurationMs == 15000);
                audio.Stop();
                await audio.Completion.ConfigureAwait(false);
                Assert(audio.Stopped && !audio.Failed && !clock.Submitted && clock.Copy == null);
            }
            clock = new SilentClock();
            using (var audio = new LocalJapaneseAudio(pcm, hz, clock))
            {
                clock.WhenPrepared = audio.Stop;
                bool canceled = false;
                try { await audio.Start().ConfigureAwait(false); }
                catch (TaskCanceledException) { canceled = true; }
                await audio.Completion.ConfigureAwait(false);
                Assert(canceled && audio.Stopped && !audio.Failed && !clock.Submitted && clock.Returned);
            }
            clock = new SilentClock();
            using (var audio = new LocalJapaneseAudio(pcm, hz, clock))
            {
                pcm[0] = 0;
                await audio.Start().ConfigureAwait(false);
                Assert(clock.Copy[0] == 17 && audio.DurationMs == 1000 && audio.PositionMs == 0);
                clock.Frames = 12000;
                await WaitFor(() => audio.PositionMs == 500).ConfigureAwait(false);
                clock.Frames = 10;
                await Task.Delay(35).ConfigureAwait(false);
                Assert(audio.PositionMs == 500 && !audio.Completed);
                clock.End = true;
                await audio.Completion.ConfigureAwait(false);
                Assert(audio.Completed && !audio.Stopped && !audio.Failed && audio.PositionMs == 1000);
                Assert(clock.Returned && !clock.Reset && clock.Copy[0] == 0);
            }
            clock = new SilentClock { Frames = 6000 };
            using (var audio = new LocalJapaneseAudio(pcm, hz, clock))
            {
                await audio.Start().ConfigureAwait(false);
                await WaitFor(() => audio.PositionMs == 250).ConfigureAwait(false);
                bool duplicate = false;
                try { await audio.Start().ConfigureAwait(false); }
                catch (InvalidOperationException) { duplicate = true; }
                Assert(duplicate);
                audio.Stop();
                audio.Dispose();
                await audio.Completion.ConfigureAwait(false);
                Assert(clock.Reset && clock.Returned && audio.Stopped && !audio.Completed && audio.PositionMs == 250);
            }
            clock = new SilentClock { Reject = true };
            using (var audio = new LocalJapaneseAudio(pcm, hz, clock))
            {
                bool rejected = false;
                try { await audio.Start().ConfigureAwait(false); }
                catch (InvalidOperationException) { rejected = true; }
                await audio.Completion.ConfigureAwait(false);
                Assert(rejected && audio.Failed && clock.Returned && !audio.Completed);
            }
            clock = new SilentClock();
            using (var audio = new LocalJapaneseAudio(pcm, hz, clock))
            {
                await audio.Start().ConfigureAwait(false);
                clock.Frames = -1;
                await audio.Completion.ConfigureAwait(false);
                Assert(audio.Failed && !audio.Completed && clock.Returned && clock.Reset);
            }
            // A native call that never returns must not strand a turn or allow
            // a replacement device to speak over it. Drive a short deadline
            // on the production timer while the simulated driver is blocked.
            using(var holding=new ManualResetEventSlim())
            using(var unblock=new ManualResetEventSlim()) {
                var slow=new SilentClock{WhenPrepared=()=>{holding.Set();unblock.Wait(6000);}};
                using(var audio=new LocalJapaneseAudio(pcm,hz,slow)){
                    try {
                        var start=audio.Start();
                        await WaitFor(()=>holding.IsSet).ConfigureAwait(false);
                        lock(audio.gate)audio.ArmWatchdog(30);
                        await WaitFor(()=>audio.Completion.IsCompleted).ConfigureAwait(false);
                        bool timedOut=false;
                        try {await start.ConfigureAwait(false);}catch(TimeoutException){timedOut=true;}
                        Assert(timedOut && audio.Failed && audio.Stopped && !slow.Submitted && !slow.Returned);
                        Assert(slow.Copy!=null && Volatile.Read(ref stalledDrivers)==1);
                        var other=new SilentClock();
                        using(var second=new LocalJapaneseAudio(pcm,hz,other)){
                            bool blocked=false;
                            try {await second.Start().ConfigureAwait(false);}catch(InvalidOperationException){blocked=true;}
                            Assert(blocked && !other.Submitted && second.Completion.IsCompleted);
                        }
                    } finally {unblock.Set();}
                    await WaitFor(()=>Volatile.Read(ref stalledDrivers)==0).ConfigureAwait(false);
                    Assert(slow.Returned && !slow.Submitted);
                }
            }
            pcm[0]=17;
            await VerifyBlockedDriver(pcm,hz,false,false).ConfigureAwait(false);
            await VerifyBlockedDriver(pcm,hz,false,true).ConfigureAwait(false);
            await VerifyBlockedDriver(pcm,hz,true,false).ConfigureAwait(false);
            clock=new SilentClock{End=true};
            using(var audio=new LocalJapaneseAudio(pcm,hz,clock)){
                await audio.Start().ConfigureAwait(false);
                await audio.Completion.ConfigureAwait(false);
                Assert(audio.Completed && !audio.Failed && clock.Returned);
            }
        }
    }
}
