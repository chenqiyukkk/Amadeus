#if AMADEUS_PORTABLE
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace Amadeus
{
    // Same queue contract as the local model edition. The portable build never
    // starts a model worker, probes a user installation or submits text online.
    internal sealed class GsvPipe : IDisposable
    {
        readonly object gate = new object();
        int generation;
        bool closed;
        internal bool WaitingForModel { get { return false; } }
        internal string ModelLabel { get { return "录音 + Windows"; } }

        internal async Task<JapaneseSource> Next(string line,string locale,CancellationToken token,bool dynamicLine=false)
        {
            token.ThrowIfCancellationRequested();
            int version;
            lock (gate) {
                if (closed) throw new ObjectDisposedException("GsvPipe");
                version = generation;
            }
            JapaneseSource.Request(line, locale);
            JapaneseSource audio;
            if (dynamicLine)
                audio = await JapaneseSource.Synthesize(line,locale,token).ConfigureAwait(false);
            else {
                audio = await Task.Run(()=>JapaneseSource.CachedReply(line,locale),token).ConfigureAwait(false);
                if (audio==null) throw new InvalidDataException("Missing fixed recording");
            }
            token.ThrowIfCancellationRequested();
            lock (gate) {
                if (closed || version!=generation) throw new OperationCanceledException();
                return audio;
            }
        }

        internal void Reset() { lock (gate) ++generation; }
        public void Dispose() { lock (gate) { closed=true; ++generation; } }
    }

    internal sealed partial class JapaneseSource
    {
        internal bool SystemVoice { get; private set; }

        // Windows may add RIFF chunks after fmt. Select exactly one 16-bit mono
        // PCM stream, never use the system default in the wrong language.
        static JapaneseSource SystemAudio(byte[] wav)
        {
            using (var reader=new BinaryReader(new MemoryStream(wav,false))) {
                if (reader.ReadUInt32()!=0x46464952 || reader.ReadUInt32()!=wav.Length-8 ||
                    reader.ReadUInt32()!=0x45564157) throw new InvalidDataException();
                int rate=0;
                byte[] samples=null;
                var stream=reader.BaseStream;
                while (stream.Position<stream.Length) {
                    uint chunk=reader.ReadUInt32();
                    int size=reader.ReadInt32();
                    long end=stream.Position+size+(size&1);
                    if (size<0 || end>stream.Length) throw new InvalidDataException();
                    if (chunk==0x20746d66) {
                        if (rate!=0 || size<16 || reader.ReadUInt16()!=1 || reader.ReadUInt16()!=1)
                            throw new InvalidDataException();
                        rate=reader.ReadInt32();
                        if (rate<16000 || rate>48000 || reader.ReadInt32()!=2*rate ||
                            reader.ReadUInt16()!=2 || reader.ReadUInt16()!=16) throw new InvalidDataException();
                    } else if (chunk==0x61746164) {
                        if (samples!=null || size==0 || (size&1)!=0 || size>rate*2*15)
                            throw new InvalidDataException();
                        samples=reader.ReadBytes(size);
                    }
                    stream.Position=end;
                }
                if (samples==null || !Array.Exists(samples,value=>value!=0)) throw new InvalidDataException();
                return new JapaneseSource(samples,rate) { SystemVoice=true };
            }
        }

        // Framework csc resolves the WinMD generic IAsyncOperation<T> and the
        // facade used by AsTask differently. Observe the WinRT operation directly.
        static async Task<T> Complete<T>(IAsyncOperation<T> operation,CancellationToken token)
        {
            var ready=new TaskCompletionSource<AsyncStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed=(sender,status)=>ready.TrySetResult(status);
            using (token.Register(()=>{
                ready.TrySetCanceled();
                try { operation.Cancel(); } catch (Exception) { }
            })) {
                var status=await ready.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (status!=AsyncStatus.Completed) throw new InvalidOperationException("Windows speech failed");
                return operation.GetResults();
            }
        }

        static async Task<JapaneseSource> WindowsVoice(string line,string locale,CancellationToken token)
        {
            using (var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                deadline.CancelAfter(10000);
                try {
                    return await Task.Run(async ()=>{
                        var cancel=deadline.Token;
                        cancel.ThrowIfCancellationRequested();
                        var voice=SpeechSynthesizer.AllVoices.FirstOrDefault(v=>
                            v.Language==locale && v.Gender==VoiceGender.Female);
                        if (voice==null) throw new InvalidOperationException("No matching Windows voice");
                        using (var synth=new SpeechSynthesizer()) {
                            synth.Voice=voice;
                            if (synth.Voice.Id!=voice.Id) throw new InvalidOperationException();
                            using (var stream=await Complete<SpeechSynthesisStream>(synth.SynthesizeTextToStreamAsync(line),cancel).ConfigureAwait(false))
                            using (var input=stream.GetInputStreamAt(0))
                            using (var reader=new DataReader(input)) {
                                if (stream.Size<46 || stream.Size>3*1024*1024) throw new InvalidDataException();
                                uint size=(uint)stream.Size;
                                if (await Complete<uint>(reader.LoadAsync(size),cancel).ConfigureAwait(false)!=size)
                                    throw new EndOfStreamException();
                                var wav=new byte[size];
                                reader.ReadBytes(wav);
                                cancel.ThrowIfCancellationRequested();
                                return SystemAudio(wav);
                            }
                        }
                    },deadline.Token).ConfigureAwait(false);
                } catch (OperationCanceledException) {
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException("Local voice timed out.");
                }
            }
        }
    }
}
#endif
