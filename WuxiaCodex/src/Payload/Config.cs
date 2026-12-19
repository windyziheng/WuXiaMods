// Config.cs - WuxiaCodex 运行时配置管理（快捷键已迁至 HotkeyManager 统一管理）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class Config
    {
        public static bool Enabled = true;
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

        static string ParseCacheMode(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "auto";
            string low = s.ToLowerInvariant();
            if (low == "on" || s.IndexOf("开启", StringComparison.Ordinal) >= 0) return "on";
            if (low == "off" || s.IndexOf("关闭", StringComparison.Ordinal) >= 0) return "off";
            return "auto";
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
            sb.AppendLine("# 武林通鉴 (WuxiaCodex) 配置文件（快捷键由 HotkeyManager 统一存 Mods\\hotkeys.txt）");
            sb.AppendLine("enabled=1");
            sb.AppendLine("spoiler_guard=1");
            sb.AppendLine("show_portraits=1");
            sb.AppendLine("cache_mode=自动（按内存余量）");
            sb.AppendLine("log=1");
            File.WriteAllText(Path, sb.ToString(), new UTF8Encoding(false));
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " key=" + HotkeyClient.GetSpec("wuxiacodex.toggle") +
                   " spoiler=" + (SpoilerGuard ? "1" : "0") +
                   " portraits=" + (ShowPortraits ? "1" : "0") +
                   " cache=" + CacheMode;
        }
    }
}
