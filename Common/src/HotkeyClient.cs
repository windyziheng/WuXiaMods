// HotkeyClient.cs - 业务 Mod 使用的跨程序集统一快捷键客户端（零分配热路径 + 离线兜底）。
//
// 所有业务 Mod（ModManager / PerfBoost / QuickSave / QuickBattle / WuxiaCodex /
// WuxiaMap / WanderPicker）禁止再各自解析 config 或直接调 Input.GetKeyDown 监听热键，
// 统一调用 HotkeyClient：
//   - IsDown(actionId) / IsHeld(actionId) / IsUp(actionId)  -> 多键组合精确触发
//   - RawKeyDown(KeyCode)                                   -> Esc 等系统键（录键期自动屏蔽）
//   - GetDisplay(actionId) / IsDirty(actionId)              -> UI/提示动态读取最新键名
//   - SetBinding / ResetBinding / OpenUI                    -> 统一写 Mods\hotkeys.txt 并防冲突互换
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace WuxiaMod
{
    public static class HotkeyClient
    {
        delegate int IntFn();
        delegate bool ActionBoolFn(string actionId);
        delegate bool KeyBoolFn(int key);
        delegate string ActionStrFn(string actionId);
        delegate string SetStrFn(string actionId, string spec);
        delegate string RegisterFn(string actionId, string name, string desc, string ownerMod, string defaultSpec);
        delegate bool BoolFn();
        delegate void VoidFn();

        static bool resolved;
        static float nextResolveTry = -10f;

        static IntFn dRevision;
        static ActionBoolFn dIsDown, dIsHeld, dIsUp, dIsBound, dIsDirty, dOpenUi;
        static KeyBoolFn dRawKeyDown;
        static ActionStrFn dGetDisplay, dGetSpec, dResetBinding;
        static SetStrFn dSetBinding;
        static RegisterFn dRegisterAction;
        static BoolFn dIsCapturing, dIsUiOpen;
        static VoidFn dConsumeRightClickEsc;

        // 兜底缓存（仅当 HotkeyManager 未加载时使用，如特殊测试夹具）
        static List<HotkeyActionDef> fallbackDefs;
        static Dictionary<string, HotkeyCombo> fallbackMap;
        static Dictionary<string, string> fallbackUnknown;
        static DateTime fallbackMtime;
        static long fallbackLen = -1;
        static int fallbackRev;

        static bool EnsureBridge()
        {
            if (resolved) return true;
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch { }
            if (now < nextResolveTry) return false;
            nextResolveTry = now + 0.5f;

            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    Type bt = null;
                    try { bt = all[i].GetType("HotkeyManager.HotkeyBridge", false); } catch { }
                    if (bt == null) continue;

                    dRevision = Bind<IntFn>(bt, "GetRevision");
                    dIsDown = Bind<ActionBoolFn>(bt, "IsDown");
                    dIsHeld = Bind<ActionBoolFn>(bt, "IsHeld");
                    dIsUp = Bind<ActionBoolFn>(bt, "IsUp");
                    dRawKeyDown = Bind<KeyBoolFn>(bt, "RawKeyDown");
                    dGetDisplay = Bind<ActionStrFn>(bt, "GetDisplay");
                    dGetSpec = Bind<ActionStrFn>(bt, "GetSpec");
                    dIsBound = Bind<ActionBoolFn>(bt, "IsBound");
                    dIsDirty = Bind<ActionBoolFn>(bt, "IsDirty");
                    dIsCapturing = Bind<BoolFn>(bt, "IsCapturing");
                    dIsUiOpen = Bind<BoolFn>(bt, "IsUIOpen");
                    dSetBinding = Bind<SetStrFn>(bt, "SetBinding");
                    dResetBinding = Bind<ActionStrFn>(bt, "ResetBinding");
                    dRegisterAction = Bind<RegisterFn>(bt, "RegisterAction");
                    dOpenUi = Bind<ActionBoolFn>(bt, "OpenUI");
                    dConsumeRightClickEsc = Bind<VoidFn>(bt, "ConsumeRightClickEsc");

                    if (dIsDown != null && dGetDisplay != null && dRawKeyDown != null)
                    {
                        resolved = true;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static T Bind<T>(Type t, string methodName) where T : class
        {
            MethodInfo m = t.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            if (m == null) return null;
            return Delegate.CreateDelegate(typeof(T), m, false) as T;
        }

        // ---- 公开统一 API ----

        public static int GetRevision()
        {
            if (EnsureBridge() && dRevision != null) return dRevision();
            EnsureFallbackMap();
            return fallbackRev;
        }

        public static bool IsDown(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return false;
            if (EnsureBridge() && dIsDown != null) return dIsDown(actionId);
            return FallbackMatch(actionId, 0);
        }

        public static bool IsHeld(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return false;
            if (EnsureBridge() && dIsHeld != null) return dIsHeld(actionId);
            return FallbackMatch(actionId, 1);
        }

        public static bool IsUp(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return false;
            if (EnsureBridge() && dIsUp != null) return dIsUp(actionId);
            return FallbackMatch(actionId, 2);
        }

        public static bool RawKeyDown(KeyCode key)
        {
            if (EnsureBridge() && dRawKeyDown != null) return dRawKeyDown((int)key);
            try { return Input.GetKeyDown(key); } catch { return false; }
        }

        public static string GetDisplay(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return "未绑定";
            if (EnsureBridge() && dGetDisplay != null) return dGetDisplay(actionId);
            return FallbackCombo(actionId).ToDisplay();
        }

        public static string GetSpec(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return "None";
            if (EnsureBridge() && dGetSpec != null) return dGetSpec(actionId);
            return FallbackCombo(actionId).ToSpec();
        }

        public static bool IsBound(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return false;
            if (EnsureBridge() && dIsBound != null) return dIsBound(actionId);
            return !FallbackCombo(actionId).IsNone;
        }

        public static bool IsDirty(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return false;
            if (EnsureBridge() && dIsDirty != null) return dIsDirty(actionId);
            EnsureFallbackMap();
            HotkeyActionDef def = HotkeyCatalog.Find(fallbackDefs, actionId);
            if (def == null) return false;
            return FallbackCombo(actionId) != def.DefaultCombo;
        }

        public static bool IsCapturing()
        {
            if (EnsureBridge() && dIsCapturing != null) return dIsCapturing();
            return false;
        }

        public static bool IsUIOpen()
        {
            if (EnsureBridge() && dIsUiOpen != null) return dIsUiOpen();
            return false;
        }

        public static string SetBinding(string actionId, string spec)
        {
            if (EnsureBridge() && dSetBinding != null) return dSetBinding(actionId, spec);
            EnsureFallbackMap();
            string modsDir = ResolveModsDir();
            HotkeyCombo c;
            if (!HotkeyCombo.TryParse(spec, out c)) return "无效快捷键：" + spec;
            HotkeySwapResult r = HotkeyStore.ApplySet(fallbackMap, fallbackDefs, actionId, c);
            if (r.Success && r.Changed && modsDir != null)
            {
                HotkeyStore.Save(modsDir, fallbackDefs, fallbackMap);
                fallbackRev++;
            }
            return r.Message;
        }

        public static string ResetBinding(string actionId)
        {
            if (EnsureBridge() && dResetBinding != null) return dResetBinding(actionId);
            EnsureFallbackMap();
            string modsDir = ResolveModsDir();
            HotkeySwapResult r = HotkeyStore.ApplyResetOne(fallbackMap, fallbackDefs, actionId);
            if (r.Success && r.Changed && modsDir != null)
            {
                HotkeyStore.Save(modsDir, fallbackDefs, fallbackMap);
                fallbackRev++;
            }
            return r.Message;
        }

        public static bool OpenUI(string focusActionId)
        {
            if (EnsureBridge() && dOpenUi != null) return dOpenUi(focusActionId);
            return false;
        }

        public static void ConsumeRightClickEsc()
        {
            if (EnsureBridge() && dConsumeRightClickEsc != null) dConsumeRightClickEsc();
        }

        // 三方/业务 Mod 注册自定义全局快捷键（需传入唯一 actionId 如 "hellowuxia.toast"）
        public static string RegisterAction(string actionId, string name, string desc, string ownerMod, string defaultSpec)
        {
            if (EnsureBridge() && dRegisterAction != null)
                return dRegisterAction(actionId, name, desc, ownerMod, defaultSpec);
            EnsureFallbackMap();
            string msg;
            if (HotkeyStore.RegisterDynamic(fallbackDefs, fallbackMap, fallbackUnknown, actionId, name, desc, ownerMod, defaultSpec, out msg))
            {
                string modsDir = ResolveModsDir();
                if (modsDir != null)
                {
                    try { HotkeyStore.Save(modsDir, fallbackDefs, fallbackMap, fallbackUnknown); } catch { }
                }
                fallbackRev++;
            }
            return msg;
        }

        // ---- 无桥接时的独立兜底实现 ----

        static string ResolveModsDir()
        {
            try
            {
                if (!string.IsNullOrEmpty(Mod.Root))
                {
                    DirectoryInfo p = Directory.GetParent(Mod.Root);
                    if (p != null) return p.FullName;
                }
            }
            catch { }
            return null;
        }

        static void EnsureFallbackMap()
        {
            if (fallbackDefs == null)
            {
                fallbackDefs = HotkeyCatalog.BuildDefaults();
                HotkeyCatalog.DiscoverModHotkeys(ResolveModsDir(), fallbackDefs);
            }
            if (fallbackUnknown == null) fallbackUnknown = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string modsDir = ResolveModsDir();
            if (string.IsNullOrEmpty(modsDir))
            {
                if (fallbackMap == null) fallbackMap = HotkeyStore.CreateDefaultMap(fallbackDefs);
                return;
            }
            string path = HotkeyStore.FilePath(modsDir);
            if (!File.Exists(path))
            {
                if (fallbackMap == null) fallbackMap = HotkeyStore.CreateDefaultMap(fallbackDefs);
                return;
            }
            try
            {
                FileInfo fi = new FileInfo(path);
                if (fallbackMap != null && fi.LastWriteTimeUtc == fallbackMtime && fi.Length == fallbackLen)
                    return;
                fallbackDefs = HotkeyCatalog.BuildDefaults();
                HotkeyCatalog.DiscoverModHotkeys(modsDir, fallbackDefs);
                List<string> warn;
                fallbackMap = HotkeyStore.LoadOrMigrate(modsDir, fallbackDefs, out warn, out fallbackUnknown);
                fallbackMtime = fi.LastWriteTimeUtc;
                fallbackLen = fi.Length;
                fallbackRev++;
            }
            catch
            {
                if (fallbackMap == null) fallbackMap = HotkeyStore.CreateDefaultMap(fallbackDefs);
            }
        }

        static HotkeyCombo FallbackCombo(string actionId)
        {
            EnsureFallbackMap();
            HotkeyCombo c;
            if (fallbackMap != null && fallbackMap.TryGetValue(actionId, out c)) return c;
            return HotkeyCombo.None;
        }

        static bool FallbackMatch(string actionId, int kind)
        {
            HotkeyCombo c = FallbackCombo(actionId);
            if (c.IsNone) return false;
            try
            {
                HotkeyMods mods = HotkeyMods.None;
                if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) mods |= HotkeyMods.Ctrl;
                if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) mods |= HotkeyMods.Alt;
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) mods |= HotkeyMods.Shift;
                if (kind == 2) return Input.GetKeyUp((KeyCode)c.Key);
                if (mods != c.Mods) return false;
                return kind == 0 ? Input.GetKeyDown((KeyCode)c.Key) : Input.GetKey((KeyCode)c.Key);
            }
            catch { return false; }
        }
    }
}
