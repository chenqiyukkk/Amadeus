using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

// Windows GPU Process Memory exposes one instance per PID / adapter.
// Both counters are instantaneous byte gauges, so one collection is enough.
internal static class GpuUsage
{
    private const uint MoreData = 0x800007D2;
    private const uint LargeNoScale = 0x400 | 0x1000; // PDH_FMT_LARGE | PDH_FMT_NOSCALE
    private const string Prefix = @"\GPU Process Memory(*)\";

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        internal uint Status;
        internal long Bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        internal IntPtr Name;
        internal CounterValue Value;
    }

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(IntPtr source, UIntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr user, out IntPtr counter);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format,
        ref uint bufferBytes, out uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(IntPtr query);

    private static object Missing(string reason)
    {
        return new { ok = false, dedicatedMiB = (double?)null, sharedMiB = (double?)null, reason = reason };
    }

    private static string Error(string operation, uint code)
    {
        return operation + " (PDH 0x" + code.ToString("X8", CultureInfo.InvariantCulture) + ")";
    }

    private static string ReadInstances(IntPtr counter, string label, HashSet<int> wanted,
        Dictionary<string, long> result)
    {
        uint size = 0, count;
        uint status = PdhGetFormattedCounterArrayW(counter, LargeNoScale, ref size, out count, IntPtr.Zero);
        if (status != MoreData && status != 0) return Error(label, status);
        if (size == 0 || size > int.MaxValue) return label + ": unavailable counter array";
        int capacity = (int)size;
        IntPtr buffer = Marshal.AllocHGlobal(capacity);
        try
        {
            status = PdhGetFormattedCounterArrayW(counter, LargeNoScale, ref size, out count, buffer);
            if (status != 0) return Error(label, status);
            int stride = Marshal.SizeOf(typeof(CounterItem));
            if (count > capacity / stride) return label + ": invalid counter array";
            for (int i = 0; i < count; i++)
            {
                IntPtr item = IntPtr.Add(buffer, i * stride);
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                // Match the complete pid_N_ token before accessing the value.
                // No process enumeration, handles, names or command lines are needed.
                if (name == null || !name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) continue;
                int end = name.IndexOf('_', 4), pid;
                if (end <= 4 || !int.TryParse(name.Substring(4, end - 4), NumberStyles.None,
                    CultureInfo.InvariantCulture, out pid) || !wanted.Contains(pid)) continue;
                CounterValue value = ((CounterItem)Marshal.PtrToStructure(item, typeof(CounterItem))).Value;
                if (value.Status > 1) return Error(label + ": invalid sample", value.Status);
                if (value.Bytes < 0 || result.ContainsKey(name)) return label + ": inconsistent sample";
                result.Add(name, value.Bytes);
            }
            return result.Count == 0 ? label + ": no matching GPU instances" : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static object Read(int[] pids)
    {
        var wanted = new HashSet<int>();
        if (pids != null) foreach (int pid in pids) if (pid > 0) wanted.Add(pid);
        if (wanted.Count == 0) return Missing("No valid PIDs");

        try
        {
            IntPtr query, dedicated, shared;
            uint status = PdhOpenQueryW(IntPtr.Zero, UIntPtr.Zero, out query);
            if (status != 0) return Missing(Error("Open query", status));
            try
            {
                status = PdhAddEnglishCounterW(query, Prefix + "Dedicated Usage", UIntPtr.Zero, out dedicated);
                if (status != 0) return Missing(Error("Dedicated Usage", status));
                status = PdhAddEnglishCounterW(query, Prefix + "Shared Usage", UIntPtr.Zero, out shared);
                if (status != 0) return Missing(Error("Shared Usage", status));
                status = PdhCollectQueryData(query);
                if (status != 0) return Missing(Error("Collect", status));

                var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                var s = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                string error = ReadInstances(dedicated, "Dedicated Usage", wanted, d)
                    ?? ReadInstances(shared, "Shared Usage", wanted, s);
                if (error != null) return Missing(error);
                // Some WebView2 children never allocate GPU memory. Require a
                // matched pair for each observed instance, not for every child.
                const string mismatch = "GPU instances differ between counters";
                if (d.Count != s.Count) return Missing(mismatch);
                double dedicatedBytes = 0, sharedBytes = 0;
                foreach (var pair in d)
                {
                    long bytes;
                    if (!s.TryGetValue(pair.Key, out bytes)) return Missing(mismatch);
                    dedicatedBytes += pair.Value;
                    sharedBytes += bytes;
                }
                return new { ok = true, dedicatedMiB = dedicatedBytes / 1048576.0,
                    sharedMiB = sharedBytes / 1048576.0, reason = (string)null };
            }
            finally { PdhCloseQuery(query); }
        }
        catch (DllNotFoundException) { return Missing("PDH unavailable"); }
        catch (EntryPointNotFoundException) { return Missing("PDH API unavailable"); }
        catch (BadImageFormatException) { return Missing("PDH architecture mismatch"); }
    }
}
