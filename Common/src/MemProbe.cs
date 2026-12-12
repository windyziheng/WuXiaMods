// MemProbe.cs - 轻量跨进程内存与 32 位虚拟地址空间(VAS)余量探针（纯 .NET，零 Unity 依赖）。
//
// 用于 ModManager 自适应页缓存（充裕档以空间换时间、常规档 LRU 限额、吃紧档自动释放防 OOM），
// 也可被其他 Mod 复用查询系统可用物理内存与 32 位进程剩余虚拟地址空间。
using System;
using System.Runtime.InteropServices;

namespace WuxiaMod
{
    public enum MemHeadroom
    {
        Tight = 0,   // VAS < 750MB 或 可用物理内存 < 1024MB：极省内存，关闭页缓存
        Normal = 1,  // VAS 750..1200MB 或 可用物理内存 1024..2048MB：适度 LRU 缓存
        Ample = 2    // VAS >= 1200MB 且 可用物理内存 >= 2048MB：内存充裕，允许全量页缓存与空闲微预热
    }

    public static class MemProbe
    {
        public static int TotalVasMB = 4096;
        public static int UsedVasMB = 0;
        public static int AvailVasMB = 4096;
        public static int TotalPhysMB = 8192;
        public static int AvailPhysMB = 4096;
        public static MemHeadroom Headroom = MemHeadroom.Normal;

        static int lastPollTick;
        static bool polledOnce;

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

        public static MemHeadroom Poll(bool force)
        {
            int now = Environment.TickCount;
            if (!force && polledOnce && unchecked(now - lastPollTick) < 1500)
                return Headroom;

            lastPollTick = now;
            polledOnce = true;

            try
            {
                MEMORYSTATUSEX st = new MEMORYSTATUSEX();
                st.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref st))
                {
                    TotalVasMB = (int)(st.ullTotalVirtual / (1024UL * 1024UL));
                    AvailVasMB = (int)(st.ullAvailVirtual / (1024UL * 1024UL));
                    UsedVasMB = Math.Max(0, TotalVasMB - AvailVasMB);
                    TotalPhysMB = (int)(st.ullTotalPhys / (1024UL * 1024UL));
                    AvailPhysMB = (int)(st.ullAvailPhys / (1024UL * 1024UL));

                    if (AvailVasMB < 750 || AvailPhysMB < 1024)
                        Headroom = MemHeadroom.Tight;
                    else if (AvailVasMB >= 1200 && AvailPhysMB >= 2048)
                        Headroom = MemHeadroom.Ample;
                    else
                        Headroom = MemHeadroom.Normal;
                    return Headroom;
                }
            }
            catch { }

            Headroom = MemHeadroom.Normal;
            return Headroom;
        }

        public static string HeadroomCn(MemHeadroom h)
        {
            if (h == MemHeadroom.Ample) return "充裕";
            if (h == MemHeadroom.Tight) return "吃紧";
            return "常规";
        }

        public static string Summary()
        {
            Poll(false);
            return "内存" + HeadroomCn(Headroom) + "(VAS剩" + AvailVasMB + "/" + TotalVasMB + "MB, 物理剩" + AvailPhysMB + "MB)";
        }
    }
}
