// Driver.cs - always-on driver that ties the letterbox to the ModManager gate.
//
// The shared Runner suspends its TickHook when a mod is disabled in the ModManager,
// which would leave the letterbox / sizing border applied with no chance to restore.
// WindowScale therefore drives itself from a plain (non-gated) MonoBehaviour that
// reads manager.txt directly: enabled + windowed -> apply; otherwise -> restore.
// LateUpdate runs after all game Update/Coroutines to keep camera rects locked and
// remap world-to-NGUI overlay coordinates via OverlayFixer.
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace WindowScale
{
    public class Driver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        string modsDir;

        public static void Ensure()
        {
            if (GameObject.Find("WindowScaleDriver") != null) return;
            GameObject go = new GameObject("WindowScaleDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true;
            }
            catch { gateEnabled = true; }
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name);
                }
                catch { gateEnabled = true; }
            }
            try { Engine.SetActive(gateEnabled && !Screen.fullScreen); }
            catch (Exception e) { Errors.Record("driver", e); Log.Line("driver " + e.GetType().Name + ": " + e.Message); }
        }

        void LateUpdate()
        {
            if (!Engine.IsApplied) return;
            try
            {
                Engine.EnforceCameraRectsLate();
                OverlayFixer.LateUpdateFix();
            }
            catch (Exception e)
            {
                Errors.Record("driver.late", e);
                Log.Line("driver.late " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
