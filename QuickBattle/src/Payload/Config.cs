// Config.cs - QuickBattle 配置（快捷键已迁至 HotkeyManager 统一管理）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace QuickBattle
{
    public static class Config
    {
        public static bool Enabled = true;
        public static bool Confirm = true;
        public static bool ShowHint = false;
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
                Confirm = ConfigFile.Bool(kv, "confirm", true);
                ShowHint = ConfigFile.Bool(kv, "show_hint", false);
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
                   " win_key=" + HotkeyClient.GetSpec("quickbattle.win") +
                   " lose_key=" + HotkeyClient.GetSpec("quickbattle.lose") +
                   " confirm=" + (Confirm ? "1" : "0") +
                   " show_hint=" + (ShowHint ? "1" : "0") +
                   " log=" + (Verbose ? "1" : "0");
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# QuickBattle 快速战斗配置（快捷键由 HotkeyManager 统一存 Mods\\hotkeys.txt）\r\n" +
                    "enabled=1\r\n" +
                    "confirm=1\r\n" +
                    "show_hint=0\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
