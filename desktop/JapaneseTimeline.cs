using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class Stage
    {
        internal void Mouth(bool active, double level)
        {
            if (disposed || !Ready || !Animated2D || View.IsDisposed || Paused || Core.Source!=Url) return;
            Core.PostWebMessageAsJson(json.Serialize(new { type="mouth", active, open=level }));
        }
    }

    internal sealed partial class ControlWindow
    {
        bool soundEnabled, silentVoiceTest, useGsv, useMiniVoice;
        readonly GsvPipe gsv=new GsvPipe();
        string voiceLocale="ja-JP";
        readonly System.Windows.Forms.Timer mouthTick=new System.Windows.Forms.Timer{Interval=30};
        readonly Stopwatch simulatedPlayback=new Stopwatch();
        JapaneseSource audioSource;
        LocalJapaneseAudio output;
        Task releasing=Task.FromResult(0);
        CancellationTokenSource preparingVoice;
        State captionFrame, fullVoiceReply;
        string[] pieces, japanesePieces;
        int activePart, voiceGeneration;
        string activeVoiceId;
        string lastVoiceStatus="本次启动尚未播放";

        static string VoiceLabel(bool enabled,bool role,string locale)
        {
            if (!enabled) return "静音";
#if AMADEUS_PORTABLE
            return (role ? "红莉栖（A）" : "仅字幕")+
#else
            return (role ? "红莉栖（A）" : "Windows 测试音")+
#endif
                   (locale=="ja-JP" ? " · 日语" : " · 普通话");
        }

        void VoiceSubmitted(bool role,string locale,int rate)
        {
            // Update after the output driver accepted the buffer. Never retain
            // the spoken text, input, timestamps, session or audio on disk.
            lastVoiceStatus="上次播放 · "+VoiceLabel(true,role,locale)+" · "+
                (rate/1000.0).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" kHz";
        }

        // Keep these independent of voice-v1.txt. Changing volume or
        // idle reactions must never turn on a muted or unapproved voice.
        const string VoiceOptionsFile="voice-options-v1.txt";
        bool ambientVoiceEnabled=true;
        partial void RestoreVoiceOptions()
        {
            LocalJapaneseAudio.Volume=100;
            ambientVoiceEnabled=true;
            try {
                var path=VoiceChoicePath(VoiceOptionsFile);
                if(!System.IO.File.Exists(path) || new System.IO.FileInfo(path).Length>16)return;
                string[] pair=System.IO.File.ReadAllText(path).Split(':');
                int gain;
                if(pair.Length!=2 || (pair[1]!="on" && pair[1]!="off") ||
                    !Int32.TryParse(pair[0],System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,out gain) ||
                    gain<25 || gain>100 || gain%25!=0)return;
                LocalJapaneseAudio.Volume=gain;
                ambientVoiceEnabled=pair[1]=="on";
            } catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        }
        void ChangeVoiceOptions(int level,bool asides)
        {
            if(closed || level<25 || level>100 || level%25!=0)return;
            LocalJapaneseAudio.Volume=level;
            ambientVoiceEnabled=asides;
            if(!asides)StopPassiveCue();
            if(RememberVoice && !SaveVoiceChoice(
                level.ToString(System.Globalization.CultureInfo.InvariantCulture)+(asides?":on":":off"),VoiceOptionsFile))
                PreferenceNotice("只调整了本次的音量与闲时语音，下次启动可能恢复之前的设置。");
        }

        ToolStripMenuItem VoiceMenu()
        {
            var root=new ToolStripMenuItem();
            Action refresh=()=>{
                string label=useMiniVoice?"MiniMax · 普通话":"本机朗读 · "+
                    VoiceLabel(soundEnabled,useGsv,voiceLocale)+(soundEnabled && useGsv?" · "+gsv.ModelLabel:"");
                if(root.IsDisposed || root.Text==label)return;
                // Updating an item's text during a nested drop-down can synchronously
                // reflow the parent context menu. Repaint the label now and let the
                // next ordinary menu layout handle any change in preferred size.
                var menu=root.Owner as ContextMenuStrip;
                if(menu==null || menu.IsDisposed) {root.Text=label;return;}
                menu.SuspendLayout();
                try {root.Text=label;}
                finally {menu.ResumeLayout(false);}
                root.Invalidate();
            };
            // Authorization and settings can change after the tray is created.
            ContextMenuStrip owner=null;
            System.ComponentModel.CancelEventHandler opening=(s,e)=>refresh();
            root.OwnerChanged+=(s,e)=>{
                if(owner!=null)owner.Opening-=opening;
                owner=root.Owner as ContextMenuStrip;
                if(owner!=null)owner.Opening+=opening;
                refresh();
            };
            Action<string,bool> choose=(locale,role)=>{ SelectVoice(locale,role); refresh(); };
            refresh();
            var silent=new ToolStripMenuItem("静音",null,(s,e)=>choose("",false));
            var aJa=new ToolStripMenuItem("日语 · 红莉栖（A）",null,(s,e)=>choose("ja-JP",true));
            var aZh=new ToolStripMenuItem("普通话 · 红莉栖（A）",null,(s,e)=>choose("zh-CN",true));
#if AMADEUS_PORTABLE
            var install=new ToolStripMenuItem(PortableSpeech.InstallLabel,null,(s,e)=>InstallPortableVoice());
#else
            var system=new ToolStripMenuItem("调试 · Windows 测试音");
            var ja=new ToolStripMenuItem("日语 · Windows 测试音",null,(s,e)=>choose("ja-JP",false));
            var zh=new ToolStripMenuItem("普通话 · Windows 测试音",null,(s,e)=>choose("zh-CN",false));
            system.DropDownItems.AddRange(new ToolStripItem[]{ja,zh});
#endif
            var last=new ToolStripMenuItem{Enabled=false};
            var availability=new ToolStripMenuItem{Name="voice-cache",Enabled=false};
            var aside=new ToolStripMenuItem("闲时语音",null,(s,e)=>ChangeVoiceOptions(LocalJapaneseAudio.Volume,!ambientVoiceEnabled)) {
                Name="voice-asides",ToolTipText="关闭后保留闲时动作和字幕。只在选择本机角色语音且开启闲时互动后发声。"
            };
            var volume=new ToolStripMenuItem{Name="voice-volume",ToolTipText="只调整 Amadeus，从下一段语音起生效。"};
            foreach(int level in new[]{25,50,75,100}) {
                int n=level;
                volume.DropDownItems.Add(new ToolStripMenuItem(n+"%",null,(s,e)=>ChangeVoiceOptions(n,ambientVoiceEnabled)){
                    Name="voice-volume-"+n,Tag=n
                });
            }
            root.DropDownItems.AddRange(new ToolStripItem[]{aJa,aZh,silent,new ToolStripSeparator(),
                volume,aside,new ToolStripSeparator(),availability,last});
#if AMADEUS_PORTABLE
            root.DropDownItems.Add(install);
#else
            root.DropDownItems.Add(system);
#endif
            // Refresh status only while the menu is open. Probe one actual
            // checksummed project greeting off the UI thread, never send text to a model.
            int revision=0;
            var clock=new System.Windows.Forms.Timer{Interval=850};
            clock.Tick+=(s,e)=>refresh();
            root.DropDownClosed+=(s,e)=>{revision++;clock.Stop();};
            root.Disposed+=(s,e)=>{revision++;clock.Dispose();};
            root.DropDownOpening+=async (s,e)=>{
                int ticket=++revision;
                bool role=soundEnabled && useGsv && !useMiniVoice;
                availability.Visible=role;
                if(!role)return;
                clock.Start();
                availability.Text="正在检查固定语音…";
                string language=voiceLocale;
                bool ok=false;
                try {
                    ok=await System.Threading.Tasks.Task.Run(() =>
                        JapaneseSource.CachedAside("嗨，我在这儿。",language)!=null);
                } catch(Exception) {}
                if(ticket==revision && !closed && !root.IsDisposed && language==voiceLocale)
                    availability.Text=ok?"固定语音可用 · 问候已校验":"固定问候不可用 · 请检查本机语音缓存";
            };
            root.DropDownOpening+=(s,e)=>{
                refresh();
                last.Text=lastVoiceStatus;
                volume.Text="朗读音量 · "+LocalJapaneseAudio.Volume+"%";
                foreach(ToolStripMenuItem choice in volume.DropDownItems)
                    choice.Checked=(int)choice.Tag==LocalJapaneseAudio.Volume;
                aside.Checked=ambientVoiceEnabled;
                silent.Checked=!soundEnabled;
                aJa.Checked=soundEnabled && useGsv && voiceLocale=="ja-JP";
                aZh.Checked=soundEnabled && useGsv && !useMiniVoice && voiceLocale=="zh-CN";
#if AMADEUS_PORTABLE
                install.Visible=!PortableSpeech.Installed;
                install.Text=PortableSpeech.InstallLabel;
                install.Enabled=!PortableSpeech.Installing;
#else
                ja.Checked=soundEnabled && !useGsv && voiceLocale=="ja-JP";
                zh.Checked=soundEnabled && !useGsv && voiceLocale=="zh-CN";
                system.Checked=ja.Checked || zh.Checked;
#endif
            };
            return root;
        }

        // Only split at text-element boundaries. Prefer Chinese clause boundaries.
        static string[] Subtitles(string text)
        {
            var split=new List<string>();
            string part="";
            var chars=System.Globalization.StringInfo.GetTextElementEnumerator(text);
            int count=0;
            while(chars.MoveNext())
            {
                string c=chars.GetTextElement();
                part+=c;
                if (++count>=24 || "。！？\n".Contains(c)) {
                    if (part.Trim().Length>0) split.Add(part.Trim());
                    count=0;
                    part="";
                }
            }
            if(part.Trim().Length>0) split.Add(part.Trim());
            return split.ToArray();
        }

        bool CanVoice(int id)
        {
            bool direct=Program.Native && covered && DirectChatOpen;
            return !closed && !switching && Program.Local && id==generation && !manual && (!covered || direct) &&
                (Program.Verify ? Program.WallCheck && silentVoiceTest : soundEnabled) &&
                Player!=null && Player.Ready && Player.Animated2D && (!Player.Paused || direct);
        }

        // Synthesis returns audio on a private pipe. Only the trusted, owned final turn
        // is eligible. No submitted input, button name, local query or model proposal.
        async Task<bool> BeginVoice(State answer,int id,CancellationToken cancellation,string requestedLocale=null)
        {
            string locale=requestedLocale??voiceLocale, key=conversation.TurnId;
            string line=locale=="zh-CN" ? conversation.SpeechZh : conversation.SpeechJa;
            if (!CanVoice(id) || answer.state!="speaking" || String.IsNullOrWhiteSpace(line) ||
                locale!=conversation.SpokenLanguage || String.IsNullOrEmpty(key)) return false;
            if(useMiniVoice && locale!="zh-CN") {
                lastVoiceStatus="本次日语朗读失败 · 请在人物与语音中选择本机日语";
                return false;
            }
            if (useGsv && !Program.Verify)
                return await BeginGsv(answer,id,key,locale,conversation.Phrase,cancellation);
            var pending=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            preparingVoice=pending;
            LocalJapaneseAudio device=null;
            try
            {
                var clip=await JapaneseSource.Synthesize(line,locale,pending.Token);
                await releasing;
                if (!CanVoice(id) || key!=conversation.TurnId || pending.IsCancellationRequested) return false;
                if (!Program.Verify)
                {
                    device=new LocalJapaneseAudio(clip.Pcm,clip.Rate);
                    releasing=device.Completion; // covers cancellation while Start is still pending
                    using (pending.Token.Register(device.Stop)) await device.Start();
                    if (CanVoice(id) && !pending.IsCancellationRequested && key==conversation.TurnId)
                        VoiceSubmitted(false,locale,clip.Rate);
                }
                if (!CanVoice(id) || key!=conversation.TurnId || pending.IsCancellationRequested) return false;
                pieces=Subtitles(answer.text);
                japanesePieces=Subtitles(answer.Japanese);
                // Keep unequal translations together rather than pairing unrelated clauses.
                if (pieces.Length!=japanesePieces.Length) {
                    pieces=new[]{answer.text}; japanesePieces=new[]{answer.Japanese};
                }
                if (pieces.Length<1) return false;
                voiceGeneration=id;
                activeVoiceId=key;
                activePart=0;
                audioSource=clip;
                output=device; device=null;
                fullVoiceReply=answer;
                if (Program.Verify) simulatedPlayback.Restart();
                captionFrame=current=new State("speaking",answer.action,pieces[0],japanesePieces[0]);
                StartSpokenPart(answer,0,1,answer.text);
                idleAt=0;
                busy=false;
                Caption.Text=current.text;
                Player.Mouth(true,0);
                RefreshState();
                mouthTick.Tick+=UpdateVoice;
                mouthTick.Start();
                return true;
            }
            catch (Exception ex)
            {
                if(!pending.IsCancellationRequested && id==generation)
                    lastVoiceStatus="本机朗读失败 · 仅显示字幕";
                if (Program.WallCheck && !pending.IsCancellationRequested)
                    Check.Write("Voice preparation unavailable: "+ex.GetType().Name);
                if (voiceGeneration==id) StopVoice(true);
                return false;
            }
            finally
            {
                if(device!=null) { device.Stop(); device.Dispose(); }
                if(preparingVoice==pending) preparingVoice=null;
                pending.Dispose();
            }
        }

        void UpdateVoice(object sender,EventArgs args)
        {
            try
            {
                if (audioSource==null || !CanVoice(voiceGeneration) || activeVoiceId!=conversation.TurnId ||
                    current!=captionFrame)
                { StopVoice(true); return; }
                if (!Program.Verify && (output==null || output.Failed)) {
                    lastVoiceStatus="音频设备播放失败 · 仅显示字幕";PreserveVoiceCaption();return;
                }
                AdvanceSpokenPart(Program.Verify?(int)simulatedPlayback.ElapsedMilliseconds:output.PositionMs);
                if (useGsv && !Program.Verify) {
                    // The sequencer owns completion. A delayed next chunk must never
                    // advance subtitles or animate the mouth on a timer.
                    Player.Mouth(true,output.Completed || output.Stopped ? 0 : audioSource.Opening(output.PositionMs));
                    return;
                }
                if (!Program.Verify && (output.Completed || output.Stopped)) {
                    StopVoice(true,output.Completed && !output.Stopped); return;
                }
                int ms=Program.Verify ? (int)simulatedPlayback.ElapsedMilliseconds : output.PositionMs;
                if (ms>=audioSource.DurationMs) { StopVoice(true,true); return; }
                int i=Math.Min(pieces.Length-1,(int)((long)ms*pieces.Length/audioSource.DurationMs));
                if (i!=activePart)
                {
                    activePart=i;
                    captionFrame=current=new State("speaking","none",pieces[i],japanesePieces[i],fullVoiceReply.action);
                    Caption.Text=current.text;
                    RefreshState();
                }
                if (audioSource!=null) Player.Mouth(true,audioSource.Opening(ms));
            }
            catch (Exception) { PreserveVoiceCaption(); }
        }

        void PreserveVoiceCaption()
        {
            var reply = fullVoiceReply;
            if (reply == null || current != captionFrame || !CanVoice(voiceGeneration) ||
                activeVoiceId != conversation.TurnId) { StopVoice(true); return; }
            StopVoice(false);
            // A driver can fail after the first subtitle. Do not replay the gesture.
            current = new State("speaking", "none", reply.text, reply.Japanese);
            Caption.Text = current.text;
            idleAt = clock.ElapsedMilliseconds + Math.Min(15000, Math.Max(3200, 200 * current.text.Length));
            RefreshState();
        }

        void StopVoice(bool clear,bool naturalEnd=false)
        {
            string continuing=naturalEnd && fullVoiceReply!=null ? fullVoiceReply.action : null;
            StopDropSpeech();
            AmbientPlayback(null);
            EndSpokenTurn();
            if (preparingVoice!=null && !preparingVoice.IsCancellationRequested) preparingVoice.Cancel();
            if (closed) gsv.Dispose();
            else if (manual || switching) gsv.Reset();
            if (audioSource==null && output==null) return;
            mouthTick.Stop();
            mouthTick.Tick-=UpdateVoice;
            simulatedPlayback.Reset();
            if (output!=null)
            {
                output.Stop(); output.Dispose(); releasing=output.Completion; output=null;
            }
            audioSource=null;activeVoiceId=null;pieces=japanesePieces=null;fullVoiceReply=null;
            try { if(!closed && Player!=null) Player.Mouth(false,0); }
            catch(InvalidOperationException) { }
            catch(System.Runtime.InteropServices.COMException) { }
            if(clear && current==captionFrame && !closed)
            {
                idleAt=0;
                current=new State("idle",continuing:continuing); Caption.Clear();
                RefreshState();
            }
            captionFrame=null;
        }
    }
}
