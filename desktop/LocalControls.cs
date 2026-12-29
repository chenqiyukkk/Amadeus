using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amadeus
{
    internal sealed partial class ControlWindow
    {
        LocalService backend;
        bool inhibitMemory;
        string database { get { return Path.Combine(Program.Data, "profile.sqlite3"); } }
        string flag { get { return Path.Combine(Program.Data, "memory-enabled"); } }
        bool optedIn { get { return File.Exists(flag); } }
        bool LocalAlive { get { return backend != null && backend.Running; } }
        internal int ServiceId { get { return LocalAlive ? backend.Id : 0; } }

        void StopService()
        {
            gsv.Reset();
            if(conversation!=null)conversation.SpeechApproved=false;
            if(useMiniVoice)SelectVoice("",remember:false);
            if (backend == null) return;
            var old = backend;
            backend = null;
            old.Dispose();
            if (Program.NativeTest && old.Port!=0) {
                NativeReport.Write("owned service exit clean="+old.CleanShutdown);
                if(!old.CleanShutdown)Program.NativePassed=false;
            }
            else if (Program.Verify && Program.Local && old.Port != 0)
            {
                Check.Write(old.CleanShutdown ? "PASS Child exit clean" : "FAIL Child exited without normal shutdown");
                if (!old.CleanShutdown) Check.Passed = false;
            }
        }

        void LostService()
        {
            gsv.Reset();
            conversation.SpeechApproved=false;
            if(useMiniVoice)SelectVoice("",remember:false);
            if(Program.Native){ liveProvider=null; serviceFault="stopped"; }
            if (service) Caption.Text = "本机服务已退出，已转到离线演示。可点「离线演示」重连。";
            service = false;
            mode.Text = "离线演示 ▾";
            memoryButton.Text = optedIn ? "记忆 · 停 ▾" : "记忆 · 关 ▾";
        }

        async Task StartLocal(int preferred = 18765,bool privateFixture=false)
        {
            configuration=null;cloudVerified=false;
            if(Program.NativeTest)preferred=0;
            if(Program.Native){liveProvider=null;serviceFault="connecting";}
            StopService();
            bool useMemory = optedIn && !inhibitMemory;
            bool memoryFault=false,portBusy=false;
            service = false;
            mode.Text = "正在连接";
            string failure = "startup";
            try
            {
                // A busy port and an unavailable optional SQLite database
                // can happen together. Each fallback is attempted at most once.
                for (int attempt = 0; attempt < 3; ++attempt)
                {
                    backend = new LocalService(portBusy ? 0 : preferred, useMemory ? database : null,false,privateFixture);
                    failure = await backend.Ready();
                    if (closed) return;
                    if (failure == null)
                    {
                        conversation.Dispose();
                        conversation = backend.Connect();
                        if(Program.Native) {
                            var owner=backend;
                            liveProvider=await conversation.Mode();
                            if(closed || owner!=backend)return;
                            // First authenticate the offline child. Only this private pipe
                            // command may restore a saved grant at startup, without a probe.
                            if(!Program.NativeTest || privateFixture) {
                                var resume=await owner.AI("resume");
                                if(closed || owner!=backend)return;
                                if(resume.ai==null || (!resume.ok && resume.ai.enabled))throw new InvalidDataException();
                                SetCloudStatus(resume.ai,restore:resume.ok);
                                var history=await owner.Chat("list");
                                if(closed || owner!=backend)return;
                                if(!history.ok || history.chat==null || !history.chat.Valid() ||
                                    (chatBook.Temporary && !history.chat.temporary)) {
                                    // Never silently reuse an unknown thread. The private
                                    // worker can still answer with a fresh temporary chat.
                                    history=await owner.Chat("temporary");
                                    if(closed || owner!=backend)return;
                                    if(history.chat==null || !history.chat.temporary || history.chat.turns==null ||
                                       history.chat.turns.Length!=0)throw new InvalidDataException();
                                }
                                if(!history.ok || !ApplySnapshot(history.chat,"restore"))
                                    throw new InvalidDataException("Unreadable conversation state");
                                NativeReport.Write("model startup="+(resume.ai.enabled?"restored":resume.ai.auto_resume?"unavailable":
                                    resume.ai.Usable?"offline":"unconfigured")+" chat="+
                                    (!history.chat.stored?"unavailable":history.chat.temporary?"temporary":"encrypted"));
                            }
                            serviceFault=null;
                            NativeReport.Write("authenticated loopback provider="+liveProvider);
                        }
                        service = true;
                        mode.Text = "本机模拟 ▾";
                        memoryButton.Text = useMemory ? "记忆 · 开 ▾" : memoryFault ? "记忆 · 停 ▾" : "记忆 · 关 ▾";
                        memoryButton.ForeColor = useMemory ? gold : paper;
                        if(memoryFault) {
                            Caption.Text=chatBook.HistoryNote="长期记忆暂不可用，会话仍可继续。";
                            NativeReport.Write("optional long-term memory unavailable, chat service retained");
                            if(access!=null && !Program.Verify)access.Notice(Caption.Text);
                        } else if (portBusy)
                            Caption.Text = "端口 " + preferred + " 已占用，原服务保持不变。当前使用本机端口 " + backend.Port + "。";
                        else if (!Player.Placeholder || !demo)
                            Caption.Text = useMemory ? "本地记忆已开启。点「记忆」可检查来源、更正、删除或关闭记录。" :
                                "本机模拟已连接。试试「挥手」「举手」「点头」，或输入「桌面助手」查看文件操作。";
                        return;
                    }
                    StopService();
                    if(failure=="port_busy" && !portBusy && preferred!=0) {portBusy=true;continue;}
                    if(failure=="memory_unavailable" && useMemory && Program.Native && !Program.NativeTest) {
                        // Keep the user's opt-in flag and existing database intact.
                        // Do not read the database again until an explicit restart.
                        memoryFault=true;useMemory=false;continue;
                    }
                    break;
                }
            }
            catch (System.ComponentModel.Win32Exception) { failure = "dependency"; }
            catch (Exception) { failure = "startup"; }
            if (closed) return;
            StopService();
            LostService();
            if(Program.Native)serviceFault=failure;
            Caption.Text = (failure == "dependency" ? "未找到可用的 Python 3.11+ 或 aiohttp。" :
                failure == "memory_unavailable" ? "本机记忆库无法打开，未写入。" :
                failure == "port_busy" ? "本机端口无法绑定，未连接已有服务。" :
                "本机服务启动失败，请检查安装和目录。") + " 当前使用离线演示。";
        }

        string TemporaryRestartWarning {
            get {return Program.Native && chatBook.Temporary && chatBook.Items.Count>0?
                "重启本机服务会清除当前临时会话的内容，未发送的草稿会保留。\n\n":"";}
        }
        async Task Reconnect(bool? remember)
        {
            if (closed || busy || switching || pendingOwner!=null || historyBusy) return;
            if(!remember.HasValue && TemporaryRestartWarning!="" &&
               !Confirm(TemporaryRestartWarning+"仍要重新连接吗？"))return;
            switching = true;
            current = new State("idle");
            idleAt = 0;
            RefreshState();
            try
            {
                if (remember.HasValue)
                {
                    if (remember.Value)
                    {
                        Directory.CreateDirectory(Program.Data);
                        File.WriteAllText(flag, "enabled");
                        inhibitMemory = false;
                    }
                    else
                    {
                        // Stop writing first, even when the file system will not save the preference.
                        inhibitMemory = true;
                        StopService();
                        LostService();
                        File.Delete(flag);
                    }
                }
                await StartLocal();
            }
            catch (Exception)
            {
                Caption.Text = remember == false ? "本次已停，未能保存关闭设置。下次启动仍可能记录，请检查权限后重试。" :
                    "记忆设置未能保存，请检查文件权限。";
                if(Program.Native && access!=null)access.Notice(Caption.Text);
            }
            finally { switching = false; RefreshState(); WarmLocalVoice(); }
        }

        void LocalMenu()
        {
            MenuAt(mode, menu => {
                menu.Items.Add(VoiceMenu());
                menu.Items.Add(LocalAlive ? "仅本机 · 端口 " + backend.Port : "服务不可用 · 演示回复").Enabled = false;
                menu.Items.Add("重新连接本机模拟服务", null, async (s, e) => await Reconnect(null));
            });
        }

        void MemoryMenu()
        {
            MenuAt(memoryButton, menu => AddMemoryItems(menu.Items));
        }

        void AddMemoryItems(ToolStripItemCollection items)
        {
                bool active = optedIn;
                var toggle = new ToolStripMenuItem(active ? "关闭记录与召回" : "开启本地记忆");
                toggle.Click += async (s,e) => {
                    if (Confirm(TemporaryRestartWarning+(active ?
                        "关闭后将停止记录和召回，保留已有记录供查看或删除。\n\n现在关闭吗？" :
                        "将把普通会话的对话原文、回复和提取的记忆保存在本机未加密的 SQLite 文件中。普通会话共享，重启后仍开启。临时会话不读写长期记忆。\n\n可随时关闭、查看或删除。现在开启吗？")))
                        await Reconnect(!active);
                };
                items.Add(toggle);
                items.Add("检查、更正和删除本机记录…", null, async (s,e) => await Browse());
        }

        async Task Browse()
        {
            if (busy || switching || closed) return;
            if (!File.Exists(database))
            {
                Caption.Text = "本机尚未保存任何记录。";
                if(Program.Native && access!=null)access.Notice(Caption.Text);
                return;
            }
            switching = true;
            RefreshState();
            LocalService temporary = null;
            try
            {
                var access = backend;
                if (!LocalAlive || !backend.Memory)
                {
                    // This short-lived worker has no chat listener or session token.
                    temporary = new LocalService(0, database, reviewOnly: true);
                    if (await temporary.Ready() != null) throw new IOException();
                    access = temporary;
                }
                if (closed) return;
                using (var dialog = new MemoryWindow(access, scale))
                {
                    await dialog.Reload();
                    if (!closed) {
                        if(Program.Native) {
                            var area=selected.WorkingArea;
                            dialog.StartPosition=FormStartPosition.Manual;
                            dialog.Location=new System.Drawing.Point(area.Left+Math.Max(0,(area.Width-dialog.Width)/2),
                                area.Top+Math.Max(0,(area.Height-dialog.Height)/2));
                        }
                        dialog.ShowDialog(this);
                    }
                    if (dialog.Changed && !closed)
                    {
                        current = new State("idle");
                        Caption.Text = "本机记录已更新。";
                        // Long-term facts and the selected conversation have
                        // separate controls. Editing facts must not erase chat.
                        if(Program.Native && nativeChat!=null)nativeChat.Latest();
                    }
                }
            }
            catch (Exception) { if (!closed) {
                Caption.Text = "无法读取本机记录，请重新连接本机模拟服务后重试。";
                if(Program.Native && access!=null)access.Notice(Caption.Text);
            }}
            finally
            {
                if (temporary != null) temporary.Dispose();
                switching = false;
                RefreshState();
            }
        }
    }

}
