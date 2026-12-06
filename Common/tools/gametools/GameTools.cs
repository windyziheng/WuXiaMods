// GameTools.cs - window capture and synthetic input for the Tale of Wuxia mod work.
// Window discovery is done through EnumWindows so the tool works even when the
// hosting sandbox hides the game's process from process enumeration.
//
//   GameTools info                          window rect / state
//   GameTools shot  <file.png> [x y w h]    capture screen (window rect by default)
//   GameTools click <x> <y> [--client]      left click (screen coords by default)
//   GameTools rclick <x> <y> [--client]
//   GameTools move  <x> <y> [--client]
//   GameTools key   <vk>                    key down+up
//   GameTools focus                         bring the game window to front
//   GameTools procs                         diagnostic: process names visible here
//
// Build: csc.exe /platform:x86 /r:System.Drawing.dll /out:GameTools.exe GameTools.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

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
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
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
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const int SRCCOPY = 0x00CC0020;

    static IntPtr g_hwnd = IntPtr.Zero;

    static void Main(string[] args)
    {
        try { Run(args); }
        catch (Exception e) { Console.Error.WriteLine("ERROR " + e.GetType().Name + ": " + e.Message); }
    }

    static bool Has(string s) { foreach (string a in Environment.GetCommandLineArgs()) if (a == s) return true; return false; }

    static void Run(string[] args)
    {
        if (args.Length == 0) { Console.WriteLine("GameTools <info|shot|click|rclick|move|key|focus|procs> ..."); return; }
        switch (args[0])
        {
            case "info": Info(); break;
            case "shot": Shot(args); break;
            case "printshot": PrintShot(args); break;
            case "click": Click(args[1], args[2], Has("--client"), false); break;
            case "rclick": Click(args[1], args[2], Has("--client"), true); break;
            case "move": Move(args[1], args[2], Has("--client")); break;
            case "key": Key(ParseInt(args[1])); break;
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
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040); // TOPMOST, no move/size, show
        SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040); // back to NOTOPMOST
        SetForegroundWindow(h);

        if (attached) AttachThreadInput(myThread, fgThread, false);
        System.Threading.Thread.Sleep(300);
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
        Console.WriteLine("foreground=" + (GetForegroundWindow() == h));
        Console.WriteLine("tool is 64bit=" + (IntPtr.Size == 8));
    }

    static void Shot(string[] args)
    {
        IntPtr h = Window();
        RECT w;
        GetWindowRect(h, out w);
        int x = w.Left, y = w.Top, cw = w.Right - w.Left, ch = w.Bottom - w.Top;
        if (args.Length >= 6)
        {
            x = int.Parse(args[2]); y = int.Parse(args[3]);
            cw = int.Parse(args[4]); ch = int.Parse(args[5]);
        }
        string file = args[1];

        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr bmp = CreateCompatibleBitmap(screen, cw, ch);
        IntPtr old = SelectObject(mem, bmp);
        bool ok = BitBlt(mem, 0, 0, cw, ch, screen, x, y, SRCCOPY);
        SelectObject(mem, old);
        using (Bitmap b = Image.FromHbitmap(bmp)) { b.Save(file, ImageFormat.Png); }
        DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        Console.WriteLine("saved " + file + " " + cw + "x" + ch + " at " + x + "," + y + " ok=" + ok);
    }

    // PW_RENDERFULLCONTENT (2) captures DWM-composited content even when occluded.
    static void PrintShot(string[] args)
    {
        IntPtr h = Window();
        RECT r;
        GetWindowRect(h, out r);
        int w = r.Right - r.Left, hh = r.Bottom - r.Top;
        using (Bitmap bmp = new Bitmap(w, hh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                bool ok = PrintWindow(h, hdc, 2);
                g.ReleaseHdc(hdc);
                if (!ok) Console.WriteLine("PrintWindow returned false");
            }
            bmp.Save(args[1], ImageFormat.Png);
        }
        Console.WriteLine("saved " + args[1] + " " + w + "x" + hh);
    }

    static void Move(string sx, string sy, bool client)
    {
        int x = int.Parse(sx), y = int.Parse(sy);
        if (client)
        {
            POINT pt = new POINT(); pt.X = x; pt.Y = y;
            ClientToScreen(Window(), ref pt);
            x = pt.X; y = pt.Y;
        }
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(40);
    }

    static void Click(string sx, string sy, bool client, bool right)
    {
        Move(sx, sy, client);
        INPUT[] inp = new INPUT[2];
        inp[0].type = INPUT_MOUSE; inp[0].u.mi.dwFlags = right ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
        inp[1].type = INPUT_MOUSE; inp[1].u.mi.dwFlags = right ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP;
        SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
    }

    static void Key(int vk)
    {
        INPUT[] inp = new INPUT[2];
        inp[0].type = INPUT_KEYBOARD; inp[0].u.ki.wVk = (ushort)vk;
        inp[1].type = INPUT_KEYBOARD; inp[1].u.ki.wVk = (ushort)vk; inp[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
        SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
    }
}



