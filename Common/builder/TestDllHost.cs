// TestDllHost.cs - load a native DLL, resolve an export and call it.
// Progress goes to a log file so a native crash cannot hide it.
// Optional third argument preloads another DLL first, which forces our image to
// be relocated if it prefers the same base (the game has mono.dll at 0x10000000).
//
// Build: csc.exe /platform:x86 /out:TestDllHost.exe TestDllHost.cs
using System;
using System.IO;
using System.Runtime.InteropServices;

static class TestDllHost
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll", EntryPoint = "GetLastError")]
    static extern uint GetLastErrorRaw();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void HelloWorldDelegate();

    static StreamWriter log;
    static void L(string s) { log.WriteLine(s); log.Flush(); }

    static int Main(string[] args)
    {
        string dll = args.Length > 0 ? args[0] : "Mod.dll";
        string export = args.Length > 1 ? args[1] : "_HelloWorld@0";
        string preload = args.Length > 2 ? args[2] : null;
        string logPath = args.Length > 3 ? args[3] : Path.ChangeExtension(dll, ".host.log");

        log = new StreamWriter(logPath, false);
        try
        {
            if (!string.IsNullOrEmpty(preload))
            {
                IntPtr ph = LoadLibraryW(preload);
                L("preload " + preload + " -> 0x" + ph.ToInt64().ToString("X8") + " err=" + Marshal.GetLastWin32Error());
            }

            IntPtr h = LoadLibraryW(dll);
            L("LoadLibrary -> 0x" + h.ToInt64().ToString("X8") + " err=" + Marshal.GetLastWin32Error());
            if (h == IntPtr.Zero) return 2;

            IntPtr fn = GetProcAddress(h, export);
            L("GetProcAddress -> 0x" + fn.ToInt64().ToString("X8"));
            if (fn == IntPtr.Zero) return 3;

            HelloWorldDelegate d = (HelloWorldDelegate)Marshal.GetDelegateForFunctionPointer(fn, typeof(HelloWorldDelegate));
            L("calling");
            d();
            L("call returned OK");
            string wait = Environment.GetEnvironmentVariable("TESTHOST_WAIT_MS");
            int ms;
            if (!string.IsNullOrEmpty(wait) && int.TryParse(wait, out ms))
            {
                L("sleeping " + ms + "ms to let the worker thread run");
                System.Threading.Thread.Sleep(ms);
                L("slept");
            }
            return 0;
        }
        catch (Exception e)
        {
            L("managed exception: " + e.GetType().FullName + ": " + e.Message);
            return 4;
        }
        finally { log.Flush(); log.Close(); }
    }
}

