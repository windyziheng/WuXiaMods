// FeedbackHelper.cs - Windows 剪贴板、浏览器安全跳转、资源管理器定位与异步原生中文编辑器。
//
// 遵循 FolderPicker.cs 同款零死锁策略：
//   * 剪贴板使用 Win32 CF_UNICODETEXT 直读直写（毫秒级、零进程启动闪烁）
//   * 多行中文编辑器与本地截图选择使用独立 STA powershell WinForms 进程，
//     通过 Base64 结果文件跨进程回传，彻底避开 Unity 4.6 NGUI 多行中文输入法痛点与主线程泵死锁
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ModManager
{
    public static class FeedbackHelper
    {
        const uint CF_UNICODETEXT = 13;
        const uint GMEM_MOVEABLE = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll")]
        static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalFree(IntPtr hMem);

        static bool TryOpenClipboard()
        {
            for (int i = 0; i < 6; i++)
            {
                if (OpenClipboard(IntPtr.Zero)) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        public static bool SetClipboardText(string text)
        {
            if (text == null) text = "";
            if (!TryOpenClipboard()) return false;
            IntPtr hGlobal = IntPtr.Zero;
            try
            {
                EmptyClipboard();
                byte[] utf16 = Encoding.Unicode.GetBytes(text + "\0");
                hGlobal = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)(uint)utf16.Length);
                if (hGlobal == IntPtr.Zero) return false;
                IntPtr ptr = GlobalLock(hGlobal);
                if (ptr == IntPtr.Zero)
                {
                    GlobalFree(hGlobal);
                    hGlobal = IntPtr.Zero;
                    return false;
                }
                try
                {
                    Marshal.Copy(utf16, 0, ptr, utf16.Length);
                }
                finally
                {
                    GlobalUnlock(hGlobal);
                }
                if (SetClipboardData(CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
                {
                    GlobalFree(hGlobal);
                    hGlobal = IntPtr.Zero;
                    return false;
                }
                hGlobal = IntPtr.Zero; // ownership transferred to OS clipboard
                return true;
            }
            catch
            {
                if (hGlobal != IntPtr.Zero) { try { GlobalFree(hGlobal); } catch { } }
                return false;
            }
            finally
            {
                try { CloseClipboard(); } catch { }
            }
        }

        public static string GetClipboardText()
        {
            try
            {
                if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return "";
                if (!TryOpenClipboard()) return "";
                try
                {
                    IntPtr hData = GetClipboardData(CF_UNICODETEXT);
                    if (hData == IntPtr.Zero) return "";
                    IntPtr ptr = GlobalLock(hData);
                    if (ptr == IntPtr.Zero) return "";
                    try { return Marshal.PtrToStringUni(ptr) ?? ""; }
                    finally { GlobalUnlock(hData); }
                }
                finally { CloseClipboard(); }
            }
            catch { return ""; }
        }

        public static bool OpenUrl(string url, bool requireMainRepo, out string error)
        {
            error = null;
            if (!BugReportCore.IsSafeExternalUrl(url, requireMainRepo))
            {
                error = "不安全的链接格式（仅允许 https://）";
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url.Trim());
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        public static bool RevealInExplorer(string filePath, out string error)
        {
            error = null;
            try
            {
                if (BugReportCore.IsBlank(filePath))
                {
                    error = "文件路径为空";
                    return false;
                }
                string full = Path.GetFullPath(filePath);
                if (File.Exists(full))
                {
                    Process.Start("explorer.exe", "/select,\"" + full + "\"");
                    return true;
                }
                string dir = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Process.Start("explorer.exe", "\"" + dir + "\"");
                    return true;
                }
                error = "目标目录不存在";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        // ---------------------------------------------------------------- 原生中文描述编辑器（STA 独立进程）

        static Process editProc;
        static string editScriptFile, editInFile, editOutFile;
        static bool editPending;

        public static bool EditPending { get { return editPending; } }

        public static bool BeginEditText(string initialTitle, string initialDesc, string workDir, out string error)
        {
            error = null;
            if (editPending) { error = "编辑器已打开"; return false; }
            try
            {
                Directory.CreateDirectory(workDir);
                string stamp = DateTime.UtcNow.Ticks.ToString();
                editScriptFile = Path.Combine(workDir, "edit-" + stamp + ".ps1");
                editInFile = Path.Combine(workDir, "edit-in-" + stamp + ".txt");
                editOutFile = Path.Combine(workDir, "edit-out-" + stamp + ".txt");

                string b64T = Convert.ToBase64String(Encoding.UTF8.GetBytes(initialTitle ?? ""));
                string b64D = Convert.ToBase64String(Encoding.UTF8.GetBytes(initialDesc ?? ""));
                File.WriteAllText(editInFile, b64T + "\r\n" + b64D + "\r\n", Encoding.UTF8);

                string ps =
                    "Add-Type -AssemblyName System.Windows.Forms\r\n" +
                    "Add-Type -AssemblyName System.Drawing\r\n" +
                    "$inLines = [System.IO.File]::ReadAllLines('" + EscPs(editInFile) + "', [System.Text.Encoding]::UTF8)\r\n" +
                    "$tVal = if ($inLines.Count -ge 1 -and $inLines[0]) { [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String($inLines[0])) } else { '' }\r\n" +
                    "$dVal = if ($inLines.Count -ge 2 -and $inLines[1]) { [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String($inLines[1])) } else { '' }\r\n" +
                    "$f = New-Object System.Windows.Forms.Form\r\n" +
                    "$f.Text = '侠客风云传 Mod 反馈 - 原生中文描述编辑器'\r\n" +
                    "$f.Size = New-Object System.Drawing.Size(680, 520)\r\n" +
                    "$f.StartPosition = 'CenterScreen'\r\n" +
                    "$f.TopMost = $true\r\n" +
                    "$f.MinimizeBox = $false\r\n" +
                    "$f.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10)\r\n" +
                    "$lbl1 = New-Object System.Windows.Forms.Label; $lbl1.Text = '问题标题（简述现象）：'; $lbl1.Location = '16,14'; $lbl1.AutoSize = $true\r\n" +
                    "$tbTitle = New-Object System.Windows.Forms.TextBox; $tbTitle.Location = '16,40'; $tbTitle.Size = '632,28'; $tbTitle.Anchor = 'Top,Left,Right'; $tbTitle.MaxLength = 120; $tbTitle.Text = $tVal\r\n" +
                    "$lbl2 = New-Object System.Windows.Forms.Label; $lbl2.Text = '复现步骤、期望行为与实际现象（支持完整中文输入法、回车换行与 Ctrl+C/V）：'; $lbl2.Location = '16,78'; $lbl2.AutoSize = $true\r\n" +
                    "$tbDesc = New-Object System.Windows.Forms.TextBox; $tbDesc.Location = '16,104'; $tbDesc.Size = '632,310'; $tbDesc.Anchor = 'Top,Bottom,Left,Right'; $tbDesc.Multiline = $true; $tbDesc.AcceptsReturn = $true; $tbDesc.ScrollBars = 'Vertical'; $tbDesc.MaxLength = 2000; $tbDesc.Text = $dVal.Replace(\"`r`n\",\"`n\").Replace(\"`n\",\"`r`n\")\r\n" +
                    "$btnOk = New-Object System.Windows.Forms.Button; $btnOk.Text = '确定并回填'; $btnOk.Size = '128,34'; $btnOk.Location = '382,428'; $btnOk.Anchor = 'Bottom,Right'; $btnOk.DialogResult = [System.Windows.Forms.DialogResult]::OK\r\n" +
                    "$btnCancel = New-Object System.Windows.Forms.Button; $btnCancel.Text = '取消'; $btnCancel.Size = '104,34'; $btnCancel.Location = '544,428'; $btnCancel.Anchor = 'Bottom,Right'; $btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel\r\n" +
                    "$f.Controls.AddRange(@($lbl1,$tbTitle,$lbl2,$tbDesc,$btnOk,$btnCancel))\r\n" +
                    "$f.CancelButton = $btnCancel\r\n" +
                    "$r = $f.ShowDialog()\r\n" +
                    "if ($r -eq [System.Windows.Forms.DialogResult]::OK) {\r\n" +
                    "  $o1 = [System.Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($tbTitle.Text))\r\n" +
                    "  $o2 = [System.Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($tbDesc.Text))\r\n" +
                    "  [System.IO.File]::WriteAllText('" + EscPs(editOutFile) + "', $o1 + \"`r`n\" + $o2, [System.Text.Encoding]::UTF8)\r\n" +
                    "}\r\n";

                File.WriteAllText(editScriptFile, ps, Encoding.UTF8);

                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -Sta -ExecutionPolicy Bypass -File \"" + editScriptFile + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                editProc = Process.Start(psi);
                editPending = true;
                return true;
            }
            catch (Exception ex)
            {
                CleanupEditTemp();
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        // 返回 true 表示本次异步编辑已完成（accepted=true 表示点击了确定；accepted=false 表示取消或出错）
        public static bool ConsumeEditText(out bool accepted, out string title, out string desc, out string error)
        {
            accepted = false;
            title = null;
            desc = null;
            error = null;
            if (!editPending) return false;
            if (editProc != null)
            {
                try { if (!editProc.HasExited) return false; }
                catch { }
            }
            editPending = false;
            try
            {
                if (editOutFile != null && File.Exists(editOutFile))
                {
                    string[] lines = File.ReadAllLines(editOutFile, Encoding.UTF8);
                    title = lines.Length >= 1 && lines[0].Length > 0
                        ? Encoding.UTF8.GetString(Convert.FromBase64String(lines[0])) : "";
                    desc = lines.Length >= 2 && lines[1].Length > 0
                        ? Encoding.UTF8.GetString(Convert.FromBase64String(lines[1])) : "";
                    accepted = true;
                }
            }
            catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            finally
            {
                if (editProc != null) { try { editProc.Dispose(); } catch { } editProc = null; }
                CleanupEditTemp();
            }
            return true;
        }

        static void CleanupEditTemp()
        {
            TryDelete(editScriptFile); editScriptFile = null;
            TryDelete(editInFile); editInFile = null;
            TryDelete(editOutFile); editOutFile = null;
        }

        // ---------------------------------------------------------------- 本地截图选择器（独立进程，不冲突 FolderPicker）

        static Process imgProc;
        static string imgOutFile;
        static bool imgPending;

        public static bool PickImagePending { get { return imgPending; } }

        public static bool BeginPickImage(string workDir, out string error)
        {
            error = null;
            if (imgPending) { error = "图片选择器已打开"; return false; }
            try
            {
                Directory.CreateDirectory(workDir);
                imgOutFile = Path.Combine(workDir, "pick-img-" + DateTime.UtcNow.Ticks + ".txt");
                string script =
                    "Add-Type -AssemblyName System.Windows.Forms; " +
                    "$d = New-Object System.Windows.Forms.OpenFileDialog; " +
                    "$d.Title = '选择附加截图（PNG / JPG，最大 8 MB）'; " +
                    "$d.Filter = '图片文件 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg'; " +
                    "if ($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { " +
                    "[System.IO.File]::WriteAllText('" + EscPs(imgOutFile) + "', $d.FileName, [System.Text.Encoding]::UTF8) }";
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -Sta -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                imgProc = Process.Start(psi);
                imgPending = true;
                return true;
            }
            catch (Exception ex)
            {
                TryDelete(imgOutFile); imgOutFile = null;
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        // null = 仍在进行；"" = 取消；"!..." = 错误；其他 = 选中的文件路径
        public static string ConsumePickImage()
        {
            if (!imgPending) return null;
            if (imgProc != null)
            {
                try { if (!imgProc.HasExited) return null; }
                catch { }
            }
            imgPending = false;
            string picked = "";
            try
            {
                if (imgOutFile != null && File.Exists(imgOutFile))
                    picked = File.ReadAllText(imgOutFile, Encoding.UTF8).Trim();
            }
            catch (Exception ex) { picked = "!" + ex.GetType().Name + ": " + ex.Message; }
            finally
            {
                if (imgProc != null) { try { imgProc.Dispose(); } catch { } imgProc = null; }
                TryDelete(imgOutFile); imgOutFile = null;
            }
            return picked;
        }

        static string EscPs(string s)
        {
            return (s ?? "").Replace("'", "''");
        }

        static void TryDelete(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
