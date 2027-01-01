// GPU Engine 性能计数器连续采样（所有引擎按 PID 汇总，另保留 3D 引擎占比）
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PaviseApp
{
    internal sealed class GpuPidSample
    {
        public double Total;
        public double ThreeD;
    }

    internal sealed class PdhGpuSampler : IDisposable
    {
        private const uint PDH_FMT_DOUBLE = 0x00000200;
        private const uint PDH_MORE_DATA = 0x800007D2;
        private IntPtr query, counter;
        private bool disposed;

        [StructLayout(LayoutKind.Sequential)]
        private struct PdhFmtCounterValue { public uint CStatus; public double DoubleValue; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PdhFmtCounterValueItem { public IntPtr Name; public PdhFmtCounterValue Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string dataSource, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string counterPath, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);

        public bool IsOpen { get { return query != IntPtr.Zero && counter != IntPtr.Zero; } }

        public bool Open()
        {
            Close();
            try
            {
                IntPtr q, c;
                if (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0 || q == IntPtr.Zero) return false;
                if (PdhAddEnglishCounterW(q, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out c) != 0 || c == IntPtr.Zero)
                {
                    PdhCloseQuery(q); return false;
                }
                query = q; counter = c;
                PdhCollectQueryData(query);
                return true;
            }
            catch { Close(); return false; }
        }

        /// <summary>读取最近一个采样周期的 GPU 利用率；返回 null 表示计数器不可用。</summary>
        public Dictionary<int, GpuPidSample> Read()
        {
            if (!IsOpen) return null;
            try
            {
                if (PdhCollectQueryData(query) != 0) return null;
                uint bufferSize = 0, itemCount = 0;
                uint status = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref bufferSize, ref itemCount, IntPtr.Zero);
                if (status != PDH_MORE_DATA || bufferSize == 0) return itemCount == 0 ? new Dictionary<int, GpuPidSample>() : null;
                IntPtr buffer = Marshal.AllocHGlobal((int)bufferSize);
                try
                {
                    status = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref bufferSize, ref itemCount, buffer);
                    if (status != 0) return null;
                    var sums = new Dictionary<int, double>();
                    var sums3d = new Dictionary<int, double>();
                    int itemSize = Marshal.SizeOf(typeof(PdhFmtCounterValueItem));
                    for (uint i = 0; i < itemCount; i++)
                    {
                        var item = (PdhFmtCounterValueItem)Marshal.PtrToStructure(
                            new IntPtr(buffer.ToInt64() + (long)i * itemSize), typeof(PdhFmtCounterValueItem));
                        if (item.Value.CStatus > 1) continue;
                        string name = Marshal.PtrToStringUni(item.Name);
                        int pid = GpuEvidence.ParsePid(name);
                        if (pid <= 0) continue;
                        double val = item.Value.DoubleValue;
                        if (val < 0 || double.IsNaN(val) || double.IsInfinity(val)) continue;
                        double sum; sums.TryGetValue(pid, out sum); sums[pid] = sum + val;
                        if (name != null && name.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            double s3; sums3d.TryGetValue(pid, out s3); sums3d[pid] = s3 + val;
                        }
                    }
                    var result = new Dictionary<int, GpuPidSample>();
                    foreach (KeyValuePair<int, double> kv in sums)
                    {
                        var sample = new GpuPidSample();
                        sample.Total = Math.Min(100.0, kv.Value);
                        double s3; sums3d.TryGetValue(kv.Key, out s3);
                        sample.ThreeD = Math.Min(100.0, s3);
                        result[kv.Key] = sample;
                    }
                    return result;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            catch { return null; }
        }

        private void Close()
        {
            if (query != IntPtr.Zero) { try { PdhCloseQuery(query); } catch { } }
            query = IntPtr.Zero; counter = IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Close();
        }
    }
}
