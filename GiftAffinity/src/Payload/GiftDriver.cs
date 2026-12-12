// GiftDriver.cs - 常开驱动器（自读 ModManager 门控，停用立即销毁全部叠加控件，零残留）。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace GiftAffinity
{
    public class GiftDriver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static bool IsGateEnabled { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find("GiftAffinityDriver") != null) return;
            GameObject go = new GameObject("GiftAffinityDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<GiftDriver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = (modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true) && Config.Enabled;
            }
            catch { gateEnabled = Config.Enabled; }
            IsGateEnabled = gateEnabled;
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name) && Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }
                catch
                {
                    gateEnabled = Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }

                if (gateEnabled && !wasEnabled)
                {
                    Log.Line("gate: ENABLED - resuming relay gift affinity overlay");
                    RelayOverlay.MarkDirty();
                }
                else if (!gateEnabled && (wasEnabled || RelayOverlay.HasOverlayObjects))
                {
                    Log.Line("gate: DISABLED - tearing down relay gift affinity overlay");
                    RelayOverlay.Teardown();
                }
                wasEnabled = gateEnabled;
            }

            if (!gateEnabled) return;

            try
            {
                RelayOverlay.Tick();
            }
            catch (Exception e)
            {
                Errors.Record("overlay.tick", e);
                Log.Line("overlay tick " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
