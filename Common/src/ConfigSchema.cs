// ConfigSchema.cs - optional per-mod config.schema.txt describing editable keys.
//
// Part of the COMMON layer. The ModManager UI renders one widget per field and
// validates edits through Normalize() before writing config.txt. Mods without a
// schema still work: the manager falls back to raw key=value string editing.
// Line format:  key|type|label|default|extra
//   type  : bool / int / float / string / enum / color / hotkey
//   extra : int|float -> "min,max[,step]";  enum -> "opt1,opt2,...";  hotkey -> default = action_id
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace WuxiaMod
{
    public sealed class ConfigField
    {
        public string Key;
        public string Type = "string";
        public string Label;
        public string Default = "";
        public string Extra = "";
        public string[] Options;      // enum choices
        public bool HasRange;         // int/float with min,max
        public float Min, Max;
        public float Step = 1;
    }

    public static class ConfigSchema
    {
        sealed class CachedSchema
        {
            public DateTime WriteUtc;
            public long Length;
            public List<ConfigField> Fields;
        }

        static readonly Dictionary<string, CachedSchema> cache =
            new Dictionary<string, CachedSchema>(StringComparer.OrdinalIgnoreCase);

        public static string SchemaPath(string modRoot)
        {
            return Path.Combine(modRoot, "config.schema.txt");
        }

        public static long SchemaStamp(string modRoot)
        {
            string path = SchemaPath(modRoot);
            if (!File.Exists(path)) return 0L;
            try
            {
                FileInfo fi = new FileInfo(path);
                return fi.LastWriteTimeUtc.Ticks ^ (fi.Length * 397L);
            }
            catch { return 0L; }
        }

        public static List<ConfigField> Read(string modRoot)
        {
            string path = SchemaPath(modRoot);
            if (!File.Exists(path)) return new List<ConfigField>();
            DateTime wt = DateTime.MinValue;
            long len = -1;
            try
            {
                FileInfo fi = new FileInfo(path);
                wt = fi.LastWriteTimeUtc;
                len = fi.Length;
                CachedSchema cs;
                if (cache.TryGetValue(path, out cs) && cs.WriteUtc == wt && cs.Length == len)
                    return cs.Fields;
            }
            catch { }

            List<ConfigField> fields = new List<ConfigField>();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p.Length < 2) continue;
                ConfigField f = new ConfigField();
                f.Key = p[0].Trim().ToLowerInvariant();
                f.Type = p[1].Trim().ToLowerInvariant();
                f.Label = p.Length > 2 ? p[2].Trim() : "";
                f.Default = p.Length > 3 ? p[3].Trim() : "";
                f.Extra = p.Length > 4 ? p[4].Trim() : "";
                if (f.Key.Length == 0) continue;
                if (f.Label.Length == 0) f.Label = f.Key;
                if (f.Type == "enum")
                {
                    f.Options = f.Extra.Split(',');
                    for (int i = 0; i < f.Options.Length; i++) f.Options[i] = f.Options[i].Trim();
                }
                if (f.Type == "int" || f.Type == "float")
                {
                    string[] r = f.Extra.Split(',');
                    float min, max;
                    if (r.Length >= 2 &&
                        float.TryParse(r[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out min) &&
                        float.TryParse(r[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out max))
                    {
                        f.HasRange = true;
                        f.Min = min;
                        f.Max = max;
                    }
                    float step;
                    if (r.Length >= 3 && float.TryParse(r[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out step) && step > 0)
                        f.Step = step;
                }
                fields.Add(f);
            }
            CachedSchema nc = new CachedSchema();
            nc.WriteUtc = wt;
            nc.Length = len;
            nc.Fields = fields;
            cache[path] = nc;
            return fields;
        }

        public static ConfigField Find(List<ConfigField> fields, string key)
        {
            if (fields == null) return null;
            foreach (ConfigField f in fields)
                if (string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        // Validate/normalize a value for the field. Returns null when invalid.
        // bool  -> "1"/"0"; int/float -> clamped invariant text; enum -> canonical
        // option; color -> uppercase 6-hex; string -> trimmed as-is.
        public static string Normalize(ConfigField f, string value)
        {
            if (f == null) return value == null ? null : value.Trim();
            string v = (value ?? "").Trim();
            switch (f.Type)
            {
                case "bool":
                    if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                        v.Equals("on", StringComparison.OrdinalIgnoreCase)) return "1";
                    if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                        v.Equals("off", StringComparison.OrdinalIgnoreCase)) return "0";
                    return null;
                case "int":
                    {
                        int n;
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return null;
                        if (f.HasRange)
                        {
                            if (n < f.Min) n = (int)f.Min;
                            if (n > f.Max) n = (int)f.Max;
                        }
                        return n.ToString(CultureInfo.InvariantCulture);
                    }
                case "float":
                    {
                        float x;
                        if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return null;
                        if (f.HasRange)
                        {
                            if (x < f.Min) x = f.Min;
                            if (x > f.Max) x = f.Max;
                        }
                        return x.ToString(CultureInfo.InvariantCulture);
                    }
                case "enum":
                    if (f.Options != null)
                        foreach (string o in f.Options)
                            if (string.Equals(o, v, StringComparison.OrdinalIgnoreCase)) return o;
                    return null;
                case "color":
                    {
                        string c = v.TrimStart('[').TrimEnd(']').TrimStart('#');
                        if (c.Length != 6) return null;
                        foreach (char ch in c)
                        {
                            bool hex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
                            if (!hex) return null;
                        }
                        return c.ToUpperInvariant();
                    }
                case "hotkey":
                    {
                        HotkeyCombo combo;
                        return HotkeyCombo.TryParse(v, out combo) ? combo.ToSpec() : null;
                    }
                default:
                    return v;
            }
        }
    }
}