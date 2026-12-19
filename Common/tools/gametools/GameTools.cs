// GameTools.cs - window capture and reliable synthetic input for Tale of Wuxia.
// Window discovery uses EnumWindows so it works even under restricted process enumeration.
//
//   GameTools info                                      window rect / client rect / DPI state
//   GameTools shot   <file.png> [x y w h]               capture window (PrintWindow + BitBlt fallback)
//   GameTools move   <x> <y> [--client] [--delay ms]    move cursor and send WM_MOUSEMOVE nudge
//   GameTools click  <x> <y> [--client] [--hold ms] [--delay ms] [--repeat n] [--interval ms]
//   GameTools rclick <x> <y> [--client] [--hold ms] [--delay ms] [--repeat n] [--interval ms]
//   GameTools key    <key|vk> [--hold ms] [--repeat n] [--interval ms]
//   GameTools focus                                     bring the game window to front
//   GameTools procs                                     diagnostic: visible process names
//
// Build: csc.exe /nologo /platform:x86 /r:System.Drawing.dll /out:GameTools.exe GameTools.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class GameTools
{
    const string TITLE_MATCH = "Tale of Wuxia";

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public INPUTUNION u; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);

    const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    const uint MOUSEEVENTF_MOVE = 0x0001;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;
    const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const int SRCCOPY = 0x00CC0020;

    static IntPtr g_hwnd = IntPtr.Zero;

    static void Main(string[] args)
    {
        EnableDpiAwareness();
        try { Run(args); }
        catch (Exception e) { Console.Error.WriteLine("ERROR " + e.GetType().Name + ": " + e.Message); Environment.ExitCode = 1; }
    }

    static void EnableDpiAwareness()
    {
        try
        {
            if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; // PER_MONITOR_AWARE_V2
        }
        catch { }
        try { SetProcessDPIAware(); }
        catch { }
    }

    static bool HasFlag(string[] args, string flag)
    {
        for (int i = 0; i < args.Length; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static int GetIntFlag(string[] args, string flag, int defVal)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return ParseInt(args[i + 1]);
        return defVal;
    }

    static string[] PositionalArgs(string[] args, int startIdx)
    {
        List<string> pos = new List<string>();
        for (int i = startIdx; i < args.Length; i++)
        {
            string a = args[i];
            if (string.Equals(a, "--client", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(a, "--delay", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--hold", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--repeat", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--interval", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }
            pos.Add(a);
        }
        return pos.ToArray();
    }

    static void Run(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("GameTools <info|shot|printshot|move|click|rclick|key|focus|procs> ...");
            Console.WriteLine("  move/click/rclick <x> <y> [--client] [--delay 60] [--hold 70] [--repeat 1] [--interval 180]");
            Console.WriteLine("  key <key|vk> [--hold 70] [--repeat 1] [--interval 180]");
            return;
        }
        string cmd = args[0].ToLowerInvariant();
        string[] pos = PositionalArgs(args, 1);
        int delayMs = Math.Max(0, GetIntFlag(args, "--delay", 60));
        int holdMs = Math.Max(15, GetIntFlag(args, "--hold", 70));
        int repeat = Math.Max(1, GetIntFlag(args, "--repeat", 1));
        int intervalMs = Math.Max(0, GetIntFlag(args, "--interval", 180));
        bool client = HasFlag(args, "--client");

        switch (cmd)
        {
            case "info": Info(); break;
            case "shot": Shot(pos); break;
            case "printshot": PrintShot(pos); break;
            case "move":
                if (pos.Length < 2) throw new ArgumentException("usage: move <x> <y> [--client]");
                Move(pos[0], pos[1], client, delayMs);
                break;
            case "click":
                if (pos.Length < 2) throw new ArgumentException("usage: click <x> <y> [--client]");
                Click(pos[0], pos[1], client, false, delayMs, holdMs, repeat, intervalMs);
                break;
            case "rclick":
                if (pos.Length < 2) throw new ArgumentException("usage: rclick <x> <y> [--client]");
                Click(pos[0], pos[1], client, true, delayMs, holdMs, repeat, intervalMs);
                break;
            case "key":
                if (pos.Length < 1) throw new ArgumentException("usage: key <key|vk>");
                SendKey(ParseKey(pos[0]), holdMs, repeat, intervalMs);
                break;
            case "focus": Focus(); break;
            case "procs": Procs(); break;
            default: Console.WriteLine("unknown command " + args[0]); break;
        }
    }

    static void Procs()
    {
        System.Diagnostics.Process[] all = System.Diagnostics.Process.GetProcesses();
        Console.WriteLine("visible processes: " + all.Length);
        foreach (System.Diagnostics.Process p in all) Console.Write(p.ProcessName + " ");
        Console.WriteLine();
    }

    static IntPtr Window()
    {
        if (g_hwnd != IntPtr.Zero) return g_hwnd;
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true;
            StringBuilder sb = new StringBuilder(512);
            GetWindowTextW(h, sb, sb.Capacity);
            string t = sb.ToString();
            if (t.IndexOf(TITLE_MATCH, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                RECT r; GetWindowRect(h, out r);
                if (r.Right - r.Left > 200 && r.Bottom - r.Top > 200) { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        if (found == IntPtr.Zero) throw new Exception("game window not found (title contains '" + TITLE_MATCH + "')");
        g_hwnd = found;
        return found;
    }

    static int ParseInt(string s)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt32(s.Substring(2), 16);
        return int.Parse(s);
    }

    static int ParseKey(string s)
    {
        string k = s.Trim().ToUpperInvariant();
        if (k == "SPACE") return 0x20;
        if (k == "ENTER" || k == "RETURN") return 0x0D;
        if (k == "ESC" || k == "ESCAPE") return 0x1B;
        if (k == "TAB") return 0x09;
        if (k == "BACKSPACE" || k == "BACK") return 0x08;
        if (k == "UP") return 0x26;
        if (k == "DOWN") return 0x28;
        if (k == "LEFT") return 0x25;
        if (k == "RIGHT") return 0x27;
        if (k == "PGUP" || k == "PAGEUP") return 0x21;
        if (k == "PGDN" || k == "PAGEDOWN" || k == "NEXT") return 0x22;
        if (k == "END") return 0x23;
        if (k == "HOME") return 0x24;
        if (k == "INSERT" || k == "INS") return 0x2D;
        if (k == "DELETE" || k == "DEL") return 0x2E;
        if (k.Length == 1)
        {
            char ch = k[0];
            if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) return (int)ch;
        }
        if (k.StartsWith("F") && k.Length >= 2 && k.Length <= 3)
        {
            int fn;
            if (int.TryParse(k.Substring(1), out fn) && fn >= 1 && fn <= 12) return 0x70 + (fn - 1);
        }
        return ParseInt(s);
    }

    static void Focus()
    {
        IntPtr h = Window();
        if (IsIconic(h)) ShowWindow(h, 9);
        ShowWindow(h, 5);

        uint pid;
        uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        uint myThread = GetCurrentThreadId();
        bool attached = false;
        if (fgThread != myThread) attached = AttachThreadInput(myThread, fgThread, true);

        BringWindowToTop(h);
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
        SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
        SetForegroundWindow(h);

        if (attached) AttachThreadInput(myThread, fgThread, false);
        Thread.Sleep(200);
        Console.WriteLine("focus -> foreground=" + (GetForegroundWindow() == h));
    }

    static void Info()
    {
        IntPtr h = Window();
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        RECT w, c;
        GetWindowRect(h, out w);
        GetClientRect(h, out c);
        POINT pt = new POINT();
        ClientToScreen(h, ref pt);
        Console.WriteLine("hwnd=0x" + h.ToInt64().ToString("X") + " pid=" + pid);
        Console.WriteLine("window = " + w.Left + "," + w.Top + " " + (w.Right - w.Left) + "x" + (w.Bottom - w.Top));
        Console.WriteLine("client = " + c.Right + "x" + c.Bottom + " origin=" + pt.X + "," + pt.Y);
        Console.WriteLine("sm=" + GetSystemMetrics(0) + "x" + GetSystemMetrics(1) + " vscreen=(" + GetSystemMetrics(76) + "," + GetSystemMetrics(77) + "," + GetSystemMetrics(78) + "," + GetSystemMetrics(79) + ")");
        Console.WriteLine("foreground=" + (GetForegroundWindow() == h));
        Console.WriteLine("tool is 64bit=" + (IntPtr.Size == 8));
    }

    static void EnsureDirForFile(string file)
    {
        string dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
    }

    static void Shot(string[] pos)
    {
        if (pos.Length < 1) throw new ArgumentException("usage: shot <file.png> [x y w h]");
        IntPtr h = Window();
        RECT wr;
        GetWindowRect(h, out wr);
        int winW = Math.Max(1, wr.Right - wr.Left);
        int winH = Math.Max(1, wr.Bottom - wr.Top);
        string file = pos[0];
        EnsureDirForFile(file);

        using (Bitmap winBmp = new Bitmap(winW, winH, PixelFormat.Format32bppArgb))
        {
            bool pwOk = false;
            using (Graphics g = Graphics.FromImage(winBmp))
            {
                IntPtr hdc = g.GetHdc();
                pwOk = PrintWindow(h, hdc, 2); // PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            if (!pwOk)
            {
                IntPtr screen = GetDC(IntPtr.Zero);
                IntPtr mem = CreateCompatibleDC(screen);
                IntPtr hbmp = CreateCompatibleBitmap(screen, winW, winH);
                IntPtr old = SelectObject(mem, hbmp);
                BitBlt(mem, 0, 0, winW, winH, screen, wr.Left, wr.Top, SRCCOPY);
                SelectObject(mem, old);
                using (Bitmap fallback = Image.FromHbitmap(hbmp))
                using (Graphics g2 = Graphics.FromImage(winBmp))
                {
                    g2.DrawImageUnscaled(fallback, 0, 0);
                }
                DeleteObject(hbmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }

            if (pos.Length >= 5)
            {
                int cx = Math.Max(0, int.Parse(pos[1]) - wr.Left);
                int cy = Math.Max(0, int.Parse(pos[2]) - wr.Top);
                int cw = Math.Min(winW - cx, int.Parse(pos[3]));
                int ch = Math.Min(winH - cy, int.Parse(pos[4]));
                using (Bitmap cropped = winBmp.Clone(new Rectangle(cx, cy, Math.Max(1, cw), Math.Max(1, ch)), PixelFormat.Format32bppArgb))
                {
                    cropped.Save(file, ImageFormat.Png);
                }
                Console.WriteLine("saved " + file + " " + cw + "x" + ch + " pw=" + pwOk);
            }
            else
            {
                winBmp.Save(file, ImageFormat.Png);
                Console.WriteLine("saved " + file + " " + winW + "x" + winH + " pw=" + pwOk);
            }
        }
    }

    static void PrintShot(string[] pos)
    {
        if (pos.Length < 1) throw new ArgumentException("usage: printshot <file.png>");
        Shot(pos);
    }

    static void SendOneMouse(uint flags)
    {
        INPUT[] inp = new INPUT[1];
        inp[0].type = INPUT_MOUSE;
        inp[0].u.mi.dwFlags = flags;
        uint sent = SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        if (sent == 0)
            Console.Error.WriteLine("WARN SendInput mouse failed err=" + Marshal.GetLastWin32Error());
    }

    static void SendAbsMouseMove(int sx, int sy)
    {
        int vx = GetSystemMetrics(76); // SM_XVIRTUALSCREEN
        int vy = GetSystemMetrics(77); // SM_YVIRTUALSCREEN
        int vw = GetSystemMetrics(78); // SM_CXVIRTUALSCREEN
        int vh = GetSystemMetrics(79); // SM_CYVIRTUALSCREEN
        if (vw <= 1 || vh <= 1)
        {
            SetCursorPos(sx, sy);
            SendOneMouse(MOUSEEVENTF_MOVE);
            return;
        }
        int dx = (int)Math.Round(((sx - vx) * 65535.0) / (vw - 1));
        int dy = (int)Math.Round(((sy - vy) * 65535.0) / (vh - 1));
        if (dx < 0) dx = 0; else if (dx > 65535) dx = 65535;
        if (dy < 0) dy = 0; else if (dy > 65535) dy = 65535;

        INPUT[] inp = new INPUT[1];
        inp[0].type = INPUT_MOUSE;
        inp[0].u.mi.dx = dx;
        inp[0].u.mi.dy = dy;
        inp[0].u.mi.dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
        uint sent = SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        if (sent == 0)
        {
            Console.Error.WriteLine("WARN SendInput abs-move failed err=" + Marshal.GetLastWin32Error());
            SetCursorPos(sx, sy);
            SendOneMouse(MOUSEEVENTF_MOVE);
        }
    }

    static void Move(string sx, string sy, bool client, int delayMs)
    {
        POINT before; GetCursorPos(out before);
        int x = int.Parse(sx), y = int.Parse(sy);
        IntPtr h = Window();
        if (client)
        {
            POINT pt = new POINT(); pt.X = x; pt.Y = y;
            ClientToScreen(h, ref pt);
            x = pt.X; y = pt.Y;
        }
        SendAbsMouseMove(x, y);
        if (delayMs > 0) Thread.Sleep(delayMs);

        POINT actual;
        GetCursorPos(out actual);
        POINT acl = actual;
        ScreenToClient(h, ref acl);
        Console.WriteLine("move before=(" + before.X + "," + before.Y + ") req=(" + x + "," + y + ") screen=(" + actual.X + "," + actual.Y + ") client=(" + acl.X + "," + acl.Y + ")");
    }

    static void Click(string sx, string sy, bool client, bool right, int delayMs, int holdMs, int repeat, int intervalMs)
    {
        Move(sx, sy, client, delayMs);
        uint downFlag = right ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
        uint upFlag = right ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP;
        for (int i = 0; i < repeat; i++)
        {
            SendOneMouse(downFlag);
            Thread.Sleep(holdMs);
            SendOneMouse(upFlag);
            if (delayMs > 0) Thread.Sleep(delayMs);
            if (i < repeat - 1 && intervalMs > 0) Thread.Sleep(intervalMs);
        }
        Console.WriteLine((right ? "rclick" : "click") + " repeat=" + repeat + " hold=" + holdMs + "ms");
    }

    static bool IsExtendedVk(int vk)
    {
        return (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E;
    }

    static void SendOneKey(int vk, bool up)
    {
        INPUT[] inp = new INPUT[1];
        inp[0].type = INPUT_KEYBOARD;
        inp[0].u.ki.wVk = (ushort)vk;
        inp[0].u.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
        uint flags = up ? KEYEVENTF_KEYUP : 0;
        if (IsExtendedVk(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
        inp[0].u.ki.dwFlags = flags;
        uint sent = SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        if (sent == 0)
            Console.Error.WriteLine("WARN SendInput key failed vk=0x" + vk.ToString("X") + " err=" + Marshal.GetLastWin32Error());
    }

    static void SendKey(int vk, int holdMs, int repeat, int intervalMs)
    {
        for (int i = 0; i < repeat; i++)
        {
            SendOneKey(vk, false);
            Thread.Sleep(holdMs);
            SendOneKey(vk, true);
            Thread.Sleep(60);
            if (i < repeat - 1 && intervalMs > 0) Thread.Sleep(intervalMs);
        }
        Console.WriteLine("key vk=0x" + vk.ToString("X") + " repeat=" + repeat + " hold=" + holdMs + "ms");
    }
}
