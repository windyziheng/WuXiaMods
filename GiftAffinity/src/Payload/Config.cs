// Config.cs - GiftAffinity 配置加载与热重载（与 F9 Mod 管理器实时同步）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace GiftAffinity
{
    public static class Config
    {
        public static bool Enabled = true;
        public static bool ApplyTalent = true;
        public static bool ShowDetail = true;
        public static bool ShowSelected = true;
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
                ApplyTalent = ConfigFile.Bool(kv, "apply_talent", true);
                ShowDetail = ConfigFile.Bool(kv, "show_detail", true);
                ShowSelected = ConfigFile.Bool(kv, "show_selected", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                Version++;
                Log.Line("config: " + Summary());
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
                   " apply_talent=" + (ApplyTalent ? "1" : "0") +
                   " show_detail=" + (ShowDetail ? "1" : "0") +
                   " show_selected=" + (ShowSelected ? "1" : "0") +
                   " log=" + (Verbose ? "1" : "0");
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# GiftAffinity 送礼好感显示配置（F9 管理器实时可调）\r\n" +
                    "enabled=1\r\n" +
                    "apply_talent=1\r\n" +
                    "show_detail=1\r\n" +
                    "show_selected=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
