// Bootstrap.cs - WuxiaCodex 入口与零成本热键驱动（未开启 F4 前不加载数据、不建 UI、不扫反射）。
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run("WuxiaCodex", new ModHooks
            {
                Configure = delegate
                {
                    HotkeyClient.RegisterAction("wuxiacodex.toggle", "打开/关闭武林通鉴",
                        "开启或收起内置武林通鉴百科（攻略/进度/图鉴）", "WuxiaCodex", "F1");
                    Config.Load();
                    CodexDriver.Ensure();
                    if (CodexUI.IsOpen) CodexUI.OnConfigChanged();
                    Log.Line("WuxiaCodex ready (" + Config.Summary() + ", data=lazy)");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }

    // 常驻轻驱动（仅自读 manager.txt 门控 + 单次按键检测 < 0.002ms），确保 F9 实时停用时即刻关闭浮窗。
    public sealed class CodexDriver : MonoBehaviour
    {
        static CodexDriver instance;
        static string modsDir;
        bool lastAllowed = true;
        bool busRegistered;
        int lastGateFrame = -999;

        public static void Ensure()
        {
            if (instance != null) return;
            try
            {
                modsDir = Directory.GetParent(Mod.Root).FullName;
                GameObject go = new GameObject("WuxiaCodexDriver");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<CodexDriver>();
                instance.SyncBus(instance.IsAllowed());
            }
            catch (Exception ex)
            {
                Log.Line("CodexDriver.Ensure failed: " + ex.Message);
            }
        }

        void SyncBus(bool active)
        {
            if (active && !busRegistered)
            {
                ModBus.RegisterOverlay("WuxiaCodex", false, delegate { return CodexUI.IsOpen; }, CodexUI.Close);
                ModBus.RegisterUriHandler("codex", delegate(string uri)
                {
                    if (!IsAllowed()) return false;
                    CodexUI.Open(uri);
                    return true;
                });
                busRegistered = true;
            }
            else if (!active && busRegistered)
            {
                ModBus.UnregisterUriHandler("codex");
                ModBus.UnregisterOverlay("WuxiaCodex");
                busRegistered = false;
            }
        }

        bool IsAllowed()
        {
            if (!Config.Enabled) return false;
            if (Time.frameCount - lastGateFrame >= 30 || lastGateFrame < 0)
            {
                lastGateFrame = Time.frameCount;
                try { lastAllowed = string.IsNullOrEmpty(modsDir) || ManagerState.IsEnabled(modsDir, Mod.Name); }
                catch { lastAllowed = true; }
            }
            return lastAllowed;
        }

        static bool IsSafeToToggleOpen()
        {
            // F9 / F11 核心管理器打开时屏蔽
            if (ModBus.IsCoreOverlayOpen()) return false;
            // 仅在非养成模式的真实换场 Loading 界面屏蔽（养成模式 loadedLevelName 恒为 "Loading" 但 m_bUIDevelop=true）
            bool inDev = false;
            try
            {
                Type gg = Util.Find("GameGlobal");
                FieldInfo f = gg != null ? gg.GetField("m_bUIDevelop", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) : null;
                if (f != null) { object v = f.GetValue(null); inDev = v is bool && (bool)v; }
            }
            catch { }
            string level = Application.loadedLevelName ?? "";
            if (!inDev && level.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            // 正在输文字时不误触
            try
            {
                Type inpT = Ngui.T("UIInput");
                if (inpT != null)
                {
                    FieldInfo sel = inpT.GetField("selection", BindingFlags.Public | BindingFlags.Static);
                    if (sel != null && sel.GetValue(null) != null) return false;
                }
            }
            catch { }
            return true;
        }

        void Update()
        {
            try
            {
                bool allowed = IsAllowed();
                SyncBus(allowed);
                if (!allowed)
                {
                    if (CodexUI.IsOpen) CodexUI.Close();
                    return;
                }

                // 统一热键开关（默认 F1，支持多键组合）
                if (HotkeyClient.IsDown("wuxiacodex.toggle"))
                {
                    if (CodexUI.IsOpen)
                    {
                        CodexUI.Close();
                        return;
                    }
                    if (IsSafeToToggleOpen())
                    {
                        CodexUI.Open(null);
                        return;
                    }
                }

                if (CodexUI.IsOpen)
                {
                    CodexUI.Tick();
                }
            }
            catch (Exception ex)
            {
                Errors.Record("codex.tick", ex);
            }
        }

        void OnDestroy()
        {
            SyncBus(false);
        }
    }
}
