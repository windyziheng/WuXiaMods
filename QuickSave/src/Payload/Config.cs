// Config.cs - QuickSave 配置：两个快捷键 + 快速槽位 + 标题读档/提示/日志开关。
//
// 键位用白名单枚举（排除原版占用键 Esc/Space/C/Q/F12 与 F9 管理器），
// F9 管理器 enum 循环按钮改键 → ConfigFile.Update 原位写 → 热重载 Configure → 即时生效。
// savekey==loadkey（非 None）视为冲突：两键均失效 + 日志警告 + selftest FAIL（防歧义）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace QuickSave
{
    public static class Config
    {
        public const int SlotMin = 1;
        public const int SlotMax = 20;   // 手动存档共 20 槽（Save0..19.Save，Phase 0 实测）
        public const int SlotDefault = 20;

        // 候选键白名单：None=禁用；刻意排除原版占用键（Esc/Space/C/Q/F12/F9，及存疑的 F2/F3）。
        public static readonly string[] AllowedKeys =
            { "None", "F1", "F4", "F5", "F6", "F7", "F8", "F10", "F11",
              "Insert", "Home", "End", "PageUp", "PageDown" };

        public static KeyCode SaveKey = KeyCode.F5;
        public static KeyCode LoadKey = KeyCode.F8;
        public static int Slot = SlotDefault;
        public static bool TitleLoad = true;
        public static bool Toast = true;
        public static bool Verbose = true;
        public static bool KeyConflict = false;

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                SaveKey = ParseKey(kv, "savekey", KeyCode.F5);
                LoadKey = ParseKey(kv, "loadkey", KeyCode.F8);
                Slot = ClampSlot(ConfigFile.Int(kv, "slot", SlotDefault));
                TitleLoad = ConfigFile.Bool(kv, "titleload", true);
                Toast = ConfigFile.Bool(kv, "toast", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                KeyConflict = SaveKey != KeyCode.None && SaveKey == LoadKey;
                if (KeyConflict)
                    Log.Line("config WARN: savekey==loadkey==" + KeyName(SaveKey) + " - 两键失效，请改键");
                Log.Line("config: save=" + KeyName(SaveKey) + " load=" + KeyName(LoadKey) +
                         " slot=" + Slot + " titleload=" + TitleLoad + " toast=" + Toast + " verbose=" + Verbose);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        // 白名单内解析（大小写不敏感）；非法/越界值回退默认并 WARN。
        static KeyCode ParseKey(Dictionary<string, string> kv, string key, KeyCode fallback)
        {
            string raw;
            if (!kv.TryGetValue(key, out raw) || string.IsNullOrEmpty((raw ?? "").Trim()))
                return fallback;
            KeyCode k;
            if (TryParseKey(raw, out k)) return k;
            Log.Line("config WARN: " + key + "=" + raw + " 不在候选键表，回退 " + KeyName(fallback));
            return fallback;
        }

        public static bool TryParseKey(string raw, out KeyCode key)
        {
            key = KeyCode.None;
            raw = (raw ?? "").Trim();
            if (raw.Length == 0) return false;
            foreach (string allowed in AllowedKeys)
            {
                if (!string.Equals(allowed, raw, StringComparison.OrdinalIgnoreCase)) continue;
                try { key = (KeyCode)Enum.Parse(typeof(KeyCode), allowed, true); return true; }
                catch { return false; }
            }
            return false;
        }

        public static string KeyName(KeyCode k) { return k.ToString(); }

        public static int ClampSlot(int v)
        {
            if (v < SlotMin) v = SlotMin;
            if (v > SlotMax) v = SlotMax;
            return v;
        }

        // ── REPL/F9 写配置（ConfigFile.Update/Remove 原位改值保留注释，随后热重载） ──
        public static void SetKey(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key.ToLowerInvariant()] = value;
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static void SetSlot(int v)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd["slot"] = ClampSlot(v).ToString(CultureInfo.InvariantCulture);
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static bool RemoveKey(string key)
        {
            bool removed = ConfigFile.Remove(Path, key);
            Load();
            return removed;
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# QuickSave 快速存档/读档\r\n" +
                    "# savekey/loadkey：快捷键（候选 None,F1,F4,F5,F6,F7,F8,F10,F11,Insert,Home,End,PageUp,PageDown）\r\n" +
                    "#   在 F9 管理器循环按钮改键（即时生效），或 qsl key <save|load> <键名>。两键相同=冲突失效。\r\n" +
                    "#   已排除原版占用：Esc菜单 Space捏人重随 C状态 Q电影跳过 F12截图 F9管理器。\r\n" +
                    "# slot：快速槽位 1..20（对应 Save0..19.Save）。快速存档=无确认直接覆盖该槽！\r\n" +
                    "#   默认 20（最后一槽）；该槽在原版存档界面仍可见可管理。首次 F5 会覆盖槽内旧档。\r\n" +
                    "# titleload=1 允许标题界面快速读档；toast=1 屏幕提示；log=1 详细日志\r\n" +
                    "savekey=F5\r\n" +
                    "loadkey=F8\r\n" +
                    "slot=20\r\n" +
                    "titleload=1\r\n" +
                    "toast=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
