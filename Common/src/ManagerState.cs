// ManagerState.cs - 共享 Mod 管理器状态文件（Mods\manager.txt）与默认值解析。
//
// 属于公共层（Mods\Common\src）。ModManager 写入 Mods\manager.txt，各 Mod 的
// Runner/Driver 轮询该状态以支持游戏内热启停。
// 行格式：<folder>|<enabled 0/1>|<priority int>（写入时完整保留 # 注释与空行）。
//
// 解析优先级（单一事实来源，与 Shim.cs 启动门控完全一致）：
//   1. 核心模块（ModManager 100 / HotkeyManager 95）永远强制启用且锁定优先级
//   2. Mods\manager.txt 中的显式用户记录（用户修改优先）
//   3. Mods\<folder>\modinfo.txt 中的 default_enabled / default_priority（仓库默认策略）
//   4. 缺省兜底：enabled=true, priority=0（向后兼容无 modinfo 的 Mod 与离线测试夹具）
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    public sealed class ModState
    {
        public string Folder;
        public bool Enabled = true;
        public int Priority;
    }

    public static class ManagerState
    {
        public static string StatePath(string modsDir)
        {
            return Path.Combine(modsDir, "manager.txt");
        }

        static string cachedPath;
        static DateTime cachedMtimeUtc;
        static long cachedLen = -1;
        static Dictionary<string, ModState> cachedMap;

        sealed class DefaultEntry
        {
            public bool Exists;
            public DateTime MtimeUtc;
            public long Len;
            public bool Enabled;
            public int Priority;
        }

        static readonly Dictionary<string, DefaultEntry> defaultCache =
            new Dictionary<string, DefaultEntry>(StringComparer.OrdinalIgnoreCase);

        public static bool IsCoreMod(string folder)
        {
            return string.Equals(folder, "ModManager", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(folder, "HotkeyManager", StringComparison.OrdinalIgnoreCase);
        }

        public static int CorePriority(string folder)
        {
            if (string.Equals(folder, "ModManager", StringComparison.OrdinalIgnoreCase)) return 100;
            if (string.Equals(folder, "HotkeyManager", StringComparison.OrdinalIgnoreCase)) return 95;
            return 0;
        }

        static bool ParseBoolDefault(string raw, bool fallback)
        {
            if (raw == null) return fallback;
            string s = raw.Trim().ToLowerInvariant();
            if (s.Length == 0) return fallback;
            if (s == "0" || s == "false" || s == "off" || s == "no") return false;
            if (s == "1" || s == "true" || s == "on" || s == "yes") return true;
            return fallback;
        }

        // 读取 Mods\<folder>\modinfo.txt 中的仓库默认配置（带文件 mtime/长度缓存）
        public static ModState DefaultOf(string modsDir, string folder)
        {
            ModState def = new ModState();
            def.Folder = folder;
            bool core = IsCoreMod(folder);
            def.Enabled = true;
            def.Priority = core ? CorePriority(folder) : 0;

            if (string.IsNullOrEmpty(modsDir) || string.IsNullOrEmpty(folder)) return def;

            string infoPath = Path.Combine(Path.Combine(modsDir, folder), "modinfo.txt");
            try
            {
                bool exists = File.Exists(infoPath);
                DateTime mtime = DateTime.MinValue;
                long len = -1;
                if (exists)
                {
                    FileInfo fi = new FileInfo(infoPath);
                    mtime = fi.LastWriteTimeUtc;
                    len = fi.Length;
                }

                if (!exists)
                {
                    if (!core)
                    {
                        // 外部数据 Mod（存于 Mods\Library\<id>\datamod.txt）：无 manager.txt 记录时默认停用，
                        // 避免误判为“已启用但未链接(broken)”。
                        string dataMark = Path.Combine(Path.Combine(Path.Combine(modsDir, "Library"), folder), "datamod.txt");
                        if (File.Exists(dataMark)) def.Enabled = false;
                    }
                    return def;
                }

                DefaultEntry ce;
                if (defaultCache.TryGetValue(infoPath, out ce) &&
                    ce.Exists == exists && ce.MtimeUtc == mtime && ce.Len == len)
                {
                    def.Enabled = core ? true : ce.Enabled;
                    def.Priority = core ? CorePriority(folder) : ce.Priority;
                    return def;
                }

                bool en = true;
                int pr = core ? CorePriority(folder) : 0;
                Dictionary<string, string> kv = ConfigFile.Read(infoPath);
                string v;
                if (!core && kv.TryGetValue("default_enabled", out v))
                    en = ParseBoolDefault(v, true);
                int parsed;
                if (kv.TryGetValue("default_priority", out v) && int.TryParse(v.Trim(), out parsed))
                    pr = parsed;

                DefaultEntry next = new DefaultEntry();
                next.Exists = exists;
                next.MtimeUtc = mtime;
                next.Len = len;
                next.Enabled = core ? true : en;
                next.Priority = pr;
                defaultCache[infoPath] = next;

                def.Enabled = next.Enabled;
                def.Priority = next.Priority;
            }
            catch { }
            return def;
        }

        static Dictionary<string, ModState> LoadCached(string modsDir)
        {
            string path = StatePath(modsDir);
            if (!File.Exists(path))
            {
                cachedPath = path;
                cachedLen = -1;
                cachedMap = new Dictionary<string, ModState>(StringComparer.OrdinalIgnoreCase);
                return cachedMap;
            }
            try
            {
                FileInfo fi = new FileInfo(path);
                DateTime mtime = fi.LastWriteTimeUtc;
                long len = fi.Length;
                if (cachedMap != null && cachedPath == path && cachedMtimeUtc == mtime && cachedLen == len)
                    return cachedMap;

                Dictionary<string, ModState> map = new Dictionary<string, ModState>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] p = line.Split('|');
                    if (p.Length < 2) continue;
                    ModState s = new ModState();
                    s.Folder = p[0].Trim();
                    if (s.Folder.Length == 0) continue;
                    bool core = IsCoreMod(s.Folder);
                    s.Enabled = core ? true : (p[1].Trim() != "0");
                    int pr;
                    if (core) s.Priority = CorePriority(s.Folder);
                    else if (p.Length > 2 && int.TryParse(p[2].Trim(), out pr)) s.Priority = pr;
                    map[s.Folder] = s;
                }
                cachedPath = path;
                cachedMtimeUtc = mtime;
                cachedLen = len;
                cachedMap = map;
                return cachedMap;
            }
            catch
            {
                return cachedMap ?? new Dictionary<string, ModState>(StringComparer.OrdinalIgnoreCase);
            }
        }

        static void InvalidateCache()
        {
            cachedLen = -1;
            cachedMap = null;
        }

        public static Dictionary<string, ModState> Load(string modsDir)
        {
            Dictionary<string, ModState> src = LoadCached(modsDir);
            Dictionary<string, ModState> copy = new Dictionary<string, ModState>(src.Count, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, ModState> kv in src)
            {
                ModState c = new ModState();
                c.Folder = kv.Value.Folder;
                c.Enabled = kv.Value.Enabled;
                c.Priority = kv.Value.Priority;
                copy[kv.Key] = c;
            }
            return copy;
        }

        public static ModState Get(string modsDir, string folder)
        {
            ModState s;
            if (LoadCached(modsDir).TryGetValue(folder, out s))
            {
                ModState copy = new ModState();
                copy.Folder = s.Folder;
                bool core = IsCoreMod(folder);
                copy.Enabled = core ? true : s.Enabled;
                copy.Priority = core ? CorePriority(folder) : s.Priority;
                return copy;
            }
            return DefaultOf(modsDir, folder);
        }

        public static bool IsEnabled(string modsDir, string folder)
        {
            if (IsCoreMod(folder)) return true;
            ModState s;
            if (LoadCached(modsDir).TryGetValue(folder, out s)) return s.Enabled;
            return DefaultOf(modsDir, folder).Enabled;
        }

        // Update (or append) one mod's line, preserving every other line verbatim.
        public static void Set(string modsDir, string folder, bool enabled, int priority)
        {
            string path = StatePath(modsDir);
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path));
            bool found = false;
            string replacement = folder + "|" + (enabled ? "1" : "0") + "|" + priority;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p.Length >= 2 && string.Equals(p[0].Trim(), folder, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = replacement;
                    found = true;
                }
            }
            if (!found) lines.Add(replacement);
            Directory.CreateDirectory(modsDir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
            InvalidateCache();
        }

        // Remove one mod's line (used by selftest cleanup); keeps everything else.
        public static void Remove(string modsDir, string folder)
        {
            string path = StatePath(modsDir);
            if (!File.Exists(path)) return;
            List<string> keep = new List<string>();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#')
                {
                    string[] p = line.Split('|');
                    if (p.Length >= 2 && string.Equals(p[0].Trim(), folder, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                keep.Add(raw);
            }
            File.WriteAllLines(path, keep.ToArray(), Encoding.UTF8);
            InvalidateCache();
        }
    }
}