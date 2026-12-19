// HotkeyEngine.cs - 帧级物理输入快照、精确组合键匹配、实时录键状态机与跨程序集门面。
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class HotkeyEngine
    {
        static int cachedFrame = -1;
        static HotkeyMods activeMods;
        static bool typingText;
        static bool modMgrOpen;
        static bool initializedUiInput;
        static FieldInfo fUiInputSel;
        static int lastModMgrProbeFrame = -999;

        // 实时录键状态机 + 释放冷却（防止按下新键的一瞬间直接触发动作，或 Esc 取消同时关掉主面板）
        public static bool IsCapturing { get; private set; }
        public static string CaptureActionId { get; private set; }
        public static string CapturePreview { get; private set; }

        static int cooldownKey;
        static int cooldownUntilFrame = -1;

        static void EnsureSnapshot()
        {
            int f = Time.frameCount;
            if (cachedFrame == f) return;
            cachedFrame = f;

            HotkeyMods m = HotkeyMods.None;
            if (InputHook.RawGetKey(306) || InputHook.RawGetKey(305)) m |= HotkeyMods.Ctrl;   // LCtrl/RCtrl
            if (InputHook.RawGetKey(308) || InputHook.RawGetKey(307)) m |= HotkeyMods.Alt;    // LAlt/RAlt
            if (InputHook.RawGetKey(304) || InputHook.RawGetKey(303)) m |= HotkeyMods.Shift;  // LShift/RShift
            activeMods = m;

            typingText = ProbeUiInputActive();

            if (f - lastModMgrProbeFrame >= 2 || f < 2)
            {
                lastModMgrProbeFrame = f;
                GameObject mgr = Util.FindUiChild("cFormModManager");
                modMgrOpen = mgr != null && mgr.activeInHierarchy;
            }

            if (cooldownUntilFrame >= 0 && f >= cooldownUntilFrame)
            {
                if (cooldownKey == 0 || !InputHook.RawGetKey(cooldownKey))
                {
                    cooldownKey = 0;
                    cooldownUntilFrame = -1;
                }
            }
        }

        static bool ProbeUiInputActive()
        {
            try
            {
                if (!initializedUiInput)
                {
                    initializedUiInput = true;
                    Type t = Ngui.T("UIInput");
                    if (t != null) fUiInputSel = t.GetField("selection", BindingFlags.Public | BindingFlags.Static);
                }
                if (fUiInputSel != null)
                {
                    object v = fUiInputSel.GetValue(null);
                    if (v != null)
                    {
                        UnityEngine.Object uo = v as UnityEngine.Object;
                        return uo != null;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsTypingText()
        {
            EnsureSnapshot();
            return typingText;
        }

        public static bool ShouldSuppressNativeKeys()
        {
            EnsureSnapshot();
            return IsCapturing || cooldownUntilFrame >= 0 || HotkeyUI.IsOpen;
        }

        public static bool IsCoolingEsc()
        {
            EnsureSnapshot();
            return cooldownUntilFrame >= 0 && cooldownKey == 27;
        }

        public static bool IsCapturingOrCooling()
        {
            EnsureSnapshot();
            return IsCapturing || cooldownUntilFrame >= 0;
        }

        public static bool IsComboDown(HotkeyCombo c)
        {
            EnsureSnapshot();
            if (c.IsNone || IsCapturing || cooldownUntilFrame >= 0) return false;
            if (activeMods != c.Mods) return false;
            return InputHook.RawGetKeyDown(c.Key);
        }

        public static bool IsComboHeld(HotkeyCombo c)
        {
            EnsureSnapshot();
            if (c.IsNone || IsCapturing || cooldownUntilFrame >= 0) return false;
            if (activeMods != c.Mods) return false;
            return InputHook.RawGetKey(c.Key);
        }

        public static bool IsComboUp(HotkeyCombo c)
        {
            EnsureSnapshot();
            if (c.IsNone || IsCapturing || cooldownUntilFrame >= 0) return false;
            return InputHook.RawGetKeyUp(c.Key);
        }

        // 供 InputHook 评估游戏原生动作：匹配后直接回传触发态给 Assembly-CSharp
        public static bool EvaluateNativeAction(HotkeyActionDef def, KeyPollKind kind)
        {
            if (def == null) return false;
            HotkeyCombo c = HotkeyRegistry.GetCombo(def.Id);
            if (c.IsNone) return false;

            if (kind == KeyPollKind.Down) return IsComboDown(c);
            if (kind == KeyPollKind.Hold) return IsComboHeld(c);
            return IsComboUp(c);
        }

        // ---- 录键状态机 ----

        public static void BeginCapture(string actionId)
        {
            HotkeyActionDef def = HotkeyRegistry.Find(actionId);
            if (def == null || def.Locked) return;
            IsCapturing = true;
            CaptureActionId = def.Id;
            CapturePreview = "请按下新快捷键…";
            cooldownKey = 0;
            cooldownUntilFrame = -1;
            if (HotkeyRegistry.Verbose) Log.Line("capture begin: " + def.Id);
        }

        public static void CancelCapture()
        {
            if (!IsCapturing) return;
            string id = CaptureActionId;
            IsCapturing = false;
            CaptureActionId = null;
            CapturePreview = "";
            cooldownKey = 27;
            cooldownUntilFrame = Time.frameCount + 2;
            HotkeyUI.OnCaptureCancelled();
            if (HotkeyRegistry.Verbose) Log.Line("capture cancelled: " + id);
        }

        public static void Tick()
        {
            EnsureSnapshot();
            RightClickEsc.EnsureFrame();
            RightClickEsc.EnsureUiPressGuard();

            if (IsCapturing)
            {
                TickCapture();
                return;
            }

            // 自身热键呼出 HotkeyManager 面板（非 Loading / 非输入文本）
            HotkeyCombo selfCombo = HotkeyRegistry.GetCombo("hotkeymanager.toggle");
            if (!selfCombo.IsNone && !(typingText && IsSingleTextKey(selfCombo)) && IsComboDown(selfCombo))
            {
                if (!IsInSceneLoading()) HotkeyUI.Toggle();
            }
        }

        static bool IsSingleTextKey(HotkeyCombo c)
        {
            if (c.Mods != HotkeyMods.None) return false;
            return (c.Key >= 97 && c.Key <= 122) || (c.Key >= 48 && c.Key <= 57) || c.Key == 32;
        }

        static bool IsInSceneLoading()
        {
            try
            {
                Type gg = Util.Find("GameGlobal");
                bool inDev = false;
                if (gg != null)
                {
                    FieldInfo fd = gg.GetField("m_bUIDevelop", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (fd != null) { object vd = fd.GetValue(null); inDev = vd is bool && (bool)vd; }
                }
                string level = Application.loadedLevelName ?? "";
                if (!inDev && level.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch { }
            return false;
        }

        static void TickCapture()
        {
            // 按 Esc 或鼠标右键取消录入
            if (InputHook.RawGetKeyDown(27) || RightClickEsc.IsSyntheticEscThisFrame())
            {
                RightClickEsc.ConsumeEscThisFrame();
                CancelCapture();
                return;
            }

            // 实时预览已按下的修饰键
            string modPrefix = HotkeyCombo.ModsPrefixDisplay(activeMods);
            CapturePreview = modPrefix.Length > 0 ? (modPrefix + "…") : "请按下新快捷键…";

            // 扫描所有合法主键
            int[] primaries = HotkeyCombo.AllowedPrimaries;
            for (int i = 0; i < primaries.Length; i++)
            {
                int k = primaries[i];
                if (!InputHook.RawGetKeyDown(k)) continue;

                HotkeyCombo next = new HotkeyCombo(activeMods, k);
                string targetId = CaptureActionId;
                IsCapturing = false;
                CaptureActionId = null;
                CapturePreview = "";
                cooldownKey = k;
                cooldownUntilFrame = Time.frameCount + 2;

                HotkeySwapResult res = HotkeyRegistry.Set(targetId, next);
                HotkeyUI.OnCaptureCommitted(res);
                return;
            }
        }
    }

    // 跨程序集公共静态门面：供 Common\src\HotkeyClient.cs 通过 Delegate.CreateDelegate 绑定调用。
    public static class HotkeyBridge
    {
        public static int GetRevision() { return HotkeyRegistry.Revision; }

        public static bool IsDown(string actionId)
        {
            HotkeyCombo c = HotkeyRegistry.GetCombo(actionId);
            if (c.IsNone) return false;
            if (HotkeyEngine.IsTypingText() && IsTextSensitiveCombo(c)) return false;
            return HotkeyEngine.IsComboDown(c);
        }

        public static bool IsHeld(string actionId)
        {
            HotkeyCombo c = HotkeyRegistry.GetCombo(actionId);
            if (c.IsNone) return false;
            if (HotkeyEngine.IsTypingText() && IsTextSensitiveCombo(c)) return false;
            return HotkeyEngine.IsComboHeld(c);
        }

        public static bool IsUp(string actionId)
        {
            return HotkeyEngine.IsComboUp(HotkeyRegistry.GetCombo(actionId));
        }

        public static bool RawKeyDown(int key)
        {
            if (HotkeyEngine.IsCapturingOrCooling()) return false;
            if (InputHook.RawGetKeyDown(key)) return true;
            if (key == 27 && RightClickEsc.IsSyntheticEscThisFrame()) return true;
            return false;
        }

        public static void ConsumeRightClickEsc()
        {
            RightClickEsc.ConsumeCurrentPress();
        }

        public static string GetDisplay(string actionId)
        {
            return HotkeyRegistry.GetCombo(actionId).ToDisplay();
        }

        public static string GetSpec(string actionId)
        {
            return HotkeyRegistry.GetCombo(actionId).ToSpec();
        }

        public static bool IsBound(string actionId)
        {
            return !HotkeyRegistry.GetCombo(actionId).IsNone;
        }

        public static bool IsDirty(string actionId)
        {
            return HotkeyRegistry.IsDirty(actionId);
        }

        public static bool IsCapturing() { return HotkeyEngine.IsCapturing; }
        public static bool IsUIOpen() { return HotkeyUI.IsOpen; }

        public static string SetBinding(string actionId, string spec)
        {
            HotkeyCombo combo;
            if (!HotkeyCombo.TryParse(spec, out combo))
                return "无效快捷键格式：" + spec + "（示例：F9、Alt+F1、Ctrl+Shift+M、None）";
            return HotkeyRegistry.Set(actionId, combo).Message;
        }

        public static string ResetBinding(string actionId)
        {
            return HotkeyRegistry.ResetOne(actionId).Message;
        }

        public static bool OpenUI(string focusActionId)
        {
            return HotkeyUI.Open(focusActionId);
        }

        public static string RegisterAction(string actionId, string name, string desc, string ownerMod, string defaultSpec)
        {
            return HotkeyRegistry.RegisterDynamic(actionId, name, desc, ownerMod, defaultSpec);
        }

        static bool IsTextSensitiveCombo(HotkeyCombo c)
        {
            if (c.Mods != HotkeyMods.None) return false;
            return (c.Key >= 97 && c.Key <= 122) || (c.Key >= 48 && c.Key <= 57) || c.Key == 32;
        }
    }
}
