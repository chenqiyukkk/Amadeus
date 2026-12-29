using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Amadeus
{
    internal sealed class SpeechPart
    {
        internal readonly string Line, Zh, Ja;
        SpeechPart(string line, string zh, string ja) { Line=line; Zh=zh; Ja=ja; }
        internal static SpeechPart[] Mandarin(string[] parts,string zh,string ja)
        {
            if(parts==null || parts.Length==0 || String.Concat(parts)!=zh)throw new ArgumentException();
            var result=new SpeechPart[parts.Length];
            for(int i=0;i<parts.Length;i++)
                result[i]=new SpeechPart(parts[i],parts[i],parts.Length==1?ja:null);
            return result;
        }

        // Wait for a complete, validated bilingual answer. Never send a partial
        // cloud response or a raw command into either voice engine.
        static bool Speakable(string s, bool japanese)
        {
            return Regex.IsMatch(s,japanese ? "[ぁ-ゖァ-ヺｦ-ﾝ]" : "[一-鿿]");
        }

        static List<string> Divide(string line, bool japanese)
        {
            var list=new List<string>();
            int first=0, count=0, boundary=0;
            var elements=StringInfo.GetTextElementEnumerator(line);
            while (elements.MoveNext())
            {
                string c=elements.GetTextElement();
                int end=elements.ElementIndex+c.Length;
                count++;
                bool stop="。！？!?；;".Contains(c);
                bool clause="、，, ".Contains(c);
                if (clause && count>=6) boundary=end;
                if (end<line.Length && "。！？!?…」』）”".IndexOf(line[end])>=0) continue;
                if (!stop && !(clause && count>=10 && line.Length-end>=6) && count<28) continue;
                int cut=!stop && count>=28 && boundary>first ? boundary : end;
                if (line.Length-cut<4 || cut-first<5) continue;
                string piece=line.Substring(first,cut-first);
                if (!Speakable(piece,japanese)) continue;
                list.Add(piece);
                first=cut; count=end-cut; boundary=0;
            }
            string tail=line.Substring(first);
            if (list.Count>0 && !Speakable(tail,japanese)) list[list.Count-1]+=tail;
            else list.Add(tail);
            return list;
        }

        internal static SpeechPart[] Build(string zh,string ja,string locale,bool cached)
        {
            if (locale!="zh-CN" && locale!="ja-JP") throw new ArgumentException("Voice locale");
            if (String.IsNullOrWhiteSpace(zh) || String.IsNullOrWhiteSpace(ja) ||
                zh.Length>240 || ja.Length>240 || !Speakable(zh,false) || !Speakable(ja,true) ||
                Speakable(zh,true) || Regex.IsMatch(zh+ja,@"[\p{C}<>/\\:]|[^\S \u3000]"))
                throw new ArgumentException("Voice line");
            bool japanese=locale=="ja-JP";
            if (cached) return new[]{new SpeechPart(japanese ? ja : zh,zh,ja)};
            var z=Divide(zh,false);
            var j=Divide(ja,true);
            var spoken=japanese ? j : z;
            var parts=new SpeechPart[spoken.Count];
            for (int i=0;i<parts.Length;i++)
            {
                // When counts differ, keep the bilingual answer intact.
                bool aligned=z.Count==j.Count;
                parts[i]=new SpeechPart(spoken[i].Trim(),aligned ? z[i].Trim() : zh,aligned ? j[i].Trim() : ja);
            }
            return parts;
        }
    }

    internal static class GsvSequence
    {
        // One currently playing buffer and at most one in preparation. The
        // callback returns once submitted, carrying the actual device completion.
        internal static async Task Run<T>(SpeechPart[] parts, Func<string,Task<T>> render,
            Func<T,SpeechPart,int,Task<Task>> submit, Task previous, CancellationToken token)
        {
            for (int i=0;i<parts.Length;i++)
            {
                token.ThrowIfCancellationRequested();
                // A failed prefetch should not cut the currently playing phrase.
                // Cancellation still resets the device through StopVoice.
                Task<T> rendering=render(parts[i].Line);
                await Task.WhenAll(previous,rendering);
                token.ThrowIfCancellationRequested();
                previous=await submit(rendering.Result,parts[i],i);
            }
            await previous;
            token.ThrowIfCancellationRequested();
        }

    }
}
