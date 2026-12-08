// ConfigFile.cs - shared config.txt parser/writer (key=value, '#' comments).
//
// Part of the COMMON layer, compiled into every mod payload. Pure file logic
// (no UnityEngine), so out-of-game harnesses (TestManager) can compile and run
// it standalone. Each mod maps the keys it cares about onto its own settings;
// the ModManager edits files through Update() preserving comments and order.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    public static class ConfigFile
    {
        public static Dictionary<string, string> Read(string path)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                kv[key] = val;
            }
            return kv;
        }

        // Update key=value lines in place (preserving comments, order and all
        // untouched lines); keys missing from the file are appended. Used by the
        // ModManager to apply config edits without rewriting the whole file.
        public static void Update(string path, Dictionary<string, string> updates)
        {
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path));
            Dictionary<string, bool> done = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val;
                if (updates.TryGetValue(key, out val))
                {
                    lines[i] = key + "=" + val;
                    done[key] = true;
                }
            }
            foreach (KeyValuePair<string, string> kv in updates)
                if (!done.ContainsKey(kv.Key)) lines.Add(kv.Key.ToLowerInvariant() + "=" + kv.Value);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
        }

        // Remove one key's line (preserving comments, order and every other line).
        // Returns true when a line was removed. Used by per-field "reset to default":
        // deleting the key lets the schema default / implicit fallback apply again.
        public static bool Remove(string path, string key)
        {
            if (!File.Exists(path)) return false;
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0) return false;
            List<string> keep = new List<string>();
            bool found = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#')
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim().ToLowerInvariant() == key)
                    { found = true; continue; }
                }
                keep.Add(raw);
            }
            if (found) File.WriteAllLines(path, keep.ToArray(), Encoding.UTF8);
            return found;
        }

        public static bool IsOn(string val)
        {
            return val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                   val.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        public static bool Bool(Dictionary<string, string> kv, string key, bool fallback)
        {
            string v;
            return kv.TryGetValue(key, out v) ? IsOn(v) : fallback;
        }

        public static int Int(Dictionary<string, string> kv, string key, int fallback)
        {
            string v;
            int n;
            if (kv.TryGetValue(key, out v) && int.TryParse(v, out n)) return n;
            return fallback;
        }
    }
}