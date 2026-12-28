// StartupReport.cs - 游戏启动健康状况四维采集器。
//
// 汇总以下 4 类真实运行期数据源（零历史旧日志误报）：
//   1. 原生入口链（Mods\Common\logs\native.txt）：链状态码与 ERR 尾注
//   2. 代码 Mod 载入态（ModRegistry.Scan + 各 Mod logs\native.txt）：区分运行中 / 停用跳过(9) / DLL 缺失 / 原生加载失败
//   3. 本次进程托管异常（跨程序集反射 WuxiaMod.Errors.Total / LastSummary）：仅采集本次启动期内异常
//   4. 外部数据 Mod 联接态（DataMod.Status）：识别已链接与 broken / version-mismatch / no-library
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using WuxiaMod;

namespace ModManager
{
    public sealed class StartupIssue
    {
        public string Folder = "";
        public string DisplayName = "";
        public string Kind = "";       // chain / missing / native / unloaded / exception / data
        public string Detail = "";
        public string LogPath = "";
        public bool OpenLogTab = true;
    }

    public sealed class StartupReport
    {
        public int EnabledCodeTotal;
        public int LoadedOk;
        public int DisabledCode;
        public int DataLinked;
        public int ChainStatus = -1;
        public readonly List<StartupIssue> Issues = new List<StartupIssue>();

        public bool HasIssues { get { return Issues.Count > 0; } }

        public string FirstIssueFolder
        {
            get
            {
                for (int i = 0; i < Issues.Count; i++)
                {
                    if (!string.IsNullOrEmpty(Issues[i].Folder) &&
                        !string.Equals(Issues[i].Folder, "Common", StringComparison.OrdinalIgnoreCase))
                        return Issues[i].Folder;
                }
                return Mod.Name;
            }
        }

        public bool FirstIssueOpenLogTab
        {
            get
            {
                for (int i = 0; i < Issues.Count; i++)
                {
                    if (!string.IsNullOrEmpty(Issues[i].Folder) &&
                        !string.Equals(Issues[i].Folder, "Common", StringComparison.OrdinalIgnoreCase))
                        return Issues[i].OpenLogTab;
                }
                return true;
            }
        }

        public string SummaryLine(string hotkeyName)
        {
            if (!HasIssues)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("启动检测通过：已加载 ").Append(LoadedOk).Append(" 个 Mod");
                if (DisabledCode > 0)
                    sb.Append("，").Append(DisabledCode).Append(" 个已停用（按 ").Append(hotkeyName).Append(" 可随时启用）");
                else
                    sb.Append("（全部运行正常）");
                if (DataLinked > 0)
                    sb.Append("；数据 Mod ").Append(DataLinked).Append(" 个已链接");
                return sb.ToString();
            }
            return "已正常加载 " + LoadedOk + " / " + EnabledCodeTotal + " 个启用 Mod，检测到 " + Issues.Count + " 项异常：";
        }

        public string LogHintLine()
        {
            if (!HasIssues) return "";
            if (Issues.Count == 1 && !string.IsNullOrEmpty(Issues[0].LogPath))
            {
                StartupIssue one = Issues[0];
                if (one.Kind == "exception")
                    return "报错日志：" + one.LogPath + "（及 Mods\\" + one.Folder + "\\logs\\mod.log）";
                return "报错日志：" + one.LogPath;
            }
            bool hasNative = false, hasExc = false, hasData = false;
            for (int i = 0; i < Issues.Count; i++)
            {
                string k = Issues[i].Kind;
                if (k == "chain" || k == "missing" || k == "native" || k == "unloaded") hasNative = true;
                else if (k == "exception") hasExc = true;
                else if (k == "data") hasData = true;
            }
            List<string> parts = new List<string>();
            if (hasNative) parts.Add("Mods\\Common\\logs\\native.txt");
            if (hasExc) parts.Add("各异常 Mod 的 logs\\errors.log");
            if (hasData) parts.Add("Mods\\ModManager\\logs\\mod.log");
            if (parts.Count == 0) parts.Add("Mods\\ModManager\\logs\\mod.log");
            return "报错日志：" + string.Join("、", parts.ToArray());
        }

        public string ShortLogSummary()
        {
            return "ok=" + LoadedOk + "/" + EnabledCodeTotal +
                   " disabled=" + DisabledCode +
                   " dataLinked=" + DataLinked +
                   " issues=" + Issues.Count +
                   " chain=" + ChainStatus;
        }

        public static StartupReport Collect()
        {
            StartupReport r = new StartupReport();
            string modsDir = ModRegistry.ModsDir;

            // 1. 原生注入链状态（Mods\Common\logs\native.txt）
            string chainNote;
            r.ChainStatus = ReadNative(Path.Combine(modsDir, "Common\\logs\\native.txt"), out chainNote);
            if (r.ChainStatus >= 0 && r.ChainStatus != 8)
            {
                StartupIssue ci = new StartupIssue();
                ci.Folder = "Common";
                ci.DisplayName = "原生入口链";
                ci.Kind = "chain";
                ci.Detail = "入口链未正常完成（状态码 " + r.ChainStatus + "）";
                ci.LogPath = "Mods\\Common\\logs\\native.txt";
                ci.OpenLogTab = true;
                r.Issues.Add(ci);
            }
            else if (!string.IsNullOrEmpty(chainNote) && chainNote.IndexOf("ERR ", StringComparison.Ordinal) >= 0)
            {
                // 若存在具体 Mod 级错误，下面按 Mod 逐项归类；此处仅在无 Mod 匹配时兜底
            }

            // 2. 扫描全部代码 Mod 与数据 Mod
            List<ModRecord> all = ModRegistry.Scan();
            for (int i = 0; i < all.Count; i++)
            {
                ModRecord m = all[i];
                if (m.Kind == "data")
                {
                    if (!m.Enabled && m.Status == "unlinked") continue;
                    if (m.Enabled && m.Status == "linked")
                    {
                        r.DataLinked++;
                        continue;
                    }
                    StartupIssue di = new StartupIssue();
                    di.Folder = m.Folder;
                    di.DisplayName = string.IsNullOrEmpty(m.Name) ? m.Folder : m.Name;
                    di.Kind = "data";
                    di.Detail = "数据 Mod 状态异常（" + m.StatusCn + "）";
                    di.LogPath = "Mods\\ModManager\\logs\\mod.log";
                    di.OpenLogTab = false;
                    r.Issues.Add(di);
                    continue;
                }

                // 仅检查清单内代码 Mod（未加入清单且未启用的散落目录不计故障）
                if (!m.InManifest && !m.Enabled && !m.Loaded) continue;

                if (!m.Enabled)
                {
                    r.DisabledCode++;
                    continue;
                }

                r.EnabledCodeTotal++;
                string display = string.IsNullOrEmpty(m.Name) ? m.Folder : m.Name;

                if (!m.HasPayload)
                {
                    StartupIssue mi = new StartupIssue();
                    mi.Folder = m.Folder;
                    mi.DisplayName = display;
                    mi.Kind = "missing";
                    mi.Detail = "负载 DLL 缺失（未编译或被移除）";
                    mi.LogPath = "Mods\\Common\\logs\\native.txt";
                    mi.OpenLogTab = false;
                    r.Issues.Add(mi);
                    continue;
                }

                string modNote;
                int modNative = ReadNative(Path.Combine(m.Root, "logs\\native.txt"), out modNote);

                if (!m.Loaded)
                {
                    StartupIssue ni = new StartupIssue();
                    ni.Folder = m.Folder;
                    ni.DisplayName = display;
                    if (modNative > 0 && modNative != 8 && modNative != 9)
                    {
                        ni.Kind = "native";
                        ni.Detail = "启动加载失败（代码 " + modNative + "，" + DecodeNativeShort(modNative) + "）";
                        ni.LogPath = "Mods\\" + m.Folder + "\\logs\\native.txt";
                    }
                    else
                    {
                        ni.Kind = "unloaded";
                        ni.Detail = "已启用但未加载（可在 F9 点「启动加载」）";
                        ni.LogPath = "Mods\\Common\\logs\\native.txt";
                    }
                    ni.OpenLogTab = true;
                    r.Issues.Add(ni);
                    continue;
                }

                // 3. 跨程序集读取本次进程托管异常计数（仅本次启动期内记录）
                int errTotal = 0;
                string errLast = "";
                ReadAssemblyErrors(m.Asm, out errTotal, out errLast);
                if (errTotal > 0 || (modNative == 27))
                {
                    StartupIssue ei = new StartupIssue();
                    ei.Folder = m.Folder;
                    ei.DisplayName = display;
                    ei.Kind = "exception";
                    string brief = ExtractExceptionBrief(errLast);
                    ei.Detail = errTotal > 0
                        ? ("初始化/运行报错（" + errTotal + " 次" + (brief.Length > 0 ? "，" + brief : "") + "）")
                        : "入口 Bootstrap 抛出未捕获异常（代码 27）";
                    ei.LogPath = errTotal > 0
                        ? ("Mods\\" + m.Folder + "\\logs\\errors.log")
                        : ("Mods\\" + m.Folder + "\\logs\\native.txt");
                    ei.OpenLogTab = true;
                    r.Issues.Add(ei);
                    continue;
                }

                if (m.Compat != null && m.Compat.Worst == CompatSeverity.Error)
                {
                    StartupIssue ci = new StartupIssue();
                    ci.Folder = m.Folder;
                    ci.DisplayName = display;
                    ci.Kind = "compat";
                    ci.Detail = "兼容性异常：" + m.Compat.SummaryLine();
                    ci.LogPath = "Mods\\" + m.Folder + "\\modinfo.txt";
                    ci.OpenLogTab = false;
                    r.Issues.Add(ci);
                    continue;
                }

                r.LoadedOk++;
            }

            return r;
        }

        // 供 REPL `mgr banner testfail` 实机预览异常卡片（纯内存构造，不修改任何文件）
        public static StartupReport BuildDemoFailure()
        {
            StartupReport r = new StartupReport();
            r.EnabledCodeTotal = 12;
            r.LoadedOk = 10;
            r.DisabledCode = 0;
            r.ChainStatus = 8;

            StartupIssue a = new StartupIssue();
            a.Folder = "DemoModA";
            a.DisplayName = "示例 Mod A";
            a.Kind = "missing";
            a.Detail = "负载 DLL 缺失（未编译或被移除）";
            a.LogPath = "Mods\\Common\\logs\\native.txt";
            a.OpenLogTab = false;
            r.Issues.Add(a);

            StartupIssue b = new StartupIssue();
            b.Folder = "DemoModB";
            b.DisplayName = "示例 Mod B";
            b.Kind = "exception";
            b.Detail = "初始化报错（1 次，MissingFieldException）";
            b.LogPath = "Mods\\DemoModB\\logs\\errors.log";
            b.OpenLogTab = true;
            r.Issues.Add(b);

            return r;
        }

        static int ReadNative(string path, out string note)
        {
            note = "";
            try
            {
                if (!File.Exists(path)) return -1;
                byte[] b = File.ReadAllBytes(path);
                if (b.Length < 8) return -1;
                if (b.Length > 8) note = Encoding.UTF8.GetString(b, 8, b.Length - 8).Trim();
                return b[0];
            }
            catch { return -1; }
        }

        static string DecodeNativeShort(int code)
        {
            switch (code)
            {
                case 7: return "入口中断";
                case 21: return "ModHook.dll 缺失";
                case 23: return "mono.dll 绑定失败";
                case 25: return "Mono 域不可用";
                case 26: return "程序集或入口解析失败";
                case 27: return "Bootstrap 异常";
                case 28: return "未发现 Mod";
                default: return "未知错误";
            }
        }

        static void ReadAssemblyErrors(Assembly asm, out int total, out string lastSummary)
        {
            total = 0;
            lastSummary = "";
            if (asm == null) return;
            try
            {
                Type et = asm.GetType("WuxiaMod.Errors", false);
                if (et == null) return;
                PropertyInfo pt = et.GetProperty("Total", BindingFlags.Public | BindingFlags.Static);
                if (pt != null)
                {
                    object v = pt.GetValue(null, null);
                    if (v is int) total = (int)v;
                }
                if (total > 0)
                {
                    MethodInfo ml = et.GetMethod("LastSummary", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    if (ml != null)
                    {
                        string s = ml.Invoke(null, null) as string;
                        if (s != null) lastSummary = s;
                    }
                }
            }
            catch { }
        }

        // 从 "HH:mm:ss.fff [ctx] System.FooException: msg" 提取简短异常类名
        static string ExtractExceptionBrief(string summary)
        {
            if (string.IsNullOrEmpty(summary) || summary == "none") return "";
            try
            {
                int rb = summary.IndexOf(']');
                string tail = rb >= 0 && rb + 1 < summary.Length ? summary.Substring(rb + 1).Trim() : summary.Trim();
                int colon = tail.IndexOf(':');
                string typeName = colon > 0 ? tail.Substring(0, colon).Trim() : tail;
                int dot = typeName.LastIndexOf('.');
                if (dot >= 0 && dot + 1 < typeName.Length) typeName = typeName.Substring(dot + 1);
                return typeName.Length > 32 ? typeName.Substring(0, 32) : typeName;
            }
            catch { return ""; }
        }
    }
}
