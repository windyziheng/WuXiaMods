// Bootstrap.cs - HotkeyManager 核心 Mod 入口、原生按键挂钩安装与常驻主循环驱动。
using System;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Commands.ModCommand;
            ReplCore.ExtraHelp = Commands.ModHelp();
            ModBus.RegisterOverlay("HotkeyManager", true, delegate { return HotkeyUI.IsOpen; }, HotkeyUI.Close);

            ModEntry.Run("HotkeyManager", new ModHooks
            {
                Configure = delegate
                {
                    HotkeyRegistry.Load();
                    InputHook.Install();
                    StorySkipController.SyncNativeGate();
                    if (HotkeyUI.IsOpen) HotkeyUI.RefreshAllRows();
                },
                AfterAttach = delegate
                {
                    HotkeyDriver.Ensure();
                },
                Tick = null,
                Command = ReplCore.Execute,
            });
        }
    }

    // 常驻驱动器（全局核心模块，确保场景切换不销毁并持续驱动输入引擎与快捷键界面）
    public sealed class HotkeyDriver : MonoBehaviour
    {
        static HotkeyDriver instance;

        public static void Ensure()
        {
            if (instance != null) return;
            try
            {
                GameObject go = new GameObject("HotkeyManagerDriver");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<HotkeyDriver>();
            }
            catch (Exception e)
            {
                Errors.Record("hk.driver.ensure", e);
                Log.Line("HotkeyDriver.Ensure failed: " + e.Message);
            }
        }

        void Update()
        {
            try
            {
                HotkeyEngine.Tick();
                HotkeyUI.Tick();
                StorySkipController.Tick();
            }
            catch (Exception e)
            {
                Errors.Record("hk.tick", e);
                Log.Line("HotkeyDriver tick error: " + e.GetType().Name + ": " + e.Message);
            }
        }

        void LateUpdate()
        {
            try
            {
                MapMoveController.TickLate();
            }
            catch (Exception e)
            {
                Errors.Record("hk.late", e);
                Log.Line("HotkeyDriver late error: " + e.GetType().Name + ": " + e.Message);
            }
        }

        void OnLevelWasLoaded(int level)
        {
            try
            {
                RightClickEsc.EnsureUiPressGuard();
                MapMoveController.OnSceneChanged();
                StorySkipController.OnSceneChanged();
            }
            catch { }
        }
    }
}
