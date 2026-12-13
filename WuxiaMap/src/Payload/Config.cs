// Config.cs - 《江湖舆图》(WuxiaMap) 运行时配置管理（与 F9 Mod 管理器双向同步）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class Config
    {
        public static bool Enabled = true;
        public static KeyCode ToggleKey = KeyCode.M;
        public static bool ShowMinimap = true;
        public static string MinimapPos = "左上";        // 左上 / 右下 / 左下
        public static int MinimapSize = 240;             // 200 / 240 / 290（恒为偶数）
        public static bool OrientScreen = true;          // true=跟随屏幕视角, false=上北下南
        public static bool ShowNavMesh = true;
        public static bool HideOpenedChest = false;
        public static bool ShowChestSpoiler = true;
        public static bool ClickAutoWalk = true;
        public static bool Verbose = false;

        // 内部持久化偏好（小地图独立缩放倍率 1.0x~3.5x）
        public static float MinimapZoom = 1.60f;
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
                ToggleKey = ParseKey(kv, "toggle_key", KeyCode.M);
                ShowMinimap = ConfigFile.Bool(kv, "show_minimap", true);

                string pos;
                if (kv.TryGetValue("minimap_pos", out pos) && !string.IsNullOrEmpty(pos))
                    MinimapPos = NormalizePos(pos);
                else
                    MinimapPos = "左上";

                string sz;
                if (kv.TryGetValue("minimap_size", out sz) && !string.IsNullOrEmpty(sz))
                    MinimapSize = ParseSize(sz);
                else
                    MinimapSize = 240;

                string ori;
                if (kv.TryGetValue("map_orient", out ori) && !string.IsNullOrEmpty(ori))
                    OrientScreen = ParseOrient(ori);
                else
                    OrientScreen = true;

                ShowNavMesh = ConfigFile.Bool(kv, "show_navmesh", true);
                HideOpenedChest = ConfigFile.Bool(kv, "hide_opened_chest", false);
                ShowChestSpoiler = ConfigFile.Bool(kv, "show_chest_spoiler", true);
                ClickAutoWalk = ConfigFile.Bool(kv, "click_autowalk", true);
                Verbose = ConfigFile.Bool(kv, "log", false);

                float mz = 1.60f;
                string mzRaw;
                if (kv.TryGetValue("minimap_zoom", out mzRaw))
                    float.TryParse((mzRaw ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out mz);
                MinimapZoom = Mathf.Clamp(mz, 1.0f, 3.5f);

                Version++;
                if (Verbose) Log.Line("config: " + Summary());
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        static string NormalizePos(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.IndexOf("右下", StringComparison.Ordinal) >= 0) return "右下";
            if (s.IndexOf("左下", StringComparison.Ordinal) >= 0) return "左下";
            return "左上";
        }

        static int ParseSize(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.IndexOf("200", StringComparison.Ordinal) >= 0 || s.StartsWith("小", StringComparison.Ordinal))
                return 200;
            if (s.IndexOf("290", StringComparison.Ordinal) >= 0 || s.StartsWith("大", StringComparison.Ordinal))
                return 290;
            return 240;
        }

        static bool ParseOrient(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.IndexOf("北", StringComparison.Ordinal) >= 0 ||
                string.Equals(s, "north", StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        static KeyCode ParseKey(Dictionary<string, string> kv, string key, KeyCode fallback)
        {
            string raw;
            if (!kv.TryGetValue(key, out raw) || string.IsNullOrEmpty((raw ?? "").Trim()))
                return fallback;
            KeyCode parsed;
            if (TryParseKey(raw, out parsed)) return parsed;
            return fallback;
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
            return k == KeyCode.None ? "禁用" : k.ToString();
        }

        public static void SaveMinimapZoom(float z)
        {
            MinimapZoom = Mathf.Clamp(z, 1.0f, 3.5f);
            try
            {
                Dictionary<string, string> upd = new Dictionary<string, string>();
                upd["minimap_zoom"] = MinimapZoom.ToString("F2", CultureInfo.InvariantCulture);
                ConfigFile.Update(Path, upd);
            }
            catch { }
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
            sb.AppendLine("# 江湖舆图 (WuxiaMap) 配置文件");
            sb.AppendLine("enabled=1");
            sb.AppendLine("toggle_key=M");
            sb.AppendLine("show_minimap=1");
            sb.AppendLine("minimap_pos=左上");
            sb.AppendLine("minimap_size=中(240)");
            sb.AppendLine("map_orient=跟随屏幕视角");
            sb.AppendLine("show_navmesh=1");
            sb.AppendLine("hide_opened_chest=0");
            sb.AppendLine("show_chest_spoiler=1");
            sb.AppendLine("click_autowalk=1");
            sb.AppendLine("log=0");
            sb.AppendLine("minimap_zoom=1.60");
            File.WriteAllText(Path, sb.ToString(), new UTF8Encoding(false));
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " key=" + KeyName(ToggleKey) +
                   " mini=" + (ShowMinimap ? "1" : "0") +
                   " pos=" + MinimapPos +
                   " size=" + MinimapSize +
                   " orient=" + (OrientScreen ? "screen" : "north") +
                   " nav=" + (ShowNavMesh ? "1" : "0") +
                   " autowalk=" + (ClickAutoWalk ? "1" : "0") +
                   " mzoom=" + MinimapZoom.ToString("F2", CultureInfo.InvariantCulture);
        }
    }
}
