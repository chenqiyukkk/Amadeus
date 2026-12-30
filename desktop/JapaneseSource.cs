using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Amadeus
{
    // Only a trusted, final voice line enters the pipe. The field name selects
    // one language. Never pass raw user input or an entire reply object.
    internal sealed partial class JapaneseSource
    {
        readonly byte[] pcm;
        internal byte[] Pcm { get { return (byte[])pcm.Clone(); } }
        internal int Rate { get; private set; }
        internal int DurationMs { get; private set; }

        JapaneseSource(byte[] samples, int rate)
        {
            pcm = samples;
            Rate = rate;
            DurationMs = (samples.Length / 2 * 1000 + rate - 1) / rate;
        }

        internal static JapaneseSource FromMiniMax(byte[] pcm)
        {
            if(pcm==null || pcm.Length==0 || pcm.Length>720000 || (pcm.Length&1)!=0)
                throw new InvalidDataException();
            return new JapaneseSource(pcm,24000);
        }

        // Apply the same fixed per-language gain used for the two A auditions.
        // Reduce it for unusually loud material, without compressing, changing
        // pitch, resampling or modifying the raw cache, device or system volume.
        internal JapaneseSource AtAuditionLevel(string locale)
        {
            if (Rate!=48000) throw new InvalidDataException("Unexpected A sample rate.");
            if (locale!="zh-CN" && locale!="ja-JP") throw new ArgumentException("Voice language");
            double db=locale=="zh-CN" ? 7.6 : 6.7;
            int peak=1;
            for (int i=0; i<pcm.Length; i+=2)
                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(pcm,i)));
            double gain=Math.Min(Math.Pow(10,db/20),23170.0/peak);
            var scaled=new byte[pcm.Length];
            for (int i=0; i<pcm.Length; i+=2)
            {
                int sample=(int)Math.Round(BitConverter.ToInt16(pcm,i)*gain);
                scaled[i]=unchecked((byte)sample);
                scaled[i+1]=unchecked((byte)(sample>>8));
            }
            return new JapaneseSource(scaled,Rate);
        }

        // Same trailing 20 ms window and normalized thresholds as lipsync.py.
        // Never predict from queued samples. End, stop and start are closed.
        internal double Opening(int positionMs)
        {
            if (positionMs <= 0 || positionMs >= DurationMs) return 0;
            int played = positionMs * Rate / 1000;
            int first = Math.Max(0, played - Rate / 50);
            long energy = 0;
            for (int i = first * 2; i < played * 2; i += 2)
            {
                int sample = unchecked((short)(pcm[i] | (pcm[i+1] << 8)));
                energy += sample * sample;
            }
            double rms = Math.Sqrt((double)energy / (played - first)) / 32768.0;
            return Math.Min(1.0, Math.Max(0.0, (rms - 0.008) / (0.20 - 0.008)));
        }

        internal static Task<JapaneseSource> Synthesize(string speechJa, CancellationToken token)
        {
            return Synthesize(speechJa, "ja-JP", token);
        }

        internal static byte[] Request(string line, string locale)
        {
            if (locale != "ja-JP" && locale != "zh-CN")
                throw new ArgumentOutOfRangeException("locale");
            if (String.IsNullOrWhiteSpace(line) || line.Length > 240 ||
                Regex.IsMatch(line, @"[\p{C}<>/\\:]|[^\S \u3000]"))
                throw new ArgumentException("Invalid voice line.", "line");
            bool kana = Regex.IsMatch(line, "[ぁ-ゖァ-ヺｦ-ﾝ]");
            if (locale == "ja-JP" ? !kana : kana || !Regex.IsMatch(line, "[一-鿿]"))
                throw new ArgumentException("Voice language mismatch.", "line");
            var serializer = new JavaScriptSerializer();
            var json = locale == "ja-JP" ? serializer.Serialize(new { speech_ja = line })
                                         : serializer.Serialize(new { speech_zh = line });
            return new UTF8Encoding(false, true).GetBytes(json);
        }

        internal static async Task<JapaneseSource> Synthesize(string line, string locale, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
#if AMADEUS_PORTABLE
            Request(line, locale);
            // The diagnostic clock can use validated recordings without a model.
            // All real role speech goes through the cancellable GsvPipe queue.
            if (!Program.Verify) throw new InvalidOperationException("Role voice required.");
            var clip = await Task.Run(()=>CachedReply(line,locale),token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (clip==null) throw new InvalidDataException("Missing verification clip.");
            return clip;
#else
            byte[] request = Request(line, locale);
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(10000);
                try
                {
                    var source = await Task.Run(() => ReadPipe(request, deadline.Token), deadline.Token)
                        .ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    return source;
                }
                catch (Exception)
                {
                    token.ThrowIfCancellationRequested();
                    if (deadline.IsCancellationRequested) throw new TimeoutException("Local voice timed out.");
                    throw;
                }
            }
#endif
        }

        // Python's wave writer produces one canonical PCM fmt + data pair.
        // Disallow ancillary data, truncated output and non-audio diagnostics.
        // Fixed bilingual replies can be read even while the synthesis worker
        // is loading. Keys come from fixed_lines.py, never from a file name or a turn.
        internal static JapaneseSource CachedReply(string line,string locale)
        {
            if(locale=="ja-JP") {
                switch(line) {
                    case "友達に送ったメッセージがネットを通るのに半秒かかったとするわ。その半秒が通信遅延よ。オフラインでは例だけね。": return FixedRecording("offline.latency_example",locale,line);
                    case "通信遅延は状況次第よ。今はオフラインだから、今回の原因までは分析できないわ。": return FixedRecording("offline.latency",locale,line);
                    case "復習で疲れたの？ じゃあ、一緒にひと休みしようか。オフラインで少ししか話せないけど、今は試験の話はなしね。": return FixedRecording("offline.review",locale,line);
                    case "今日？ あなたが話しに来てくれて、ちょっと嬉しいわ。今はオフラインで少ししか話せないけど、つながったらあなたの一日も聞かせて。": return FixedRecording("offline.day",locale,line);
                    case "話したいのね。今はオフラインで決まった返事しかできないの。つながったらゆっくり話しましょう。": return FixedRecording("offline.chat",locale,line);
                    case "それは詳しい説明が必要ね。今はオフラインだから、接続してから答えるわ。": return FixedRecording("offline.explain",locale,line);
                    case "こんにちは、牧瀬紅莉栖よ。今日はどんな仮説を思いついたの？": return FixedRecording("greeting",locale,line);
                    case "おはよう。今日はどの問題から始める？": return FixedRecording("morning",locale,line);
                    case "おかえり。昨日の話の続きをする？": return FixedRecording("welcome",locale,line);
                    case "おやすみ。実験の続きは明日よ。夜更かししないでね。": return FixedRecording("goodnight",locale,line);
                    case "じゃあ、またね。": return FixedRecording("bye",locale,line);
                    case "急に改まってどうしたのよ……どういたしまして。": return FixedRecording("thanks",locale,line);
                    case "やあ、ここにいるわよ。": return FixedRecording("wave",locale,line);
                    case "一つ仮説があるの。反論は最後まで聞いてからにして。": return FixedRecording("raise_hand",locale,line);
                    case "うん、ここまでは筋が通ってる。それで？": return FixedRecording("nod",locale,line);
                    case "まずはデスクトップアシスタントの使い方を見てね。": return FixedRecording("desktop.help",locale,line);
                    case "まず提案を見て。決めるのはあなたよ。": return FixedRecording("desktop.review",locale,line);
                    case "この操作はデスクトップで確認してね。まだ何も変えてないわ。": return FixedRecording("desktop.local",locale,line);
                    case "はい、操作は終わったわ。": return FixedRecording("desktop.done",locale,line);
                    case "わかった、取り消したわ。": return FixedRecording("desktop.cancelled",locale,line);
                    case "操作が完了しなかったわ。表示を確認しましょう。": return FixedRecording("desktop.failed",locale,line);
                    case "結果が出たわ。見てみて。": return FixedRecording("desktop.results",locale,line);
                    case "記録には見当たらないわ。手がかりをくれる？": return FixedRecording("offline.record_missing",locale,line);
                    case "牧瀬紅莉栖よ。脳の研究をしてるの。あなたも興味あるの？": return FixedRecording("offline.intro",locale,line);
                    case "タイムマシン？ じゃあ一つ聞くけど、どうやって確かめるつもり？": return FixedRecording("offline.time",locale,line);
                    case "結論を急がないで。実験の条件は前と同じだったの？": return FixedRecording("offline.experiment",locale,line);
                    case "もうお昼？ この一行を書き終えたら、一緒に行くわ。": return FixedRecording("offline.lunch",locale,line);
                    case "紅莉栖でいいって言ったでしょ……わざとやってるの？": return FixedRecording("offline.name",locale,line);
                    case "メッセージは届いてるわ。うん、続けて。": return FixedRecording("offline.heard",locale,line);
                    case "少し休んだら？ 実験はやり直せても、寝不足は放っておけないわ。": return FixedRecording("offline.rest",locale,line);
                    case "今はオフラインだから、天気は確認できないわ。": return FixedRecording("offline.weather",locale,line);
                    case "ええ、聞いてるわ。今はオフラインだから、難しい話はひとまず実験ノートにね。": return FixedRecording("offline.fallback",locale,line);
                }
            } else if(locale=="zh-CN") {
                switch(line) {
                    case "想象你给朋友发消息，数据在网络里走了半秒。这半秒就是网络延迟。离线只能先举个例子。": return FixedRecording("offline.latency_example",locale,line);
                    case "网络延迟要看具体场景。我现在离线，没法替你分析这次的原因。": return FixedRecording("offline.latency",locale,line);
                    case "复习累了？好啊，我陪你歇会儿。虽然离线只能说几句，但这几分钟，咱们就不聊考试了。": return FixedRecording("offline.review",locale,line);
                    case "今天嘛，你来找我聊天，我还挺高兴的。可惜现在离线，只能先说几句。等联网了，换你讲讲今天的事吧。": return FixedRecording("offline.day",locale,line);
                    case "想聊聊啊。我现在离线，只能回几句固定的话。等连上了，再慢慢说吧。": return FixedRecording("offline.chat",locale,line);
                    case "这个问题得展开讲。我现在离线，要连上对话服务才能具体回答。": return FixedRecording("offline.explain",locale,line);
                    case "你好，我是牧濑红莉栖。今天又冒出什么新假设了？": return FixedRecording("greeting",locale,line);
                    case "早。今天打算从哪个问题开始？": return FixedRecording("morning",locale,line);
                    case "回来啦。要接着昨天的话题聊吗？": return FixedRecording("welcome",locale,line);
                    case "晚安。剩下的实验明天再做，别熬夜。": return FixedRecording("goodnight",locale,line);
                    case "那就回头见。": return FixedRecording("bye",locale,line);
                    case "突然这么郑重干嘛……好啦，不客气。": return FixedRecording("thanks",locale,line);
                    case "嗨，我在这儿。": return FixedRecording("wave",locale,line);
                    case "我有一个假设。先听我说完，再反驳也不迟。": return FixedRecording("raise_hand",locale,line);
                    case "嗯，推理到这里还说得通。然后呢？": return FixedRecording("nod",locale,line);
                    case "可以先看看桌面助手的操作说明。": return FixedRecording("desktop.help",locale,line);
                    case "先看一下提案，确认权在你手上。": return FixedRecording("desktop.review",locale,line);
                    case "这项操作请在桌面助手里确认。我还没做任何改动。": return FixedRecording("desktop.local",locale,line);
                    case "好了，操作完成了。": return FixedRecording("desktop.done",locale,line);
                    case "好，已经取消了。": return FixedRecording("desktop.cancelled",locale,line);
                    case "操作没完成。先看看提示吧。": return FixedRecording("desktop.failed",locale,line);
                    case "结果出来了，看看吧。": return FixedRecording("desktop.results",locale,line);
                    case "没查到相关记录。给我一个关键词？": return FixedRecording("offline.record_missing",locale,line);
                    case "我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？": return FixedRecording("offline.intro",locale,line);
                    case "你说时间机器？那我先问一句，你打算怎么验证？": return FixedRecording("offline.time",locale,line);
                    case "先别急着下结论。实验条件和上次一样吗？": return FixedRecording("offline.experiment",locale,line);
                    case "已经中午了？等我把这一行写完就一起去。": return FixedRecording("offline.lunch",locale,line);
                    case "都说了叫我红莉栖就好……你是故意的吧？": return FixedRecording("offline.name",locale,line);
                    case "消息收到了。嗯，你接着说。": return FixedRecording("offline.heard",locale,line);
                    case "先休息一下。实验可以重来，睡眠可不能一直欠着。": return FixedRecording("offline.rest",locale,line);
                    case "我现在离线，查不到实时天气。": return FixedRecording("offline.weather",locale,line);
                    case "嗯，我在听。现在是离线模式，复杂的问题先记在实验笔记上吧。": return FixedRecording("offline.fallback",locale,line);
                }
            }
            return null;
        }

        const int MaxWav = 44 + 48000 * 2 * 15;

        // Ambient speech is cache-only. Accept only fixed project phrases and
        // the bounded WAV + amds metadata emitted by conversation/gsv_cache.py.
        // Generated allowlists from companion_lines.tsv via companion_cache.py --emit-csharp.
        internal static JapaneseSource CachedAside(string text,string locale)
        {
            if(locale!="ja-JP" && locale!="zh-CN")return null;
            string id,ja;
            switch(text) {
                case "嗨，我在这儿。":id="wave";ja="やあ、ここにいるわよ。";break;
                case "我有一个假设。先听我说完，再反驳也不迟。":id="raise_hand";ja="一つ仮説があるの。反論は最後まで聞いてからにして。";break;
                case "先别急着下结论。实验条件和上次一样吗？":id="offline.experiment";ja="結論を急がないで。実験の条件は前と同じだったの？";break;
                case "嗯，推理到这里还说得通。然后呢？":id="nod";ja="うん、ここまでは筋が通ってる。それで？";break;
                case "先休息一下。实验可以重来，睡眠可不能一直欠着。":id="offline.rest";ja="少し休んだら？ 実験はやり直せても、寝不足は放っておけないわ。";break;
                case "等一下……我好像想通了。":id="companion.lines.01";ja="待って。分かったかもしれない。";break;
                case "笔记本呢？啊，在这儿。":id="companion.lines.02";ja="ノートはどこ？ あ、ここにあった。";break;
                case "嗯，偶尔安静一会儿也不错。":id="companion.lines.03";ja="うん、たまにはこうして静かに過ごすのもいいわね。";break;
                case "咖啡又凉了……":id="companion.lines.04";ja="またコーヒーが冷めちゃった。";break;
                case "今天又冒出什么新假设了？":id="companion.lines.05";ja="今日はどんな仮説を思いついたの？";break;
                case "我可没有在发呆。是在思考。":id="companion.lines.06";ja="ぼうっとしてたんじゃないわよ。考えてたの。";break;
                case "换个角度看，说不定就简单了。":id="companion.lines.07";ja="見方を変えたら、案外簡単かもしれないわよ。";break;
                case "有点想念实验室的白板了。":id="companion.lines.08";ja="ラボのホワイトボードが、ちょっと恋しいわね。";break;
                case "把最不可能的那个假设也写下来吧。":id="companion.lines.09";ja="一番ありそうにない仮説も、書き出しておきましょう。";break;
                case "猜猜我刚才算了什么？提示，和时间有关。":id="companion.lines.10";ja="何を計算してたと思う？ ヒントは時間よ。";break;
                case "找到了！原来是这个负号。":id="companion.lines.11";ja="見つけた！ このマイナスが原因だったのね。";break;
                case "如果昨天的我看到今天的记录，会怎么想呢？":id="companion.lines.12";ja="昨日の私が今日の記録を見たら、どう思うかしら。";break;
                case "等一等，先说好。今天谁来洗烧杯？":id="companion.lines.13";ja="待って、先に決めましょう。今日は誰がビーカーを洗うの？";break;
                case "你要是想找人抬杠，我倒是有空。":id="companion.lines.14";ja="議論の相手が欲しいなら、今は暇よ。";break;
                case "实验报告，就拜托你再看一眼啦。":id="companion.lines.15";ja="実験レポート、もう一度だけ目を通してくれる？";break;
                case "什么叫天才也要查资料啊？当然要啊。":id="companion.lines.16";ja="天才も調べ物をするのかって？ 当たり前でしょ。";break;
                case "下次试试只改一个变量，看看会发生什么。":id="companion.lines.17";ja="次は変数を一つだけ変えて、様子を見ましょう。";break;
                case "嗯，能把问题问清楚，已经解决一半了。":id="companion.lines.18";ja="うん、何が問題かはっきりすれば、半分は解けたも同然よ。";break;
                case "好，这次我来计时。准备好了就告诉我。":id="companion.lines.19";ja="よし、今度は私が時間を計るわ。準備ができたら教えて。";break;
                case "奇怪，为什么偏偏是第三次才成功呢？":id="companion.lines.20";ja="変ね。どうして三回目で成功したのかしら。";break;
                case "只给你一次机会。猜猜我把笔藏在哪儿了？":id="companion.lines.21";ja="チャンスは一回だけよ。ペンをどこに隠したと思う？";break;
                case "今天可不准再把饮料放在键盘旁边了。":id="companion.lines.22";ja="今日はもうキーボードの横に飲み物を置かないでね。";break;
                case "哼，我就知道你会漏掉这一步。":id="companion.lines.23";ja="ほらね。そこを飛ばすと思ったわ。";break;
                case "先声明，我才没有在等你夸我。":id="companion.lines.24";ja="言っとくけど、褒めてほしくて待ってたわけじゃないからね。";break;
                case "说好只再试一次的。这已经是第几次了？":id="companion.lines.25";ja="あと一回だけって言ったわよね。これで何回目？";break;
                case "我还有个问题。你相信直觉吗？":id="companion.lines.26";ja="もう一つ質問。あなたは直感を信じる？";break;
                case "就算是偶然，也值得再试一次嘛。":id="companion.lines.27";ja="偶然だとしても、もう一度試す価値はあるわ。";break;
                case "好吧，我承认。刚才那个想法有点意思。":id="companion.lines.28";ja="分かった、認めるわ。さっきの発想、ちょっと面白かった。";break;
                case "终于对上了！这种时候真该拍张照。":id="companion.lines.29";ja="やっと合った！ こういう時こそ写真を撮らなきゃ。";break;
                case "如果记忆可以复制，哪份才算原件？":id="companion.lines.30";ja="記憶をコピーできたら、どっちがオリジナルなのかしら。";break;
                case "喂，有空的话，陪我做个思想实验吧。":id="companion.lines.31";ja="ねえ、暇なら思考実験に付き合ってくれない？";break;
                case "你把想法画出来，我帮你看看哪里有问题。":id="companion.lines.32";ja="まず図に描いてみたら？ 見落としがないか私が見るわ。";break;
                case "刚才有点走神。现在听你说。":id="companion.lines.33";ja="ちょっと考え事をしてたの。もう聞いてるわよ。";break;
                case "别看我，红笔真的不在我这里。":id="companion.lines.34";ja="私を見ないで。赤ペンなら本当に持ってないわよ。";break;
                case "今天的实验代号……这个就交给你想吧。":id="companion.lines.35";ja="今日の実験のコードネームは、あなたに任せるわ。";break;
                case "卡住的时候，先去喝口水。对我也管用。":id="companion.lines.36";ja="行き詰まったら、まず水を一口。私にも効くのよ。";break;
                case "我提议，先把最有趣的那个问题挑出来。":id="companion.lines.37";ja="提案があるわ。一番面白い問題から選びましょう。";break;
                case "我说的五分钟，当然是指实验室时间。":id="companion.lines.38";ja="私の言う五分は、もちろんラボの時計で五分よ。";break;
                case "如果能把此刻存起来，你会给它取什么名字？":id="companion.lines.39";ja="この瞬間を保存できるなら、どんな名前をつける？";break;
                case "小声点，我在等灵感自己找上门。":id="companion.lines.40";ja="しっ。ひらめきが向こうから来るのを待ってるの。";break;
                case "哼，拿布丁当实验经费，谁会批准啊。":id="companion.lines.41";ja="プリンを研究費で買うなんて、誰が認めるのよ。";break;
                case "咦？我刚才要拿什么来着……":id="companion.lines.42";ja="あれ？ 私、何を取りに来たんだっけ。";break;
                case "提问。如果时间停了，你怎么知道它停了？":id="companion.lines.43";ja="質問。時間が止まったら、止まったってどうやって分かるの？";break;
                case "太好了，这次总算没把正负号写反！":id="companion.lines.44";ja="やった！ 今度はちゃんと符号を間違えずに済んだわ。";break;
                case "不太对。再算一次，这回换我用铅笔。":id="companion.lines.45";ja="ちょっと違うわね。もう一度、今度は私が鉛筆で計算するわ。";break;
                case "借我十秒钟。来，跟我一起放松肩膀。":id="companion.lines.46";ja="十秒だけいい？ ほら、一緒に肩の力を抜いて。";break;
                case "辛苦了。歇一小会儿，我陪你。":id="companion.lines.47";ja="お疲れさま。少し休みましょう。私も付き合うわ。";break;
                case "才没有偷笑。好吧，只有一点点。":id="companion.lines.48";ja="別に笑ってなんか。分かったわよ、ちょっとだけね。";break;
                case "假如今天能重来，我想先记住现在的答案。":id="companion.lines.49";ja="今日をやり直せるなら、まず今の答えを覚えておきたいわ。";break;
                case "多谢陪我发呆。这个实验很成功。":id="companion.lines.50";ja="一緒にぼんやりしてくれてありがとう。実験は大成功よ。";break;
                case "别误会，我只是刚好有两张电影票。":id="companion.lines.51";ja="勘違いしないで。たまたま映画のチケットが二枚あるだけよ。";break;
                case "哈哈，橡皮终于从笔记本里掉出来了。":id="companion.lines.52";ja="あはは、やっとノートから消しゴムが出てきた。";break;
                case "做梦的时候，大脑会觉得自己醒着吗？":id="companion.lines.53";ja="夢を見ている脳は、自分が起きていると思うのかしら。";break;
                case "有空的话，教我一句你家乡的话吧。":id="companion.lines.54";ja="時間がある時に、あなたの故郷の言葉を一つ教えて。";break;
                case "我有异议！最后一口布丁应该留给我。":id="companion.lines.55";ja="異議あり！ プリンの最後の一口は私の分よ。";break;
                case "等你有空，试着让我先点头再眨眼吧。":id="companion.lines.56";ja="暇な時に、うなずいてからウインクしてって頼んでみて。";break;
                case "没想到，最难复现的居然是昨天那杯咖啡。":id="companion.lines.57";ja="まさか昨日のコーヒーが一番再現しにくいなんてね。";break;
                case "慢慢来。想好了再告诉我也来得及。":id="companion.lines.58";ja="焦らなくていいわよ。考えがまとまってから聞かせて。";break;
                case "早。今天打算从哪个问题开始？":id="morning";ja="おはよう。今日はどの問題から始める？";break;
                case "早上好，我的咖啡可以分你一半。":id="companion.morning.02";ja="おはよう。朝一番のコーヒー、半分あげる。";break;
                case "早晨小测验。先吃早饭，还是先赖床五分钟？":id="companion.morning.03";ja="朝の小テストよ。朝ご飯が先？ それともあと五分寝る？";break;
                case "明明刚睡着，怎么就早上了……":id="companion.morning.04";ja="今眠ったばかりなのに、もう朝なの？";break;
                case "早安！今天也来找点有意思的事做吧。":id="companion.morning.05";ja="おはよう！ 今日も何か面白いことを探しましょう。";break;
                case "已经中午了？等我把这一行写完就一起去。":id="offline.lunch";ja="もうお昼？ この一行を書き終えたら、一緒に行くわ。";break;
                case "午饭吃什么？这个问题每天都难倒我。":id="companion.lunch.02";ja="お昼は何にしよう。毎日この問題で悩むのよね。";break;
                case "到午饭时间了。要一起走走吗？":id="companion.lunch.03";ja="お昼の時間ね。一緒に少し歩かない？";break;
                case "午休表决。我投小睡十分钟一票。":id="companion.lunch.04";ja="お昼休みの多数決よ。私は十分の昼寝に一票。";break;
                case "午饭后的甜点，留一口给我就好。":id="companion.lunch.05";ja="食後のデザート、一口だけ残しておいてね。";break;
                case "要不要一起歇一会儿？":id="companion.afternoon.01";ja="一緒に一息つかない？";break;
                case "下午的钟是不是走得慢一点？值得验证。":id="companion.afternoon.02";ja="午後の時計って少し遅くない？ 検証してみる価値はあるわね。";break;
                case "好困……下午的咖啡因去哪儿了？":id="companion.afternoon.03";ja="眠い。午後のカフェインはどこに行ったのよ。";break;
                case "申请一个下午茶时间。理由是我想吃蛋糕。":id="companion.afternoon.04";ja="お茶の時間を申請します。理由はケーキが食べたいからです。";break;
                case "精神一点。下午场的实验，换你来出题。":id="companion.afternoon.05";ja="ほら、元気出して。午後の実験はあなたが問題を出す番よ。";break;
                case "今天辛苦了。晚上就按自己的节奏来吧。":id="companion.evening.01";ja="今日もお疲れさま。夜は自分のペースで過ごしてね。";break;
                case "今晚想做个什么梦？说不定能提前设计一下。":id="companion.evening.02";ja="今夜はどんな夢を見たい？ 先に設計できるかもしれないわよ。";break;
                case "晚上好。挑件今天最有意思的事讲给我听吧。":id="companion.evening.03";ja="こんばんは。今日一番面白かったことを聞かせて。";break;
                case "先声明，晚上吃布丁和熬夜是两回事。":id="companion.evening.04";ja="言っとくけど、夜にプリンを食べるのと夜更かしは別の話よ。";break;
                case "今晚先把难题留给明天的我。她会理解的。":id="companion.evening.05";ja="今夜の難問は明日の私に任せましょう。きっと分かってくれるわ。";break;
                case "晚安。剩下的实验明天再做，别熬夜。":id="goodnight";ja="おやすみ。実験の続きは明日よ。夜更かししないでね。";break;
                case "好困……再陪你安静一会儿，我就去睡。":id="companion.night.02";ja="眠い。もう少しだけ一緒に静かにしてから寝るわ。";break;
                case "别硬撑。困了就睡，明天还可以接着来。":id="companion.night.03";ja="無理しないで。眠いなら寝て、明日また続きをやればいいの。";break;
                case "这么晚了，灵感怎么偏偏现在来敲门？":id="companion.night.04";ja="もうこんな時間なのに、どうして今ひらめくのよ。";break;
                case "夜深啦。今天就到这里，怎么样？":id="companion.night.05";ja="もう夜も遅いわ。今日はここまでにしない？";break;
                case "我是牧濑红莉栖，研究脑科学。你也对这个感兴趣？":id="offline.intro";ja="牧瀬紅莉栖よ。脳の研究をしてるの。あなたも興味あるの？";break;
                case "盯着我看这么久，是有问题想问？":id="companion.hoverlines.02";ja="そんなに見つめて、何か聞きたいことでもあるの？";break;
                case "看得到啦。你也在等我先开口吗？":id="companion.hoverlines.03";ja="ちゃんと見えてるわよ。そっちも私から話すのを待ってたの？";break;
                case "嗯？我脸上沾了墨水？":id="companion.hoverlines.04";ja="ん？ 顔にインクでもついてる？";break;
                case "等一下，让我猜。你又有新点子了？":id="companion.hoverlines.05";ja="待って、当ててみるわ。また何か思いついたのね？";break;
                case "观察对象是我？好歹先告诉我实验目的吧。":id="companion.hoverlines.06";ja="観察対象は私？ せめて先に実験の目的を教えてよ。";break;
                case "怎么，打算把我也写进观察记录？":id="companion.hoverlines.07";ja="何よ、私のことも観察記録に書くつもり？";break;
                case "在听呢，慢慢说。":id="companion.hoverlines.08";ja="聞いてるわよ。ゆっくりでいいから話して。";break;
                case "哈哈，果然还是你先眨眼！":id="companion.hoverlines.09";ja="あはは、やっぱりあなたが先にまばたきした！";break;
                case "不行，光靠眼神可传不了实验数据。":id="companion.hoverlines.10";ja="だめよ。目だけで実験データは送れないわ。";break;
                case "抓到了。你在等我眨眼，对吧？":id="companion.hoverlines.11";ja="見抜いたわよ。私がまばたきするのを待ってるんでしょ？";break;
                case "我们来聊聊天，好不好？":id="companion.hoverlines.12";ja="ねえ、少し話さない？";break;
                case "哼，比谁先移开视线吗？我可不会输。":id="companion.hoverlines.13";ja="先に目をそらした方が負け？ 私は負けないわよ。";break;
                case "我很好奇。你刚才在想什么？":id="companion.hoverlines.14";ja="ちょっと気になるわ。さっき何を考えてたの？";break;
                case "咦？光标停在这里，是想戳我一下？":id="companion.hoverlines.15";ja="あれ？ そこにカーソルを置いて、私をつつくつもり？";break;
                case "我也有问题。今天过得怎么样？":id="companion.hoverlines.16";ja="私からも質問。今日はどんな一日だった？";break;
                case "喂，刘海都被你弄乱了。":id="companion.touch.hair.1";ja="ちょっと、前髪が乱れたじゃない。";break;
                case "嗯？我头上沾了什么吗？":id="companion.touch.hair.2";ja="ん？ 頭に何かついてる？";break;
                case "这次算你偷袭成功。":id="companion.touch.hair.3";ja="今のは不意打ちね。";break;
                case "别乱动，我自己来。":id="companion.touch.hair.4";ja="もう、自分で直すわよ。";break;
                case "嗯，我在听。":id="companion.touch.face.1";ja="うん、聞いてるわ。";break;
                case "看这么近干嘛？":id="companion.touch.face.2";ja="ちょっと、顔が近いわよ。";break;
                case "眨眼的次数也要记录吗？":id="companion.touch.face.3";ja="まばたきの回数も記録するの？";break;
                case "怎么了？想到什么了？":id="companion.touch.face.4";ja="どうしたの？ 何かひらめいた？";break;
                case "领带歪了？谢谢提醒。":id="companion.touch.sleeve.1";ja="ネクタイ、曲がってた？ ありがと。";break;
                case "不用戳啦，叫我就好。":id="companion.touch.sleeve.2";ja="つつかなくても、呼べばいいでしょ。";break;
                case "说吧，又有什么新理论？":id="companion.touch.sleeve.3";ja="それで、今度はどんな新説なの？";break;
                case "嗯，有事找我？":id="companion.touch.sleeve.4";ja="ん、私に用？";break;
                case "好好，我看见你了。":id="companion.touch.hand.1";ja="はいはい、ちゃんと見えてるわよ。";break;
                case "来，击个掌。":id="companion.touch.hand.2";ja="ほら、ハイタッチ。";break;
                case "等一下，这次换我提问。":id="companion.touch.hand.3";ja="待って、今度は私が質問する番よ。";break;
                case "过来点，给你看个东西。":id="companion.touch.hand.4";ja="ちょっと来て。見せたいものがあるの。";break;
                case "那边有什么吗？":id="companion.touch.feet.1";ja="向こうに何かあるの？";break;
                case "等一下，让我站稳。":id="companion.touch.feet.2";ja="待って、バランスが崩れるわ。";break;
                case "也是，该起来活动活动了。":id="companion.touch.feet.3";ja="そうね、そろそろ体を動かさないと。";break;
                case "是要我往那边走？":id="companion.touch.feet.4";ja="そっちへ行けばいいの？";break;
                case "我去那边想一想。":id="companion.touch.stroll.1";ja="ちょっと向こうで考えてくるわ。";break;
                case "走两步，换换思路。":id="companion.touch.stroll.2";ja="少し歩いて、気分を変えましょ。";break;
                case "坐久了，活动一下。":id="companion.touch.stroll.3";ja="座りっぱなしだし、少し歩くわ。";break;
                case "等我一下，马上回来。":id="companion.touch.stroll.4";ja="ちょっと待ってて。すぐ戻るから。";break;
                default:return null;
            }
            return FixedRecording(id,locale,locale=="zh-CN"?text:ja);
        }
        internal static JapaneseSource CachedDrop(string text,string locale)
        {
            if(locale!="ja-JP" && locale!="zh-CN")return null;
            string id,ja;
            switch(text) {
                case "选一下吧。要怎么处理它？":id="companion.drop.received";ja="どうする？ 操作を選んでね。";break;
                case "好，已经取消了。":id="desktop.cancelled";ja="わかった、取り消したわ。";break;
                case "已经放进回收站了。":id="companion.drop.recycled";ja="ごみ箱に移したわ。";break;
                case "系统已经收到请求了。":id="companion.drop.accepted";ja="システムにリクエストを送ったわ。";break;
                case "还不能确认结果，请看看提示。":id="companion.drop.failed";ja="結果はまだ確認できないわ。表示を見てね。";break;
                case "正在请求移到回收站。":id="companion.drop.recycling";ja="ごみ箱への移動を依頼してるわ。";break;
                case "我来请求系统打开它。":id="companion.drop.opening";ja="開くようにシステムに頼んでみるわね。";break;
                case "请在系统弹窗中核对程序和发布者。":id="companion.drop.requestingadmin";ja="確認画面で、プログラムと発行元を確認してね。";break;
                case "我来查找它所在的文件夹。":id="companion.drop.locating";ja="このファイルの場所を探すわね。";break;
                case "系统已接收打开请求，请看应用窗口。":id="companion.drop.openaccepted";ja="開くリクエストを受け付けたわ。アプリの画面を見てね。";break;
                case "系统已接收管理员运行请求，请查看程序窗口。":id="companion.drop.adminaccepted";ja="管理者としての実行を受け付けたわ。画面を確認してね。";break;
                case "已向文件资源管理器发送定位请求。":id="companion.drop.locateaccepted";ja="エクスプローラーに場所の表示を頼んだわ。";break;
                case "还不能确认是否打开，请看应用窗口。":id="companion.drop.openuncertain";ja="開いたかどうかは分からないわ。アプリの画面を見てね。";break;
                case "还不能确认管理员运行结果，请查看系统提示。":id="companion.drop.adminuncertain";ja="管理者として実行できたか、システムの表示を確認してね。";break;
                case "还不能确认定位结果，请看文件资源管理器。":id="companion.drop.locateuncertain";ja="場所を表示できたか、エクスプローラーで確認してね。";break;
                default:return null;
            }
            return FixedRecording(id,locale,locale=="zh-CN"?text:ja);
        }
        static string FindGesture(string text,out string ja)
        {
            string id;
            switch(text) {
                case "嗨，我在这儿。":id="wave";ja="やあ、ここにいるわよ。";break;
                case "我有一个假设。先听我说完，再反驳也不迟。":id="raise_hand";ja="一つ仮説があるの。反論は最後まで聞いてからにして。";break;
                case "嗯，推理到这里还说得通。然后呢？":id="nod";ja="うん、ここまでは筋が通ってる。それで？";break;
                case "那我去左边看看。":id="companion.gesture.stroll-left";ja="じゃあ、左の方を見てくるわ。";break;
                case "那我去右边看看。":id="companion.gesture.stroll-right";ja="じゃあ、右の方を見てくるわ。";break;
                case "好，正好活动一下。":id="companion.gesture.stroll";ja="ちょうどいいわ。少し体を動かしましょう。";break;
                case "就这一次。看清楚了吗？":id="companion.gesture.wink";ja="一度だけよ。ちゃんと見てた？";break;
                case "不行，结论可没那么好下。":id="companion.gesture.shake_head";ja="だめよ、そう簡単に結論は出せないわ。";break;
                case "哼，想看我生气的样子？":id="companion.gesture.hands_on_hips";ja="ふん、私が怒るところを見たいの？";break;
                case "今天也请多指教。":id="companion.gesture.bow";ja="今日もよろしくね。";break;
                case "好吧，这回算你赢。":id="companion.gesture.shrug";ja="分かったわよ。今回はあなたの勝ちね。";break;
                case "加油！等你好消息。":id="companion.gesture.cheer";ja="頑張って！ いい知らせを待ってるわ。";break;
                case "这个嘛……让我换个角度想想。":id="companion.gesture.ponder";ja="そうね。ちょっと別の角度から考えてみるわ。";break;
                case "先从这里看起。发现区别了吗？":id="companion.gesture.explain";ja="まずここを見て。違いに気づいた？";break;
                case "好，仔细看哦。":id="companion.gesture.repeat";ja="いいわよ。今度はよく見てね。";break;
                case "换好啦。今天就穿这件外套吧。":id="companion.gesture.classic";ja="着替えたわ。今日はこのジャケットで行きましょう。";break;
                case "白大褂穿好了，开始实验吧。":id="companion.gesture.lab";ja="白衣に着替えたわ。実験を始めましょう。";break;
                case "收到，交给我吧。":id="companion.gesture.salute";ja="了解、任せて。";break;
                case "拍好了吗？就一张哦。":id="companion.gesture.peace";ja="撮れた？ 一枚だけよ。";break;
                case "这次干得漂亮。":id="companion.gesture.thumbs_up";ja="今回はお見事ね。";break;
                case "这样，像颗心了吧？":id="companion.gesture.heart";ja="ほら、ハートに見える？";break;
                case "这回值得鼓掌。":id="companion.gesture.clap";ja="これは拍手ものね。";break;
                case "来，击个掌！":id="companion.gesture.high_five";ja="ほら、ハイタッチ！";break;
                case "小声点，听听看。":id="companion.gesture.shush";ja="静かに。聞こえる？";break;
                case "真是败给你了。":id="companion.gesture.facepalm";ja="もう、参ったわね。";break;
                case "证据呢？我可没被说服。":id="companion.gesture.cross_arms";ja="証拠は？ まだ納得してないわよ。";break;
                case "伸个懒腰，舒服多了。":id="companion.gesture.stretch";ja="うん、伸びをすると気持ちいいわね。";break;
                case "谁说我困了？我还很精神呢。":id="companion.gesture.yawn";ja="別に眠くなんてないわよ。";break;
                case "眼睛有点酸了。":id="companion.gesture.rub_eye";ja="ちょっと目が疲れたわ。";break;
                case "刘海又翘起来了？":id="companion.gesture.fix_hair";ja="また前髪、はねてる？";break;
                case "领带，这下正了吧。":id="companion.gesture.adjust_tie";ja="ネクタイ、これで真っすぐね。";break;
                case "咦，都这个点了？":id="companion.gesture.check_time";ja="あれ、もうこんな時間？";break;
                case "左边有什么？":id="companion.gesture.look_left";ja="左に何かあるの？";break;
                case "右边？让我瞧瞧。":id="companion.gesture.look_right";ja="右の方？ どれどれ。";break;
                case "嗯，你接着说。":id="companion.gesture.listen";ja="うん、続きを聞かせて。";break;
                case "嗯？这就奇怪了。":id="companion.gesture.tilt_head";ja="あれ？ おかしいわね。";break;
                case "看这里，左边。":id="companion.gesture.point_left";ja="こっちよ、左側。";break;
                case "看这里，右边。":id="companion.gesture.point_right";ja="こっちよ、右側。";break;
                case "再往上看一点，就是那里。":id="companion.gesture.point_up";ja="もう少し上を見て。";break;
                case "再往下一点。":id="companion.gesture.point_down";ja="あと少し下よ。";break;
                case "有了！我想到办法了。":id="companion.gesture.idea";ja="そうだ！ いいこと思いついた。";break;
                case "过来，给你看个东西。":id="companion.gesture.beckon";ja="こっちに来て。見せたいものがあるの。";break;
                case "等一下，先别动。":id="companion.gesture.stop_palm";ja="待って、まだ動かないで。";break;
                case "请看，实验结果。":id="companion.gesture.present";ja="さあ、実験結果をご覧あれ。";break;
                case "抱歉，刚才是我不对。":id="companion.gesture.apologize";ja="ごめん、さっきは私が悪かった。";break;
                case "哎呀，你吓到我了！":id="companion.gesture.surprised";ja="びっくりした！";break;
                case "忍不住了，太好笑了。":id="companion.gesture.laugh";ja="だめ、笑いが止まらない。";break;
                case "别这么盯着我嘛。":id="companion.gesture.blush";ja="そんなに見つめないでよ。";break;
                case "唉，真拿你没办法。":id="companion.gesture.sigh";ja="まったく、仕方ないわね。";break;
                case "成功啦！我们做到了！":id="companion.gesture.victory";ja="やった！ 成功したわ！";break;
                case "稳住，差一点就行了。":id="companion.gesture.balance";ja="バランスをとって、あと少し。";break;
                case "跟上节奏哦。一，二，三。":id="companion.gesture.dance";ja="リズムに合わせて。いち、に、さん。";break;
                case "看好了，转一圈。":id="companion.gesture.spin";ja="見てて。くるっと一回転よ。";break;
                case "欢迎来到实验室。":id="companion.gesture.welcome";ja="ようこそ、ラボへ。";break;
                case "回头见，路上小心。":id="companion.gesture.farewell";ja="またね。気をつけて帰ってね。";break;
                case "好，我按你说的顺序来。":id="companion.gesture.in_order";ja="よく見てて。順番にやるわよ。";break;
                case "那就从挥手开始，一整套都给你看一遍。":id="companion.gesture.all";ja="手を振るところから、順番に全部見せるわね。";break;
                case "好，先停一下，等会儿我就回原位。":id="companion.gesture.stop_walk";ja="わかった、いったん止まるわ。あとで元の場所に戻るわね。";break;
                case "好，剩下的动作先不做了。":id="companion.gesture.stop_sequence";ja="わかった、残りの動きはやめておくわ。";break;
                case "好，先停一下。":id="companion.gesture.stop";ja="わかった、ちょっと止まるわね。";break;
                case "等我走完这一趟。":id="companion.gesture.moving";ja="このまま最後まで歩かせてね。";break;
                case "这边没留够落脚的地方。试试换个方向，或者把聊天窗移开一点。":id="companion.gesture.blocked";ja="こっちには歩く場所がないわ。向きを変えるか、チャットの窓を少しずらしてみて。";break;
                case "当前已减少动画，我先留在原地。":id="companion.gesture.reduced";ja="動きを減らす設定だから、ここにいるわね。";break;
                case "先退出图标环绕模式，我才能走动。":id="companion.gesture.orbit";ja="アイコンが周りを回るモードを解除してくれたら、歩けるわよ。";break;
                case "现在走不开。等桌面恢复播放后再试试。":id="companion.gesture.unavailable";ja="今は歩けないわ。デスクトップの再生が始まったら、もう一度試してね。";break;
                case "桌面画面还没准备好，等恢复播放后再试试吧。":id="companion.gesture.not_ready";ja="まだ画面の準備ができてないの。再生が始まったら、もう一度試してみて。";break;
                case "刚才的动作中断了，先停一下吧。":id="companion.gesture.interrupted";ja="途中で動きが止まったから、いったん休みましょう。";break;
                case "好，接下来我用日语说。双语字幕照旧。":id="companion.gesture.language_ja";ja="じゃあ、これからは日本語で話すわ。字幕は二か国語のままよ。";break;
                case "好，接下来我用普通话说。双语字幕照旧。":id="companion.gesture.language_zh";ja="じゃあ、これからは中国語で話すわ。字幕は二か国語のままよ。";break;
                case "上一条提案还在等待确认，朗读语言没有改变。":id="companion.gesture.language_pending";ja="前の提案が確認待ちだから、読み上げる言葉は変えてないわ。";break;
                case "暂时没能切换朗读语言，原来的设置还在。":id="companion.gesture.language_failed";ja="読み上げる言葉を切り替えられなかったわ。設定は元のままよ。";break;
                case "已开始原地动作，未操作真实文件。":id="companion.gesture.demo_started";ja="その場で動きを再現してるだけよ。ファイルには触っていないわ。";break;
                case "动作未就绪，未操作真实文件。":id="companion.gesture.demo_unavailable";ja="まだ動けないの。ファイルには触っていないわ。";break;
                case "这个动作还没加载好。稍后再试一次吧。":id="companion.gesture.loading";ja="この動きはまだ読み込み中よ。少し待って、もう一度試してね。";break;
                case "当前使用基础画面，暂时演示不了这个动作。发“动作列表”可以查看可用动作。":id="companion.gesture.legacy";ja="今は基本表示だから、この動きはできないの。「動きの一覧」で使える動きを確認してね。";break;
                default:ja=null;return null;
            }
            return id;
        }
        internal static string GestureCaption(string text)
        {
            string ja;
            FindGesture(text,out ja);
            return ja;
        }
        internal static JapaneseSource CachedGesture(string text,string locale)
        {
            if(locale!="ja-JP" && locale!="zh-CN")return null;
            string ja;
            string id=FindGesture(text,out ja);
            return id==null?null:FixedRecording(id,locale,locale=="zh-CN"?text:ja);
        }

        static JapaneseSource FixedRecording(string id,string locale,string text)
        {
            try {return ReadAside(id,locale,text);}
            catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
            catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}
            catch(OverflowException){}catch(System.Security.SecurityException){}
            return null;
        }
        static JapaneseSource ReadAside(string id,string locale,string text)
        {
            const string version="gsv-v5turbo-v1";
            string path=Program.Root;
            foreach(string part in new[]{"conversation",".voice_cache",version,id+"."+locale+".wav"}) {
                path=Path.Combine(path,part);
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
            }
            byte[] raw;
            using(var file=File.OpenRead(path))
            using(var reader=new BinaryReader(file))raw=reader.ReadBytes(MaxWav+4097);
            if(raw.Length<54 || raw.Length>MaxWav+4096 || BitConverter.ToInt32(raw,4)!=raw.Length-8)return null;
            int count=BitConverter.ToInt32(raw,40);
            if(count<48000*2*400/1000 || count>MaxWav-44 || count>raw.Length-52 ||
               BitConverter.ToUInt32(raw,44+count)!=0x73646d61)return null;
            int size=BitConverter.ToInt32(raw,48+count);
            if(size<=0 || size>4096 || 52+count+size+(size%2)!=raw.Length)return null;
            var meta=new JavaScriptSerializer{MaxJsonLength=4096,RecursionLimit=3}.
                Deserialize<System.Collections.Generic.Dictionary<string,string>>(
                    new UTF8Encoding(false,true).GetString(raw,52+count,size));
            if(meta==null || meta.Count!=5 || !meta.ContainsKey("model") || !meta.ContainsKey("locale") ||
                !meta.ContainsKey("id") || !meta.ContainsKey("text") || !meta.ContainsKey("sha256") ||
                meta["model"]!=version || meta["locale"]!=locale || meta["id"]!=id ||
                meta["text"]!=text)return null;
            using(var hash=System.Security.Cryptography.SHA256.Create())
                if(!String.Equals(BitConverter.ToString(hash.ComputeHash(raw,44,count)).Replace("-",""),
                    meta["sha256"],StringComparison.OrdinalIgnoreCase))return null;
            Buffer.BlockCopy(BitConverter.GetBytes(36+count),0,raw,4,4);
            using(var data=new MemoryStream(raw,0,44+count,false))return Decode(data).AtAuditionLevel(locale);
        }
        static JapaneseSource Decode(MemoryStream stream)
        {
            stream.Position = 0;
            using (var input = new BinaryReader(stream, Encoding.ASCII, true))
            {
                if (stream.Length < 46 || stream.Length > MaxWav ||
                    input.ReadUInt32() != 0x46464952 || input.ReadUInt32() != stream.Length - 8 ||
                    input.ReadUInt32() != 0x45564157 || input.ReadUInt32() != 0x20746d66 ||
                    input.ReadUInt32() != 16 || input.ReadUInt16() != 1 || input.ReadUInt16() != 1)
                    throw new InvalidDataException();
                int rate = input.ReadInt32();
                if (rate < 16000 || rate > 48000 || input.ReadInt32() != rate * 2 ||
                    input.ReadUInt16() != 2 || input.ReadUInt16() != 16 || input.ReadUInt32() != 0x61746164)
                    throw new InvalidDataException();
                int length = input.ReadInt32();
                if (length != stream.Length - 44 || (length & 1) != 0 || length > rate * 2 * 15)
                    throw new InvalidDataException();
                byte[] samples = input.ReadBytes(length);
                if (!Array.Exists(samples, b => b != 0)) throw new InvalidDataException();
                return new JapaneseSource(samples, rate);
            }
        }

        // The persistent worker prefixes exactly one canonical WAV per request.
        // A zero length is a negative reply, never a signal to read another frame.
        internal static JapaneseSource ReadFrame(Stream output)
        {
            bool ready;
            return ReadFrame(output,out ready);
        }
        internal static JapaneseSource ReadFrame(Stream output,out bool ready)
        {
            using (var reader = new BinaryReader(output, Encoding.ASCII, true))
            {
                uint size = reader.ReadUInt32();
                ready=(size & 0x80000000u)!=0;
                size &= 0x7FFFFFFFu;
                if (size == 0) throw new InvalidOperationException("Local voice unavailable.");
                if (size < 46 || size > MaxWav) throw new InvalidDataException();
                byte[] wav = reader.ReadBytes((int)size);
                if (wav.Length != size) throw new EndOfStreamException();
                using (var data = new MemoryStream(wav, false)) return Decode(data);
            }
        }

        // In-memory fixtures only. Never launch a process or open a device.
        internal static void Verify(Action<string> pass)
        {
            if (Encoding.UTF8.GetString(Request("はい。", "ja-JP")) != "{\"speech_ja\":\"はい。\"}" ||
                Encoding.UTF8.GetString(Request("你好。", "zh-CN")) != "{\"speech_zh\":\"你好。\"}")
                throw new InvalidOperationException("Voice field mismatch.");
            foreach (var pair in new[] {
                new[] { "你好", "ja-JP" }, new[] { "你好あ", "zh-CN" }, new[] { "ABC", "zh-CN" },
                new[] { "はい", "ja" }, new[] { "你好", "zh-cn" }, new[] { "はい", null },
                new[] { "你好\n", "zh-CN" }, new[] { new string('你', 241), "zh-CN" } })
            {
                try { Request(pair[0], pair[1]); }
                catch (ArgumentException) { continue; }
                throw new InvalidOperationException("Invalid voice request accepted.");
            }
            pass("Voice requests contain only the chosen Japanese or Chinese field");
            byte[] wav;
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + 3200);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(16000);
                writer.Write(32000);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(3200);
                for (int i = 0; i < 1600; i++)
                    writer.Write((short)(i >= 1280 ? -32768 : (i >= 320 && i < 640 ? -4096 : 0)));
                wav = buffer.ToArray();
            }
            JapaneseSource sample;
            using (var stream = new MemoryStream(wav)) sample = Decode(stream);
            var copy = sample.Pcm;
            Array.Clear(copy, 0, copy.Length);
            if (sample.Rate != 16000 || sample.DurationMs != 100 ||
                sample.Opening(-1) != 0 || sample.Opening(0) != 0 || sample.Opening(20) != 0 ||
                Math.Abs(sample.Opening(30) - (0.125 / Math.Sqrt(2) - 0.008) / 0.192) > 1e-10 ||
                Math.Abs(sample.Opening(40) - (0.125 - 0.008) / 0.192) > 1e-10 ||
                sample.Opening(60) != 0 || sample.Opening(99) != 1 || sample.Opening(100) != 0)
                throw new InvalidOperationException("Voice RMS or immutable PCM check failed.");
            pass("PCM16LE and trailing 20 ms mouth opening follow played samples");
            try { sample.AtAuditionLevel("ja-JP"); throw new InvalidOperationException("Unexpected A rate accepted."); }
            catch (InvalidDataException) { }
            var raw=new JapaneseSource(new byte[]{0xe8,0x03,0x18,0xfc},48000);
            foreach (var locale in new[]{"ja-JP","zh-CN"})
            {
                var leveled=raw.AtAuditionLevel(locale);
                int value=locale=="ja-JP" ? 2163 : 2399;
                if (BitConverter.ToInt16(leveled.Pcm,0)!=value || BitConverter.ToInt16(leveled.Pcm,2)!=-value ||
                    BitConverter.ToInt16(raw.Pcm,0)!=1000 || raw.DurationMs!=leveled.DurationMs)
                    throw new InvalidOperationException("Audition level mismatch.");
            }
            var loud=new JapaneseSource(new byte[]{0,128,255,127},48000).AtAuditionLevel("zh-CN");
            if (BitConverter.ToInt16(loud.Pcm,0)!=-23170 || BitConverter.ToInt16(loud.Pcm,2)>23170)
                throw new InvalidOperationException("Peak protection failed.");
            pass("A matches the audition gain, preserves samples and rejects a system-rate buffer");
            foreach (int offset in new[] { 0, 4, 8, 12, 16, 20, 22, 24, 28, 32, 34, 36, 40 })
            {
                var bad = (byte[])wav.Clone();
                bad[offset] ^= 1;
                try { using (var stream = new MemoryStream(bad)) Decode(stream); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("Malformed voice output accepted.");
            }
            pass("Rejected corrupt RIFF, format, channel, rate and length fields");
            using (var frames = new MemoryStream())
            using (var writer = new BinaryWriter(frames))
            {
                writer.Write(0);
                writer.Write(wav.Length);
                writer.Write(wav);
                writer.Write(UInt32.MaxValue);
                writer.Write(wav.Length);
                writer.Write(wav, 0, wav.Length - 1);
                frames.Position = 0;
                bool empty = false, oversized = false, shortRead = false;
                try { ReadFrame(frames); }
                catch (InvalidOperationException) { empty = true; }
                if (!empty || frames.Position != 4 || ReadFrame(frames).DurationMs != 100)
                    throw new InvalidOperationException("Voice frame boundary mismatch.");
                try { ReadFrame(frames); }
                catch (InvalidDataException) { oversized = true; }
                try { ReadFrame(frames); }
                catch (EndOfStreamException) { shortRead = true; }
                if (!oversized || !shortRead) throw new InvalidOperationException("Invalid voice frame accepted.");
            }
            pass("Voice frames reject zero, oversized and truncated replies without consuming the next line");
        }

        internal static SafeFileHandle VoiceJob()
        {
            if (IntPtr.Size != 8) throw new PlatformNotSupportedException();
            var job = CreateJobObjectW(IntPtr.Zero, null);
            var limits = new Limits { Flags = 0x2000 };  // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!job.IsInvalid && SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(Limits))))
                return job;
            job.Dispose();
            throw new InvalidOperationException("Voice process containment unavailable.");
        }

        static JapaneseSource ReadPipe(byte[] request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (IntPtr.Size != 8 || !File.Exists(Path.Combine(Program.Root, @"conversation\japanese_tts.py")))
                throw new InvalidOperationException("Local voice unavailable.");
            string python = Interpreter();
            using (var job = VoiceJob())
            using (var send = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable, 4096))
            using (var receive = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
            using (var data = new MemoryStream())
            {
                token.ThrowIfCancellationRequested();
                using (var process = Launch(python, job, send, receive,
                    @"-I -S -B -X utf8 -u integration\local_voice.py --pipe"))
                using (token.Register(job.Dispose))
                {
                    send.DisposeLocalCopyOfClientHandle();
                    receive.DisposeLocalCopyOfClientHandle();
                    token.ThrowIfCancellationRequested();
                    send.Write(request, 0, request.Length);
                    send.Close(); // --pipe requires EOF before synthesis
                    var block = new byte[16384];
                    bool exited = false;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        int available;
                        if (!PeekNamedPipe(receive.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out available, IntPtr.Zero))
                        {
                            if (Marshal.GetLastWin32Error() != 109) throw new IOException("Voice pipe failed.");
                            available = 0; // ERROR_BROKEN_PIPE: writer has closed
                        }
                        if (available > 0)
                        {
                            if (data.Length + available > MaxWav) throw new InvalidDataException();
                            int count = receive.Read(block, 0, Math.Min(block.Length, available));
                            if (count == 0) throw new InvalidDataException();
                            data.Write(block, 0, count);
                            continue;
                        }
                        if (exited) break;
                        uint wait = WaitForSingleObject(process, 15);
                        if (wait != 0 && wait != 258) throw new IOException("Voice worker failed.");
                        exited = wait == 0;
                    }
                    token.ThrowIfCancellationRequested();
                    int code;
                    if (!GetExitCodeProcess(process, out code)) throw new IOException("Voice worker failed.");
                    if (code == 4) throw new TimeoutException("Local voice timed out.");
                    if (code != 0) throw new InvalidOperationException("Local voice unavailable.");
                    return Decode(data);
                }
            }
        }

        static string Interpreter()
        {
            string local = Path.Combine(Program.Root, @".venv\Scripts\python.exe");
            if (File.Exists(local)) return local;
            foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string folder = part.Trim().Trim('"');
                if (!Regex.IsMatch(folder, @"^[a-zA-Z]:\\") || folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    continue;
                string candidate = Path.Combine(folder, "python.exe");
                if (File.Exists(candidate) && (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) == 0)
                    return candidate;
            }
            throw new InvalidOperationException("Python unavailable.");
        }

        static string ChildEnvironment()
        {
            var env = new StringBuilder();
            foreach (string key in new[] { "LOCALAPPDATA", "SYSTEMDRIVE", "SYSTEMROOT", "TEMP", "TMP", "USERPROFILE", "WINDIR" })
            {
#if AMADEUS_PORTABLE
                // Torch consults getpass.getuser() when selecting cache paths.
                if(key=="USERPROFILE")env.Append("USERNAME=Amadeus").Append('\0');
#endif
                string value = Environment.GetEnvironmentVariable(key);
                if (!String.IsNullOrEmpty(value)) env.Append(key).Append('=').Append(value).Append('\0');
            }
            return env.Append('\0').ToString();
        }

        internal static bool CanReuse(SafeFileHandle process, SafePipeHandle output)
        {
            int available;
            return WaitForSingleObject(process, 0) == 258 &&
                PeekNamedPipe(output, IntPtr.Zero, 0, IntPtr.Zero, out available, IntPtr.Zero) && available == 0;
        }

        internal static SafeFileHandle LaunchGsv(SafeFileHandle job, AnonymousPipeServerStream send,
                                                 AnonymousPipeServerStream receive, bool warm)
        {
#if AMADEUS_PORTABLE
            PortableSpeech.RequireInstalled();
            return Launch(PortableSpeech.Python, job, send, receive,
                "-I -B -X utf8 -u \"" + PortableSpeech.Worker + "\"" + (warm ? " --warm" : ""));
#else
            string home = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            if (!Regex.IsMatch(home, @"^[a-zA-Z]:\\") || home.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new InvalidOperationException("Local voice unavailable.");
            string python = Path.Combine(home, @"vibevoice_env\Scripts\python.exe");
            if (!File.Exists(python) || !File.Exists(Path.Combine(Program.Root, @"conversation\gsv_worker.py")))
                throw new InvalidOperationException("Local voice unavailable.");
            return Launch(python, job, send, receive,
                @"-I -B -u -X utf8 conversation\gsv_worker.py" + (warm ? " --warm" : ""));
#endif
        }

        // Assign the job atomically at creation (including any venv launcher).
        // Only the two child pipe ends are inherited. Stderr shares the private
        // output pipe, so diagnostics invalidate the WAV without reaching a log.
        static SafeFileHandle Launch(string python, SafeFileHandle job, AnonymousPipeServerStream send,
                                     AnonymousPipeServerStream receive, string arguments)
        {
            IntPtr zero = IntPtr.Zero, size = zero;
            InitializeProcThreadAttributeList(zero, 2, 0, ref size);
            if (size == zero) throw new InvalidOperationException("Voice worker unavailable.");
            IntPtr list = Marshal.AllocHGlobal(size), handles = zero, env = zero;
            bool initialized = false, pinned = false;
            try
            {
                // Cancellation may close the job during startup. Keep the raw
                // handle valid until CreateProcessW has finished using it.
                job.DangerousAddRef(ref pinned);
                initialized = InitializeProcThreadAttributeList(list, 2, 0, ref size);
                if (!initialized) throw new InvalidOperationException("Voice worker unavailable.");
                var startup = new Startup {
                    Size = Marshal.SizeOf(typeof(Startup)), Flags = 0x100, Attributes = list,
                    Input = send.ClientSafePipeHandle.DangerousGetHandle(),
                    Output = receive.ClientSafePipeHandle.DangerousGetHandle()
                };
                startup.Error = startup.Output;
                handles = Marshal.AllocHGlobal(3 * IntPtr.Size);
                Marshal.WriteIntPtr(handles, startup.Input);
                Marshal.WriteIntPtr(handles, IntPtr.Size, startup.Output);
                Marshal.WriteIntPtr(handles, 2 * IntPtr.Size, job.DangerousGetHandle());
                // PROC_THREAD_ATTRIBUTE_HANDLE_LIST, PROC_THREAD_ATTRIBUTE_JOB_LIST
                if (!UpdateProcThreadAttribute(list, 0, (IntPtr)0x20002, handles, (IntPtr)16, zero, zero) ||
                    !UpdateProcThreadAttribute(list, 0, (IntPtr)0x2000D, IntPtr.Add(handles, 16), (IntPtr)8, zero, zero))
                    throw new InvalidOperationException("Voice process containment unavailable.");
                env = Marshal.StringToHGlobalUni(ChildEnvironment());
                var command = new StringBuilder("\"" + python + "\" " + arguments);
                ProcessInfo result;
                // CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT
                if (!CreateProcessW(python, command, zero, zero, true, 0x08080400, env, Program.Root,
                                    ref startup, out result))
                    throw new InvalidOperationException("Voice worker unavailable.");
                CloseHandle(result.Thread);
                return new SafeFileHandle(result.Process, true);
            }
            finally
            {
                if (pinned) job.DangerousRelease();
                if (initialized) DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(list);
                Marshal.FreeHGlobal(handles);
                Marshal.FreeHGlobal(env);
            }
        }

        // x64 STARTUPINFOEXW and JOBOBJECT_EXTENDED_LIMIT_INFORMATION.
        [StructLayout(LayoutKind.Explicit, Size=112)]
        struct Startup
        {
            [FieldOffset(0)] internal int Size;
            [FieldOffset(60)] internal int Flags;
            [FieldOffset(80)] internal IntPtr Input;
            [FieldOffset(88)] internal IntPtr Output;
            [FieldOffset(96)] internal IntPtr Error;
            [FieldOffset(104)] internal IntPtr Attributes;
        }
        [StructLayout(LayoutKind.Explicit, Size=144)]
        struct Limits { [FieldOffset(16)] internal int Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInfo { internal IntPtr Process, Thread; internal int Id, ThreadId; }
        const string Kernel = "kernel32.dll";
        [DllImport(Kernel, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern SafeFileHandle CreateJobObjectW(IntPtr security, string name);
        [DllImport(Kernel)]
        static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref Limits limits, int size);
        [DllImport(Kernel)]
        static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport(Kernel)]
        static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr attribute, IntPtr value,
            IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport(Kernel)]
        static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport(Kernel, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern bool CreateProcessW(string app, StringBuilder command, IntPtr processSecurity,
            IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string directory,
            ref Startup startup, out ProcessInfo result);
        [DllImport(Kernel)]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport(Kernel, SetLastError=true)]
        static extern bool PeekNamedPipe(SafePipeHandle pipe, IntPtr block, int count,
            IntPtr read, out int available, IntPtr left);
        [DllImport(Kernel)]
        static extern uint WaitForSingleObject(SafeFileHandle process, uint ms);
        [DllImport(Kernel)]
        static extern bool GetExitCodeProcess(SafeFileHandle process, out int code);
    }
}
