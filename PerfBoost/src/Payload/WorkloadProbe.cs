// WorkloadProbe.cs - 实时 CPU 主线程/进程忙碌度与 Win10/11 PDH GPU 3D 引擎占用率探针。
//
// 设计原则：
//   1. CPU 采样（kernel32!GetThreadTimes + GetProcessTimes + Stopwatch 单调时钟）在主线程每 0.50s 执行一次，耗时 <0.002ms；
//   2. GPU 采样（pdh!PdhGetFormattedCounterArrayW "\GPU Engine(*engtype_3D)\Utilization Percentage"）
//      运行在独立低优先级后台线程（1Hz），绝不阻塞 Unity 主线程；Win7/8 无此计数器时优雅退出并回退推断；
//   3. 通过显式 [StructLayout(LayoutKind.Explicit, Size = 24)] 避免 Mono 2.6 在 32 位下的结构体对齐偏移陷阱。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace PerfBoost
{
    public enum BottleneckKind
    {
        Unknown = 0,
        Balanced = 1,
        CpuBound = 2,
        GpuBound = 3
    }

    public static class WorkloadProbe
    {
        const uint PDH_FMT_DOUBLE = 0x00000200;
        const uint PDH_MORE_DATA = 0x800007D2;
        const string Gpu3dCounterPath = @"\GPU Engine(*engtype_3D)\Utilization Percentage";

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PdhFmtCounterValueItem
        {
            [FieldOffset(0)] public IntPtr szName;
            [FieldOffset(8)] public uint CStatus;
            [FieldOffset(16)] public double doubleValue;
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")]
        static extern bool GetThreadTimes(IntPtr hThread, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        static extern bool GetProcessTimes(IntPtr hProcess, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

        [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(IntPtr dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr itemBuffer);

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        static volatile bool running;
        static volatile bool stopRequested;
        static volatile bool cpuSampleReady;
        static volatile bool gpuCounterAvail;
        static volatile bool gpuSampleReady;
        static volatile float mainThreadCpuPct;
        static volatile float processCpuPct;
        static volatile float gpu3dAdapterPct;
        static volatile float gpu3dSelfPct;
        static volatile int bottleneckInt;

        static Thread gpuThread;
        static bool cpuBaselineInit;
        static long lastWallTs;
        static long lastThread100ns;
        static long lastProc100ns;

        public static bool IsActive { get { return running; } }
        public static bool CpuSampleReady { get { return cpuSampleReady; } }
        public static bool GpuCounterAvailable { get { return gpuCounterAvail; } }
        public static bool GpuSampleReady { get { return gpuSampleReady; } }
        public static float MainThreadCpuPct { get { return mainThreadCpuPct; } }
        public static float ProcessCpuPct { get { return processCpuPct; } }
        public static float Gpu3dAdapterPct { get { return gpu3dAdapterPct; } }
        public static float Gpu3dSelfPct { get { return gpu3dSelfPct; } }
        public static BottleneckKind Bottleneck { get { return (BottleneckKind)bottleneckInt; } }

        public static void EnsureStarted()
        {
            if (running) return;
            stopRequested = false;
            running = true;
            cpuBaselineInit = false;
            cpuSampleReady = false;
            gpuSampleReady = false;
            bottleneckInt = (int)BottleneckKind.Unknown;

            try
            {
                gpuThread = new Thread(GpuWorkerLoop);
                gpuThread.IsBackground = true;
                gpuThread.Priority = System.Threading.ThreadPriority.BelowNormal;
                gpuThread.Name = "PerfBoost.GpuProbe";
                gpuThread.Start();
            }
            catch
            {
                gpuCounterAvail = false;
                gpuThread = null;
            }
        }

        public static void Stop()
        {
            stopRequested = true;
            running = false;
            Thread t = gpuThread;
            gpuThread = null;
            if (t != null)
            {
                try { t.Join(350); } catch { }
            }
            cpuBaselineInit = false;
            cpuSampleReady = false;
            gpuSampleReady = false;
            mainThreadCpuPct = 0f;
            processCpuPct = 0f;
            gpu3dAdapterPct = 0f;
            gpu3dSelfPct = 0f;
            bottleneckInt = (int)BottleneckKind.Unknown;
        }

        public static void SampleMainThread()
        {
            if (!running) return;

            long nowTs = Stopwatch.GetTimestamp();
            long c, e, tk, tu, pk, pu;
            if (!GetThreadTimes(GetCurrentThread(), out c, out e, out tk, out tu)) return;
            if (!GetProcessTimes(GetCurrentProcess(), out c, out e, out pk, out pu)) return;
            long thr100 = tk + tu;
            long prc100 = pk + pu;

            if (!cpuBaselineInit)
            {
                lastWallTs = nowTs;
                lastThread100ns = thr100;
                lastProc100ns = prc100;
                cpuBaselineInit = true;
                return;
            }

            double freq = Stopwatch.Frequency > 0 ? (double)Stopwatch.Frequency : 1e7;
            double elapsedSec = (nowTs - lastWallTs) / freq;
            if (elapsedSec < 0.50) return;

            double wall100ns = elapsedSec * 10000000.0;
            if (wall100ns <= 1000.0) return;

            double dThr = (double)(thr100 - lastThread100ns);
            double dPrc = (double)(prc100 - lastProc100ns);
            lastWallTs = nowTs;
            lastThread100ns = thr100;
            lastProc100ns = prc100;

            float rawThr = ClampPct((float)(100.0 * (dThr / wall100ns)));
            int cores = Math.Max(1, HardwareProfile.ProcessorCount);
            float rawPrc = ClampPct((float)(100.0 * (dPrc / (wall100ns * cores))));

            if (!cpuSampleReady)
            {
                mainThreadCpuPct = rawThr;
                processCpuPct = rawPrc;
                cpuSampleReady = true;
            }
            else
            {
                mainThreadCpuPct = mainThreadCpuPct * 0.55f + rawThr * 0.45f;
                processCpuPct = processCpuPct * 0.55f + rawPrc * 0.45f;
            }

            bottleneckInt = (int)ClassifyBottleneck();
        }

        static BottleneckKind ClassifyBottleneck()
        {
            float fps = FpsOverlay.CurrentFps;
            if (QualitySettings.vSyncCount > 0 ||
                (Application.targetFrameRate > 0 && fps >= Application.targetFrameRate - 2.5f))
            {
                return BottleneckKind.Balanced;
            }

            float mt = mainThreadCpuPct;
            if (gpuCounterAvail && gpuSampleReady)
            {
                float g3d = gpu3dAdapterPct;
                if (g3d >= 78f && mt < 72f) return BottleneckKind.GpuBound;
                if (mt >= 68f && g3d <= 60f) return BottleneckKind.CpuBound;
                if (g3d >= 86f) return BottleneckKind.GpuBound;
                if (mt >= 78f) return BottleneckKind.CpuBound;
                return BottleneckKind.Balanced;
            }

            if (fps > 1f && fps < 46f)
            {
                if (mt >= 68f) return BottleneckKind.CpuBound;
                if (mt <= 55f) return BottleneckKind.GpuBound;
                return (HardwareProfile.Gpu == GpuTier.LowIgpu || HardwareProfile.Pixels == PixelTier.HiDpi)
                    ? BottleneckKind.GpuBound
                    : BottleneckKind.CpuBound;
            }
            return BottleneckKind.Balanced;
        }

        static void GpuWorkerLoop()
        {
            IntPtr query = IntPtr.Zero;
            IntPtr counter = IntPtr.Zero;
            IntPtr buf = IntPtr.Zero;
            uint bufCap = 0;

            try
            {
                uint rOpen = PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out query);
                if (rOpen != 0 || query == IntPtr.Zero)
                {
                    gpuCounterAvail = false;
                    return;
                }
                uint rAdd = PdhAddEnglishCounter(query, Gpu3dCounterPath, IntPtr.Zero, out counter);
                if (rAdd != 0 || counter == IntPtr.Zero)
                {
                    gpuCounterAvail = false;
                    return;
                }

                gpuCounterAvail = true;
                PdhCollectQueryData(query);

                int myPid = 0;
                try { myPid = Process.GetCurrentProcess().Id; } catch { }
                string pidPrefix = myPid > 0 ? ("pid_" + myPid.ToString(CultureInfo.InvariantCulture) + "_") : "";
                Dictionary<string, double> luidSums = new Dictionary<string, double>(8, StringComparer.Ordinal);
                int stride = Marshal.SizeOf(typeof(PdhFmtCounterValueItem));

                while (!stopRequested)
                {
                    for (int s = 0; s < 5; s++)
                    {
                        if (stopRequested) return;
                        Thread.Sleep(200);
                    }
                    if (stopRequested) return;

                    if (PdhCollectQueryData(query) != 0) continue;

                    uint sz = 0, cnt = 0;
                    uint rFmt = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref sz, ref cnt, IntPtr.Zero);
                    if (rFmt != PDH_MORE_DATA || sz == 0 || cnt == 0) continue;

                    if (sz > bufCap)
                    {
                        if (buf != IntPtr.Zero) { Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; }
                        buf = Marshal.AllocHGlobal((int)sz);
                        bufCap = sz;
                    }

                    rFmt = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref sz, ref cnt, buf);
                    if (rFmt != 0 || cnt == 0) continue;

                    luidSums.Clear();
                    double selfSum = 0.0;
                    string selfLuid = null;

                    long baseAddr = buf.ToInt64();
                    for (int i = 0; i < cnt; i++)
                    {
                        PdhFmtCounterValueItem item = (PdhFmtCounterValueItem)Marshal.PtrToStructure(
                            new IntPtr(baseAddr + (long)i * stride), typeof(PdhFmtCounterValueItem));
                        if (item.CStatus != 0 && item.CStatus != 1) continue;
                        double val = item.doubleValue;
                        if (double.IsNaN(val) || val < 0.0 || val > 100.5) continue;

                        string instName = item.szName != IntPtr.Zero ? Marshal.PtrToStringUni(item.szName) : null;
                        if (string.IsNullOrEmpty(instName)) continue;

                        string luid = ExtractLuid(instName);
                        if (!string.IsNullOrEmpty(luid))
                        {
                            double prev;
                            luidSums.TryGetValue(luid, out prev);
                            luidSums[luid] = prev + val;
                        }

                        if (!string.IsNullOrEmpty(pidPrefix) && instName.StartsWith(pidPrefix, StringComparison.Ordinal))
                        {
                            selfSum += val;
                            if (selfLuid == null && !string.IsNullOrEmpty(luid)) selfLuid = luid;
                        }
                    }

                    double adapterRaw = 0.0;
                    if (!string.IsNullOrEmpty(selfLuid))
                    {
                        luidSums.TryGetValue(selfLuid, out adapterRaw);
                    }
                    else
                    {
                        foreach (KeyValuePair<string, double> kv in luidSums)
                        {
                            if (kv.Value > adapterRaw) adapterRaw = kv.Value;
                        }
                    }

                    float nextAdapter = ClampPct((float)adapterRaw);
                    float nextSelf = ClampPct((float)selfSum);

                    if (!gpuSampleReady)
                    {
                        gpu3dAdapterPct = nextAdapter;
                        gpu3dSelfPct = nextSelf;
                        gpuSampleReady = true;
                    }
                    else
                    {
                        gpu3dAdapterPct = gpu3dAdapterPct * 0.50f + nextAdapter * 0.50f;
                        gpu3dSelfPct = gpu3dSelfPct * 0.50f + nextSelf * 0.50f;
                    }
                }
            }
            catch
            {
                gpuCounterAvail = false;
            }
            finally
            {
                if (buf != IntPtr.Zero) { try { Marshal.FreeHGlobal(buf); } catch { } }
                if (query != IntPtr.Zero) { try { PdhCloseQuery(query); } catch { } }
            }
        }

        static string ExtractLuid(string instName)
        {
            int idx = instName.IndexOf("luid_", StringComparison.Ordinal);
            if (idx < 0) return null;
            int phys = instName.IndexOf("_phys_", idx + 5, StringComparison.Ordinal);
            if (phys <= idx) return null;
            return instName.Substring(idx, phys - idx);
        }

        static float ClampPct(float v)
        {
            if (float.IsNaN(v) || v < 0f) return 0f;
            if (v > 100f) return 100f;
            return v;
        }

        public static string BottleneckShortLabel()
        {
            switch (Bottleneck)
            {
                case BottleneckKind.CpuBound: return "CPU限";
                case BottleneckKind.GpuBound: return "GPU限";
                case BottleneckKind.Balanced: return "均衡";
                default: return "探测";
            }
        }

        public static string Summary()
        {
            string gpuPart = gpuCounterAvail
                ? (gpuSampleReady
                    ? ("GPU3D=" + gpu3dAdapterPct.ToString("F0", CultureInfo.InvariantCulture) + "%(本进程" + gpu3dSelfPct.ToString("F0", CultureInfo.InvariantCulture) + "%)")
                    : "GPU3D=采样中")
                : "GPU3D=回退推断";
            string cpuPart = cpuSampleReady
                ? ("主线程CPU=" + MainThreadCpuPct.ToString("F0", CultureInfo.InvariantCulture) + "%(进程" + ProcessCpuPct.ToString("F0", CultureInfo.InvariantCulture) + "%)")
                : "主线程CPU=采样中";
            return cpuPart + " " + gpuPart + " 瓶颈=" + BottleneckShortLabel();
        }
    }
}
