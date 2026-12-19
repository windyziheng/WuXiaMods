// ArchiveExtract.cs - 通用压缩包解压与目录剥壳助手（纯 .NET 3.5，无 UnityEngine 依赖）。
//
// 供 DataMod（官方通道数据包）与 ModPackage（三方代码/混合/数据包）共用：
//   - 支持 .zip / .wuxiamod（零依赖走内置 ZipExtract，含 zip-slip 路径穿越防护）
//   - 支持 .rar / .7z 及特殊 zip（按 WUXIA_MOD_EXTRACTOR -> PATH -> 注册表 -> 常见目录回退外部工具）
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace WuxiaMod
{
    public static class ArchiveExtract
    {
        public static bool IsArchivePath(string p)
        {
            string e = Path.GetExtension(p ?? "").ToLowerInvariant();
            return e == ".rar" || e == ".zip" || e == ".7z" || e == ".wuxiamod";
        }

        // 若目录内无文件且仅含唯一非重解析点子目录，自动向下剥壳最多 maxDepth 层。
        public static string UnwrapSingleRoot(string dir, int maxDepth)
        {
            string cur = Path.GetFullPath(dir);
            for (int depth = 0; depth < maxDepth; depth++)
            {
                try
                {
                    if (Directory.GetFiles(cur).Length > 0) break;
                    string[] subDirs = Directory.GetDirectories(cur);
                    if (subDirs.Length != 1) break;
                    string next = subDirs[0];
                    if ((File.GetAttributes(next) & FileAttributes.ReparsePoint) != 0) break;
                    cur = next;
                }
                catch { break; }
            }
            return cur;
        }

        sealed class ToolCand
        {
            public string Kind;
            public string Exe;
        }

        static List<string> regInstallDirs;

        static List<string> RegistryInstallDirs()
        {
            if (regInstallDirs != null) return regInstallDirs;
            regInstallDirs = new List<string>();
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return regInstallDirs;
            try
            {
                string[] roots = new string[] {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                };
                foreach (string root in roots)
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root))
                        if (k != null) CollectInstallDirs(k);
                }
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(roots[0]))
                    if (k != null) CollectInstallDirs(k);
            }
            catch { }
            return regInstallDirs;
        }

        static void CollectInstallDirs(Microsoft.Win32.RegistryKey root)
        {
            foreach (string sub in root.GetSubKeyNames())
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(sub))
                    {
                        if (k == null) continue;
                        string dn = k.GetValue("DisplayName") as string;
                        if (dn == null) continue;
                        if (dn.IndexOf("7-Zip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            dn.IndexOf("WinRAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            dn.IndexOf("Bandizip", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string loc = k.GetValue("InstallLocation") as string;
                            if (string.IsNullOrEmpty(loc)) loc = k.GetValue("DisplayIcon") as string;
                            if (!string.IsNullOrEmpty(loc))
                            {
                                loc = loc.Trim('"');
                                int comma = loc.IndexOf(',');
                                if (comma > 0) loc = loc.Substring(0, comma);
                                string dir = Path.GetDirectoryName(loc);
                                if (!string.IsNullOrEmpty(dir)) regInstallDirs.Add(dir);
                            }
                        }
                    }
                }
                catch { }
            }
        }

        static string Which(string name)
        {
            try
            {
                bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
                ProcessStartInfo psi = new ProcessStartInfo(win ? "where.exe" : "which", name);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode == 0)
                    {
                        foreach (string line in o.Split('\n'))
                        {
                            string first = line.Trim();
                            if (first.Length > 0 && File.Exists(first)) return first;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        static string KindOfName(string bn)
        {
            if (bn.StartsWith("7z", StringComparison.Ordinal)) return "7z";
            if (bn == "unrar") return "unrar";
            if (bn == "unar") return "unar";
            if (bn == "winrar") return "winrar";
            if (bn == "bz" || bn == "bandizip") return "bz";
            if (bn == "bsdtar" || bn == "tar") return "bsdtar";
            return null;
        }

        static string ResolveTool(string kind)
        {
            string env = Environment.GetEnvironmentVariable("WUXIA_MOD_EXTRACTOR");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
            {
                string bn = Path.GetFileNameWithoutExtension(env).ToLowerInvariant();
                if (KindOfName(bn) == kind) return env;
            }
            string[] names;
            string[] winPaths;
            string[] nixPaths;
            if (kind == "7z")
            {
                names = new string[] { "7z", "7za" };
                winPaths = new string[] { @"C:\Program Files\7-Zip\7z.exe", @"C:\Program Files (x86)\7-Zip\7z.exe" };
                nixPaths = new string[] { "/usr/bin/7z", "/usr/local/bin/7z", "/opt/homebrew/bin/7z" };
            }
            else if (kind == "unrar")
            {
                names = new string[] { "unrar" };
                winPaths = new string[] { @"C:\Program Files\WinRAR\UnRAR.exe", @"C:\Program Files (x86)\WinRAR\UnRAR.exe" };
                nixPaths = new string[] { "/usr/bin/unrar", "/usr/local/bin/unrar", "/opt/homebrew/bin/unrar" };
            }
            else if (kind == "unar")
            {
                names = new string[] { "unar" };
                winPaths = new string[] { };
                nixPaths = new string[] { "/usr/bin/unar", "/usr/local/bin/unar", "/opt/homebrew/bin/unar" };
            }
            else if (kind == "winrar")
            {
                names = new string[] { "WinRAR" };
                winPaths = new string[] { @"C:\Program Files\WinRAR\WinRAR.exe", @"C:\Program Files (x86)\WinRAR\WinRAR.exe" };
                nixPaths = new string[] { };
            }
            else if (kind == "bz")
            {
                names = new string[] { "bz", "Bandizip" };
                winPaths = new string[] { @"C:\Program Files\Bandizip\bz.exe", @"C:\Program Files (x86)\Bandizip\bz.exe" };
                nixPaths = new string[] { };
            }
            else
            {
                names = new string[] { "bsdtar", "tar" };
                winPaths = new string[] { };
                nixPaths = new string[] { "/usr/bin/bsdtar", "/usr/bin/tar", "/usr/local/bin/bsdtar" };
            }
            foreach (string n in names)
            {
                string w = Which(n);
                if (w != null) return w;
            }
            foreach (string dir in RegistryInstallDirs())
            {
                foreach (string n in names)
                {
                    string p = Path.Combine(dir, n + ".exe");
                    if (File.Exists(p)) return p;
                }
            }
            bool win2 = Environment.OSVersion.Platform == PlatformID.Win32NT;
            foreach (string p in win2 ? winPaths : nixPaths)
                if (File.Exists(p)) return p;
            return null;
        }

        static List<ToolCand> CandidateTools(string ext)
        {
            string[] order;
            if (ext == ".rar") order = new string[] { "unrar", "unar", "7z", "bz", "winrar", "bsdtar" };
            else if (ext == ".7z") order = new string[] { "7z", "bz", "bsdtar", "unar" };
            else order = new string[] { "7z", "bz", "bsdtar", "winrar" };
            List<ToolCand> list = new List<ToolCand>();
            string env = Environment.GetEnvironmentVariable("WUXIA_MOD_EXTRACTOR");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
            {
                string k = KindOfName(Path.GetFileNameWithoutExtension(env).ToLowerInvariant());
                if (k != null) list.Add(new ToolCand { Kind = k, Exe = env });
            }
            foreach (string k in order)
            {
                string exe = ResolveTool(k);
                if (exe == null) continue;
                bool dup = false;
                foreach (ToolCand t in list) if (t.Exe == exe) dup = true;
                if (!dup) list.Add(new ToolCand { Kind = k, Exe = exe });
            }
            return list;
        }

        static string BuildArgs(string kind, string archive, string staging)
        {
            if (kind == "7z") return "x -y -o\"" + staging + "\" \"" + archive + "\"";
            if (kind == "bz") return "x -y -o:\"" + staging + "\" \"" + archive + "\"";
            if (kind == "unar") return "-f -o \"" + staging + "\" \"" + archive + "\"";
            if (kind == "bsdtar") return "-xf \"" + archive + "\" -C \"" + staging + "\"";
            return "x -y \"" + archive + "\" \"" + staging + "\\\"";
        }

        static void ClearDir(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir)) File.Delete(f);
                foreach (string d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
            }
            catch { }
        }

        static string Tail(string s, int n)
        {
            if (s == null) return "";
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(s.Length - n);
        }

        static int RunExe(string exe, string args, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = (so + " " + se).Trim();
                return p.ExitCode;
            }
        }

        public static string Extract(string archive, string staging)
        {
            Directory.CreateDirectory(staging);
            string ext = Path.GetExtension(archive ?? "").ToLowerInvariant();
            List<string> errors = new List<string>();
            if (ext == ".zip" || ext == ".wuxiamod")
            {
                string zr = ZipExtract.Extract(archive, staging);
                if (zr == "OK" && Directory.GetFileSystemEntries(staging).Length > 0)
                    return "OK: 内置 zip 解析";
                if (zr.StartsWith("FAIL: zip 内不安全路径", StringComparison.Ordinal)) return zr;
                errors.Add(zr);
                ClearDir(staging);
            }
            foreach (ToolCand t in CandidateTools(ext))
            {
                string output;
                int code = RunExe(t.Exe, BuildArgs(t.Kind, archive, staging), out output);
                if (code == 0 && Directory.GetFileSystemEntries(staging).Length > 0)
                    return "OK: " + t.Kind + " (" + Path.GetFileName(t.Exe) + ")";
                errors.Add(t.Kind + " exit=" + code + " " + Tail(output, 200));
                ClearDir(staging);
            }
            return "FAIL: 无法解压 " + ext + "（" + string.Join("；", errors.ToArray()) +
                "）。对策：安装 7-Zip/WinRAR/Bandizip/unar 任一；或设环境变量 WUXIA_MOD_EXTRACTOR 指向解压 exe；或改封装为 zip/wuxiamod";
        }
    }
}
