// Native.cs - Win32 interop to make the game window mouse-resizable.
//
// Unity 4.6 windowed windows are created with a fixed border (no WS_THICKFRAME),
// so the user cannot drag-resize them. Adding WS_THICKFRAME (+WS_MAXIMIZEBOX) and
// forcing a frame change gives the window a standard sizing border; the OS then
// handles drag-resize and Unity follows the new client size. The original style is
// saved and restored on disable / fullscreen so the change is fully reversible.
using System;
using System.Runtime.InteropServices;

namespace WindowScale
{
    public static class Native
    {
        const int GWL_STYLE = -16;
        const int WS_THICKFRAME = 0x00040000;
        const int WS_MAXIMIZEBOX = 0x00010000;
        const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_FRAMECHANGED = 0x0020;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int idx, IntPtr val);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        const uint SWP_NOACTIVATE = 0x0010;

        // Resize the window to a target CLIENT size while KEEPING its position.
        // Screen.SetResolution re-centers the window in Unity 4.6 windowed mode, which
        // fights the user moving/resizing it; SetWindowPos with the current origin does
        // not. The non-client border (thick frame + caption) is compensated so the client
        // area lands exactly on the target (otherwise a min-size clamp oscillates).
        public static bool ResizeWindow(int clientW, int clientH)
        {
            IntPtr h = GameHwnd();
            if (h == IntPtr.Zero) return false;
            RECT wr, cr;
            if (!GetWindowRect(h, out wr) || !GetClientRect(h, out cr)) return false;
            int bw = (wr.Right - wr.Left) - (cr.Right - cr.Left);
            int bh = (wr.Bottom - wr.Top) - (cr.Bottom - cr.Top);
            return SetWindowPos(h, IntPtr.Zero, wr.Left, wr.Top, clientW + bw, clientH + bh,
                                SWP_NOZORDER | SWP_NOACTIVATE);
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr hMon, ref MONITORINFO mi);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
        const uint WM_NCHITTEST = 0x0084;
        const uint MONITOR_DEFAULTTONEAREST = 2;

        // Full size of the monitor the game window is on. Unity 4.6 Screen.resolutions
        // may omit the native ultrawide mode (e.g. lists up to 2560x1440 on a 3440x1440
        // panel), so the window clamp must use the real monitor bounds to allow maximize.
        public static bool MonitorSize(out int w, out int h)
        {
            w = 0; h = 0;
            try
            {
                IntPtr hwnd = GameHwnd();
                if (hwnd == IntPtr.Zero) return false;
                IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfoW(mon, ref mi)) return false;
                w = mi.rcMonitor.Right - mi.rcMonitor.Left;
                h = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                return w > 0 && h > 0;
            }
            catch { return false; }
        }

        // In-process (correct bitness) view of the window style + border hit-test.
        public static string StyleInfo()
        {
            IntPtr h = GameHwnd();
            if (h == IntPtr.Zero) return "no hwnd";
            long s = GetStyle(h).ToInt64();
            RECT r;
            GetWindowRect(h, out r);
            int x = (r.Left + r.Right) / 2, y = r.Bottom - 2;
            IntPtr lp = new IntPtr(x | (y << 16));
            int ht = SendMessage(h, WM_NCHITTEST, IntPtr.Zero, lp).ToInt32();
            return "hwnd=0x" + h.ToInt64().ToString("X") +
                   " style=0x" + s.ToString("X8") +
                   " THICKFRAME=" + ((s & WS_THICKFRAME) != 0) +
                   " rect=" + r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) +
                   " NCHITTEST(bottom)=" + ht + " (15=HTBOTTOM resize,18=HTBORDER fixed,1=HTCLIENT)";
        }

        // Unity's window is not always exposed as Process.MainWindowHandle, so find the
        // visible top-level window that belongs to this process via EnumWindows.
        public static IntPtr GameHwnd()
        {
            try
            {
                uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
                IntPtr found = IntPtr.Zero;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == self && IsWindowVisible(h)) { found = h; return false; }
                    return true;
                }, IntPtr.Zero);
                if (found != IntPtr.Zero) return found;
            }
            catch { }
            try { return System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; }
            catch { return IntPtr.Zero; }
        }

        static IntPtr GetStyle(IntPtr h)
        {
            if (IntPtr.Size == 8) return GetWindowLongPtr64(h, GWL_STYLE);
            return new IntPtr(GetWindowLong(h, GWL_STYLE));
        }
        static void SetStyle(IntPtr h, IntPtr style)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, GWL_STYLE, style);
            else SetWindowLong(h, GWL_STYLE, style.ToInt32());
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
        }

        public static bool IsResizable(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            long s = GetStyle(h).ToInt64();
            return (s & WS_THICKFRAME) != 0;
        }

        // Add the sizing border; returns the original style (for restore).
        public static IntPtr EnableResize(IntPtr h)
        {
            if (h == IntPtr.Zero) return IntPtr.Zero;
            IntPtr orig = GetStyle(h);
            long s = orig.ToInt64() | WS_THICKFRAME | WS_MAXIMIZEBOX;
            SetStyle(h, new IntPtr(s));
            return orig;
        }

        public static void RestoreStyle(IntPtr h, IntPtr orig)
        {
            if (h == IntPtr.Zero || orig == IntPtr.Zero) return;
            SetStyle(h, orig);
        }
    }
}
