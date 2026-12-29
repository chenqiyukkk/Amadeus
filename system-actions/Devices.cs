using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace Amadeus.Actions
{
    // One on-demand probe per device family. There is no live writer, hotkey,
    // observer, media metadata request or callback supplied by a request.
    internal sealed class DeviceActions
    {
        internal sealed class Snapshot
        {
            internal int Volume;
            internal bool Muted;
            internal int[] Panels;
            internal byte[] Levels;
            internal string Playback;
            internal string[] Controls;
            internal int SampleIndex;
        }

        readonly Snapshot sample;
        readonly bool allowSampleChanges;
        internal DeviceActions() { }

        // Only native tests can install a fixture. Even a mutable fixture has
        // no access to a live backend. Plan data never contains the fixture.
        internal DeviceActions(Snapshot fixture, bool mutable)
        {
            if (fixture == null) throw new ArgumentNullException("fixture");
            sample = fixture;
            allowSampleChanges = mutable;
        }

        static readonly int[] busy = new int[3];
        static Snapshot Probe(int family, Func<Snapshot> read)
        {
            // Bound the wait even if a driver or COM server stops responding.
            // Subsequent requests cannot queue more work behind a stuck call.
            if (Interlocked.Exchange(ref busy[family], 1) != 0) return null;
            Task<Snapshot> task = Task.Run(() =>
            {
                try { return read(); }
                catch (Exception) { return null; } // No exception text from device providers.
                finally { Interlocked.Exchange(ref busy[family], 0); }
            });
            return task.Wait(3000) ? task.Result : null;
        }

        internal Reply Plan(Request r)
        {
            switch (r.Action)
            {
                case "audio.status": case "audio.volume": case "audio.mute":
                    return Audio(r, sample ?? Probe(0, ReadAudio));
                case "brightness.status": case "brightness.set":
                    return Brightness(r, sample ?? Probe(1, ReadBrightness));
                case "media.status": case "media.control":
                    return Media(r, sample ?? Probe(2, ReadMedia));
                default: return Reply.Refuse("未识别的设备操作。");
            }
        }

        string Label { get { return sample == null ? "" : "【模拟】"; } }

        Reply Change(string message, object data, Func<bool> unchanged, Action<Snapshot> apply)
        {
            if (sample == null || !allowSampleChanges)
                return Reply.Preview(Label + "仅预览。" + message + "未向设备发送操作。", data);
            return Reply.Ask(Label + message + "仅更改内存样本，继续吗？", () =>
            {
                if (!unchanged()) return Reply.Fail("【模拟】样本状态已变化，请重新预览。");
                apply(sample);
                return Reply.Done("【模拟】已更新内存样本，真实设备未变。", new { simulated = true });
            }, data);
        }

        Reply Audio(Request r, Snapshot s)
        {
            if (s == null) return Reply.Fail("无法读取默认多媒体输出设备。请检查设备是否可用，稍后重试。");
            int level = s.Volume;
            bool muted = s.Muted;
            var now = new { percent = level, muted, simulated = sample != null };
            string description = "默认多媒体输出音量 " + level + "%，" + (muted ? "已静音。" : "未静音。");
            if (r.Action == "audio.status") return Reply.Read(Label + description, now);
            Func<bool> same = () => level == s.Volume && muted == s.Muted;
            if (r.Action == "audio.mute")
            {
                bool next = r.Flag("muted");
                if (muted == next) return Reply.Noop(Label + description + "无需更改。");
                return Change(description + (next ? "计划静音。" : "计划解除静音，可能立即发声。"),
                    new { current = now, muted = next }, same, x => x.Muted = next);
            }
            int target = r.Number("percent");
            if (target < 0 || target > 100) return Reply.Refuse("音量须为 0 到 100 的整数。");
            if (target == level) return Reply.Noop(Label + description + "无需更改。");
            return Change(description + "目标音量 " + target + "%，保持静音开关不变。",
                new { current = now, percent = target }, same, x => x.Volume = target);
        }

        Reply Brightness(Request r, Snapshot s)
        {
            if (s == null || s.Panels == null || s.Panels.Length == 0)
                return Reply.Fail(Label + "没有读到活动屏幕亮度。驱动可能不支持 WMI，或当前无法访问。");
            var now = new { percentages = s.Panels.ToArray(), simulated = sample != null };
            if (r.Action == "brightness.status")
                return Reply.Read(Label + "支持 WMI 的活动屏幕亮度为 " +
                    String.Join("、", s.Panels.Select(p => p + "%")) + "。", now);
            if (s.Panels.Length != 1)
                return Reply.Clarify(Label + "检测到多个亮度读数，请在系统显示设置中自行选屏。", now);
            int level = s.Panels[0], target = r.Number("percent");
            if (target < 0 || target > 100) return Reply.Refuse("亮度须为 0 到 100 的整数。");
            if (target == level) return Reply.Noop(Label + "亮度已为 " + level + "%。");
            if (s.Levels == null || !s.Levels.Contains((byte)target))
                return Reply.Clarify(Label + "无法确认屏幕支持这个档位，请选择支持的亮度。",
                    new { current = now, levels = s.Levels == null ? new int[0] : s.Levels.Select(v => (int)v).ToArray() });
            return Change("屏幕亮度从 " + level + "% 调至 " + target + "%。",
                new { current = now, percent = target },
                () => s.Panels != null && s.Panels.Length == 1 && s.Panels[0] == level &&
                      s.Levels != null && s.Levels.Contains((byte)target),
                x => x.Panels[0] = target);
        }

        Reply Media(Request r, Snapshot s)
        {
            if (s == null) return Reply.Fail("无法读取 Windows 当前媒体会话，请检查系统支持和权限。");
            string state = s.Playback;
            string status;
            switch (state)
            {
                case "none": status = "没有当前媒体会话"; break;
                case "playing": status = "正在播放"; break;
                case "paused": status = "已暂停"; break;
                case "opened": status = "已打开"; break;
                case "closed": status = "已关闭"; break;
                case "stopped": status = "已停止"; break;
                case "changing": status = "正在切换"; break;
                default: return Reply.Fail(Label + "未知媒体状态。");
            }
            var now = new { state, controls = s.Controls.ToArray(), simulated = sample != null };
            if (r.Action == "media.status") return Reply.Read(Label + status + "。", now);
            string command = r.Text("command"), caption;
            switch (command)
            {
                case "play": caption = "播放"; break;
                case "pause": caption = "暂停"; break;
                case "next": caption = "下一项"; break;
                case "previous": caption = "上一项"; break;
                default: return Reply.Refuse("不支持此媒体操作。");
            }
            if ((command == "play" && state == "playing") || (command == "pause" && state == "paused"))
                return Reply.Noop(Label + status + "，无需更改。");
            if (state == "none" || state == "closed" || state == "changing" || !s.Controls.Contains(command))
                return Reply.Fail(Label + status + "，当前无法使用「" + caption + "」。");
            int index = s.SampleIndex;
            return Change(status + "，计划对当前媒体会话使用「" + caption + "」。",
                new { current = now, command },
                () => s.Playback == state && s.SampleIndex == index && s.Controls.Contains(command),
                x =>
                {
                    if (command == "play") x.Playback = "playing";
                    else if (command == "pause") x.Playback = "paused";
                    else x.SampleIndex += command == "next" ? 1 : -1;
                });
        }

        static Snapshot ReadBrightness()
        {
            var panels = new List<int>();
            byte[] levels = null;
            var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), Rewindable = false };
            using (var query = new ManagementObjectSearcher(@"root\wmi",
                "SELECT CurrentBrightness, Level FROM WmiMonitorBrightness WHERE Active = TRUE", options))
            using (var rows = query.Get())
            {
                foreach (ManagementBaseObject row in rows)
                using (row)
                {
                    int value = (byte)row["CurrentBrightness"];
                    if (value > 100 || panels.Count >= 16) return null;
                    panels.Add(value);
                    levels = row["Level"] as byte[];
                }
            }
            return new Snapshot { Panels = panels.ToArray(), Levels = panels.Count == 1 ? levels : null };
        }

        static Snapshot ReadMedia()
        {
            // Handle WinRT completion directly. The Framework AsTask overloads
            // target the unified SDK contract, not the split system metadata.
            var request = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var completion = new TaskCompletionSource<Windows.Foundation.AsyncStatus>();
            request.Completed = (_, status) => completion.TrySetResult(status);
            if (!completion.Task.Wait(2000))
            {
                request.Cancel();
                return null;
            }
            GlobalSystemMediaTransportControlsSession session;
            try
            {
                if (completion.Task.Result != Windows.Foundation.AsyncStatus.Completed) return null;
                session = request.GetResults().GetCurrentSession();
            }
            finally { request.Close(); }
            var snapshot = new Snapshot { Playback = "none", Controls = new string[0] };
            if (session == null) return snapshot;
            var playback = session.GetPlaybackInfo();
            snapshot.Playback = playback.PlaybackStatus.ToString().ToLowerInvariant();
            var controls = playback.Controls;
            var commands = new List<string>();
            if (controls.IsPlayEnabled) commands.Add("play");
            if (controls.IsPauseEnabled) commands.Add("pause");
            if (controls.IsNextEnabled) commands.Add("next");
            if (controls.IsPreviousEnabled) commands.Add("previous");
            snapshot.Controls = commands.ToArray();
            return snapshot;
        }

        static Snapshot ReadAudio()
        {
            var devices = (IEndpoints)new EndpointEnumerator();
            IEndpoint output = null;
            IVolume volume = null;
            try
            {
                devices.GetDefaultAudioEndpoint(0, 1, out output); // eRender, eMultimedia
                var iid = typeof(IVolume).GUID;
                output.Activate(ref iid, 1, IntPtr.Zero, out volume); // CLSCTX_INPROC_SERVER
                float scalar;
                bool muted;
                volume.GetMasterVolumeLevelScalar(out scalar);
                volume.GetMute(out muted);
                if (Single.IsNaN(scalar) || scalar < 0 || scalar > 1) return null;
                return new Snapshot { Volume = (int)Math.Round(100 * scalar), Muted = muted };
            }
            finally
            {
                if (volume != null) Marshal.ReleaseComObject(volume);
                if (output != null) Marshal.ReleaseComObject(output);
                Marshal.ReleaseComObject(devices);
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class EndpointEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoints
        {
            void Reserved1();
            void GetDefaultAudioEndpoint(int flow, int role, out IEndpoint device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoint
        {
            void Activate(ref Guid iid, uint context, IntPtr options, out IVolume volume);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            // Maintain endpointvolume.h vtable offsets. Only the two getters are called.
            void Reserved1(); void Reserved2(); void Reserved3();
            void Reserved4(); void Reserved5(); void Reserved6();
            void GetMasterVolumeLevelScalar(out float level);
            void Reserved8(); void Reserved9(); void Reserved10(); void Reserved11(); void Reserved12();
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }
    }
}
