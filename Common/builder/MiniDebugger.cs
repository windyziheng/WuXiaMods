// MiniDebugger.cs - minimal first-chance exception logger for the game process.
//
// Usage: MiniDebugger.exe <exePath> <logPath> [seconds]
//
// It starts the target under DEBUG_ONLY_THIS_PROCESS and logs every exception with
// its code / address / owning module + offset, then continues first-chance faults so
// the game keeps running (a swallowed fault inside DllMain is exactly what we need
// to see). Second-chance faults are logged and passed through.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class MiniDebugger
{
    const uint DEBUG_ONLY_THIS_PROCESS = 0x00000002;
    const uint DBG_CONTINUE = 0x00010002;
    const uint DBG_EXCEPTION_NOT_HANDLED = 0x80010001;
    const uint EXCEPTION_DEBUG_EVENT = 1;
    const uint LOAD_DLL_DEBUG_EVENT = 6;
    const uint EXIT_PROCESS_DEBUG_EVENT = 5;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public uint cb;
        public string lpReserved, lpDesktop, lpTitle;
        public uint dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public ushort wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public uint dwProcessId, dwThreadId;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct DEBUG_EVENT
    {
        [FieldOffset(0)] public uint dwDebugEventCode;
        [FieldOffset(4)] public uint dwProcessId;
        [FieldOffset(8)] public uint dwThreadId;
        [FieldOffset(12)] public uint ExceptionCode;
        [FieldOffset(16)] public uint ExceptionFlags;
        [FieldOffset(20)] public uint ExceptionNext;
        [FieldOffset(24)] public uint ExceptionAddress;
        [FieldOffset(28)] public uint NumberParameters;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MODULEENTRY32W
    {
        public uint dwSize, th32ModuleID, th32ProcessID, GlblcntUsage, ProccntUsage;
        public IntPtr modBaseAddr;
        public uint modBaseSize;
        public IntPtr hModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExePath;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WaitForDebugEvent(out DEBUG_EVENT de, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ContinueDebugEvent(uint pid, uint tid, uint status);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DebugActiveProcessStop(uint pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool Module32FirstW(IntPtr snap, ref MODULEENTRY32W me);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool Module32NextW(IntPtr snap, ref MODULEENTRY32W me);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr h, uint code);

    static StreamWriter log;
    static List<KeyValuePair<uint, KeyValuePair<uint, string>>> mods =
        new List<KeyValuePair<uint, KeyValuePair<uint, string>>>();

    static void L(string s) { log.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s); log.Flush(); }

    static void RefreshModules(uint pid)
    {
        mods.Clear();
        IntPtr snap = CreateToolhelp32Snapshot(0x00000008 | 0x00000010, pid);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return;
        MODULEENTRY32W me = new MODULEENTRY32W();
        me.dwSize = (uint)Marshal.SizeOf(typeof(MODULEENTRY32W));
        if (Module32FirstW(snap, ref me))
        {
            do
            {
                mods.Add(new KeyValuePair<uint, KeyValuePair<uint, string>>(
                    (uint)me.modBaseAddr.ToInt64(),
                    new KeyValuePair<uint, string>(me.modBaseSize, me.szModule)));
            } while (Module32NextW(snap, ref me));
        }
        CloseHandle(snap);
    }

    static string Describe(uint addr)
    {
        foreach (var m in mods)
        {
            uint b = m.Key, size = m.Value.Key;
            if (size == 0) size = 0x100000;
            if (addr >= b && addr < b + size)
                return m.Value.Value + "+0x" + (addr - b).ToString("X");
        }
        return "?";
    }

    static int Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wuxia.exe");
        string logPath = args.Length > 1 ? args[1] : Path.Combine(Path.GetDirectoryName(exe), @"debug\minidbg.log");
        int seconds = args.Length > 2 ? int.Parse(args[2]) : 40;

        Directory.CreateDirectory(Path.GetDirectoryName(logPath));
        log = new StreamWriter(logPath, false, Encoding.UTF8);

        STARTUPINFO si = new STARTUPINFO();
        si.cb = (uint)Marshal.SizeOf(typeof(STARTUPINFO));
        PROCESS_INFORMATION pi;
        string dir = Path.GetDirectoryName(exe);
        if (!CreateProcessW(exe, null, IntPtr.Zero, IntPtr.Zero, false,
            DEBUG_ONLY_THIS_PROCESS, IntPtr.Zero, dir, ref si, out pi))
        {
            L("CreateProcess failed, err=" + Marshal.GetLastWin32Error());
            log.Close();
            return 2;
        }
        L("started pid=" + pi.dwProcessId);

        Stopwatch sw = Stopwatch.StartNew();
        int faults = 0;
        RefreshModules(pi.dwProcessId);

        while (sw.Elapsed.TotalSeconds < seconds)
        {
            DEBUG_EVENT de;
            if (!WaitForDebugEvent(out de, 500)) continue;

            if (de.dwDebugEventCode == EXCEPTION_DEBUG_EVENT)
            {
                faults++;
                string desc = Describe(de.ExceptionAddress);
                bool first = de.ExceptionFlags == 0;
                L("EXCEPTION #" + faults + " code=0x" + de.ExceptionCode.ToString("X8") +
                  " addr=0x" + de.ExceptionAddress.ToString("X8") + " (" + desc + ")" +
                  (first ? " first-chance" : " second-chance"));
                if (de.ExceptionCode == 0xC0000005 && de.NumberParameters >= 2)
                {
                    L("   access violation");
                }
                ContinueDebugEvent(de.dwProcessId, de.dwThreadId, first ? DBG_CONTINUE : DBG_EXCEPTION_NOT_HANDLED);
            }
            else if (de.dwDebugEventCode == LOAD_DLL_DEBUG_EVENT)
            {
                RefreshModules(de.dwProcessId);
                ContinueDebugEvent(de.dwProcessId, de.dwThreadId, DBG_CONTINUE);
            }
            else if (de.dwDebugEventCode == EXIT_PROCESS_DEBUG_EVENT)
            {
                L("process exited");
                ContinueDebugEvent(de.dwProcessId, de.dwThreadId, DBG_CONTINUE);
                break;
            }
            else
            {
                ContinueDebugEvent(de.dwProcessId, de.dwThreadId, DBG_CONTINUE);
            }
        }

        L("stopping after " + seconds + "s, faults=" + faults);
        try { DebugActiveProcessStop(pi.dwProcessId); } catch { }
        try { TerminateProcess(pi.hProcess, 0); } catch { }
        try { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); } catch { }
        log.Close();
        return 0;
    }
}

