// Config.cs - WuxiaCodex 运行时配置管理（与 F9 ModManager 实时双向同步）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class Config
    {
        public static bool Enabled = true;
        public static KeyCode ToggleKey = KeyCode.F1;
        public static bool SpoilerGuard = true;
        public static bool ShowPortraits = true;
        public static string CacheMode = "auto";
        public static bool Verbose = true;
        public static int Version = 1;

        public static string Path
        {
            get { return System.IO.Path.Combine(Mod.Root, "config.txt"); }
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Enabled = ConfigFile.Bool(kv, "enabled", true);
                ToggleKey = ParseKey(kv, "toggle_key", KeyCode.F1);
                SpoilerGuard = ConfigFile.Bool(kv, "spoiler_guard", true);
                ShowPortraits = ConfigFile.Bool(kv, "show_portraits", true);
                string cm;
                CacheMode = ParseCacheMode(kv.TryGetValue("cache_mode", out cm) ? cm : "");
                Verbose = ConfigFile.Bool(kv, "log", true);
                Version++;
                if (Verbose) Log.Line("config: " + Summary());
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        static KeyCode ParseKey(Dictionary<string, string> kv, string key, KeyCode fallback)
        {
            string raw;
            if (!kv.TryGetValue(key, out raw) || string.IsNullOrEmpty((raw ?? "").Trim()))
                return fallback;
            KeyCode parsed;
            if (TryParseKey(raw, out parsed)) return parsed;
            Log.Line("config WARN: " + key + "=" + raw + " 无效，回退 " + fallback);
            return fallback;
        }

        static string ParseCacheMode(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "auto";
            string low = s.ToLowerInvariant();
            if (low == "on" || s.IndexOf("开启", StringComparison.Ordinal) >= 0) return "on";
            if (low == "off" || s.IndexOf("关闭", StringComparison.Ordinal) >= 0) return "off";
            return "auto";
        }

        public static bool TryParseKey(string raw, out KeyCode key)
        {
            key = KeyCode.None;
            raw = (raw ?? "").Trim();
            if (raw.Length == 0) return false;
            if (string.Equals(raw, "None", StringComparison.OrdinalIgnoreCase) || raw == "禁用")
            {
                key = KeyCode.None;
                return true;
            }
            try
            {
                KeyCode k = (KeyCode)Enum.Parse(typeof(KeyCode), raw, true);
                if (k == KeyCode.Escape) return false;
                if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) return false;
                key = k;
                return true;
            }
            catch { return false; }
        }

        public static string KeyName(KeyCode k)
        {
            return k == KeyCode.None ? "未绑定" : k.ToString();
        }

        public static void SetKey(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key.ToLowerInvariant()] = value;
            ConfigFile.Update(Path, upd);
            Load();
        }

        static void SaveDefault()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 武林通鉴 (WuxiaCodex) 配置文件");
            sb.AppendLine("enabled=1");
            sb.AppendLine("toggle_key=F1");
            sb.AppendLine("spoiler_guard=1");
            sb.AppendLine("show_portraits=1");
            sb.AppendLine("cache_mode=自动（按内存余量）");
            sb.AppendLine("log=1");
            File.WriteAllText(Path, sb.ToString(), new UTF8Encoding(false));
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " key=" + ToggleKey +
                   " spoiler=" + (SpoilerGuard ? "1" : "0") +
                   " portraits=" + (ShowPortraits ? "1" : "0") +
                   " cache=" + CacheMode;
        }
    }
}
