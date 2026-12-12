// ManagerState.cs - shared mod-manager state file (Mods\manager.txt).
//
// Part of the COMMON layer. The ModManager mod writes this file; every mod's
// Runner polls it (gate) so enable/disable takes effect in-game without restart.
// Format: one line per mod:  <folder>|<enabled 0/1>|<priority int>
// '#' comments and blank lines are preserved on write. A missing entry means
// enabled=1, priority=0. No mod-specific knowledge lives here.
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
                    s.Enabled = p[1].Trim() != "0";
                    int pr;
                    if (p.Length > 2 && int.TryParse(p[2].Trim(), out pr)) s.Priority = pr;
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
                copy.Enabled = s.Enabled;
                copy.Priority = s.Priority;
                return copy;
            }
            s = new ModState();
            s.Folder = folder;
            return s;
        }

        public static bool IsEnabled(string modsDir, string folder)
        {
            ModState s;
            if (LoadCached(modsDir).TryGetValue(folder, out s)) return s.Enabled;
            return true;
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