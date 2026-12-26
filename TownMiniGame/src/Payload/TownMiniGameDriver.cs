// TownMiniGameDriver.cs - 常开驱动器（自读 ModManager 门控，停用立即还原全部对话选项与小游戏时间，零残留）。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace TownMiniGame
{
    public class TownMiniGameDriver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;
        string lastScene = "";

        public static bool IsGateEnabled { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find("TownMiniGameDriver") != null) return;
            GameObject go = new GameObject("TownMiniGameDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<TownMiniGameDriver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = (modsDir == null || ManagerState.IsEnabled(modsDir, Mod.Name)) && Config.Enabled;
            }
            catch { gateEnabled = Config.Enabled; }
            IsGateEnabled = gateEnabled;
            try { lastScene = Application.loadedLevelName ?? ""; } catch { }
        }

        void Update()
        {
            string curScene = "";
            try { curScene = Application.loadedLevelName ?? ""; } catch { }
            if (!string.Equals(curScene, lastScene, StringComparison.Ordinal))
            {
                lastScene = curScene;
                CraftTalkInjector.OnSceneChanged();
                MapSmallGameTimeTuner.OnSceneChanged();
            }

            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = (modsDir == null || ManagerState.IsEnabled(modsDir, Mod.Name)) && Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }
                catch
                {
                    gateEnabled = Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }

                if (gateEnabled && !wasEnabled)
                {
                    Log.Line("gate: ENABLED - town minigame enhancements active");
                    CraftTalkInjector.OnConfigChanged();
                    MapSmallGameTimeTuner.OnConfigChanged();
                }
                else if (!gateEnabled && (wasEnabled || CraftTalkInjector.HasInjectedSlot || MapSmallGameTimeTuner.HasActiveOverrides))
                {
                    Log.Line("gate: DISABLED - restoring talk options and smallgame times");
                    CraftTalkInjector.Teardown();
                    MapSmallGameTimeTuner.Teardown();
                }
                wasEnabled = gateEnabled;
            }

            if (!gateEnabled)
            {
                if (CraftTalkInjector.HasInjectedSlot) CraftTalkInjector.Teardown();
                if (MapSmallGameTimeTuner.HasActiveOverrides) MapSmallGameTimeTuner.Teardown();
                return;
            }

            try
            {
                CraftTalkInjector.Tick();
                MapSmallGameTimeTuner.Tick();
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.tick", e);
                if (Config.Verbose) Log.Line("townminigame tick " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
