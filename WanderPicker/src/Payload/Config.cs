// Config.cs - WanderPicker 配置加载与热重载（与 F9 Mod 管理器双向同步）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace WanderPicker
{
    public static class Config
    {
        public static bool Enabled = true;
        public static bool EndingFirst = true;
        public static bool SkipSingle = false;
        public static bool QuickLocTabs = true;
        public static bool ShowSubtitle = true;
        public static bool ShowRemainingRounds = true;
        public static bool Verbose = true;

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
                EndingFirst = ConfigFile.Bool(kv, "ending_first", true);
                SkipSingle = ConfigFile.Bool(kv, "skip_single", false);
                QuickLocTabs = ConfigFile.Bool(kv, "quick_loc_tabs", true);
                ShowSubtitle = ConfigFile.Bool(kv, "show_subtitle", true);
                ShowRemainingRounds = ConfigFile.Bool(kv, "show_remaining_rounds", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                Log.Line("config: enabled=" + Enabled + " ending_first=" + EndingFirst +
                         " skip_single=" + SkipSingle + " quick_loc_tabs=" + QuickLocTabs +
                         " show_subtitle=" + ShowSubtitle +
                         " show_remaining_rounds=" + ShowRemainingRounds);
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        public static void SetKey(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key.ToLowerInvariant()] = value;
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static bool RemoveKey(string key)
        {
            bool removed = ConfigFile.Remove(Path, key);
            Load();
            return removed;
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " ending_first=" + (EndingFirst ? "1" : "0") +
                   " skip_single=" + (SkipSingle ? "1" : "0") +
                   " quick_loc_tabs=" + (QuickLocTabs ? "1" : "0") +
                   " show_subtitle=" + (ShowSubtitle ? "1" : "0") +
                   " show_remaining_rounds=" + (ShowRemainingRounds ? "1" : "0") +
                   " log=" + (Verbose ? "1" : "0");
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# WanderPicker 养成模式闲逛事件自选配置（F9 管理器实时可调）\r\n" +
                    "enabled=1\r\n" +
                    "ending_first=1\r\n" +
                    "skip_single=0\r\n" +
                    "quick_loc_tabs=1\r\n" +
                    "show_subtitle=1\r\n" +
                    "show_remaining_rounds=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
