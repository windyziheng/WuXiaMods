// Config.cs - QuickBattle 配置与快捷键解析（与 F9 Mod 管理器实时双向同步）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace QuickBattle
{
    public static class Config
    {
        // F9 管理器枚举白名单（避开原版占用键 Esc/Space/C/Q/Tab/F12 及 F9 管理器）
        public static readonly string[] AllowedKeys =
        {
            "None", "F1", "F4", "F5", "F6", "F7", "F8", "F10", "F11",
            "Insert", "Home", "End", "PageUp", "PageDown"
        };

        public static bool Enabled = true;
        public static KeyCode WinKey = KeyCode.F6;
        public static KeyCode LoseKey = KeyCode.F7;
        public static bool Confirm = true;
        public static bool ShowHint = false;
        public static bool Verbose = true;
        public static bool KeyConflict = false;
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
                WinKey = ParseKey(kv, "win_key", KeyCode.F6);
                LoseKey = ParseKey(kv, "lose_key", KeyCode.F7);
                Confirm = ConfigFile.Bool(kv, "confirm", true);
                ShowHint = ConfigFile.Bool(kv, "show_hint", false);
                Verbose = ConfigFile.Bool(kv, "log", true);

                KeyConflict = WinKey != KeyCode.None && WinKey == LoseKey;
                Version++;

                if (KeyConflict)
                    Log.Line("config WARN: win_key==lose_key==" + KeyName(WinKey) + " - 两键冲突已保护性失效，请改键");
                Log.Line("config: " + Summary());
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
            KeyCode k;
            if (TryParseKey(raw, out k)) return k;
            Log.Line("config WARN: " + key + "=" + raw + " 无效或被禁止，回退 " + KeyName(fallback));
            return fallback;
        }

        // 支持 F9 白名单键名，亦兼容手动编辑 config.txt 指定其他安全 KeyCode（禁止 Escape/鼠标键）。
        public static bool TryParseKey(string raw, out KeyCode key)
        {
            key = KeyCode.None;
            raw = (raw ?? "").Trim();
            if (raw.Length == 0) return false;
            if (string.Equals(raw, "None", StringComparison.OrdinalIgnoreCase))
            {
                key = KeyCode.None;
                return true;
            }
            try
            {
                KeyCode parsed = (KeyCode)Enum.Parse(typeof(KeyCode), raw, true);
                if (parsed == KeyCode.Escape) return false;
                if (parsed >= KeyCode.Mouse0 && parsed <= KeyCode.Mouse6) return false;
                key = parsed;
                return true;
            }
            catch
            {
                return false;
            }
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

        public static bool RemoveKey(string key)
        {
            bool removed = ConfigFile.Remove(Path, key);
            Load();
            return removed;
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " win_key=" + WinKey.ToString() +
                   " lose_key=" + LoseKey.ToString() +
                   (KeyConflict ? " [CONFLICT]" : "") +
                   " confirm=" + (Confirm ? "1" : "0") +
                   " show_hint=" + (ShowHint ? "1" : "0") +
                   " log=" + (Verbose ? "1" : "0");
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# QuickBattle 快速战斗配置（F9 管理器实时可调）\r\n" +
                    "enabled=1\r\n" +
                    "win_key=F6\r\n" +
                    "lose_key=F7\r\n" +
                    "confirm=1\r\n" +
                    "show_hint=0\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
