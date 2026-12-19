// Config.cs - QuickSave 配置：快速槽位 + 标题读档/提示/日志开关（快捷键已迁至 HotkeyManager 统一管理）。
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

        public static int Slot = SlotDefault;
        public static bool TitleLoad = true;
        public static bool Toast = true;
        public static bool Verbose = true;

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Slot = ClampSlot(ConfigFile.Int(kv, "slot", SlotDefault));
                TitleLoad = ConfigFile.Bool(kv, "titleload", true);
                Toast = ConfigFile.Bool(kv, "toast", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                Log.Line("config: save=" + HotkeyClient.GetSpec("quicksave.save") +
                         " load=" + HotkeyClient.GetSpec("quicksave.load") +
                         " slot=" + Slot + " titleload=" + TitleLoad + " toast=" + Toast + " verbose=" + Verbose);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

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
                    "# QuickSave 快速存档/读档（快捷键由 HotkeyManager 统一存 Mods\\hotkeys.txt）\r\n" +
                    "# slot：快速槽位 1..20（对应 Save0..19.Save）。快速存档=无确认直接覆盖该槽！\r\n" +
                    "#   默认 20（最后一槽）；该槽在原版存档界面仍可见可管理。首次快速存档会覆盖槽内旧档。\r\n" +
                    "# titleload=1 允许标题界面快速读档；toast=1 屏幕提示；log=1 详细日志\r\n" +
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
