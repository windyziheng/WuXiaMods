// HotkeyRegistry.cs - 全局快捷键单一真相注册表与持久化。
//
// 职责：
//   1. 维护内置 19 项快捷键定义（核心 + Mod + 原生）
//   2. 启动时读取/迁移 Mods\hotkeys.txt，自动修复异常重复键
//   3. 暴露防冲突改键 / 解绑 / 重置（撞键自动 1 对 1 原子互换）与修订版本号
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class HotkeyRegistry
    {
        public static bool SwapToast = true;
        public static bool Verbose = true;
        public static bool RightClickEscEnabled = true;
        public static bool StorySkipEnabled = true;
        public static string MapMoveStyle = "WASD";
        public static bool MapMoveEnabled { get { return !string.Equals(MapMoveStyle, "关闭", StringComparison.Ordinal); } }
        public static int Revision { get; private set; }

        static bool hasLoadedOnce;
        static string lastLoadedMoveStyle = "WASD";

        public static readonly List<HotkeyActionDef> Defs = HotkeyCatalog.BuildDefaults();
        static Dictionary<string, HotkeyCombo> bindings = new Dictionary<string, HotkeyCombo>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, string> unknownSaved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, HotkeyActionDef> byId = new Dictionary<string, HotkeyActionDef>(StringComparer.OrdinalIgnoreCase);

        static string modsDir;
        static DateTime lastOwnerCacheAt;
        static Dictionary<string, bool> ownerEnabledCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public static string ModsDir
        {
            get
            {
                if (modsDir == null && !string.IsNullOrEmpty(Mod.Root))
                    modsDir = Directory.GetParent(Mod.Root).FullName;
                return modsDir;
            }
        }

        public static void Load()
        {
            Defs.Clear();
            Defs.AddRange(HotkeyCatalog.BuildDefaults());
            HotkeyCatalog.DiscoverModHotkeys(ModsDir, Defs);
            byId.Clear();
            for (int i = 0; i < Defs.Count; i++) byId[Defs[i].Id] = Defs[i];

            bool hadHotkeysFile = File.Exists(HotkeyStore.FilePath(ModsDir));
            bool hadMapMoveKey = false;
            try
            {
                if (hadHotkeysFile)
                {
                    Dictionary<string, string> hkv = ConfigFile.Read(HotkeyStore.FilePath(ModsDir));
                    hadMapMoveKey = hkv.ContainsKey("mapmove.up");
                }
            }
            catch { }

            try
            {
                string cfgPath = Path.Combine(Mod.Root, "config.txt");
                if (!File.Exists(cfgPath)) SaveSelfDefaultConfig(cfgPath);
                Dictionary<string, string> kv = ConfigFile.Read(cfgPath);
                SwapToast = ConfigFile.Bool(kv, "swap_toast", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                RightClickEscEnabled = ConfigFile.Bool(kv, "right_click_esc", true);
                StorySkipEnabled = ConfigFile.Bool(kv, "story_skip", true);
                string rawStyle;
                MapMoveStyle = HotkeyStore.NormalizeMapMoveStyle(kv.TryGetValue("map_move_style", out rawStyle) ? rawStyle : "WASD");
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.Message);
            }

            List<string> notes;
            bindings = HotkeyStore.LoadOrMigrate(ModsDir, Defs, out notes, out unknownSaved);
            for (int i = 0; i < notes.Count; i++) Log.Line(notes[i]);

            bool styleChangedOnReload = hasLoadedOnce && !string.Equals(lastLoadedMoveStyle, MapMoveStyle, StringComparison.Ordinal);
            bool firstTimeNonDefaultStyle = !hasLoadedOnce && !hadMapMoveKey && !string.Equals(MapMoveStyle, "WASD", StringComparison.Ordinal);
            if (styleChangedOnReload || firstTimeNonDefaultStyle)
            {
                int chg;
                List<string> swNotes;
                HotkeyStore.ApplyMapMovePreset(bindings, Defs, MapMoveStyle, out chg, out swNotes);
                if (chg > 0)
                {
                    try { HotkeyStore.Save(ModsDir, Defs, bindings); } catch { }
                    for (int i = 0; i < swNotes.Count; i++) Log.Line("preset swap: " + swNotes[i]);
                }
            }
            lastLoadedMoveStyle = MapMoveStyle;
            hasLoadedOnce = true;

            InputHook.RefreshNativeTable(Defs);
            Revision++;
            if (Verbose)
                Log.Line("registry ready: actions=" + Defs.Count + " rev=" + Revision +
                         " rclickEsc=" + (RightClickEscEnabled ? 1 : 0) + " storySkip=" + (StorySkipEnabled ? 1 : 0) +
                         " moveStyle=" + MapMoveStyle + " store=" + HotkeyStore.FilePath(ModsDir));
        }

        static void SaveSelfDefaultConfig(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# HotkeyManager config\r\n" +
                    "# 说明：全局快捷键绑定统一保存于 Mods\\hotkeys.txt。\r\n" +
                    "right_click_esc=1\r\n" +
                    "story_skip=1\r\n" +
                    "map_move_style=WASD\r\n" +
                    "swap_toast=1\r\n" +
                    "log=1\r\n");
            }
            catch { }
        }

        public static HotkeyActionDef Find(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return null;
            HotkeyActionDef d;
            return byId.TryGetValue(actionId, out d) ? d : null;
        }

        public static HotkeyCombo GetCombo(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return HotkeyCombo.None;
            HotkeyActionDef d = Find(actionId);
            if (d != null && d.Locked) return d.DefaultCombo;
            HotkeyCombo c;
            if (bindings.TryGetValue(actionId, out c)) return c;
            return d != null ? d.DefaultCombo : HotkeyCombo.None;
        }

        public static bool IsDirty(string actionId)
        {
            HotkeyActionDef d = Find(actionId);
            if (d == null || d.Locked) return false;
            return GetCombo(actionId) != d.DefaultCombo;
        }

        public static bool IsOwnerEnabled(HotkeyActionDef d)
        {
            if (d == null) return true;
            if (string.IsNullOrEmpty(d.OwnerMod) || string.Equals(d.OwnerMod, "Native", StringComparison.OrdinalIgnoreCase))
                return true;
            if (ManagerState.IsCoreMod(d.OwnerMod)) return true;

            DateTime now = DateTime.UtcNow;
            if ((now - lastOwnerCacheAt).TotalSeconds >= 0.8 || !ownerEnabledCache.ContainsKey(d.OwnerMod))
            {
                lastOwnerCacheAt = now;
                ownerEnabledCache.Clear();
                try
                {
                    Dictionary<string, ModState> st = ManagerState.Load(ModsDir);
                    for (int i = 0; i < Defs.Count; i++)
                    {
                        string ow = Defs[i].OwnerMod;
                        if (string.IsNullOrEmpty(ow) || string.Equals(ow, "Native", StringComparison.OrdinalIgnoreCase)) continue;
                        if (ownerEnabledCache.ContainsKey(ow)) continue;
                        ModState ms;
                        bool dirExists = !string.IsNullOrEmpty(ModsDir) && Directory.Exists(Path.Combine(ModsDir, ow));
                        bool en = dirExists && (st.TryGetValue(ow, out ms) ? ms.Enabled : ManagerState.DefaultOf(ModsDir, ow).Enabled);
                        ownerEnabledCache[ow] = en;
                    }
                }
                catch { }
            }
            bool res;
            return ownerEnabledCache.TryGetValue(d.OwnerMod, out res) ? res : true;
        }

        public static HotkeySwapResult Set(string actionId, HotkeyCombo combo)
        {
            HotkeySwapResult res = HotkeyStore.ApplySet(bindings, Defs, actionId, combo);
            if (res.Success && res.Changed)
            {
                SaveAndNotify();
                Log.Line("set: " + res.Message);
            }
            return res;
        }

        public static HotkeySwapResult Clear(string actionId)
        {
            return Set(actionId, HotkeyCombo.None);
        }

        public static HotkeySwapResult ResetOne(string actionId)
        {
            HotkeySwapResult res = HotkeyStore.ApplyResetOne(bindings, Defs, actionId);
            if (res.Success && res.Changed)
            {
                SaveAndNotify();
                Log.Line("reset: " + res.Message);
            }
            return res;
        }

        public static int ResetAll()
        {
            int n = HotkeyStore.ApplyResetAll(bindings, Defs);
            bool styleWasCustom = !string.Equals(MapMoveStyle, "WASD", StringComparison.Ordinal);
            if (styleWasCustom)
            {
                MapMoveStyle = "WASD";
                lastLoadedMoveStyle = "WASD";
                SaveConfigKey("map_move_style", "WASD");
            }
            if (n > 0 || styleWasCustom)
            {
                SaveAndNotify();
                Log.Line("reset all: " + n + " binding(s) restored to defaults");
            }
            return n;
        }

        public static string SetRightClickEsc(bool enabled)
        {
            RightClickEscEnabled = enabled;
            SaveConfigKey("right_click_esc", enabled ? "1" : "0");
            Revision++;
            string msg = enabled ? "已开启鼠标右键快捷返回（等效 ESC）" : "已关闭鼠标右键快捷返回";
            Log.Line("rclick: " + msg);
            return msg;
        }

        public static string SetStorySkip(bool enabled)
        {
            StorySkipEnabled = enabled;
            SaveConfigKey("story_skip", enabled ? "1" : "0");
            StorySkipController.SyncNativeGate();
            Revision++;
            string msg = enabled ? "已开启增强剧情与对话跳过" : "已关闭增强剧情与对话跳过";
            Log.Line("storyskip: " + msg);
            return msg;
        }

        public static string SetMapMoveStyle(string rawStyle)
        {
            int chg;
            List<string> swNotes;
            string style = HotkeyStore.ApplyMapMovePreset(bindings, Defs, rawStyle, out chg, out swNotes);
            MapMoveStyle = style;
            lastLoadedMoveStyle = style;
            SaveConfigKey("map_move_style", style);
            if (chg > 0) SaveAndNotify();
            else Revision++;

            string desc = style == "关闭"
                ? "已关闭大地图八向移动（已释放对应移动按键）"
                : ("已切换大地图八向移动风格为「" + style + "」");
            if (swNotes.Count > 0)
                desc += "（" + string.Join("；", swNotes.ToArray()) + "）";
            Log.Line("movestyle: " + desc);
            return desc;
        }

        static void SaveConfigKey(string key, string val)
        {
            try
            {
                if (string.IsNullOrEmpty(Mod.Root)) return;
                string cfgPath = Path.Combine(Mod.Root, "config.txt");
                Dictionary<string, string> up = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                up[key] = val;
                ConfigFile.Update(cfgPath, up);
            }
            catch (Exception e)
            {
                Log.Line("save config key failed (" + key + "): " + e.Message);
            }
        }

        public static bool BothCoreHotkeysUnbound()
        {
            return GetCombo("modmanager.toggle").IsNone && GetCombo("hotkeymanager.toggle").IsNone;
        }

        public static string RegisterDynamic(string actionId, string name, string desc, string ownerMod, string defaultSpec)
        {
            string msg;
            bool changed = HotkeyStore.RegisterDynamic(Defs, bindings, unknownSaved, actionId, name, desc, ownerMod, defaultSpec, out msg);
            HotkeyActionDef d = HotkeyCatalog.Find(Defs, actionId);
            if (d != null) byId[d.Id] = d;
            if (changed) SaveAndNotify();
            else Revision++;
            if (Verbose) Log.Line("dynamic: " + msg);
            return msg;
        }

        public static bool UnregisterDynamic(string actionId, bool saveToDisk)
        {
            bool removed = HotkeyStore.UnregisterDynamic(Defs, bindings, actionId);
            if (removed)
            {
                byId.Remove(actionId);
                if (saveToDisk) SaveAndNotify();
                else Revision++;
            }
            return removed;
        }

        static void SaveAndNotify()
        {
            try { HotkeyStore.Save(ModsDir, Defs, bindings, unknownSaved); }
            catch (Exception e) { Log.Line("save hotkeys.txt failed: " + e.Message); }
            InputHook.RefreshNativeTable(Defs);
            Revision++;
        }
    }
}
