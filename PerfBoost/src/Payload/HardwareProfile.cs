// HardwareProfile.cs - 5 维跨硬件画像探测与 32 位虚拟地址空间(VAS)实时监测。
//
// 专门规避 Unity 4.6 DX9 硬件上报陷阱（已从 output_log 实锤）：
//   * SystemInfo.graphicsMemorySize 在 32 位 DX9 下会被截断至 3072 MB（即使 RTX 5060 Ti 16GB），
//     SystemInfo.graphicsPixelFillrate 恒为 -1；绝不用 VRAM > 3072 判定高端显卡！
//   * 改用 5 个正交维度独立分级：CPU / GPU型号 / 像素填充量 / 内存与32位VAS / 磁盘吞吐。
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PerfBoost
{
    public enum CpuTier { Low = 0, Mid = 1, High = 2 }
    public enum GpuTier { LowIgpu = 0, Mid = 1, High = 2 }
    public enum PixelTier { Std = 0, Fhd = 1, HiDpi = 2 }
    public enum MemTier { Tight = 0, Normal = 1, Ample = 2 }
    public enum StorageTier { Unknown = 0, Ssd = 1, Hdd = 2 }

    public static class HardwareProfile
    {
        public static bool Detected { get; private set; }

        public static string CpuName = "";
        public static int ProcessorCount = 4;
        public static string GpuName = "";
        public static string GpuVendor = "";
        public static int ReportedVramMB = 0;
        public static int SystemRamMB = 8192;
        public static string OsName = "";
        public static bool Is64BitOs = true;
        public static int RefreshRate = 60;

        public static CpuTier Cpu = CpuTier.Mid;
        public static GpuTier Gpu = GpuTier.Mid;
        public static PixelTier Pixels = PixelTier.Std;
        public static MemTier Mem = MemTier.Normal;
        public static StorageTier DetectedStorage = StorageTier.Unknown;

        public static int LastScreenW;
        public static int LastScreenH;
        public static float LastBigMapIoSec = -1f;

        // 32 位进程虚拟地址空间与物理内存实时读数（MB）
        public static int TotalVasMB = 4096;
        public static int UsedVasMB = 0;
        public static int AvailVasMB = 4096;
        public static int AvailPhysMB = 0;
        public static bool VasWarning = false;

        static float nextMemPoll;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static void Detect()
        {
            try { CpuName = SystemInfo.processorType ?? ""; } catch { CpuName = ""; }
            try { ProcessorCount = Math.Max(1, SystemInfo.processorCount); } catch { ProcessorCount = 4; }
            try { GpuName = SystemInfo.graphicsDeviceName ?? ""; } catch { GpuName = ""; }
            try { GpuVendor = SystemInfo.graphicsDeviceVendor ?? ""; } catch { GpuVendor = ""; }
            try { ReportedVramMB = SystemInfo.graphicsMemorySize; } catch { ReportedVramMB = 0; }
            try { SystemRamMB = SystemInfo.systemMemorySize; } catch { SystemRamMB = 8192; }
            try { OsName = SystemInfo.operatingSystem ?? ""; } catch { OsName = ""; }
            try { RefreshRate = Screen.currentResolution.refreshRate > 0 ? Screen.currentResolution.refreshRate : 60; } catch { RefreshRate = 60; }

            Is64BitOs = OsName.IndexOf("64", StringComparison.OrdinalIgnoreCase) >= 0 || IntPtr.Size == 8;

            Cpu = ClassifyCpu(CpuName, ProcessorCount);
            Gpu = ClassifyGpu(GpuName, GpuVendor, ReportedVramMB);
            Mem = ClassifyMem(SystemRamMB, Is64BitOs);
            RefreshPixels();
            PollMemory(true);
            Detected = true;
        }

        public static bool RefreshPixels()
        {
            int w = 0, h = 0;
            try { w = Screen.width; h = Screen.height; } catch { }
            if (w <= 0 || h <= 0) return false;
            PixelTier next;
            long px = (long)w * (long)h;
            if (px <= 1300000L) next = PixelTier.Std;
            else if (px <= 2300000L) next = PixelTier.Fhd;
            else next = PixelTier.HiDpi;

            bool changed = (w != LastScreenW || h != LastScreenH || next != Pixels);
            LastScreenW = w;
            LastScreenH = h;
            Pixels = next;
            return changed;
        }

        public static void PollMemory(bool force)
        {
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch { }
            if (!force && now < nextMemPoll) return;
            nextMemPoll = now + 2.5f;

            try
            {
                MEMORYSTATUSEX st = new MEMORYSTATUSEX();
                st.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref st))
                {
                    TotalVasMB = (int)(st.ullTotalVirtual / (1024UL * 1024UL));
                    AvailVasMB = (int)(st.ullAvailVirtual / (1024UL * 1024UL));
                    UsedVasMB = Math.Max(0, TotalVasMB - AvailVasMB);
                    AvailPhysMB = (int)(st.ullAvailPhys / (1024UL * 1024UL));
                    int warnThreshold = TotalVasMB > 3000 ? 3200 : (int)(TotalVasMB * 0.80f);
                    VasWarning = UsedVasMB >= warnThreshold;
                    return;
                }
            }
            catch { }

            // Fallback：无法调用 Win32 时仅做安全估算
            TotalVasMB = Is64BitOs ? 4096 : 2048;
            UsedVasMB = 0;
            AvailVasMB = TotalVasMB;
            VasWarning = false;
        }

        public static void ObserveBigMapIo(string sceneName, float ioSec)
        {
            if (ioSec <= 0.1f) return;
            if (!IsLargeScene(sceneName)) return;
            LastBigMapIoSec = ioSec;
            // 大场景包体 280~388MB（加密未压缩）：SSD 通常 3~8s，机械盘通常 >11s
            if (ioSec >= 11.0f) DetectedStorage = StorageTier.Hdd;
            else if (ioSec <= 8.5f) DetectedStorage = StorageTier.Ssd;
        }

        public static bool IsLargeScene(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s == "M0000" || s == "M0013" || s == "M0001" || s == "M0019" || s == "M0020" || s == "M0031" || s == "M0022";
        }

        public static StorageTier EffectiveStorage(string storageCfg)
        {
            if (storageCfg == "hdd") return StorageTier.Hdd;
            if (storageCfg == "ssd") return StorageTier.Ssd;
            return DetectedStorage == StorageTier.Unknown ? StorageTier.Ssd : DetectedStorage;
        }

        static CpuTier ClassifyCpu(string name, int cores)
        {
            string u = (name ?? "").ToUpperInvariant();
            if (cores <= 2) return CpuTier.Low;
            if (ContainsAny(u, new string[] { "CELERON", "PENTIUM", "ATOM", "CORE2", "CORE(TM)2", "ATHLON", "SEMPRON", "A4-", "A6-", "A8-", "E1-", "E2-" }))
                return CpuTier.Low;
            // 低压轻薄本双核四线程（如 i5-6200U / i5-7200U / M3 / Y 系列）
            if (cores <= 4 && (u.IndexOf("U ", StringComparison.Ordinal) >= 0 || u.EndsWith("U") || u.IndexOf("Y ", StringComparison.Ordinal) >= 0))
                return CpuTier.Low;
            if (cores >= 8) return CpuTier.High;
            if (cores >= 6 && ContainsAny(u, new string[] { "I5-", "I7-", "I9-", "RYZEN", "XEON", "ULTRA" }))
                return CpuTier.High;
            return CpuTier.Mid;
        }

        static GpuTier ClassifyGpu(string name, string vendor, int vramMB)
        {
            string u = ((name ?? "") + " " + (vendor ?? "")).ToUpperInvariant();
            // 显存明确偏低（<1536MB，注意 Unity 4.6 DX9 高端卡截断为 3072MB，不受此影响）
            if (vramMB > 0 && vramMB < 1536) return GpuTier.LowIgpu;
            // 核显 / 极低端独显 / 软件光栅
            if (ContainsAny(u, new string[] {
                "INTEL", "UHD", "HD GRAPHICS", "IRIS", "VEGA", "RADEON(TM) GRAPHICS", "RADEON GRAPHICS",
                "MX1", "MX2", "MX3", "MX4", "GT 6", "GT 7", "GT 1030", "GT 1010", "GMA",
                "R5 ", "R7 ", "BASIC RENDER", "MICROSOFT", "SWIFT", "SOFTWARE"
            }))
            {
                // 排除 Intel Arc 独立显卡
                if (u.IndexOf("ARC", StringComparison.Ordinal) >= 0 && u.IndexOf("PRO", StringComparison.Ordinal) < 0)
                    return GpuTier.Mid;
                return GpuTier.LowIgpu;
            }
            // 中高端独显（在 Unity 4.6 DX9 下 GPU 几乎无瓶颈，主瓶颈在 CPU DrawCall）
            if (ContainsAny(u, new string[] {
                "RTX 206", "RTX 207", "RTX 208", "RTX 30", "RTX 40", "RTX 50",
                "RX 66", "RX 67", "RX 68", "RX 69", "RX 76", "RX 77", "RX 78", "RX 79", "RX 90",
                "GTX 107", "GTX 108", "GTX 166", "GTX 980", "TITAN", "ARC A7", "ARC B5"
            }))
            {
                // RTX 3050 / 2050 移动版归 Mid 更稳妥
                if (ContainsAny(u, new string[] { "RTX 3050", "RTX 2050" })) return GpuTier.Mid;
                return GpuTier.High;
            }
            return GpuTier.Mid;
        }

        static MemTier ClassifyMem(int ramMB, bool is64)
        {
            if (!is64 || (ramMB > 0 && ramMB <= 6144)) return MemTier.Tight;
            if (ramMB <= 10240) return MemTier.Normal;
            return MemTier.Ample;
        }

        static bool ContainsAny(string hay, string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
                if (hay.IndexOf(needles[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public static string CpuLabel()
        {
            return Cpu == CpuTier.High ? "高" : (Cpu == CpuTier.Mid ? "中" : "低");
        }

        public static string GpuLabel()
        {
            return Gpu == GpuTier.High ? "高端独显" : (Gpu == GpuTier.Mid ? "主流独显" : "核显/低端");
        }

        public static string PixelLabel()
        {
            return Pixels == PixelTier.HiDpi ? "高分屏(2K/4K)" : (Pixels == PixelTier.Fhd ? "1080P" : "标清/768P");
        }

        public static string MemLabel()
        {
            return Mem == MemTier.Ample ? "充裕" : (Mem == MemTier.Normal ? "常规(8G)" : "吃紧(<=6G/32位)");
        }

        public static string StorageLabel(string cfg)
        {
            StorageTier s = EffectiveStorage(cfg);
            string src = cfg == "auto" ? (DetectedStorage == StorageTier.Unknown ? "默认SSD" : "实测") : "手动";
            return (s == StorageTier.Hdd ? "HDD机械" : "SSD固态") + "(" + src + ")";
        }

        public static string ShortSummary()
        {
            return "CPU=" + CpuLabel() + "(" + ProcessorCount + "T) GPU=" + GpuLabel() +
                   " 屏=" + LastScreenW + "x" + LastScreenH + "@" + RefreshRate + "Hz(" + PixelLabel() + ")" +
                   " RAM=" + SystemRamMB + "MB(" + MemLabel() + ")" +
                   " VAS=" + UsedVasMB + "/" + TotalVasMB + "MB";
        }

        public static string FullReport(string storageCfg)
        {
            PollMemory(true);
            RefreshPixels();
            return
                "CPU       : " + CpuName + " (" + ProcessorCount + " 线程 -> " + CpuLabel() + ")\n" +
                "GPU       : " + GpuName + " [DX9上报VRAM=" + ReportedVramMB + "MB] -> " + GpuLabel() + "\n" +
                "分辨率    : " + LastScreenW + "x" + LastScreenH + " @" + RefreshRate + "Hz -> " + PixelLabel() + "\n" +
                "系统内存  : " + SystemRamMB + " MB (可用 " + AvailPhysMB + " MB, " + (Is64BitOs ? "64位OS" : "32位OS") + ") -> " + MemLabel() + "\n" +
                "32位VAS   : 已用 " + UsedVasMB + " / " + TotalVasMB + " MB (剩余 " + AvailVasMB + " MB)" + (VasWarning ? " [接近上限!]" : "") + "\n" +
                "磁盘策略  : " + StorageLabel(storageCfg) + (LastBigMapIoSec > 0 ? " (最近大地图I/O=" + LastBigMapIoSec.ToString("F2", CultureInfo.InvariantCulture) + "s)" : "");
        }
    }
}
