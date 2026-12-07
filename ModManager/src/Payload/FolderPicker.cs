// FolderPicker.cs - Windows 资源管理器文件夹选择对话框（导入数据 Mod 用）。
//
// 不让玩家手输路径：启动独立 powershell -STA 进程弹 System.Windows.Forms.
// FolderBrowserDialog（系统标准文件夹选择器），选中路径写结果文件；游戏 Tick
// 轮询进程退出+读文件。Unity Managed 无 Forms，且进程内 STA 线程弹 Shell 对话框
// 会因消息泵死锁（实证），故用独立进程——自带泵的主线程，游戏主线程零阻塞。
// 取消/关闭 → 无结果文件 → 视为取消。
using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace ModManager
{
    public static class FolderPicker
    {
        public static volatile bool Done;     // 一次选择结束（含取消/异常）
        public static bool Ok;                // 是否选到路径
        public static string Picked;          // 选中的绝对路径
        public static string Error;           // 异常信息（不可用时）
        static Process proc;
        static string resultFile;
        static bool pending;

        public static bool Pending { get { return pending && !Done; } }

        // 打开选择器；已在 pending 时忽略重复调用。resultDir 用 Mod 日志目录（可写、gitignore）。
        public static void BeginPick(string title, string resultDir)
        {
            string t = (title ?? "选择文件夹").Replace("'", "''");
            string script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "$d = New-Object System.Windows.Forms.FolderBrowserDialog; " +
                "$d.Description = '" + t + "'; $d.ShowNewFolderButton = $true; " +
                "$r = $d.ShowDialog(); " +
                "if ($r -eq [System.Windows.Forms.DialogResult]::OK) { " +
                "[System.IO.File]::WriteAllText('<RF>', $d.SelectedPath, [System.Text.Encoding]::UTF8) }";
            StartPicker(script, resultDir);
        }

        // 压缩包文件选择（rar/zip/7z）。
        public static void BeginPickFile(string title, string filter, string resultDir)
        {
            string t = (title ?? "选择压缩包").Replace("'", "''");
            string f = (filter ?? "所有文件 (*.*)|*.*").Replace("'", "''");
            string script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "$d = New-Object System.Windows.Forms.OpenFileDialog; " +
                "$d.Title = '" + t + "'; $d.Filter = '" + f + "'; " +
                "$r = $d.ShowDialog(); " +
                "if ($r -eq [System.Windows.Forms.DialogResult]::OK) { " +
                "[System.IO.File]::WriteAllText('<RF>', $d.FileName, [System.Text.Encoding]::UTF8) }";
            StartPicker(script, resultDir);
        }

        static void StartPicker(string script, string resultDir)
        {
            if (Pending) return;
            Done = false; Ok = false; Picked = null; Error = null;
            pending = true;
            try
            {
                Directory.CreateDirectory(resultDir);
                resultFile = Path.Combine(resultDir, "pick-" + DateTime.UtcNow.Ticks + ".txt");
                script = script.Replace("<RF>", resultFile.Replace("'", "''"));
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -Sta -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Error = ex.GetType().Name + ": " + ex.Message;
                Done = true;
            }
        }

        // 消费一次结果（Tick 调用）；返回 null=无新结果；""=取消；"!..."=异常。
        public static string Consume()
        {
            if (!pending || Done) return null;
            if (proc == null) { pending = false; return Error != null ? "!" + Error : ""; }
            try
            {
                if (!proc.HasExited) return null;
            }
            catch { }
            pending = false;
            try
            {
                if (resultFile != null && File.Exists(resultFile))
                {
                    Picked = File.ReadAllText(resultFile, Encoding.UTF8).Trim();
                    Ok = Picked.Length > 0;
                    try { File.Delete(resultFile); } catch { }
                }
                proc.Dispose();
            }
            catch (Exception ex) { Error = ex.GetType().Name + ": " + ex.Message; }
            proc = null;
            Done = true;
            if (Ok) return Picked;
            return Error != null ? "!" + Error : "";
        }
    }
}
